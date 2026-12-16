// Copyright (c) 2026 Spencer Park. All rights reserved.

using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;
using Unity.Transforms;

namespace DotsAnimationToolkit
{
    /// <summary>
    /// Moves the parts of a fused shape: writes each <see cref="ShapePartBone"/>'s movement since rest into the
    /// instance's pose row, which the shape set shaders read by part id. The instance stays in its shared draw.
    /// </summary>
    // The bones' LocalTransforms are walked directly: LocalToWorld is still last frame's here.
    [UpdateInGroup(typeof(AnimationToolkitPresentationSystemGroup))]
    [UpdateAfter(typeof(TransformApplySystem))]
    [UpdateAfter(typeof(AnimationToolkitRagdollSystemGroup))]
    [UpdateBefore(typeof(PoseRowTextureSystem))]
    [BurstCompile]
    public partial struct ShapePartPoseSystem : ISystem
    {
        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<PoseRowStore>();
            state.RequireForUpdate<ShapePartBone>();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            PoseRowStore poseRowStore = SystemAPI.GetSingletonRW<PoseRowStore>().ValueRO;
            if (!poseRowStore.pendingShapeWrites.IsCreated)
            {
                return;
            }

            TakeRowsForInstancesWithoutOne(ref state, ref poseRowStore);

            WriteShapePartPosesJob writeJob = new WriteShapePartPosesJob
            {
                localTransformLookup = SystemAPI.GetComponentLookup<LocalTransform>(true),
                postTransformMatrixLookup = SystemAPI.GetComponentLookup<PostTransformMatrix>(true),
                parentLookup = SystemAPI.GetComponentLookup<Parent>(true),
                poseRowTexels = poseRowStore.texels,
                shapeRowsChanged = poseRowStore.shapeRowsChanged,
            };
            // One worker, not parallel: every instance writes into the same texel array and the one changed flag.
            state.Dependency = writeJob.Schedule(state.Dependency);
            poseRowStore.pendingShapeWrites.Value = state.Dependency;
        }

        // Main thread: the row allocator is not thread safe. The owner test also catches an instantiated copy, which
        // starts with the original's row number and must not write into it.
        private void TakeRowsForInstancesWithoutOne(ref SystemState state, ref PoseRowStore poseRowStore)
        {
            foreach ((RefRW<ShapePoseRow> poseRow, Entity instanceEntity)
                in SystemAPI.Query<RefRW<ShapePoseRow>>().WithAll<ShapePartBone, VatPoseRowProperty>().WithEntityAccess())
            {
                int heldRow = poseRow.ValueRO.row;
                if (heldRow >= 0 && heldRow < poseRowStore.owners.Length && poseRowStore.owners[heldRow] == instanceEntity)
                {
                    continue;
                }

                int takenRow = poseRowStore.allocator.Take();
                if (takenRow < 0 && heldRow < 0)
                {
                    continue; // The texture is full: the parts stay at rest until a row frees.
                }

                if (takenRow >= 0)
                {
                    poseRowStore.owners[takenRow] = instanceEntity;

                    // The texture has never been sent this row, so it must go up even if the part never moves.
                    poseRowStore.dirty.Value = 1;
                }

                poseRow.ValueRW = new ShapePoseRow { row = takenRow, needsIdentityFill = 1 };
                SystemAPI.SetComponent(instanceEntity, new VatPoseRowProperty { Value = takenRow });
            }
        }
    }

    [BurstCompile]
    internal partial struct WriteShapePartPosesJob : IJobEntity
    {
        private const int MaximumParentSteps = 64;

        [ReadOnly] public ComponentLookup<LocalTransform> localTransformLookup;
        [ReadOnly] public ComponentLookup<PostTransformMatrix> postTransformMatrixLookup;
        [ReadOnly] public ComponentLookup<Parent> parentLookup;
        public NativeArray<float4> poseRowTexels;
        public NativeReference<int> shapeRowsChanged;

        private void Execute(Entity instanceEntity, ref ShapePoseRow poseRow, in DynamicBuffer<ShapePartBone> partBones)
        {
            if (poseRow.row < 0)
            {
                return;
            }

            if (poseRow.needsIdentityFill != 0)
            {
                for (int partId = 0; partId < PoseRowStore.BonesPerRow; partId++)
                {
                    WritePartMatrix(poseRow.row, partId, float4x4.identity);
                }

                poseRow.needsIdentityFill = 0;
            }

            for (int boneIndex = 0; boneIndex < partBones.Length; boneIndex++)
            {
                ShapePartBone partBone = partBones[boneIndex];
                if (partBone.partId < 0 || partBone.partId >= PoseRowStore.BonesPerRow
                    || !TryGetMatrixInInstanceSpace(partBone.bone, instanceEntity, out float4x4 boneInInstanceSpace))
                {
                    continue;
                }

                WritePartMatrix(poseRow.row, partBone.partId, math.mul(boneInInstanceSpace, partBone.restBoneInverse));
            }
        }

        private bool TryGetMatrixInInstanceSpace(Entity boneEntity, Entity instanceEntity, out float4x4 matrixInInstanceSpace)
        {
            matrixInInstanceSpace = float4x4.identity;
            Entity walkedEntity = boneEntity;
            for (int stepCount = 0; stepCount < MaximumParentSteps; stepCount++)
            {
                if (walkedEntity == instanceEntity)
                {
                    return true;
                }

                if (!localTransformLookup.TryGetComponent(walkedEntity, out LocalTransform localTransform)
                    || !parentLookup.TryGetComponent(walkedEntity, out Parent parent))
                {
                    return false;
                }

                float4x4 localMatrix = localTransform.ToMatrix();
                if (postTransformMatrixLookup.TryGetComponent(walkedEntity, out PostTransformMatrix postTransformMatrix))
                {
                    localMatrix = math.mul(localMatrix, postTransformMatrix.Value);
                }

                matrixInInstanceSpace = math.mul(localMatrix, matrixInInstanceSpace);
                walkedEntity = parent.Value;
            }

            return false;
        }

        // Only a real change sets the flag: the upload it triggers sends the whole texture, so a still door must cost nothing.
        private void WritePartMatrix(int row, int partId, in float4x4 partMatrix)
        {
            float4x4 matrixRows = math.transpose(partMatrix);
            for (int matrixRow = 0; matrixRow < PoseRowStore.TexelsPerBone; matrixRow++)
            {
                int texelIndex = PoseRowStore.TexelIndex(row, partId, matrixRow);
                if (math.any(poseRowTexels[texelIndex] != matrixRows[matrixRow]))
                {
                    poseRowTexels[texelIndex] = matrixRows[matrixRow];
                    shapeRowsChanged.Value = 1;
                }
            }
        }
    }
}
