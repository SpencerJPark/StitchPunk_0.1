using Unity.Burst;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

[BurstCompile]
[UpdateInGroup(typeof(BuildingsSystemGroup))]
public partial struct WorkstationSummonSystem : ISystem
{
    private BufferLookup<ResourceStack> resourceStackLookup;
    private BufferLookup<ResourceChangeRequest> resourceChangeRequestLookup;
    private ComponentLookup<ResourceShortfall> resourceShortfallLookup;
    private ComponentLookup<ResourceLedgerLink> resourceLedgerLinkLookup;

    [BurstCompile]
    public void OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<UnitDataLibrary>();
        resourceStackLookup = state.GetBufferLookup<ResourceStack>(true);
        resourceChangeRequestLookup = state.GetBufferLookup<ResourceChangeRequest>();
        resourceShortfallLookup = state.GetComponentLookup<ResourceShortfall>();
        resourceLedgerLinkLookup = state.GetComponentLookup<ResourceLedgerLink>(true);
    }

    [BurstCompile]
    public void OnUpdate(ref SystemState state)
    {
        // PowerGridJob writes these and may still be running; a main-thread lookup does not wait for it by itself.
        state.EntityManager.CompleteDependencyBeforeRW<ResourceChangeRequest>();
        resourceStackLookup.Update(ref state);
        resourceChangeRequestLookup.Update(ref state);
        resourceShortfallLookup.Update(ref state);
        resourceLedgerLinkLookup.Update(ref state);

        BlobAssetReference<UnitLibraryBlob> unitLibrary = SystemAPI.GetSingleton<UnitDataLibrary>().library;
        double elapsedTime = SystemAPI.Time.ElapsedTime;
        float deltaTime = SystemAPI.Time.DeltaTime;

        // LocalTransform is read only when a summon is actually released, never in the query: a main-thread
        // read of it every frame stops the frame for the crowd's move jobs.
        foreach ((RefRO<Workstation> workstation,
                  DynamicBuffer<WorkstationSummonOption> options,
                  DynamicBuffer<WorkstationSummonRequest> requests,
                  DynamicBuffer<WorkstationSummonQueueEntry> queue,
                  DynamicBuffer<PendingMinionSpawn> pendingSpawns,
                  Entity workstationEntity) in
            SystemAPI.Query<
                RefRO<Workstation>,
                DynamicBuffer<WorkstationSummonOption>,
                DynamicBuffer<WorkstationSummonRequest>,
                DynamicBuffer<WorkstationSummonQueueEntry>,
                DynamicBuffer<PendingMinionSpawn>>()
                .WithEntityAccess())
        {
            // A broken caravan can't summon (CV-D13): requests are dropped unpaid and the queue waits for the repair.
            bool caravanBroken = SystemAPI.HasComponent<CaravanBroken>(workstationEntity)
                && SystemAPI.IsComponentEnabled<CaravanBroken>(workstationEntity);
            if (caravanBroken)
            {
                requests.Clear();
                continue;
            }

            bool isCaravan = SystemAPI.HasBuffer<CaravanExitLineEntry>(workstationEntity);
            if (isCaravan)
            {
                // A caravan summons only while parked; a request made any other time is refused unpaid.
                if (!SystemAPI.IsComponentEnabled<CaravanParked>(workstationEntity))
                {
                    requests.Clear();
                    continue;
                }
                if (requests.Length == 0) continue;

                // One request per frame: TrySpend reads the live stack, so two in one frame could both pass.
                UnitType caravanRequestedType = requests[0].unitType;
                requests.RemoveAt(0);

                // No build timer and no queue (OS-D23); buildSeconds only gates a plain workstation.
                if (TryPaySummon(
                        workstation.ValueRO.ownerPlayer, caravanRequestedType, options, unitLibrary, elapsedTime,
                        out float caravanBuildSeconds))
                {
                    int requestedUnitIndex = unitLibrary.Value.FindByUnitType(caravanRequestedType);
                    CaravanExitStyle exitStyle = requestedUnitIndex >= 0
                        ? unitLibrary.Value.units[requestedUnitIndex].caravanExitStyle
                        : CaravanExitStyle.WalkOutAndHop;
                    SystemAPI.GetBuffer<CaravanExitLineEntry>(workstationEntity).Add(new CaravanExitLineEntry
                    {
                        style = exitStyle,
                        unitType = caravanRequestedType
                    });
                }
                continue;
            }

            // One request per frame: TrySpend reads the live stack, so two in one frame could both pass.
            if (requests.Length > 0)
            {
                UnitType requestedType = requests[0].unitType;
                requests.RemoveAt(0);
                if (TryPaySummon(
                        workstation.ValueRO.ownerPlayer, requestedType, options, unitLibrary, elapsedTime,
                        out float buildSeconds))
                {
                    queue.Add(new WorkstationSummonQueueEntry
                    {
                        unitType = requestedType,
                        remainingSeconds = buildSeconds,
                        totalSeconds = buildSeconds
                    });
                }
            }

            if (queue.Length == 0) continue;

            WorkstationSummonQueueEntry head = queue[0];
            head.remainingSeconds -= deltaTime;
            if (head.remainingSeconds > 0f)
            {
                DynamicBuffer<WorkstationSummonQueueEntry> writableQueue = queue;
                writableQueue[0] = head;
                continue;
            }

            queue.RemoveAt(0);

            LocalTransform workstationTransform = SystemAPI.GetComponent<LocalTransform>(workstationEntity);
            float3 spawnPosition = workstationTransform.Position
                + math.rotate(workstationTransform.Rotation, workstation.ValueRO.summonSpawnLocalOffset);
            pendingSpawns.Add(new PendingMinionSpawn { unitType = head.unitType, position = spawnPosition });
        }
    }

    private bool TryPaySummon(
        Entity ownerPlayer,
        UnitType requestedType,
        in DynamicBuffer<WorkstationSummonOption> options,
        BlobAssetReference<UnitLibraryBlob> unitLibrary,
        double elapsedTime,
        out float buildSeconds)
    {
        buildSeconds = -1f;
        for (int optionIndex = 0; optionIndex < options.Length; optionIndex++)
        {
            if (options[optionIndex].unitType != requestedType) continue;
            buildSeconds = options[optionIndex].buildSeconds;
            break;
        }
        if (buildSeconds < 0f) return false;

        int unitIndex = unitLibrary.Value.FindByUnitType(requestedType);
        if (unitIndex < 0) return false;

        if (ownerPlayer == Entity.Null) return false;
        Entity ledgerHolder = ResourceLedger.HolderOf(ownerPlayer, in resourceLedgerLinkLookup);
        if (!resourceStackLookup.HasBuffer(ledgerHolder)
            || !resourceChangeRequestLookup.HasBuffer(ledgerHolder)
            || !resourceShortfallLookup.HasComponent(ledgerHolder)) return false;

        SummonCostBlob cost = unitLibrary.Value.units[unitIndex].summonCost;
        DynamicBuffer<ResourceStack> stack = resourceStackLookup[ledgerHolder];
        DynamicBuffer<ResourceChangeRequest> changeRequests = resourceChangeRequestLookup[ledgerHolder];
        bool paid = ResourceLedger.TrySpend(
            in stack, ref changeRequests, in cost, true, elapsedTime,
            ref resourceShortfallLookup.GetRefRW(ledgerHolder).ValueRW,
            resourceShortfallLookup.GetEnabledRefRW<ResourceShortfall>(ledgerHolder));
        return paid;
    }

    [BurstCompile]
    public void OnDestroy(ref SystemState state) { }
}
