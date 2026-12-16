using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

// Wood in, electricity out: into the caravan, then into the batteries at its camp (OS-D38). With nowhere to put it the fire waits.
[BurstCompile]
[UpdateInGroup(typeof(BuildingsSystemGroup))]
public partial struct WorkstationFurnaceSystem : ISystem
{
    private BufferLookup<ResourceStack> resourceStackLookup;
    private BufferLookup<ResourceChangeRequest> resourceChangeRequestLookup;
    private ComponentLookup<ResourceLedgerLink> resourceLedgerLinkLookup;
    private BufferLookup<StorageCapacity> storageCapacityLookup;
    private ComponentLookup<LocalTransform> transformLookup;
    private EntityQuery campStoreQuery;

    public void OnCreate(ref SystemState state)
    {
        resourceStackLookup = state.GetBufferLookup<ResourceStack>(true);
        resourceChangeRequestLookup = state.GetBufferLookup<ResourceChangeRequest>();
        resourceLedgerLinkLookup = state.GetComponentLookup<ResourceLedgerLink>(true);
        storageCapacityLookup = state.GetBufferLookup<StorageCapacity>(true);
        transformLookup = state.GetComponentLookup<LocalTransform>(true);
        campStoreQuery = CampStorage.BuildStoreQuery(ref state);
    }

    [BurstCompile]
    public void OnUpdate(ref SystemState state)
    {
        resourceStackLookup.Update(ref state);
        resourceChangeRequestLookup.Update(ref state);
        resourceLedgerLinkLookup.Update(ref state);
        storageCapacityLookup.Update(ref state);
        transformLookup.Update(ref state);
        float deltaTime = SystemAPI.Time.DeltaTime;

        // The requests are usually disabled, so the query must ignore enabled state; the bits are checked by hand.
        foreach ((RefRW<WorkstationFurnace> furnace, RefRO<Workstation> workstation,
                  EnabledRefRW<WorkstationFurnaceToggleRequest> workstationFurnaceToggleRequestEnabled,
                  EnabledRefRW<WorkstationFurnaceRateStepRequest> workstationFurnaceRateStepRequestEnabled)
                 in SystemAPI.Query<RefRW<WorkstationFurnace>, RefRO<Workstation>,
                         EnabledRefRW<WorkstationFurnaceToggleRequest>, EnabledRefRW<WorkstationFurnaceRateStepRequest>>()
                     .WithOptions(EntityQueryOptions.IgnoreComponentEnabledState))
        {
            if (workstationFurnaceToggleRequestEnabled.ValueRO)
            {
                furnace.ValueRW.isBurning = !furnace.ValueRO.isBurning;
                workstationFurnaceToggleRequestEnabled.ValueRW = false;
            }

            if (workstationFurnaceRateStepRequestEnabled.ValueRO)
            {
                furnace.ValueRW.burnRate = FurnaceRules.NextBurnRate(furnace.ValueRO.burnRate);
                workstationFurnaceRateStepRequestEnabled.ValueRW = false;
            }

            Entity owner = workstation.ValueRO.ownerPlayer;
            Entity ledgerHolder = owner == Entity.Null ? Entity.Null : ResourceLedger.HolderOf(owner, in resourceLedgerLinkLookup);
            bool hasWood = false;
            if (furnace.ValueRO.isBurning
                && ledgerHolder != Entity.Null
                && resourceStackLookup.TryGetBuffer(ledgerHolder, out DynamicBuffer<ResourceStack> resourceStack))
            {
                hasWood = ResourceLedger.Get(in resourceStack, ResourceType.Wood) >= 1;
            }

            furnace.ValueRW.hasNowhereToCharge = false;
            if (!hasWood)
            {
                furnace.ValueRW.burnTimer = 0f;
                continue;
            }
            if (FindRoomForCharge(ledgerHolder, out int caravanRoom, out Entity battery, out int batteryRoom) <= 0)
            {
                furnace.ValueRW.hasNowhereToCharge = true;
                continue;
            }

            float secondsPerWood = FurnaceRules.SecondsPerWood(in furnace.ValueRO);
            furnace.ValueRW.burnTimer += deltaTime;
            if (furnace.ValueRO.burnTimer < secondsPerWood) continue;

            furnace.ValueRW.burnTimer -= secondsPerWood;
            if (resourceChangeRequestLookup.TryGetBuffer(ledgerHolder, out DynamicBuffer<ResourceChangeRequest> resourceChangeRequests))
            {
                ResourceLedger.QueueAdd(ref resourceChangeRequests, ResourceType.Wood, -1);
                int chargeForCaravan = math.min(furnace.ValueRO.electricityPerWood, caravanRoom);
                ResourceLedger.QueueAdd(ref resourceChangeRequests, ResourceType.Electricity, chargeForCaravan);
                int chargeForBattery = math.min(furnace.ValueRO.electricityPerWood - chargeForCaravan, batteryRoom);
                if (chargeForBattery > 0)
                {
                    DynamicBuffer<ResourceChangeRequest> batteryRequests = resourceChangeRequestLookup[battery];
                    ResourceLedger.QueueAdd(ref batteryRequests, ResourceType.Electricity, chargeForBattery);
                }
            }
        }
    }

    // The battery is only looked for once the caravan is full or nearly so.
    private int FindRoomForCharge(Entity ledgerHolder, out int caravanRoom, out Entity battery, out int batteryRoom)
    {
        battery     = Entity.Null;
        batteryRoom = 0;
        caravanRoom = RoomFor(ledgerHolder);
        if (caravanRoom >= ConstGameData.Building.BATTERY_CHARGES_WHEN_CARAVAN_ROOM_BELOW
            || !transformLookup.TryGetComponent(ledgerHolder, out LocalTransform caravanTransform)) return caravanRoom;

        NativeArray<Entity> storeEntities = campStoreQuery.ToEntityArray(Allocator.Temp);
        NativeArray<CampStore> campStores = campStoreQuery.ToComponentDataArray<CampStore>(Allocator.Temp);
        for (int storeIndex = 0; storeIndex < storeEntities.Length && batteryRoom <= 0; storeIndex++)
        {
            if (campStores[storeIndex].resourceType != ResourceType.Electricity) continue;
            if (!CampStorage.IsInCamp(caravanTransform.Position, transformLookup[storeEntities[storeIndex]].Position)) continue;
            batteryRoom = RoomFor(storeEntities[storeIndex]);
            battery     = storeEntities[storeIndex];
        }
        storeEntities.Dispose();
        campStores.Dispose();
        return caravanRoom + batteryRoom;
    }

    private int RoomFor(Entity ledger)
    {
        if (!resourceStackLookup.TryGetBuffer(ledger, out DynamicBuffer<ResourceStack> stack)
            || !storageCapacityLookup.TryGetBuffer(ledger, out DynamicBuffer<StorageCapacity> capacities)
            || !resourceChangeRequestLookup.TryGetBuffer(ledger, out DynamicBuffer<ResourceChangeRequest> requests)) return int.MaxValue;
        return CargoSpace.RoomFor(in stack, in capacities, in requests, ResourceType.Electricity);
    }
}
