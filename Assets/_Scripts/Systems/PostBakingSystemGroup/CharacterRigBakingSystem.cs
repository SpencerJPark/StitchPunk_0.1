using DotsAnimationToolkit;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

// Cross-entity baking for the character rig. Assembles the BodyPart buffer (subscene / non-prefab):
// clear every BodyPart buffer, then for each BodyPartInfo child map it to its root via BaseParent
// and append a BodyPart entry. Prefab-instantiated units rebuild their buffer at runtime in
// BodyPartInitSystem (entity refs aren't reliably remapped). Pieces a merged rig strips (BakingOnlyEntity)
// are left out, as the spawn-time scan leaves them out: an entry for one points at an entity the output world
// never gets, and live baking warned "PatchEntities<BodyPart> ... guid-to-patch-to does not exist" for each.
//
// Ragdoll component stamping (formerly section 2 here, Ragdoll2D/Ragdoll2DJoint) is gone — the
// toolkit's own ActorBaker stamps RagdollActor/RagdollLaunch/RagdollBody from the rig's authored
// ragdoll bodies, nothing for this system to do.
[BakingVersion("stitchpunk", 5)]
[WorldSystemFilter(WorldSystemFilterFlags.BakingSystem)]
[UpdateInGroup(typeof(PostBakingSystemGroup))]
public partial struct CharacterRigBakingSystem : ISystem
{
    // Built in OnCreate: building a query in OnUpdate made Entities warn on every bake pass ("creates a query during OnUpdate").
    private EntityQuery actorsWithMergedRigQuery;
    private EntityQuery groupsWithoutRegionSlotsQuery;
    private EntityQuery groupsWithoutSlotQuery;

    public void OnCreate(ref SystemState state)
    {
        EntityQueryOptions options = EntityQueryOptions.IncludePrefab | EntityQueryOptions.IncludeDisabledEntities;
        actorsWithMergedRigQuery = new EntityQueryBuilder(Allocator.Temp)
            .WithAll<MergedRig>()
            .WithOptions(options)
            .Build(ref state);
        groupsWithoutRegionSlotsQuery = new EntityQueryBuilder(Allocator.Temp)
            .WithAll<MergedGroup, MergedGroupColourRegionAnchor>()
            .WithNone<MergedGroupRegionDesignSlot>()
            .WithOptions(options)
            .Build(ref state);
        groupsWithoutSlotQuery = new EntityQueryBuilder(Allocator.Temp)
            .WithAll<MergedGroup, MergedGroupAnchorPiece>()
            .WithNone<MergedGroupDesignSlot>()
            .WithOptions(options)
            .Build(ref state);
    }

    public void OnUpdate(ref SystemState state)
    {
        foreach (DynamicBuffer<BodyPart> buffer in SystemAPI.Query<DynamicBuffer<BodyPart>>())
            buffer.Clear();

        foreach ((RefRO<BodyPartInfo> info, RefRO<BaseParent> baseParent, Entity partEntity) in
            SystemAPI.Query<RefRO<BodyPartInfo>, RefRO<BaseParent>>().WithNone<BakingOnlyEntity>().WithEntityAccess())
        {
            Entity rootEntity = baseParent.ValueRO.baseParentEntity;
            if (!SystemAPI.HasBuffer<BodyPart>(rootEntity)) continue;

            SystemAPI.GetBuffer<BodyPart>(rootEntity).Add(new BodyPart
            {
                entity  = partEntity,
                target  = info.ValueRO.target,
                unitPart = info.ValueRO.unitPart,
                flags   = info.ValueRO.flags,
            });
        }

        // Merged group entities are created by the package without the game's per-instance colour,
        // flash and highlight components that every piece entity gets from BodyPartAuthoring.
        EntityQuery groupsMissingColourQuery = SystemAPI.QueryBuilder()
            .WithAll<MergedGroup>()
            .WithNone<BodyPartTint>()
            .Build();
        NativeArray<Entity> groupEntities = groupsMissingColourQuery.ToEntityArray(Allocator.Temp);
        NativeArray<MergedGroup> groupData = groupsMissingColourQuery.ToComponentDataArray<MergedGroup>(Allocator.Temp);
        for (int groupIndex = 0; groupIndex < groupEntities.Length; groupIndex++)
        {
            Entity groupEntity = groupEntities[groupIndex];
            state.EntityManager.AddComponentData(groupEntity, new BodyPartTint { Value = new float4(1f, 1f, 1f, 1f) });
            state.EntityManager.AddComponentData(groupEntity, new BodyPartSecondaryTint { Value = new float4(1f, 1f, 1f, 0f) });
            state.EntityManager.AddComponentData(groupEntity, new BodyPartTertiaryTint { Value = new float4(1f, 1f, 1f, 0f) });
            state.EntityManager.AddComponentData(groupEntity, new BodyPartFlash { Value = new float4(1f, 1f, 1f, 0f) });
            state.EntityManager.AddComponentData(groupEntity, new InteractableVisual { value = 0f });
            // InteractionHighlightSystem gathers highlight targets by BaseParent == highlighted unit.
            state.EntityManager.AddComponentData(groupEntity, new BaseParent { baseParentEntity = groupData[groupIndex].actor });
        }

        CopyFakeRagdollLimbsThatSurviveStripping(ref state);
        StampDesignSlotOnMergedGroups(ref state, groupsWithoutSlotQuery);
        StampRegionDesignSlotsOnMergedGroups(ref state, groupsWithoutRegionSlotsQuery);
        BillboardMergedBodiesThatHangFromTheirActor(ref state, actorsWithMergedRigQuery);
    }

    // Rebuilt every pass from the baker's full list, so a limb comes back when a piece leaves the strip list.
    private void CopyFakeRagdollLimbsThatSurviveStripping(ref SystemState state)
    {
        foreach ((DynamicBuffer<FakeRagdollLimbBakingSource> limbSources, DynamicBuffer<FakeRagdollLimb> limbs) in
            SystemAPI.Query<DynamicBuffer<FakeRagdollLimbBakingSource>, DynamicBuffer<FakeRagdollLimb>>()
                .WithOptions(EntityQueryOptions.IncludePrefab | EntityQueryOptions.IncludeDisabledEntities))
        {
            limbs.Clear();
            for (int sourceIndex = 0; sourceIndex < limbSources.Length; sourceIndex++)
            {
                FakeRagdollLimbBakingSource limbSource = limbSources[sourceIndex];
                if (SystemAPI.HasComponent<BakingOnlyEntity>(limbSource.limb))
                    continue;
                limbs.Add(new FakeRagdollLimb
                {
                    limb = limbSource.limb,
                    flailDegrees = limbSource.flailDegrees,
                    flailPhase = limbSource.flailPhase,
                });
            }
        }
    }

    // A body that hangs straight from its actor has no Visual object above it any more, so it faces the camera itself.
    private static void BillboardMergedBodiesThatHangFromTheirActor(ref SystemState state, EntityQuery actorsWithMergedRigQuery)
    {
        NativeArray<Entity> actorEntities = actorsWithMergedRigQuery.ToEntityArray(Allocator.Temp);
        NativeArray<MergedRig> mergedRigs = actorsWithMergedRigQuery.ToComponentDataArray<MergedRig>(Allocator.Temp);
        for (int actorIndex = 0; actorIndex < actorEntities.Length; actorIndex++)
        {
            Entity bodyEntity = mergedRigs[actorIndex].visualRoot;
            if (!state.EntityManager.Exists(bodyEntity)
                || !state.EntityManager.HasComponent<MergedGroup>(bodyEntity)
                || !state.EntityManager.HasComponent<Parent>(bodyEntity)
                || state.EntityManager.GetComponentData<Parent>(bodyEntity).Value != actorEntities[actorIndex])
                continue;

            if (!state.EntityManager.HasComponent<VisualBillboard>(bodyEntity))
                state.EntityManager.AddComponent<VisualBillboard>(bodyEntity);
            // The knock-down topple was authored against the Visual object, which this body replaces.
            if (state.EntityManager.HasComponent<FakeRagdollRig>(actorEntities[actorIndex]))
            {
                state.EntityManager.SetComponentData(actorEntities[actorIndex], new FakeRagdollRig { visual = bodyEntity });
            }
        }
    }

    // One design slot per colour region, read from the stripped piece the package names for that region.
    private static void StampRegionDesignSlotsOnMergedGroups(ref SystemState state, EntityQuery groupsWithoutRegionSlotsQuery)
    {
        if (groupsWithoutRegionSlotsQuery.IsEmptyIgnoreFilter)
            return;

        NativeArray<Entity> groupEntities = groupsWithoutRegionSlotsQuery.ToEntityArray(Allocator.Temp);
        for (int groupIndex = 0; groupIndex < groupEntities.Length; groupIndex++)
        {
            NativeArray<MergedGroupColourRegionAnchor> regionAnchors = state.EntityManager
                .GetBuffer<MergedGroupColourRegionAnchor>(groupEntities[groupIndex], true)
                .ToNativeArray(Allocator.Temp);
            NativeArray<MergedGroupRegionDesignSlot> regionSlots =
                new NativeArray<MergedGroupRegionDesignSlot>(regionAnchors.Length, Allocator.Temp);
            for (int regionIndex = 0; regionIndex < regionAnchors.Length; regionIndex++)
            {
                Entity anchorPiece = regionAnchors[regionIndex].piece;
                if (anchorPiece == Entity.Null || !state.EntityManager.HasComponent<BodyPartInfo>(anchorPiece))
                    continue;

                BodyPartInfo pieceInfo = state.EntityManager.GetComponentData<BodyPartInfo>(anchorPiece);
                regionSlots[regionIndex] = new MergedGroupRegionDesignSlot
                {
                    unitPart = pieceInfo.unitPart,
                    target = pieceInfo.target,
                };
            }

            DynamicBuffer<MergedGroupRegionDesignSlot> slotBuffer =
                state.EntityManager.AddBuffer<MergedGroupRegionDesignSlot>(groupEntities[groupIndex]);
            slotBuffer.AddRange(regionSlots);
        }
    }

    // The package names the stripped piece each group stands for; that piece still carries BodyPartInfo in the baking world.
    private static void StampDesignSlotOnMergedGroups(ref SystemState state, EntityQuery groupsWithoutSlotQuery)
    {
        if (groupsWithoutSlotQuery.IsEmptyIgnoreFilter)
            return;

        NativeArray<Entity> groupEntities = groupsWithoutSlotQuery.ToEntityArray(Allocator.Temp);
        NativeArray<MergedGroupAnchorPiece> anchorPieces = groupsWithoutSlotQuery.ToComponentDataArray<MergedGroupAnchorPiece>(Allocator.Temp);
        for (int groupIndex = 0; groupIndex < groupEntities.Length; groupIndex++)
        {
            Entity anchorPiece = anchorPieces[groupIndex].piece;
            if (!state.EntityManager.HasComponent<BodyPartInfo>(anchorPiece))
                continue;

            BodyPartInfo pieceInfo = state.EntityManager.GetComponentData<BodyPartInfo>(anchorPiece);
            if (pieceInfo.unitPart == UnitPartId.None)
                continue;

            state.EntityManager.AddComponentData(groupEntities[groupIndex], new MergedGroupDesignSlot
            {
                unitPart = pieceInfo.unitPart,
                target = pieceInfo.target,
            });
        }
    }
}
