// Copyright (c) 2026 Spencer Park. All rights reserved.

using System.Collections.Generic;
using DotsAnimationToolkit.Authoring;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace DotsAnimationToolkit.Editor
{
    /// <summary>
    /// The GameObject stand-in the clip preview poses: one untextured quad per rig target, posed
    /// every preview tick from the same <c>TargetPose</c> the runtime produces. A GameObject mirror
    /// rather than an editor ECS world, since Entities Graphics outside the default world is
    /// unsupported territory. Shows motion, not art — previewing real artwork is the actor-prefab route.
    /// </summary>
    public sealed class PreviewRigMirror
    {
        private static readonly int ImageIndexPropertyId = Shader.PropertyToID("_ImageIndex");

        private static readonly int ShapeIndexPropertyId = Shader.PropertyToID("_ShapeIndex");
        private static readonly int ShapeBlendTargetPropertyId = Shader.PropertyToID("_ShapeIndexB");
        private static readonly int ShapeBlendPropertyId = Shader.PropertyToID("_ShapeBlend");

        private sealed class ShapePart
        {
            public ShapeSetRendererAuthoring shapeRenderer;
            public BlobAssetReference<ShapeSetLookupBlob> shapeNames;
            public int startingShapeIndex;
            public int sliceOffset; // copied, since a prefab reimport destroys the component
            public ulong shownBakeHash;
            public bool clipDrivesSlice;
        }

        private readonly Dictionary<uint, ShapePart> shapePartsByTargetId = new Dictionary<uint, ShapePart>();

        private GameObject rootObject;
        private readonly List<Transform> partTransforms = new List<Transform>();
        private readonly List<MeshRenderer> partRenderers = new List<MeshRenderer>();
        private readonly Dictionary<uint, int> targetIdToMirrorIndex = new Dictionary<uint, int>();
        private MaterialPropertyBlock propertyBlock;
        // Owned by this mirror: created fresh on every Rebuild, destroyed in Dispose.
        private Material neutralSurfaceMaterial;
        private readonly List<string> borrowedSourceNodePaths = new List<string>();

        /// <summary>Source-prefab node paths whose art a proxy now draws, so the static clone can hide them.</summary>
        public IReadOnlyList<string> BorrowedSourceNodePaths
        {
            get { return borrowedSourceNodePaths; }
        }

        /// <summary>The mirror's root, or null when nothing is built.</summary>
        public GameObject RootObject
        {
            get { return rootObject; }
        }

        /// <summary>How many parts the mirror currently holds.</summary>
        public int PartCount
        {
            get { return partTransforms.Count; }
        }

        // The rig target a mirrored quad stands for, so a click in the viewport can name a part.
        // Searched linearly rather than through a reverse dictionary: a rig has tens of targets,
        // not thousands, and this runs once per click.
        public bool TryGetTargetId(Transform partTransform, out uint targetId)
        {
            foreach (KeyValuePair<uint, int> pair in targetIdToMirrorIndex)
            {
                if (pair.Value < partTransforms.Count && partTransforms[pair.Value] == partTransform)
                {
                    targetId = pair.Key;
                    return true;
                }
            }
            targetId = 0u;
            return false;
        }

        /// <summary>The quad standing for a rig target, or null when the target has none.</summary>
        public Transform GetPartTransform(uint targetId)
        {
            int mirrorIndex;
            if (!targetIdToMirrorIndex.TryGetValue(targetId, out mirrorIndex)
                || mirrorIndex >= partTransforms.Count)
            {
                return null;
            }
            return partTransforms[mirrorIndex];
        }

        /// <summary>
        /// Rebuilds the mirror to match <paramref name="rig"/>. Safe to call repeatedly.
        /// </summary>
        public void Rebuild(RigAsset rig)
        {
            Dispose();

            if (rig == null || rig.targets == null || rig.targets.Count == 0)
            {
                return;
            }

            propertyBlock = new MaterialPropertyBlock();
            rootObject = new GameObject("ClipPreviewMirror");
            rootObject.hideFlags = HideFlags.HideAndDontSave;

            // The whole collection of parts hangs off this one transform, and it sits on the origin
            // deliberately: every part's pose is expressed relative to it, so moving it would move
            // the rig off the point the camera orbits and the floor grid centres on.
            rootObject.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);

            neutralSurfaceMaterial = PreviewSurfaceMaterialResolver.CreateNeutralSurfaceMaterial();

            for (int targetIndex = 0; targetIndex < rig.targets.Count; targetIndex++)
            {
                RigTargetDefinition target = rig.targets[targetIndex];
                if (target == null)
                {
                    continue;
                }

                // The rig's own id accessor, not the serialized field behind it — that one is
                // internal to the authoring assembly and invisible from here.
                uint targetId = target.Id.Value;

                GameObject partObject = GameObject.CreatePrimitive(PrimitiveType.Quad);
                partObject.name = string.IsNullOrEmpty(target.displayName)
                    ? "Target " + targetId.ToString()
                    : target.displayName;
                partObject.hideFlags = HideFlags.HideAndDontSave;
                partObject.transform.SetParent(rootObject.transform, false);

                // The collider would do nothing here but cost physics registration on every rebuild.
                Collider partCollider = partObject.GetComponent<Collider>();
                if (partCollider != null)
                {
                    Object.DestroyImmediate(partCollider);
                }

                MeshRenderer partRenderer = partObject.GetComponent<MeshRenderer>();
                if (partRenderer != null)
                {
                    partRenderer.sharedMaterial = neutralSurfaceMaterial;
                    // A Shape Set Renderer draws no mesh in the static clone, so there is nothing there to hide.
                    if (!TryBorrowShapeSet(rig, target, partObject, partRenderer)
                        && TryBorrowSourceArt(rig, target, partObject, partRenderer))
                    {
                        borrowedSourceNodePaths.Add(target.sourceNodePath);
                    }
                    partRenderer.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
                    partRenderer.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
                    partRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                }

                targetIdToMirrorIndex[targetId] = partTransforms.Count;
                partTransforms.Add(partObject.transform);
                partRenderers.Add(partRenderer);
                ApplyShape(targetId, default);
            }

        }

        // A shape set part draws its set's baked mesh and material, so the preview shows what the game draws.
        private bool TryBorrowShapeSet(RigAsset rig, RigTargetDefinition target, GameObject partObject, MeshRenderer partRenderer)
        {
            ShapeSetRendererAuthoring shapeRenderer = ClipShapeEditing.FindShapeRendererOfTarget(rig, target.Id.Value);
            if (shapeRenderer == null)
            {
                return false;
            }

            ShapePart shapePart = new ShapePart
            {
                shapeRenderer = shapeRenderer,
                clipDrivesSlice = target.kind == TargetKind.FlipbookPlane
            };
            if (!TryReadBakedShapes(shapePart, partObject.GetComponent<MeshFilter>(), partRenderer))
            {
                return false;
            }

            shapePartsByTargetId[target.Id.Value] = shapePart;
            return true;
        }

        private static bool TryReadBakedShapes(ShapePart shapePart, MeshFilter partFilter, MeshRenderer partRenderer)
        {
            ShapeSetAsset shapeSet = shapePart.shapeRenderer.shapeSet;
            if (!ShapeSetValidation.TryResolveShape(
                    shapeSet, shapePart.shapeRenderer.shapeName, out int startingShapeIndex, out string _))
            {
                return false;
            }

            if (shapePart.shapeNames.IsCreated)
            {
                shapePart.shapeNames.Dispose();
            }
            shapePart.shapeNames = ShapeSetLookupBuilder.Build(shapeSet, Allocator.Persistent);
            shapePart.startingShapeIndex = startingShapeIndex;
            shapePart.sliceOffset = shapePart.shapeRenderer.sliceOffset;
            shapePart.shownBakeHash = shapeSet.bakedSourceHash;
            partFilter.sharedMesh = shapeSet.templateMesh;
            partRenderer.sharedMaterial = shapeSet.material;
            return true;
        }

        // A part no key drives shows the shape it starts on, so a scrub never depends on where it was before.
        public void ApplyShape(uint targetId, in ShapeSample sample)
        {
            if (!shapePartsByTargetId.TryGetValue(targetId, out ShapePart shapePart))
            {
                return;
            }

            // Baking the set again renumbers its shapes while this preview is open.
            MeshRenderer partRenderer = partRenderers[targetIdToMirrorIndex[targetId]];
            if (shapePart.shapeRenderer != null && shapePart.shapeRenderer.shapeSet != null
                && shapePart.shapeRenderer.shapeSet.bakedSourceHash != shapePart.shownBakeHash)
            {
                TryReadBakedShapes(shapePart, partRenderer.GetComponent<MeshFilter>(), partRenderer);
            }

            if (!ShapeTrackSampler.TryResolveIndices(
                    ref shapePart.shapeNames.Value, in sample, out int shapeIndex, out int blendTargetIndex, out float blend))
            {
                shapeIndex = shapePart.startingShapeIndex;
                blendTargetIndex = shapePart.startingShapeIndex;
                blend = 0f;
            }

            partRenderer.GetPropertyBlock(propertyBlock);
            propertyBlock.SetFloat(ShapeIndexPropertyId, shapeIndex);
            propertyBlock.SetFloat(ShapeBlendTargetPropertyId, blendTargetIndex);
            propertyBlock.SetFloat(ShapeBlendPropertyId, blend);
            partRenderer.SetPropertyBlock(propertyBlock);
        }

        // Assigns (never edits) the source node's shared mesh and materials, so the animated proxy
        // wears the painted art. Skinned and VAT nodes keep the neutral quad: a VAT material
        // without its frame parameters draws wrong, and a skinned mesh needs its bones.
        private static bool TryBorrowSourceArt(
            RigAsset rig, RigTargetDefinition target, GameObject partObject, MeshRenderer partRenderer)
        {
            if (rig.sourcePrefab == null
                || target.kind != TargetKind.Quad
                || string.IsNullOrEmpty(target.sourceNodePath))
            {
                return false;
            }

            Transform sourceNode = rig.sourcePrefab.transform.Find(target.sourceNodePath);
            if (sourceNode == null)
            {
                return false;
            }

            MeshRenderer sourceRenderer = sourceNode.GetComponent<MeshRenderer>();
            MeshFilter sourceFilter = sourceNode.GetComponent<MeshFilter>();
            if (sourceRenderer == null || sourceFilter == null || sourceFilter.sharedMesh == null)
            {
                return false;
            }

            MeshFilter partFilter = partObject.GetComponent<MeshFilter>();
            if (partFilter == null)
            {
                return false;
            }

            partFilter.sharedMesh = sourceFilter.sharedMesh;
            partRenderer.sharedMaterials = sourceRenderer.sharedMaterials;
            partRenderer.sortingLayerID = sourceRenderer.sortingLayerID;
            partRenderer.sortingOrder = sourceRenderer.sortingOrder;
            return true;
        }

        // Poses the part bound to targetId. Unknown ids are ignored. pose carries rotation in
        // radians (the runtime's unit); dropping the degrees conversion below runs the preview at
        // 57x the authored rotation.
        public void ApplyPose(uint targetId, in TargetPose pose)
        {
            int mirrorIndex;
            if (!targetIdToMirrorIndex.TryGetValue(targetId, out mirrorIndex))
            {
                return;
            }

            Transform partTransform = partTransforms[mirrorIndex];
            partTransform.localPosition = new Vector3(
                pose.localPosition.x, pose.localPosition.y, pose.localPosition.z);
            partTransform.localRotation = Quaternion.Euler(
                pose.rotation.x * Mathf.Rad2Deg,
                pose.rotation.y * Mathf.Rad2Deg,
                pose.rotation.z * Mathf.Rad2Deg);

            // z stays 1: the pose's 2D scale is the authored channel, and zeroing depth scale would
            // collapse the quad rather than leave it flat.
            partTransform.localScale = new Vector3(pose.scale.x, pose.scale.y, pose.scale.z);

            MeshRenderer partRenderer = partRenderers[mirrorIndex];
            if (partRenderer == null || propertyBlock == null)
            {
                return;
            }
            partRenderer.GetPropertyBlock(propertyBlock);
            bool isFixedShapeSlice = shapePartsByTargetId.TryGetValue(targetId, out ShapePart shapePart) && !shapePart.clipDrivesSlice;
            propertyBlock.SetFloat(
                ImageIndexPropertyId, isFixedShapeSlice ? shapePart.sliceOffset : pose.sliceIndex);
            partRenderer.SetPropertyBlock(propertyBlock);
        }

        /// <summary>Destroys the mirror. Idempotent.</summary>
        public void Dispose()
        {
            if (rootObject != null)
            {
                Object.DestroyImmediate(rootObject);
                rootObject = null;
            }
            partTransforms.Clear();
            partRenderers.Clear();
            targetIdToMirrorIndex.Clear();
            borrowedSourceNodePaths.Clear();
            foreach (ShapePart shapePart in shapePartsByTargetId.Values)
            {
                shapePart.shapeNames.Dispose();
            }
            shapePartsByTargetId.Clear();

            // The marker GameObjects were children of rootObject, so destroying it took them with
            // it; only the bookkeeping needs clearing here.
            propertyBlock = null;

            if (neutralSurfaceMaterial != null)
            {
                Object.DestroyImmediate(neutralSurfaceMaterial);
                neutralSurfaceMaterial = null;
            }
        }
    }
}
