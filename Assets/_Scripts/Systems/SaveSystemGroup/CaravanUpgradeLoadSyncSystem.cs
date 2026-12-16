using Unity.Collections;
using Unity.Entities;

// Weather_System.md 3.3: after PersistentLoadSystem patches the GameData snapshot, re-applies the lightning rod to the player's caravan.
// Waits (RequireForUpdate) until the caravan exists. Not Burst-compiled (structural access on the main thread), like its weather twin.
[UpdateInGroup(typeof(SaveSystemGroup))]
[UpdateAfter(typeof(PersistentLoadSystem))]
public partial struct CaravanUpgradeLoadSyncSystem : ISystem
{
    private EntityQuery playerCaravanCandidateQuery;

    public void OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<GameDataTag>();
        playerCaravanCandidateQuery = new EntityQueryBuilder(Allocator.Temp)
            .WithAll<LightningRod, Workstation>()
            .WithOptions(EntityQueryOptions.IgnoreComponentEnabledState)
            .Build(ref state);
        state.RequireForUpdate(playerCaravanCandidateQuery);
    }

    public void OnUpdate(ref SystemState state)
    {
        EntityManager entityManager = state.EntityManager;
        Entity gameDataEntity = SystemAPI.GetSingletonEntity<GameDataTag>();
        if (!entityManager.HasComponent<CaravanUpgradeSnapshot>(gameDataEntity))
            return;

        CaravanUpgradeSnapshot snapshot = entityManager.GetComponentData<CaravanUpgradeSnapshot>(gameDataEntity);
        if (snapshot.hasData == 0)
            return;

        bool lightningRodInstalled = snapshot.hasLightningRod != 0;
        NativeArray<Entity> candidates = playerCaravanCandidateQuery.ToEntityArray(Allocator.Temp);
        foreach (Entity candidate in candidates)
        {
            if (entityManager.GetComponentData<Workstation>(candidate).ownerPlayer == Entity.Null)
                continue;

            entityManager.SetComponentEnabled<LightningRod>(candidate, lightningRodInstalled);
            snapshot.hasData = 0;
        }
        // Still pending while no caravan is linked: right after a load, CaravanLinkSystem has yet to run.
        entityManager.SetComponentData(gameDataEntity, snapshot);
        candidates.Dispose();
    }
}
