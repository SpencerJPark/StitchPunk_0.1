// Copyright (c) 2026 Spencer Park. All rights reserved.

using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace DotsAnimationToolkit.Authoring
{
    /// <summary>Bakes a <see cref="ShapeSetRendererAuthoring"/> onto its set's shared mesh and material.</summary>
    [BakingVersion("dotsanimationtoolkit", 3)]
    public sealed class ShapeSetRendererBaker : Baker<ShapeSetRendererAuthoring>
    {
        private const string MessagePrefix = "[DOTS Animation Toolkit] ";

        /// <inheritdoc />
        public override void Bake(ShapeSetRendererAuthoring authoring)
        {
            ShapeSetAsset shapeSet = authoring.shapeSet;
            DependsOn(shapeSet);
            if (shapeSet != null)
            {
                DependsOn(shapeSet.templateMesh);
                DependsOn(shapeSet.material);
            }

            if (!ShapeSetValidation.TryResolveShape(shapeSet, authoring.shapeName, out int shapeIndex, out string problem))
            {
                Debug.LogError(MessagePrefix + "'" + authoring.name + "' will not draw. " + problem, authoring);
                return;
            }

            bool hasPartBones = authoring.partBones != null && authoring.partBones.Count > 0;
            Entity entity = GetEntity(hasPartBones ? TransformUsageFlags.Dynamic : TransformUsageFlags.Renderable);

            AddComponent(entity, new ShapeIndexProperty { Value = shapeIndex });
            AddComponent(entity, new ShapeBlendTargetProperty { Value = shapeIndex });
            AddComponent(entity, new ShapeBlendProperty { Value = 0f });
            AddComponent(entity, new SpriteSliceProperty { Value = authoring.sliceOffset });

            if (authoring.ownColours)
            {
                // Instanced properties skip the colour conversion a material's colours get. Alpha stays 1 on the base: it feeds the clip.
                Color baseColour = authoring.baseColour.linear;
                baseColour.a = 1f;
                AddComponent(entity, new ShapeBaseColourProperty { Value = (Vector4)baseColour });
                AddComponent(entity, new ShapeSecondColourProperty { Value = (Vector4)authoring.secondColour.linear });
                AddComponent(entity, new ShapeThirdColourProperty { Value = (Vector4)authoring.thirdColour.linear });
            }

            BlobAssetReference<ShapeSetLookupBlob> lookup = ShapeSetLookupBuilder.Build(shapeSet, Allocator.Persistent);
            AddBlobAsset(ref lookup, out Unity.Entities.Hash128 lookupHash);
            AddComponent(entity, new ShapeSetLookup { Value = lookup });

            if (hasPartBones)
            {
                BakePartBones(entity, authoring, shapeSet, shapeIndex);
            }

            // Rig Slot Tracks adds the groups it drives itself; adding them twice is a baking error.
            if (authoring.partFramesFromCode && GetComponent<RigSlotTracksAuthoring>() == null)
            {
                AddComponent(entity, new SlotFramesAProperty { Value = float4.zero });
                AddComponent(entity, new SlotFramesBProperty { Value = float4.zero });
                AddComponent(entity, new SlotFramesCProperty { Value = float4.zero });
                AddComponent(entity, new SlotFramesDProperty { Value = float4.zero });
            }

            AddComponent(entity, new MergedGroupRenderRequest
            {
                mesh = shapeSet.templateMesh,
                material = shapeSet.material,
                layer = GetLayer(),
                renderingLayerMask = 1u,
                shadowCastingMode = authoring.castShadows,
                receiveShadows = authoring.receiveShadows,
                lightProbeUsage = LightProbeUsage.Off,
                boundsPadding = hasPartBones ? authoring.partReach : 0f,
            });
        }

        private void BakePartBones(Entity entity, ShapeSetRendererAuthoring authoring, ShapeSetAsset shapeSet, int shapeIndex)
        {
            AddComponent(entity, new VatPoseRowProperty { Value = MergedPose.NoPoseRow });
            AddComponent(entity, new ShapePoseRow { row = MergedPose.NoPoseRow });
            DynamicBuffer<ShapePartBone> bakedBones = AddBuffer<ShapePartBone>(entity);
            Transform instanceTransform = GetComponent<Transform>();

            for (int entryIndex = 0; entryIndex < authoring.partBones.Count; entryIndex++)
            {
                ShapeSetPartBoneEntry entry = authoring.partBones[entryIndex];
                if (entry == null)
                {
                    continue;
                }

                if (!ShapeSetValidation.TryResolvePart(shapeSet, shapeIndex, entry.partName, out int partId, out string problem))
                {
                    Debug.LogError(
                        MessagePrefix + "Part bone " + entryIndex + " on '" + authoring.name + "' is skipped. " + problem, authoring);
                    continue;
                }

                if (entry.bone == null || entry.bone == instanceTransform || !entry.bone.IsChildOf(instanceTransform))
                {
                    Debug.LogError(
                        MessagePrefix + "Part bone '" + entry.partName + "' on '" + authoring.name
                        + "' is skipped. Its bone must be a child of this object.", authoring);
                    continue;
                }

                // The rest matrix depends on every transform between the bone and this object.
                for (Transform walker = entry.bone; walker != null && walker != instanceTransform; walker = walker.parent)
                {
                    DependsOn(walker);
                }

                Matrix4x4 boneInInstanceSpace = instanceTransform.worldToLocalMatrix * entry.bone.localToWorldMatrix;
                bakedBones.Add(new ShapePartBone
                {
                    bone = GetEntity(entry.bone, TransformUsageFlags.Dynamic),
                    partId = partId,
                    restBoneInverse = boneInInstanceSpace.inverse,
                });
            }
        }
    }
}
