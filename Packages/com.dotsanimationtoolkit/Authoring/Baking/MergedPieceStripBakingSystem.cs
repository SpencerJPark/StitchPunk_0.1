// Copyright (c) 2026 Spencer Park. All rights reserved.

using Unity.Collections;
using Unity.Entities;
using Unity.Transforms;

namespace DotsAnimationToolkit.Authoring
{
    /// <summary>Baking only: marks a piece this toolkit tagged BakingOnlyEntity, so the tag is removed again when the piece leaves the strip list.</summary>
    [BakingType]
    internal struct MergedPieceStripTagged : IComponentData
    {
    }

    // Runs in BakingSystemGroup, not PostBakingSystemGroup: LinkedEntityGroupBaking runs between the two
    // (BakingUtility.PostprocessBake) and skips BakingOnlyEntity entities (LinkedEntityGroupBaking.cs:89),
    // so tagging after it would leave stripped pieces in the unit's LinkedEntityGroup.
    // It also runs after TransformBakingSystemGroup, and TransformBakingSystem only revisits entities whose
    // TransformAuthoring changed (TransformBaking.cs:276-278), so the follower reparent below is reapplied every
    // pass to survive that system rewriting Parent from the stripped prefab parent.
    // Direct EntityManager calls are fine here: baking systems run on the main thread and the lists below are
    // copied out first so no buffer handle is held across a structural change.
    // A billboard root whose node is stripped is dropped from the actor's buffer. The node never reaches the output
    // world, so the entry did nothing (BillboardResolveSystem skips a node with no transform), and live baking warned
    // "PatchEntities ... guid-to-patch-to does not exist" for it on every pass. Filtering in place is safe: the same
    // ActorBaker writes both the strip list and the billboard buffer, so whenever the strip list changes the buffer
    // has just been rewritten in full.
    [WorldSystemFilter(WorldSystemFilterFlags.BakingSystem)]
    [UpdateInGroup(typeof(BakingSystemGroup))]
    public partial class MergedPieceStripBakingSystem : SystemBase
    {
        private EntityQuery stripBufferQuery;
        private EntityQuery followerBufferQuery;
        private EntityQuery taggedPieceQuery;

        protected override void OnCreate()
        {
            EntityQueryOptions options = EntityQueryOptions.IncludeDisabledEntities | EntityQueryOptions.IncludePrefab;
            stripBufferQuery = new EntityQueryBuilder(Allocator.Temp).WithAll<MergedPieceStrip>().WithOptions(options).Build(this);
            followerBufferQuery = new EntityQueryBuilder(Allocator.Temp).WithAll<MergedFollowerLink>().WithOptions(options).Build(this);
            taggedPieceQuery = new EntityQueryBuilder(Allocator.Temp).WithAll<MergedPieceStripTagged>().WithOptions(options).Build(this);
        }

        protected override void OnUpdate()
        {
            NativeList<Entity> currentPieces = new NativeList<Entity>(Allocator.Temp);
            NativeArray<Entity> stripActors = stripBufferQuery.ToEntityArray(Allocator.Temp);
            for (int actorIndex = 0; actorIndex < stripActors.Length; actorIndex++)
            {
                DynamicBuffer<MergedPieceStrip> strips = EntityManager.GetBuffer<MergedPieceStrip>(stripActors[actorIndex], true);
                for (int stripIndex = 0; stripIndex < strips.Length; stripIndex++)
                {
                    currentPieces.Add(strips[stripIndex].piece);
                }
            }

            NativeArray<Entity> followerActors = followerBufferQuery.ToEntityArray(Allocator.Temp);

            NativeHashSet<Entity> currentPieceSet = new NativeHashSet<Entity>(currentPieces.Length + 1, Allocator.Temp);
            for (int pieceIndex = 0; pieceIndex < currentPieces.Length; pieceIndex++)
            {
                currentPieceSet.Add(currentPieces[pieceIndex]);
            }

            // Untag pieces we tagged on an earlier pass that are no longer in any strip list.
            NativeArray<Entity> previouslyTagged = taggedPieceQuery.ToEntityArray(Allocator.Temp);
            for (int taggedIndex = 0; taggedIndex < previouslyTagged.Length; taggedIndex++)
            {
                Entity taggedPiece = previouslyTagged[taggedIndex];
                if (currentPieceSet.Contains(taggedPiece))
                {
                    continue;
                }
                EntityManager.RemoveComponent<BakingOnlyEntity>(taggedPiece);
                EntityManager.RemoveComponent<MergedPieceStripTagged>(taggedPiece);
            }

            // A piece that already carries BakingOnlyEntity from someone else gets no marker, so we never remove their tag.
            for (int pieceIndex = 0; pieceIndex < currentPieces.Length; pieceIndex++)
            {
                Entity piece = currentPieces[pieceIndex];
                if (!EntityManager.Exists(piece) || EntityManager.HasComponent<BakingOnlyEntity>(piece))
                {
                    continue;
                }
                EntityManager.AddComponent<BakingOnlyEntity>(piece);
                EntityManager.AddComponent<MergedPieceStripTagged>(piece);
            }

            for (int actorIndex = 0; actorIndex < stripActors.Length; actorIndex++)
            {
                DropBillboardRootsOnStrippedNodes(stripActors[actorIndex]);
            }

            // Re-walk the actors so each link knows its actor; the buffers are re-read, not cached across the edits above.
            for (int actorIndex = 0; actorIndex < followerActors.Length; actorIndex++)
            {
                Entity actor = followerActors[actorIndex];
                NativeArray<MergedFollowerLink> actorLinks = EntityManager.GetBuffer<MergedFollowerLink>(actor, true).ToNativeArray(Allocator.Temp);
                if (actorLinks.Length == 0)
                {
                    continue;
                }

                // Baking reruns every pass, so the shared-bone list is rebuilt from empty. Slots are computed before any
                // follower structural change so no buffer handle is held across one.
                DynamicBuffer<FollowedBonePose> followedBones = EntityManager.HasBuffer<FollowedBonePose>(actor)
                    ? EntityManager.GetBuffer<FollowedBonePose>(actor)
                    : EntityManager.AddBuffer<FollowedBonePose>(actor);
                followedBones.Clear();
                if (EntityManager.HasComponent<FollowedBoneSampleState>(actor))
                {
                    EntityManager.SetComponentData(actor, default(FollowedBoneSampleState));
                }
                else
                {
                    EntityManager.AddComponentData(actor, default(FollowedBoneSampleState));
                }
                followedBones = EntityManager.GetBuffer<FollowedBonePose>(actor);

                NativeArray<int> followedBoneSlots = new NativeArray<int>(actorLinks.Length, Allocator.Temp);
                for (int linkIndex = 0; linkIndex < actorLinks.Length; linkIndex++)
                {
                    int slot = -1;
                    for (int boneIndex = 0; boneIndex < followedBones.Length; boneIndex++)
                    {
                        if (followedBones[boneIndex].mergedBoneIndex == actorLinks[linkIndex].mergedBoneIndex)
                        {
                            slot = boneIndex;
                            break;
                        }
                    }
                    if (slot < 0)
                    {
                        slot = followedBones.Length;
                        followedBones.Add(new FollowedBonePose
                        {
                            mergedBoneIndex = actorLinks[linkIndex].mergedBoneIndex,
                            boneRootMatrix = Unity.Mathematics.float4x4.identity
                        });
                    }
                    followedBoneSlots[linkIndex] = slot;
                }

                for (int linkIndex = 0; linkIndex < actorLinks.Length; linkIndex++)
                {
                    ReparentFollowerUnderMergedRoot(actor, actorLinks[linkIndex], followedBoneSlots[linkIndex]);
                }
            }
        }

        // Read after the tagging above, so a piece another system already marked BakingOnlyEntity counts too.
        private void DropBillboardRootsOnStrippedNodes(Entity actor)
        {
            if (!EntityManager.HasBuffer<BillboardRootElement>(actor))
            {
                return;
            }

            DynamicBuffer<BillboardRootElement> rootElements = EntityManager.GetBuffer<BillboardRootElement>(actor);
            // Backwards, so RemoveAt keeps the shallowest-first order BillboardResolveSystem relies on.
            for (int rootIndex = rootElements.Length - 1; rootIndex >= 0; rootIndex--)
            {
                Entity node = rootElements[rootIndex].node;
                if (EntityManager.Exists(node) && EntityManager.HasComponent<BakingOnlyEntity>(node))
                {
                    rootElements.RemoveAt(rootIndex);
                }
            }
        }

        private void ReparentFollowerUnderMergedRoot(Entity actor, MergedFollowerLink link, int followedBoneSlot)
        {
            if (!EntityManager.Exists(link.follower) || !EntityManager.Exists(link.mergedRoot))
            {
                return;
            }

            Parent newParent = new Parent { Value = link.mergedRoot };
            if (EntityManager.HasComponent<Parent>(link.follower))
            {
                EntityManager.SetComponentData(link.follower, newParent);
            }
            else
            {
                EntityManager.AddComponentData(link.follower, newParent);
            }

            SocketFollow socketFollow = new SocketFollow
            {
                actor = actor,
                mergedBoneIndex = link.mergedBoneIndex,
                restLocalMatrix = link.restLocalMatrix,
                followedBoneSlot = followedBoneSlot
            };
            if (EntityManager.HasComponent<SocketFollow>(link.follower))
            {
                EntityManager.SetComponentData(link.follower, socketFollow);
            }
            else
            {
                EntityManager.AddComponentData(link.follower, socketFollow);
            }

            if (!EntityManager.HasComponent<PostTransformMatrix>(link.follower))
            {
                EntityManager.AddComponentData(link.follower, new PostTransformMatrix { Value = Unity.Mathematics.float4x4.identity });
            }
        }
    }
}
