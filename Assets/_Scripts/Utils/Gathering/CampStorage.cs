using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

// Where a zombie delivers a load or fetches one from: the stores at its caravan's camp, or the caravan itself (OS-D35).
// Every station a zombie can be assigned to should fetch and deliver through this. For single-threaded jobs: it queues ledger changes.
public struct CampStorage
{
    // The caravan a zombie works for: its ledger, where its camp is centred and where loads are handed over.
    public struct Home
    {
        public Entity ledger;
        public float3 campCentre;
        public float3 handOverPoint;
    }

    public struct Place
    {
        public Entity ledger;
        public float3 centre;
        public float3 standPosition;
        public float  reachMetres;
        public bool   isStore;

        public bool IsReachedFrom(float3 position) => math.distance(position.xz, centre.xz) <= reachMetres;
    }

    [ReadOnly] private NativeArray<Entity>            storeEntities;
    [ReadOnly] private NativeArray<CampStore>         stores;
    [ReadOnly] private NativeArray<LocalTransform>    storeTransforms;
    [ReadOnly] private BufferLookup<ResourceStack>    stackLookup;
    [ReadOnly] private BufferLookup<StorageCapacity>  capacityLookup;
    private BufferLookup<ResourceChangeRequest>       requestLookup;

    public static EntityQuery BuildStoreQuery(ref SystemState state)
    {
        return new EntityQueryBuilder(Allocator.Temp).WithAll<CampStore, LocalTransform>().Build(ref state);
    }

    public void CreateLookups(ref SystemState state)
    {
        stackLookup    = state.GetBufferLookup<ResourceStack>(true);
        capacityLookup = state.GetBufferLookup<StorageCapacity>(true);
        requestLookup  = state.GetBufferLookup<ResourceChangeRequest>(false);
    }

    public void Refresh(ref SystemState state, EntityQuery storeQuery)
    {
        stackLookup.Update(ref state);
        capacityLookup.Update(ref state);
        requestLookup.Update(ref state);
        storeEntities   = storeQuery.ToEntityArray(state.WorldUpdateAllocator);
        stores          = storeQuery.ToComponentDataArray<CampStore>(state.WorldUpdateAllocator);
        storeTransforms = storeQuery.ToComponentDataArray<LocalTransform>(state.WorldUpdateAllocator);
    }

    // Neither smelters nor stores carry an owner, so the caravan's camp stands in for one.
    public static bool IsInCamp(float3 campCentre, float3 buildingPosition)
    {
        return math.distancesq(campCentre.xz, buildingPosition.xz)
            <= ConstGameData.Gathering.CAMP_RANGE_METRES * ConstGameData.Gathering.CAMP_RANGE_METRES;
    }

    // Beside a building on the side the zombie comes from: units walk through buildings, so its middle would put the zombie inside it.
    public static float3 StandPositionBeside(float3 buildingPosition, float3 approachFrom)
    {
        float2 towardZombie = math.normalizesafe(approachFrom.xz - buildingPosition.xz, new float2(0f, -1f));
        float2 spot = buildingPosition.xz + towardZombie * ConstGameData.Minions.BUILDING_STAND_DISTANCE_METRES;
        return new float3(spot.x, buildingPosition.y, spot.y);
    }

    // The preferred store if it can take any, else the nearest that can, else the caravan.
    public Place FindDropOff(in Home home, ResourceType resourceType, float3 zombiePosition, Entity preferredStore)
    {
        int   nearestIndex           = -1;
        float nearestDistanceSquared = float.MaxValue;
        for (int storeIndex = 0; storeIndex < storeEntities.Length; storeIndex++)
        {
            if (!IsStoreAtCamp(storeIndex, in home, resourceType) || RoomInStore(storeEntities[storeIndex], resourceType) <= 0) continue;
            float distanceSquared = math.distancesq(storeTransforms[storeIndex].Position.xz, zombiePosition.xz);
            if (storeEntities[storeIndex] == preferredStore) distanceSquared = -1f;
            if (distanceSquared >= nearestDistanceSquared) continue;
            nearestDistanceSquared = distanceSquared;
            nearestIndex           = storeIndex;
        }
        return nearestIndex >= 0 ? StorePlace(nearestIndex, zombiePosition) : CaravanPlace(in home);
    }

    public bool TryFindSource(in Home home, ResourceType resourceType, float3 zombiePosition, out Place source)
    {
        source = CaravanPlace(in home);
        bool  found                  = AmountToTakeFrom(home.ledger, resourceType) > 0;
        float nearestDistanceSquared = found ? math.distancesq(home.handOverPoint.xz, zombiePosition.xz) : float.MaxValue;
        for (int storeIndex = 0; storeIndex < storeEntities.Length; storeIndex++)
        {
            if (!IsStoreAtCamp(storeIndex, in home, resourceType) || AmountToTakeFrom(storeEntities[storeIndex], resourceType) <= 0) continue;
            float distanceSquared = math.distancesq(storeTransforms[storeIndex].Position.xz, zombiePosition.xz);
            if (distanceSquared >= nearestDistanceSquared) continue;
            nearestDistanceSquared = distanceSquared;
            source                 = StorePlace(storeIndex, zombiePosition);
            found                  = true;
        }
        return found;
    }

    public int AmountAtCamp(in Home home, ResourceType resourceType)
    {
        int amount = AmountToTakeFrom(home.ledger, resourceType);
        for (int storeIndex = 0; storeIndex < storeEntities.Length; storeIndex++)
            if (IsStoreAtCamp(storeIndex, in home, resourceType)) amount += AmountToTakeFrom(storeEntities[storeIndex], resourceType);
        return amount;
    }

    // Returns how much was accepted: never more than there is room for, so 0 at a full caravan. False while the ledger does not exist yet.
    public bool TryDeliver(in Place place, ResourceType resourceType, int amount, out int delivered)
    {
        delivered = 0;
        if (!requestLookup.TryGetBuffer(place.ledger, out DynamicBuffer<ResourceChangeRequest> requests)) return false;
        delivered = math.min(amount, place.isStore ? RoomInStore(place.ledger, resourceType) : RoomInCaravan(place.ledger, resourceType));
        ResourceLedger.QueueAdd(ref requests, resourceType, delivered);
        return true;
    }

    public int Take(in Place place, ResourceType resourceType, int wanted)
    {
        int taken = math.min(wanted, AmountToTakeFrom(place.ledger, resourceType));
        if (taken <= 0 || !requestLookup.TryGetBuffer(place.ledger, out DynamicBuffer<ResourceChangeRequest> requests)) return 0;
        ResourceLedger.QueueTakeFromHolderOnly(ref requests, resourceType, taken);
        return taken;
    }

    public bool TryGetStoreAtCamp(in Home home, Entity storeEntity, ResourceType resourceType, float3 zombiePosition, out Place store)
    {
        for (int storeIndex = 0; storeIndex < storeEntities.Length; storeIndex++)
        {
            if (storeEntities[storeIndex] != storeEntity || !IsStoreAtCamp(storeIndex, in home, resourceType)) continue;
            store = StorePlace(storeIndex, zombiePosition);
            return true;
        }
        store = default;
        return false;
    }

    // What a store holds that the caravan still has room for (OS-D37).
    public int AmountLoadable(in Place store, in Home home, ResourceType resourceType)
    {
        return math.min(AmountToTakeFrom(store.ledger, resourceType), RoomInCaravan(home.ledger, resourceType));
    }

    public void MoveToCaravan(in Place store, in Home home, ResourceType resourceType, int wanted)
    {
        if (!requestLookup.HasBuffer(home.ledger)) return;
        int moved = Take(in store, resourceType, math.min(wanted, AmountLoadable(in store, in home, resourceType)));
        DynamicBuffer<ResourceChangeRequest> caravanRequests = requestLookup[home.ledger];
        ResourceLedger.QueueAdd(ref caravanRequests, resourceType, moved);
    }

    private bool IsStoreAtCamp(int storeIndex, in Home home, ResourceType resourceType)
    {
        return stores[storeIndex].resourceType == resourceType && IsInCamp(home.campCentre, storeTransforms[storeIndex].Position);
    }

    private int AmountToTakeFrom(Entity ledger, ResourceType resourceType)
    {
        if (!stackLookup.TryGetBuffer(ledger, out DynamicBuffer<ResourceStack> stack)
            || !requestLookup.TryGetBuffer(ledger, out DynamicBuffer<ResourceChangeRequest> requests)) return 0;
        return CargoSpace.AmountToTakeFrom(in stack, in requests, resourceType);
    }

    private int RoomInStore(Entity store, ResourceType resourceType)
    {
        return TryGetRoom(store, resourceType, out int room) ? room : 0;
    }

    // A ledger without limits (the player before there is a caravan) takes everything.
    private int RoomInCaravan(Entity caravanLedger, ResourceType resourceType)
    {
        return TryGetRoom(caravanLedger, resourceType, out int room) ? room : int.MaxValue;
    }

    private bool TryGetRoom(Entity ledger, ResourceType resourceType, out int room)
    {
        room = 0;
        if (!stackLookup.TryGetBuffer(ledger, out DynamicBuffer<ResourceStack> stack)
            || !capacityLookup.TryGetBuffer(ledger, out DynamicBuffer<StorageCapacity> capacities)
            || !requestLookup.TryGetBuffer(ledger, out DynamicBuffer<ResourceChangeRequest> requests)) return false;
        room = CargoSpace.RoomFor(in stack, in capacities, in requests, resourceType);
        return true;
    }

    private Place StorePlace(int storeIndex, float3 zombiePosition)
    {
        float3 storePosition = storeTransforms[storeIndex].Position;
        return new Place
        {
            ledger        = storeEntities[storeIndex],
            centre        = storePosition,
            standPosition = StandPositionBeside(storePosition, zombiePosition),
            reachMetres   = ConstGameData.Minions.BUILDING_REACH_METRES,
            isStore       = true,
        };
    }

    public static Place CaravanPlace(in Home home)
    {
        return new Place
        {
            ledger        = home.ledger,
            centre        = home.handOverPoint,
            standPosition = home.handOverPoint,
            reachMetres   = ConstGameData.Minions.GATHER_STATION_REACH_METRES,
            isStore       = false,
        };
    }
}
