using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

[BurstCompile]
[UpdateInGroup(typeof(UtilityAwarenessSystemGroup))]
public partial struct ScheduleAwarenessSystem : ISystem
{
    private ComponentLookup<LocalTransform> transformLookup;
    private ComponentLookup<Interaction>    interactionLookup;

    [BurstCompile]
    public void OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<CitizenRoleLibrary>();
        state.RequireForUpdate<WorldClock>();
        state.RequireForUpdate<InteractionSpotRegistry>();
        state.RequireForUpdate<SpatialHashRegistry>();
        state.RequireForUpdate<InteractionLibrary>();
        state.RequireForUpdate<BrainLibrary>();
        state.RequireForUpdate<TargetOccupancy>();

        transformLookup   = state.GetComponentLookup<LocalTransform>(true);
        interactionLookup = state.GetComponentLookup<Interaction>(true);
    }

    [BurstCompile]
    public void OnUpdate(ref SystemState state)
    {
        transformLookup.Update(ref state);
        interactionLookup.Update(ref state);

        state.Dependency = new ScheduleAwarenessJob
        {
            roleLibrary        = SystemAPI.GetSingleton<CitizenRoleLibrary>().library,
            timeOfDay01        = SystemAPI.GetSingleton<WorldClock>().timeOfDay01,
            spotEntityById     = SystemAPI.GetSingleton<InteractionSpotRegistry>().spotEntityById,
            registry           = SystemAPI.GetSingleton<SpatialHashRegistry>(),
            occupantsByTarget  = SystemAPI.GetSingleton<TargetOccupancy>().occupantsByTarget,
            interactionLibrary = SystemAPI.GetSingleton<InteractionLibrary>().library,
            aiConfig           = SystemAPI.GetSingleton<BrainLibrary>().blob,
            transformLookup    = transformLookup,
            interactionLookup  = interactionLookup,
        }.ScheduleParallel(state.Dependency);
    }
}

[BurstCompile]
[WithAll(typeof(UtilityBrain), typeof(ActionRequest))]
[WithDisabled(typeof(CutsceneActor))]
public partial struct ScheduleAwarenessJob : IJobEntity
{
    [ReadOnly] public BlobAssetReference<CitizenRoleLibraryBlob>      roleLibrary;
    public float timeOfDay01;
    [ReadOnly] public NativeHashMap<int, Entity>                      spotEntityById;
    [ReadOnly] public SpatialHashRegistry                             registry;
    [ReadOnly] public NativeParallelMultiHashMap<Entity, Entity>      occupantsByTarget;
    [ReadOnly] public BlobAssetReference<InteractionLibraryBlob>      interactionLibrary;
    [ReadOnly] public BlobAssetReference<BrainLibraryBlob>            aiConfig;
    [ReadOnly] public ComponentLookup<LocalTransform>                 transformLookup;
    [ReadOnly] public ComponentLookup<Interaction>                    interactionLookup;

    public void Execute(
        Entity                            entity,
        in UtilityBrain                   utilityBrain,
        in Citizen                        citizen,
        in Resident                       resident,
        in LocalTransform                 localTransform,
        ref DynamicBuffer<UtilityActions> options)
    {
        ScheduleBlock block = ScheduleQuery.CurrentBlock(ref roleLibrary.Value, citizen.roleIndex, timeOfDay01);
        if (block == ScheduleBlock.None)
            return;

        // A body with no role (a mob reinforcement once the mob is gone) is leaving town: it looks further for a gate and prefers it to wandering.
        bool isLeavingTown = citizen.roleIndex == PopulationSlotKeys.NoRoleIndex;
        int searchCellRange = isLeavingTown ? LeavingTownSearchCellRange : OrdinarySearchCellRange;

        Entity spot = Entity.Null;
        bool isHeroAtOwnSpotBlock = citizen.kind == PopulationKind.Hero
            && (block == ScheduleBlock.Work || block == ScheduleBlock.Sleep);

        if (isHeroAtOwnSpotBlock)
        {
            int ownSpotId = block == ScheduleBlock.Work ? resident.workSpotId : resident.homeSpotId;
            if (ownSpotId != 0 && spotEntityById.TryGetValue(ownSpotId, out Entity ownSpot))
                spot = ownSpot;
        }
        else
        {
            spot = FindNearestFreeSpot(entity, localTransform.Position, block, searchCellRange);
        }

        if (spot == Entity.Null)
            return;

        if (!interactionLookup.TryGetComponent(spot, out Interaction interaction))
            return;

        int actionDefIndex = BrainBlobUtils.GetActionDefIndex(ref aiConfig.Value, utilityBrain.unitType, interaction.action);
        if (actionDefIndex < 0)
            return;

        options.Add(new UtilityActions
        {
            targetEntity   = spot,
            actionType     = interaction.action,
            priority       = isLeavingTown ? AIPriorityTier.Engage : AIPriorityTier.Ambient,
            actionDefIndex = actionDefIndex,
        });
    }

    private const int OrdinarySearchCellRange = 1;
    private const int LeavingTownSearchCellRange = 4;

    private Entity FindNearestFreeSpot(Entity self, float3 position, ScheduleBlock block, int searchCellRange)
    {
        int2   centerCell       = InteractionSpatialHashSystem.GetCell(position);
        Entity nearestSpot      = Entity.Null;
        float  nearestDistance  = float.MaxValue;

        for (int offsetX = -searchCellRange; offsetX <= searchCellRange; offsetX++)
        {
            for (int offsetZ = -searchCellRange; offsetZ <= searchCellRange; offsetZ++)
            {
                SpatialScheduleKey key = new SpatialScheduleKey(centerCell + new int2(offsetX, offsetZ), block);
                if (!registry.scheduleSpotCells.TryGetFirstValue(key, out Entity candidate,
                        out NativeParallelMultiHashMapIterator<SpatialScheduleKey> iterator))
                    continue;

                do
                {
                    if (!transformLookup.TryGetComponent(candidate, out LocalTransform candidateTransform))
                        continue;
                    if (!interactionLookup.TryGetComponent(candidate, out Interaction candidateInteraction))
                        continue;

                    float distance = math.distance(position, candidateTransform.Position);
                    if (distance >= nearestDistance)
                        continue;

                    ref InteractionBlob blob = ref interactionLibrary.Value.interactions[(int)candidateInteraction.action];
                    if (TargetReservationUtils.IsFullForUnit(in occupantsByTarget, candidate, self,
                            TargetReservationUtils.CapacityFromMaxOccupants(blob.maxOccupants)))
                        continue;

                    nearestDistance = distance;
                    nearestSpot     = candidate;
                }
                while (registry.scheduleSpotCells.TryGetNextValue(out candidate, ref iterator));
            }
        }
        return nearestSpot;
    }
}
