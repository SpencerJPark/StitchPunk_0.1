// Copyright (c) 2026 Spencer Park. All rights reserved.

using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace DotsAnimationToolkit
{
    /// <summary>
    /// Composes a node's world transform by walking live <c>LocalTransform</c> values up the parent
    /// chain, rather than reading <c>LocalToWorld</c> (which is a frame stale relative to what this
    /// same presentation group already wrote — an ancestor billboard root's fresh rotation would not
    /// be visible yet). Shared by <c>RagdollCaptureSystem</c> and <c>RagdollApplySystem</c>.
    /// </summary>
    [BurstCompile]
    internal static class RagdollTransformMath
    {
        /// <param name="node">The node to resolve; must carry <c>LocalTransform</c>.</param>
        // Does not fold in an ancestor's PostTransformMatrix (matching BillboardResolveSystem's own
        // walk). A ragdoll body under a non-uniformly scaled or mirrored ancestor could drift
        // slightly as a result; no fixture here exercises that combination.
        [BurstCompile]
        public static void ComputeWorldTransform(
            in Entity node,
            in ComponentLookup<LocalTransform> localTransformLookup,
            in ComponentLookup<Parent> parentLookup,
            out LocalTransform worldTransform)
        {
            LocalTransform accumulated = localTransformLookup[node];
            Entity walker = node;

            // Bounded by the rig's depth, which is small. A cycle is impossible: the Entities parent
            // hierarchy is a tree by construction.
            while (parentLookup.HasComponent(walker))
            {
                Entity parent = parentLookup[walker].Value;
                if (!localTransformLookup.HasComponent(parent))
                {
                    break;
                }

                LocalTransform parentTransform = localTransformLookup[parent];
                accumulated = new LocalTransform
                {
                    Position = parentTransform.Position
                        + math.mul(parentTransform.Rotation, accumulated.Position * parentTransform.Scale),
                    Rotation = math.mul(parentTransform.Rotation, accumulated.Rotation),
                    Scale = parentTransform.Scale * accumulated.Scale
                };
                walker = parent;
            }
            worldTransform = accumulated;
        }

        /// <summary>The world transform of <paramref name="node"/>'s parent — identity when it has none, the "no parent" reading a root-body node needs.</summary>
        [BurstCompile]
        public static void ComputeParentWorldTransform(
            in Entity node,
            in ComponentLookup<LocalTransform> localTransformLookup,
            in ComponentLookup<Parent> parentLookup,
            out LocalTransform parentWorldTransform)
        {
            if (!parentLookup.HasComponent(node))
            {
                parentWorldTransform = LocalTransform.Identity;
                return;
            }
            Entity parent = parentLookup[node].Value;
            if (!localTransformLookup.HasComponent(parent))
            {
                parentWorldTransform = LocalTransform.Identity;
                return;
            }
            ComputeWorldTransform(in parent, in localTransformLookup, in parentLookup, out parentWorldTransform);
        }

        // Unity's rule: LocalToWorld = parentLocalToWorld * LocalTransform matrix * PostTransformMatrix.
        [BurstCompile]
        public static void ComputeWorldMatrix(
            in Entity entity,
            in ComponentLookup<LocalTransform> localTransformLookup,
            in ComponentLookup<Parent> parentLookup,
            in ComponentLookup<PostTransformMatrix> postTransformMatrixLookup,
            out float4x4 worldMatrix)
        {
            ComputeWorldMatrixWithAnchor(
                in entity, in localTransformLookup, in parentLookup, in postTransformMatrixLookup,
                Entity.Null, float4x4.identity, out worldMatrix);
        }

        [BurstCompile]
        public static void ComputeParentWorldMatrix(
            in Entity entity,
            in ComponentLookup<LocalTransform> localTransformLookup,
            in ComponentLookup<Parent> parentLookup,
            in ComponentLookup<PostTransformMatrix> postTransformMatrixLookup,
            out float4x4 parentWorldMatrix)
        {
            ComputeParentWorldMatrixWithAnchor(
                in entity, in localTransformLookup, in parentLookup, in postTransformMatrixLookup,
                Entity.Null, float4x4.identity, out parentWorldMatrix);
        }

        // The anchor's world matrix is taken as given and the walk stops there, so a merged actor's head
        // agrees with its merged bones, which read the visual root's LocalToWorld.
        public static void ComputeWorldMatrixWithAnchor(
            in Entity entity,
            in ComponentLookup<LocalTransform> localTransformLookup,
            in ComponentLookup<Parent> parentLookup,
            in ComponentLookup<PostTransformMatrix> postTransformMatrixLookup,
            Entity anchorEntity,
            in float4x4 anchorWorldMatrix,
            out float4x4 worldMatrix)
        {
            if (entity == anchorEntity)
            {
                worldMatrix = anchorWorldMatrix;
                return;
            }
            float4x4 accumulated = LocalMatrixOf(in entity, in localTransformLookup, in postTransformMatrixLookup);
            Entity walker = entity;
            while (parentLookup.HasComponent(walker))
            {
                Entity parent = parentLookup[walker].Value;
                if (parent == anchorEntity)
                {
                    accumulated = math.mul(anchorWorldMatrix, accumulated);
                    break;
                }
                if (!localTransformLookup.HasComponent(parent))
                {
                    break;
                }
                accumulated = math.mul(LocalMatrixOf(in parent, in localTransformLookup, in postTransformMatrixLookup), accumulated);
                walker = parent;
            }
            worldMatrix = accumulated;
        }

        public static void ComputeParentWorldMatrixWithAnchor(
            in Entity entity,
            in ComponentLookup<LocalTransform> localTransformLookup,
            in ComponentLookup<Parent> parentLookup,
            in ComponentLookup<PostTransformMatrix> postTransformMatrixLookup,
            Entity anchorEntity,
            in float4x4 anchorWorldMatrix,
            out float4x4 parentWorldMatrix)
        {
            if (!parentLookup.HasComponent(entity))
            {
                parentWorldMatrix = float4x4.identity;
                return;
            }
            Entity parent = parentLookup[entity].Value;
            if (parent != anchorEntity && !localTransformLookup.HasComponent(parent))
            {
                parentWorldMatrix = float4x4.identity;
                return;
            }
            ComputeWorldMatrixWithAnchor(
                in parent, in localTransformLookup, in parentLookup, in postTransformMatrixLookup,
                anchorEntity, in anchorWorldMatrix, out parentWorldMatrix);
        }

        public static float4x4 LocalMatrixOf(
            in Entity entity,
            in ComponentLookup<LocalTransform> localTransformLookup,
            in ComponentLookup<PostTransformMatrix> postTransformMatrixLookup)
        {
            float4x4 localMatrix = localTransformLookup[entity].ToMatrix();
            if (postTransformMatrixLookup.HasComponent(entity))
            {
                localMatrix = math.mul(localMatrix, postTransformMatrixLookup[entity].Value);
            }
            return localMatrix;
        }
    }
}
