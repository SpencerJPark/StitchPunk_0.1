// Copyright (c) 2026 Spencer Park. All rights reserved.

using System.Collections.Generic;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;
using UnityEngine;
using UnityEngine.Rendering;

namespace DotsAnimationToolkit.Authoring
{
    internal static class MergedGroupBaking
    {
        // Null = the actor bakes layered, exactly as before.
        public static MergedBoneLayout Bake(
            Baker<ActorAuthoring> baker,
            Entity actorEntity,
            ActorAuthoring authoring,
            RigAsset rig,
            VatTextureSetAsset vatTextures,
            BlobAssetReference<ClipRegistryBlob> registry)
        {
            MergedBoneLayout layout = MergedBoneLayoutBuilder.Build(rig, vatTextures);
            if (layout == null)
            {
                return null;
            }

            baker.DependsOn(rig);
            baker.DependsOn(vatTextures);

            Transform actorRoot = authoring.transform;
            Dictionary<string, int> boneIndexByNodePath = new Dictionary<string, int>();
            List<Transform> boneNodes = new List<Transform>();
            for (int boneIndex = 0; boneIndex < layout.bones.Count; boneIndex++)
            {
                string nodePath = layout.bones[boneIndex].nodePath;
                Transform boneNode = FindNode(actorRoot, nodePath);
                boneNodes.Add(boneNode);
                if (!boneIndexByNodePath.ContainsKey(nodePath))
                {
                    boneIndexByNodePath.Add(nodePath, boneIndex);
                }
            }

            Transform parentNode = ResolveMergedRootParentNode(authoring, rig, layout, boneNodes);

            // One merged mesh needs no separate root to hold several together: the mesh's own entity is the root.
            int vatGroupCount = 0;
            for (int groupIndex = 0; groupIndex < layout.groups.Count; groupIndex++)
            {
                vatGroupCount += layout.groups[groupIndex].isPlain ? 0 : 1;
            }
            bool bodyIsVisualRoot = vatGroupCount == 1;
            bool bodyHangsFromActor = bodyIsVisualRoot && authoring.mergedBodyHangsFromActor;
            Entity mergedRootEntity = bodyIsVisualRoot ? Entity.Null : CreateMergedRootEntity(baker, authoring, parentNode);

            DynamicBuffer<MergedGroupRef> groupRefs = baker.AddBuffer<MergedGroupRef>(actorEntity);
            for (int groupIndex = 0; groupIndex < layout.groups.Count; groupIndex++)
            {
                MergedGroupLayoutEntry group = layout.groups[groupIndex];
                if (group.part.runtimeMesh != null)
                {
                    baker.DependsOn(group.part.runtimeMesh);
                }
                if (group.isPlain)
                {
                    continue;
                }
                Entity groupParentEntity = mergedRootEntity;
                if (bodyIsVisualRoot)
                {
                    groupParentEntity = bodyHangsFromActor ? actorEntity : baker.GetEntity(parentNode, TransformUsageFlags.Dynamic);
                }
                Entity groupEntity = CreateVatGroupEntity(baker, actorEntity, authoring, rig, registry, group, groupParentEntity);
                groupRefs.Add(new MergedGroupRef { group = groupEntity });
                if (bodyIsVisualRoot)
                {
                    mergedRootEntity = groupEntity;
                    if (!bodyHangsFromActor)
                    {
                        // Same cancel the separate root carried: the mesh is in actor space, its parent may not be.
                        Matrix4x4 parentInActorSpace = authoring.transform.worldToLocalMatrix * parentNode.localToWorldMatrix;
                        baker.AddComponent(groupEntity, new PostTransformMatrix { Value = ToFloat4x4(parentInActorSpace.inverse) });
                    }
                }
            }

            BlobAssetReference<MergedRigBlob> blob = BuildBlob(layout, rig, registry);
            baker.AddBlobAsset(ref blob, out Unity.Entities.Hash128 blobHash);
            baker.AddComponent(actorEntity, new MergedRig { Value = blob, visualRoot = mergedRootEntity });
            baker.AddComponent(actorEntity, new ActorPoseRow { row = MergedPose.NoPoseRow });

            BakeStripAndFollowers(
                baker, actorEntity, authoring, rig, layout, boneIndexByNodePath, mergedRootEntity, bodyHangsFromActor ? parentNode : null);
            return layout;
        }

        // The body hangs from the actor, so the objects that used to sit between them hold nothing an entity is needed for.
        private static void StripEmptyObjectsBetweenActorAndBody(
            Baker<ActorAuthoring> baker, DynamicBuffer<MergedPieceStrip> strips, Transform actorRoot, Transform formerBodyParent)
        {
            for (Transform node = formerBodyParent; node != null && node != actorRoot; node = node.parent)
            {
                strips.Add(new MergedPieceStrip { piece = baker.GetEntity(node, TransformUsageFlags.None) });
            }
        }

        // A bone of a VAT group, or a plain group's member other than its anchor.
        public static bool IsStrippedTarget(MergedBoneLayout layout, uint targetStableId)
        {
            if (layout == null)
            {
                return false;
            }
            int ignoredBoneIndex;
            if (layout.TryGetBone(targetStableId, out ignoredBoneIndex))
            {
                return true;
            }
            for (int groupIndex = 0; groupIndex < layout.groups.Count; groupIndex++)
            {
                MergedGroupLayoutEntry group = layout.groups[groupIndex];
                if (!group.isPlain || group.group.memberTargetIds == null)
                {
                    continue;
                }
                if (targetStableId != group.anchorTargetStableId && group.group.memberTargetIds.Contains(targetStableId))
                {
                    return true;
                }
            }
            return false;
        }

        private static Transform FindNode(Transform actorRoot, string nodePath)
        {
            return string.IsNullOrEmpty(nodePath) ? actorRoot : actorRoot.Find(nodePath);
        }

        private static string PathFromRoot(Transform actorRoot, Transform node)
        {
            if (node == actorRoot)
            {
                return string.Empty;
            }
            string path = node.name;
            Transform walker = node.parent;
            while (walker != null && walker != actorRoot)
            {
                path = walker.name + "/" + path;
                walker = walker.parent;
            }
            return path;
        }

        // The deepest declared billboard root that is an ancestor-or-self of every bone node; the actor transform otherwise.
        private static Transform ResolveMergedRootParentNode(ActorAuthoring authoring, RigAsset rig, MergedBoneLayout layout, List<Transform> boneNodes)
        {
            List<string> unresolvedRoots = new List<string>();
            List<ResolvedBillboardRoot> resolvedRoots = BillboardRootResolver.Resolve(rig, authoring.transform, unresolvedRoots);
            Transform best = authoring.transform;
            int bestDepth = 0;
            for (int rootIndex = 0; rootIndex < resolvedRoots.Count; rootIndex++)
            {
                Transform candidate = resolvedRoots[rootIndex].node;
                // IsChildOf is true for the node itself, and a merged node is stripped from the entity world.
                if (layout.IsMergedNodePath(PathFromRoot(authoring.transform, candidate)))
                {
                    continue;
                }
                bool containsEveryBone = true;
                for (int boneIndex = 0; boneIndex < boneNodes.Count; boneIndex++)
                {
                    if (boneNodes[boneIndex] == null || !boneNodes[boneIndex].IsChildOf(candidate))
                    {
                        containsEveryBone = false;
                        break;
                    }
                }
                if (!containsEveryBone)
                {
                    continue;
                }
                int depth = 0;
                for (Transform walker = candidate; walker != null && walker != authoring.transform; walker = walker.parent)
                {
                    depth++;
                }
                if (depth > bestDepth)
                {
                    best = candidate;
                    bestDepth = depth;
                }
            }
            return best;
        }

        private static float4x4 ToFloat4x4(Matrix4x4 matrix)
        {
            return new float4x4(
                matrix.GetColumn(0),
                matrix.GetColumn(1),
                matrix.GetColumn(2),
                matrix.GetColumn(3));
        }

        // TRS(position, EulerZXY(rotation), 1) x Scale(scale) == local for a matrix without shear; a mirror becomes a negative scale.x.
        private static TargetRestPose DecomposeToRestPose(Matrix4x4 local)
        {
            Vector3 column0 = local.GetColumn(0);
            Vector3 column1 = local.GetColumn(1);
            Vector3 column2 = local.GetColumn(2);
            Vector3 scale = new Vector3(column0.magnitude, column1.magnitude, column2.magnitude);
            float determinant = Vector3.Dot(Vector3.Cross(column0, column1), column2);
            if (determinant < 0f)
            {
                scale.x = -scale.x;
                column0 = -column0;
            }
            Quaternion rotation = Quaternion.LookRotation(column2 / scale.z, column1 / scale.y);
            return new TargetRestPose
            {
                localPosition = (Vector3)local.GetColumn(3),
                rotation = RestPoseCapture.ExtractZxyEulerRadians(rotation),
                scale = scale,
                restSliceIndex = 0
            };
        }

        // Additional entities get no hierarchy from Unity; None would make the transform baker strip the manual
        // Parent / LocalTransform / LocalToWorld below, ManualOverride makes it skip the entity.
        private static Entity CreateChildEntity(
            Baker<ActorAuthoring> baker,
            string entityName,
            Entity parentEntity,
            LocalTransform localTransform,
            float4x4 localToWorld)
        {
            Entity entity = baker.CreateAdditionalEntity(TransformUsageFlags.ManualOverride, false, entityName);
            baker.AddComponent(entity, new Parent { Value = parentEntity });
            baker.AddComponent(entity, localTransform);
            baker.AddComponent(entity, new LocalToWorld { Value = localToWorld });
            return entity;
        }

        // The full inverse rides in PostTransformMatrix so a non-uniform or mirrored billboard parent still cancels exactly.
        private static Entity CreateMergedRootEntity(Baker<ActorAuthoring> baker, ActorAuthoring authoring, Transform parentNode)
        {
            Entity parentEntity = baker.GetEntity(parentNode, TransformUsageFlags.Dynamic);
            Matrix4x4 parentInActorSpace = authoring.transform.worldToLocalMatrix * parentNode.localToWorldMatrix;
            float4x4 inverseMatrix = ToFloat4x4(parentInActorSpace.inverse);
            Entity entity = CreateChildEntity(
                baker, "Merged Root", parentEntity, LocalTransform.Identity, ToFloat4x4(authoring.transform.localToWorldMatrix));
            baker.AddComponent(entity, new PostTransformMatrix { Value = inverseMatrix });
            return entity;
        }

        private static Entity CreateVatGroupEntity(
            Baker<ActorAuthoring> baker,
            Entity actorEntity,
            ActorAuthoring authoring,
            RigAsset rig,
            BlobAssetReference<ClipRegistryBlob> registry,
            MergedGroupLayoutEntry group,
            Entity mergedRootEntity)
        {
            Entity entity = CreateChildEntity(baker, "Merged Group " + group.group.displayName, mergedRootEntity, LocalTransform.Identity, float4x4.identity);

            baker.AddComponent(entity, new VatFrameAProperty { Value = 0f });
            baker.AddComponent(entity, new VatFrameBProperty { Value = 0f });
            baker.AddComponent(entity, new VatBlendProperty { Value = 0f });
            baker.AddComponent(entity, new VatPoseRowProperty { Value = MergedPose.NoPoseRow });
            baker.AddComponent(entity, new VatBoneColumnProperty { Value = group.firstBone });
            baker.AddComponent(entity, new VatDriven { layerIndex = ResolveDrivingLayerIndex(baker, authoring, group.anchorTargetStableId) });
            baker.AddComponent(entity, new VatPartTextureBinding
            {
                boneOrPositionTexture = baker.DependsOn(group.part.boneTexture)
            });
            baker.AddComponent<AnimVisible>(entity);
            baker.AddComponent(entity, new MergedGroup
            {
                actor = actorEntity,
                groupIndex = group.groupIndex,
                firstBoneColumn = group.firstBone,
                boneCount = group.boneCount
            });

            // Set directly instead of through RigPartBakeLink: the job would also append the group to RigPartRef.
            baker.AddComponent(entity, new RigPartBinding
            {
                actorRoot = actorEntity,
                targetIndex = ResolveDenseTargetIndex(registry, group.anchorTargetStableId)
            });

            // The baked copy carries the bone texture; the group's own material stays on the layered pieces.
            Material material = group.part.mergedMaterial != null ? group.part.mergedMaterial : group.group.material;
            baker.DependsOn(material);
            MergedGroupRenderRequest request = new MergedGroupRenderRequest
            {
                mesh = group.part.runtimeMesh,
                material = material,
                layer = authoring.gameObject.layer,
                renderingLayerMask = 1u,
                shadowCastingMode = ShadowCastingMode.On,
                receiveShadows = true,
                lightProbeUsage = LightProbeUsage.Off
            };
            MeshRenderer anchorRenderer = FindAnchorRenderer(authoring, rig, group.anchorTargetStableId);
            if (anchorRenderer != null)
            {
                baker.AddComponent(entity, new MergedGroupAnchorPiece { piece = baker.GetEntity(anchorRenderer.transform, TransformUsageFlags.None) });
            }
            if (anchorRenderer != null)
            {
                request.layer = anchorRenderer.gameObject.layer;
                request.renderingLayerMask = anchorRenderer.renderingLayerMask;
                request.shadowCastingMode = anchorRenderer.shadowCastingMode;
                request.receiveShadows = anchorRenderer.receiveShadows;
                request.lightProbeUsage = anchorRenderer.lightProbeUsage;
            }
            baker.AddComponent(entity, request);
            AddColourRegions(baker, entity, authoring, rig, group.group);
            return entity;
        }

        // A group with colour regions gets one colour per region; the first region keeps the material's own main colour.
        private static void AddColourRegions(
            Baker<ActorAuthoring> baker, Entity groupEntity, ActorAuthoring authoring, RigAsset rig, RigMergeGroup mergeGroup)
        {
            if (mergeGroup.colourRegions == null || mergeGroup.colourRegions.Count == 0)
            {
                return;
            }

            baker.AddComponent(groupEntity, new RegionTintsAProperty { Value = UntintedRegionAt(mergeGroup, 0) });
            baker.AddComponent(groupEntity, new RegionTintsBProperty { Value = UntintedRegionAt(mergeGroup, 1) });
            baker.AddComponent(groupEntity, new RegionTintsCProperty { Value = UntintedRegionAt(mergeGroup, 2) });
            baker.AddComponent(groupEntity, new RegionTintsDProperty { Value = UntintedRegionAt(mergeGroup, 3) });

            DynamicBuffer<MergedGroupColourRegionAnchor> regionAnchors = baker.AddBuffer<MergedGroupColourRegionAnchor>(groupEntity);
            int regionCount = math.min(mergeGroup.colourRegions.Count, RigMergeGroup.MaximumColourRegionCount);
            for (int regionIndex = 0; regionIndex < regionCount; regionIndex++)
            {
                RigMergeColourRegion region = mergeGroup.colourRegions[regionIndex];
                Transform anchorNode = null;
                for (int memberIndex = 0; anchorNode == null && memberIndex < region.memberTargetIds.Count; memberIndex++)
                {
                    MeshRenderer memberRenderer = FindAnchorRenderer(authoring, rig, region.memberTargetIds[memberIndex]);
                    anchorNode = memberRenderer != null ? memberRenderer.transform : null;
                }
                for (int pathIndex = 0; anchorNode == null && pathIndex < region.memberNodePaths.Count; pathIndex++)
                {
                    anchorNode = FindNode(authoring.transform, region.memberNodePaths[pathIndex]);
                }
                regionAnchors.Add(new MergedGroupColourRegionAnchor
                {
                    piece = anchorNode != null ? baker.GetEntity(anchorNode, TransformUsageFlags.None) : Entity.Null
                });
            }
        }

        private static float4 UntintedRegionAt(RigMergeGroup mergeGroup, int regionIndex)
        {
            bool tintLayers = regionIndex < mergeGroup.colourRegions.Count
                && mergeGroup.colourRegions[regionIndex].tintMode == RigMergeRegionTintMode.TintedLayers;
            return PackedTintMath.UntintedRegion(tintLayers);
        }

        private static MeshRenderer FindAnchorRenderer(ActorAuthoring authoring, RigAsset rig, uint anchorTargetStableId)
        {
            for (int targetIndex = 0; rig.targets != null && targetIndex < rig.targets.Count; targetIndex++)
            {
                if (rig.targets[targetIndex] != null && rig.targets[targetIndex].stableId == anchorTargetStableId)
                {
                    Transform node = FindNode(authoring.transform, rig.targets[targetIndex].sourceNodePath);
                    return node != null ? node.GetComponent<MeshRenderer>() : null;
                }
            }
            return null;
        }

        private static byte ResolveDrivingLayerIndex(Baker<ActorAuthoring> baker, ActorAuthoring authoring, uint anchorTargetStableId)
        {
            RigTargetAuthoring[] targets = baker.GetComponentsInChildren<RigTargetAuthoring>(authoring.gameObject);
            for (int targetIndex = 0; targetIndex < targets.Length; targetIndex++)
            {
                if (targets[targetIndex].targetStableId == anchorTargetStableId)
                {
                    return (byte)math.clamp(targets[targetIndex].vatDrivingLayerIndex, 0, ActorProfileAsset.MaxLayerCount - 1);
                }
            }
            return 0;
        }

        private static int ResolveDenseTargetIndex(BlobAssetReference<ClipRegistryBlob> registry, uint targetStableId)
        {
            if (!registry.IsCreated)
            {
                return -1;
            }
            int denseTargetIndex;
            return ClipRegistryApi.TryResolveTarget(ref registry.Value, new TargetId(targetStableId), out denseTargetIndex)
                ? denseTargetIndex
                : -1;
        }

        private static BlobAssetReference<MergedRigBlob> BuildBlob(MergedBoneLayout layout, RigAsset rig, BlobAssetReference<ClipRegistryBlob> registry)
        {
            BlobBuilder builder = new BlobBuilder(Allocator.Temp);
            ref MergedRigBlob root = ref builder.ConstructRoot<MergedRigBlob>();
            BlobBuilderArray<MergedBoneBlob> bones = builder.Allocate(ref root.bones, layout.bones.Count);
            BlobBuilderArray<float4x4> restBoneInverse = builder.Allocate(ref root.restBoneInverse, layout.bones.Count);
            for (int boneIndex = 0; boneIndex < layout.bones.Count; boneIndex++)
            {
                MergedBoneLayoutEntry entry = layout.bones[boneIndex];
                Matrix4x4 local = entry.restLocalToParentBone;
                bones[boneIndex] = new MergedBoneBlob
                {
                    targetIndex = ResolveDenseTargetIndex(registry, entry.targetStableId),
                    parentMergedBone = entry.parentBone,
                    restPose = DecomposeToRestPose(local),
                    groupIndex = entry.groupIndex,
                    boneIndex = entry.boneIndexInGroup,
                    bodySourceBone = entry.bodySourceBone
                };
                restBoneInverse[boneIndex] = ToFloat4x4(entry.restRootMatrix.inverse);
            }
            BlobAssetReference<MergedRigBlob> blob = builder.CreateBlobAssetReference<MergedRigBlob>(Allocator.Persistent);
            builder.Dispose();
            return blob;
        }

        private static void BakeStripAndFollowers(
            Baker<ActorAuthoring> baker,
            Entity actorEntity,
            ActorAuthoring authoring,
            RigAsset rig,
            MergedBoneLayout layout,
            Dictionary<string, int> boneIndexByNodePath,
            Entity mergedRootEntity,
            Transform emptyParentToStripOrNull)
        {
            Transform actorRoot = authoring.transform;
            HashSet<string> plainAnchorPaths = new HashSet<string>();
            for (int groupIndex = 0; groupIndex < layout.groups.Count; groupIndex++)
            {
                if (!layout.groups[groupIndex].isPlain)
                {
                    continue;
                }
                for (int targetIndex = 0; rig.targets != null && targetIndex < rig.targets.Count; targetIndex++)
                {
                    RigTargetDefinition target = rig.targets[targetIndex];
                    if (target != null && target.stableId == layout.groups[groupIndex].anchorTargetStableId)
                    {
                        plainAnchorPaths.Add(target.sourceNodePath ?? string.Empty);
                    }
                }
            }

            DynamicBuffer<MergedPieceStrip> strips = baker.AddBuffer<MergedPieceStrip>(actorEntity);
            DynamicBuffer<MergedFollowerLink> followers = baker.AddBuffer<MergedFollowerLink>(actorEntity);
            if (emptyParentToStripOrNull != null)
            {
                StripEmptyObjectsBetweenActorAndBody(baker, strips, actorRoot, emptyParentToStripOrNull);
            }
            Transform[] allNodes = actorRoot.GetComponentsInChildren<Transform>(true);

            for (int nodeIndex = 0; nodeIndex < allNodes.Length; nodeIndex++)
            {
                Transform node = allNodes[nodeIndex];
                if (node == actorRoot)
                {
                    continue;
                }
                string nodePath = PathFromRoot(actorRoot, node);
                if (!IsStrippedNode(layout, plainAnchorPaths, nodePath))
                {
                    continue;
                }
                strips.Add(new MergedPieceStrip { piece = baker.GetEntity(node, TransformUsageFlags.None) });

                int boneIndex = FindRiddenBoneIndex(actorRoot, node, boneIndexByNodePath);
                Transform boneNode = boneIndex >= 0 ? FindNode(actorRoot, layout.bones[boneIndex].nodePath) : actorRoot;
                for (int childIndex = 0; childIndex < node.childCount; childIndex++)
                {
                    Transform child = node.GetChild(childIndex);
                    if (IsStrippedNode(layout, plainAnchorPaths, PathFromRoot(actorRoot, child)))
                    {
                        continue;
                    }
                    followers.Add(new MergedFollowerLink
                    {
                        follower = baker.GetEntity(child, TransformUsageFlags.Dynamic),
                        mergedRoot = mergedRootEntity,
                        mergedBoneIndex = boneIndex,
                        restLocalMatrix = ToFloat4x4(boneNode.worldToLocalMatrix * child.localToWorldMatrix)
                    });
                }
            }
        }

        private static bool IsStrippedNode(MergedBoneLayout layout, HashSet<string> plainAnchorPaths, string nodePath)
        {
            return layout.IsMergedNodePath(nodePath) && !plainAnchorPaths.Contains(nodePath);
        }

        // The node itself when it is a bone, else its nearest ancestor bone; -1 = the visual root.
        private static int FindRiddenBoneIndex(Transform actorRoot, Transform node, Dictionary<string, int> boneIndexByNodePath)
        {
            for (Transform walker = node; walker != null; walker = walker.parent)
            {
                int boneIndex;
                if (boneIndexByNodePath.TryGetValue(PathFromRoot(actorRoot, walker), out boneIndex))
                {
                    return boneIndex;
                }
                if (walker == actorRoot)
                {
                    break;
                }
            }
            return -1;
        }
    }
}
