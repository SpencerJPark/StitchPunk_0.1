// Copyright (c) 2026 Spencer Park. All rights reserved.

using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;

namespace DotsAnimationToolkit
{
    /// <summary>Owns the pose-row store singleton and its GPU texture; uploads rows written this frame.</summary>
    [UpdateInGroup(typeof(AnimationToolkitPresentationSystemGroup))]
    [UpdateAfter(typeof(AnimationToolkitRagdollSystemGroup))]
    public partial class PoseRowTextureSystem : SystemBase
    {
        private const int DefaultRowCount = 1024;

        private static readonly int PoseRowTexId = Shader.PropertyToID("_ToolkitPoseRowTex");
        private static readonly int PoseRowTexelParamsId = Shader.PropertyToID("_ToolkitPoseRowTexelParams");

        private Texture2D poseRowTexture;
        private Entity storeEntity;
        private NativeArray<float4> ownedTexels;
        private PoseRowAllocator ownedAllocator;
        private NativeReference<int> ownedDirty;
        private NativeArray<Entity> ownedOwners;
        private NativeReference<JobHandle> ownedPendingShapeWrites;
        private NativeReference<int> ownedShapeRowsChanged;
        private int updateCount;

        private const int OwnerSweepInterval = 30;

        // Main thread only; writers call this after changing a row.
        public static void MarkDirty(ref PoseRowStore store)
        {
            if (store.dirty.IsCreated)
            {
                store.dirty.Value = 1;
            }
        }

        protected override void OnUpdate()
        {
            if (!ownedTexels.IsCreated)
            {
                CreateStoreAndTexture();
            }

            updateCount++;
            if (updateCount % OwnerSweepInterval == 0)
            {
                SweepRowsOfDestroyedOwners();
            }

            // Only the shape job is waited for, never every job that reads the store: ragdoll jobs keep running.
            ownedPendingShapeWrites.Value.Complete();
            ownedPendingShapeWrites.Value = default;
            if (ownedShapeRowsChanged.Value != 0)
            {
                ownedDirty.Value = 1;
                ownedShapeRowsChanged.Value = 0;
            }

            if (ownedDirty.Value != 0)
            {
                // Writers read the singleton by value, so finish any job that touches it before reading texels.
                CompleteDependency();
                EntityManager.CompleteDependencyBeforeRW<PoseRowStore>();
                int highestRowInUse = FindHighestRowInUse();
                if (highestRowInUse >= 0)
                {
                    // Apply still uploads the whole CPU copy; the saving is only the CPU-side copy of unused rows. Unity 6 has no partial Texture2D upload.
                    int usedTexelCount = (highestRowInUse + 1) * PoseRowStore.BonesPerRow * PoseRowStore.TexelsPerBone;
                    NativeArray<float4> textureTexels = poseRowTexture.GetPixelData<float4>(0);
                    NativeArray<float4>.Copy(ownedTexels, 0, textureTexels, 0, usedTexelCount);
                    poseRowTexture.Apply(false, false);
                }
                ownedDirty.Value = 0;
            }

            Shader.SetGlobalTexture(PoseRowTexId, poseRowTexture);
            Shader.SetGlobalVector(PoseRowTexelParamsId, new Vector4(poseRowTexture.width, poseRowTexture.height, 0f, 0f));
        }

        private int FindHighestRowInUse()
        {
            for (int row = ownedOwners.Length - 1; row >= 0; row--)
            {
                if (ownedOwners[row] != Entity.Null)
                {
                    return row;
                }
            }
            return -1;
        }

        // A destroyed actor never runs the ragdoll release, so its row would be held forever.
        private void SweepRowsOfDestroyedOwners()
        {
            for (int row = 0; row < ownedOwners.Length; row++)
            {
                Entity owner = ownedOwners[row];
                if (owner != Entity.Null && !EntityManager.Exists(owner))
                {
                    ownedAllocator.Free(row);
                    ownedOwners[row] = Entity.Null;
                }
            }
        }

        private void CreateStoreAndTexture()
        {
            int rowCount = DefaultRowCount;
            if (SystemAPI.HasSingleton<PoseRowTextureConfig>())
            {
                int configuredRowCount = SystemAPI.GetSingleton<PoseRowTextureConfig>().rowCount;
                if (configuredRowCount > 0)
                {
                    rowCount = configuredRowCount;
                }
            }

            int bonesPerRowTexels = PoseRowStore.BonesPerRow * PoseRowStore.TexelsPerBone;
            ownedTexels = new NativeArray<float4>(rowCount * bonesPerRowTexels, Allocator.Persistent, NativeArrayOptions.UninitializedMemory);
            for (int texelIndex = 0; texelIndex < ownedTexels.Length; texelIndex += PoseRowStore.TexelsPerBone)
            {
                ownedTexels[texelIndex] = new float4(1f, 0f, 0f, 0f);
                ownedTexels[texelIndex + 1] = new float4(0f, 1f, 0f, 0f);
                ownedTexels[texelIndex + 2] = new float4(0f, 0f, 1f, 0f);
            }
            ownedAllocator = new PoseRowAllocator(rowCount, Allocator.Persistent);
            ownedDirty = new NativeReference<int>(1, Allocator.Persistent);
            ownedOwners = new NativeArray<Entity>(rowCount, Allocator.Persistent, NativeArrayOptions.ClearMemory);
            ownedPendingShapeWrites = new NativeReference<JobHandle>(Allocator.Persistent);
            ownedShapeRowsChanged = new NativeReference<int>(Allocator.Persistent);

            poseRowTexture = new Texture2D(bonesPerRowTexels, rowCount, TextureFormat.RGBAFloat, false, true);
            poseRowTexture.name = "Toolkit Pose Rows";
            poseRowTexture.filterMode = FilterMode.Point;
            poseRowTexture.wrapMode = TextureWrapMode.Clamp;
            poseRowTexture.hideFlags = HideFlags.HideAndDontSave;

            storeEntity = EntityManager.CreateEntity();
            EntityManager.AddComponentData(storeEntity, new PoseRowStore
            {
                texels = ownedTexels,
                rowCount = rowCount,
                allocator = ownedAllocator,
                owners = ownedOwners,
                dirty = ownedDirty,
                pendingShapeWrites = ownedPendingShapeWrites,
                shapeRowsChanged = ownedShapeRowsChanged,
            });
        }

        protected override void OnDestroy()
        {
            if (ownedPendingShapeWrites.IsCreated)
            {
                ownedPendingShapeWrites.Value.Complete();
                ownedPendingShapeWrites.Dispose();
            }
            if (ownedShapeRowsChanged.IsCreated)
            {
                ownedShapeRowsChanged.Dispose();
            }
            if (ownedTexels.IsCreated)
            {
                ownedTexels.Dispose();
            }
            if (ownedAllocator.IsCreated)
            {
                ownedAllocator.Dispose();
            }
            if (ownedDirty.IsCreated)
            {
                ownedDirty.Dispose();
            }
            if (ownedOwners.IsCreated)
            {
                ownedOwners.Dispose();
            }
            if (poseRowTexture != null)
            {
                if (Application.isPlaying)
                {
                    Object.Destroy(poseRowTexture);
                }
                else
                {
                    Object.DestroyImmediate(poseRowTexture);
                }
            }
        }
    }
}
