using Unity.Collections;
using Unity.Entities;

// Weather_System.md 3.3: copies whether the player's caravan has the lightning rod installed into the GameData CaravanUpgradeSnapshot
// just before PersistentSaveSystem serializes it. Not Burst-compiled: it adds a component to GameData.
[UpdateInGroup(typeof(SaveSystemGroup))]
[UpdateAfter(typeof(AutoSaveTimerSystem))]
[UpdateBefore(typeof(PersistentSaveSystem))]
public partial struct CaravanUpgradeSaveSyncSystem : ISystem
{
    private EntityQuery playerCaravanCandidateQuery;

    public void OnCreate(ref SystemState state)
    {
        // No caravan requirement: load can only restore into components GameData already has, so the snapshot must exist everywhere.
        state.RequireForUpdate<GameDataTag>();
        playerCaravanCandidateQuery = new EntityQueryBuilder(Allocator.Temp)
            .WithAll<LightningRod, Workstation>()
            .WithOptions(EntityQueryOptions.IgnoreComponentEnabledState)
            .Build(ref state);
    }

    public void OnUpdate(ref SystemState state)
    {
        EntityManager entityManager = state.EntityManager;
        Entity gameDataEntity = SystemAPI.GetSingletonEntity<GameDataTag>();

        if (!entityManager.HasComponent<CaravanUpgradeSnapshot>(gameDataEntity))
            entityManager.AddComponent<CaravanUpgradeSnapshot>(gameDataEntity);

        if (!entityManager.IsComponentEnabled<SaveRequest>(gameDataEntity))
            return;

        NativeArray<Entity> candidates = playerCaravanCandidateQuery.ToEntityArray(Allocator.Temp);
        foreach (Entity candidate in candidates)
        {
            if (entityManager.GetComponentData<Workstation>(candidate).ownerPlayer == Entity.Null)
                continue;

            // No player caravan yet: the loop never reaches here, so a loaded snapshot still waiting for the subscene is re-saved intact.
            entityManager.SetComponentData(gameDataEntity, new CaravanUpgradeSnapshot
            {
                hasData = 1,
                hasLightningRod = (byte)(entityManager.IsComponentEnabled<LightningRod>(candidate) ? 1 : 0)
            });
            break;
        }
        candidates.Dispose();
    }
}
