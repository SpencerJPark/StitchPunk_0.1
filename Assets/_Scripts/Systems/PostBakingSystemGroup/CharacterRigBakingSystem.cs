using DotsAnimationToolkit;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

// Cross-entity baking for the character rig. Assembles the BodyPart buffer (subscene / non-prefab):
// clear every BodyPart buffer, then for each BodyPartInfo child map it to its root via BaseParent
// and append a BodyPart entry. Prefab-instantiated units rebuild their buffer at runtime in
// BodyPartInitSystem (entity refs aren't reliably remapped).
//
// Ragdoll component stamping (formerly section 2 here, Ragdoll2D/Ragdoll2DJoint) is gone — the
// toolkit's own ActorBaker stamps RagdollActor/RagdollLaunch/RagdollBody from the rig's authored
// ragdoll bodies, nothing for this system to do.
[BakingVersion("stitchpunk", 2)]
[WorldSystemFilter(WorldSystemFilterFlags.BakingSystem)]
[UpdateInGroup(typeof(PostBakingSystemGroup))]
public partial struct CharacterRigBakingSystem : ISystem
{
    public void OnUpdate(ref SystemState state)
    {
        foreach (DynamicBuffer<BodyPart> buffer in SystemAPI.Query<DynamicBuffer<BodyPart>>())
            buffer.Clear();

        foreach ((RefRO<BodyPartInfo> info, RefRO<BaseParent> baseParent, Entity partEntity) in
            SystemAPI.Query<RefRO<BodyPartInfo>, RefRO<BaseParent>>().WithEntityAccess())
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

        StampDesignSlotOnMergedGroups(ref state);
    }

    // The package names the stripped piece each group stands for; that piece still carries BodyPartInfo in the baking world.
    private static void StampDesignSlotOnMergedGroups(ref SystemState state)
    {
        EntityQueryOptions options = EntityQueryOptions.IncludePrefab | EntityQueryOptions.IncludeDisabledEntities;
        EntityQuery groupsWithoutSlotQuery = new EntityQueryBuilder(Allocator.Temp)
            .WithAll<MergedGroup, MergedGroupAnchorPiece>()
            .WithNone<MergedGroupDesignSlot>()
            .WithOptions(options)
            .Build(ref state);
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
