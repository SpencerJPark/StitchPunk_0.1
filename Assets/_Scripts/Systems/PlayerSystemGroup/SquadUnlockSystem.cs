using Unity.Entities;

// Unlocks one more squad (capped) per SquadUnlockRequest entity, then consumes the requests.
// Raise a SquadUnlockRequest entity to unlock (OS-D20).
[UpdateInGroup(typeof(PlayerSystemGroup))]
public partial struct SquadUnlockSystem : ISystem
{
    private EntityQuery requestQuery;

    public void OnCreate(ref SystemState state)
    {
        requestQuery = state.GetEntityQuery(ComponentType.ReadOnly<SquadUnlockRequest>());
        state.RequireForUpdate<SquadUnlockRequest>();
    }

    public void OnUpdate(ref SystemState state)
    {
        int requestCount = requestQuery.CalculateEntityCount();

        foreach (RefRW<PlayerMinionGroupsData> groups in SystemAPI.Query<RefRW<PlayerMinionGroupsData>>().WithAll<Player>())
        {
            int previousCount = groups.ValueRO.unlockedGroupCount;
            int newCount = previousCount;
            for (int requestIndex = 0; requestIndex < requestCount; requestIndex++)
                newCount = SquadRules.UnlockOneMoreSquad(newCount);

            if (newCount == previousCount)
                continue;

            groups.ValueRW.unlockedGroupCount = newCount;
            CommandFeedback.Post($"Squad {newCount} unlocked: press {newCount} to command it, Tab to cycle");
        }

        state.EntityManager.DestroyEntity(requestQuery);
    }
}
