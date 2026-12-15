using Unity.Entities;
using UnityEngine;

// Copies the clock and the trade board into the GameData snapshot components just before PersistentSaveSystem serializes them
// (the ResourceSaveSyncSystem pattern). Only on a save request: the board buffers are not worth copying every frame.
// The snapshots ride on GameData, not the Player: the Player's chunk cannot fit them (Gotchas, "save mirrors").
// Not Burst-compiled: it adds components to GameData and logs a warning on overflow.
[UpdateInGroup(typeof(SaveSystemGroup))]
[UpdateAfter(typeof(AutoSaveTimerSystem))]
[UpdateBefore(typeof(PersistentSaveSystem))]
public partial struct TradeSaveSyncSystem : ISystem
{
    public void OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<Player>();
        state.RequireForUpdate<GameDataTag>();
        state.RequireForUpdate<TradeBoard>();
        state.RequireForUpdate<WorldClock>();
    }

    public void OnUpdate(ref SystemState state)
    {
        EntityManager entityManager = state.EntityManager;
        Entity gameDataEntity = SystemAPI.GetSingletonEntity<GameDataTag>();

        // The load side can only restore into components GameData already has, so they must exist from the first frame.
        if (!entityManager.HasComponent<WorldClockSnapshot>(gameDataEntity))
            entityManager.AddComponent<WorldClockSnapshot>(gameDataEntity);
        if (!entityManager.HasComponent<TradeBoardSnapshot>(gameDataEntity))
            entityManager.AddComponent<TradeBoardSnapshot>(gameDataEntity);

        if (!entityManager.IsComponentEnabled<SaveRequest>(gameDataEntity))
            return;

        Entity clockEntity = SystemAPI.GetSingletonEntity<WorldClock>();
        Entity boardEntity = SystemAPI.GetSingletonEntity<TradeBoard>();

        WorldClock clock = SystemAPI.GetComponent<WorldClock>(clockEntity);
        entityManager.SetComponentData(gameDataEntity, new WorldClockSnapshot
        {
            hasData = 1,
            timeOfDay01 = clock.timeOfDay01,
            dayOfWeek = clock.dayOfWeek,
            weekNumber = clock.weekNumber,
            totalWorldSeconds = clock.totalWorldSeconds,
        });

        TradeBoardSnapshot boardSnapshot = default;
        boardSnapshot.hasData = 1;
        boardSnapshot.worldSeed = SystemAPI.GetComponent<TradeBoard>(boardEntity).worldSeed;

        DynamicBuffer<TradeOrder> orders = SystemAPI.GetBuffer<TradeOrder>(boardEntity);
        for (int orderIndex = 0; orderIndex < orders.Length; orderIndex++)
        {
            if (boardSnapshot.orders.Length >= boardSnapshot.orders.Capacity)
            {
                Debug.LogWarning($"[TradeSave] The save holds {boardSnapshot.orders.Capacity} orders; {orders.Length - orderIndex} were left out.");
                break;
            }
            boardSnapshot.orders.Add(orders[orderIndex]);
        }

        DynamicBuffer<ClientRelationship> relationships = SystemAPI.GetBuffer<ClientRelationship>(boardEntity);
        for (int relationshipIndex = 0; relationshipIndex < relationships.Length; relationshipIndex++)
        {
            if (boardSnapshot.relationships.Length >= boardSnapshot.relationships.Capacity)
            {
                Debug.LogWarning($"[TradeSave] The save holds {boardSnapshot.relationships.Capacity} client relationships; the rest were left out.");
                break;
            }
            boardSnapshot.relationships.Add(relationships[relationshipIndex]);
        }

        entityManager.SetComponentData(gameDataEntity, boardSnapshot);
    }
}
