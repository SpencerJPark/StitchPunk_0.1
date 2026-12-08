using Unity.Burst;
using Unity.Collections;
using Unity.Entities;

// Keeps the spot id to entity map current, and copies each spot's schedule data out of the interaction library.
[BurstCompile]
[UpdateInGroup(typeof(GameManagerSystemGroup))]
public partial struct InteractionSpotRegistrySystem : ISystem
{
    private Entity registryEntity;
    private EntityQuery spotQuery;
    private int lastEntityCount;
    private uint lastOrderVersion;
    private bool hasRebuilt;

    public void OnCreate(ref SystemState state)
    {
        registryEntity = state.EntityManager.CreateEntity();
        state.EntityManager.AddComponentData(registryEntity, new InteractionSpotRegistry
        {
            spotEntityById = new NativeHashMap<int, Entity>(256, Allocator.Persistent),
        });
        spotQuery = SystemAPI.QueryBuilder().WithAll<InteractionSpot>().Build();
        state.RequireForUpdate<InteractionLibrary>();
    }

    public void OnDestroy(ref SystemState state)
    {
        if (registryEntity != Entity.Null && state.EntityManager.Exists(registryEntity))
        {
            InteractionSpotRegistry registry = state.EntityManager.GetComponentData<InteractionSpotRegistry>(registryEntity);
            if (registry.spotEntityById.IsCreated) registry.spotEntityById.Dispose();
        }
    }

    public void OnUpdate(ref SystemState state)
    {
        int entityCount = spotQuery.CalculateEntityCount();
        uint orderVersion = (uint)spotQuery.GetCombinedComponentOrderVersion(false);
        if (hasRebuilt && entityCount == lastEntityCount && orderVersion == lastOrderVersion) return;

        hasRebuilt = true;
        lastEntityCount = entityCount;
        lastOrderVersion = orderVersion;

        EntityManager entityManager = state.EntityManager;
        InteractionSpotRegistry registry = entityManager.GetComponentData<InteractionSpotRegistry>(registryEntity);
        registry.spotEntityById.Clear();

        BlobAssetReference<InteractionLibraryBlob> library = SystemAPI.GetSingleton<InteractionLibrary>().library;
        bool libraryReady = library.IsCreated;

        bool loggedDuplicate = false;
        NativeArray<Entity> spotEntities = spotQuery.ToEntityArray(Allocator.Temp);
        for (int spotIndex = 0; spotIndex < spotEntities.Length; spotIndex++)
        {
            Entity spotEntity = spotEntities[spotIndex];
            InteractionSpot spot = entityManager.GetComponentData<InteractionSpot>(spotEntity);

            if (libraryReady && entityManager.HasComponent<Interaction>(spotEntity))
            {
                int actionIndex = (int)entityManager.GetComponentData<Interaction>(spotEntity).action;
                if (actionIndex >= 0 && actionIndex < library.Value.interactions.Length)
                {
                    ref InteractionBlob interactionBlob = ref library.Value.interactions[actionIndex];
                    spot.scheduleBlock = interactionBlob.scheduleBlock;
                    spot.isLongStay = interactionBlob.isLongStay;
                    spot.hidesOccupant = interactionBlob.hidesOccupant;
                    entityManager.SetComponentData(spotEntity, spot);
                }
            }

            // Only schedule spots are looked up by id. Every unit also carries a Talk interaction, and spawned units share their prefab's id.
            if (spot.scheduleBlock == ScheduleBlock.None)
                continue;

            if (!registry.spotEntityById.TryAdd(spot.spotId, spotEntity) && !loggedDuplicate)
            {
                loggedDuplicate = true;
                UnityEngine.Debug.LogWarning("InteractionSpotRegistrySystem: two interaction spots share one spot id, the first is kept.");
            }
        }
        spotEntities.Dispose();
    }
}

public static class InteractionSpotLookup
{
    public static bool TryResolve(in InteractionSpotRegistry registry, int spotId, out Entity spotEntity)
    {
        spotEntity = Entity.Null;
        if (spotId == 0 || !registry.spotEntityById.IsCreated) return false;
        return registry.spotEntityById.TryGetValue(spotId, out spotEntity);
    }
}
