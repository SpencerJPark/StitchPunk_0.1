using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

// A parried attacker is marked for a few seconds; the first frame a mark is seen, the active squad
// is ordered onto it with the same OnMinionAttackCommand the squad radial's AttackTarget writes.
[UpdateInGroup(typeof(MinionActionSelectionSystemGroup))]
[UpdateBefore(typeof(MinionActionSelectionSystem))]
public partial struct ParryMarkOrderSystem : ISystem
{
    private NativeHashSet<Entity> _alreadyOrderedMarks;
    private EntityQuery _markedQuery;
    private EntityQuery _playerQuery;
    private EntityQuery _squadMinionQuery;

    public void OnCreate(ref SystemState state)
    {
        _alreadyOrderedMarks = new NativeHashSet<Entity>(16, Allocator.Persistent);
        _markedQuery = state.GetEntityQuery(ComponentType.ReadOnly<ParryMarked>());
        _playerQuery = state.GetEntityQuery(
            ComponentType.ReadOnly<Player>(),
            ComponentType.ReadOnly<PlayerCombatSettings>(),
            ComponentType.ReadOnly<PlayerMinionGroupsData>(),
            ComponentType.ReadOnly<LocalTransform>());
        _squadMinionQuery = state.GetEntityQuery(
            ComponentType.ReadOnly<Minion>(),
            ComponentType.ReadOnly<SquadMember>(),
            ComponentType.ReadOnly<LocalTransform>(),
            ComponentType.ReadWrite<OnMinionAttackCommand>());
    }

    public void OnDestroy(ref SystemState state)
    {
        if (_alreadyOrderedMarks.IsCreated) _alreadyOrderedMarks.Dispose();
    }

    public void OnUpdate(ref SystemState state)
    {
        EntityManager entityManager = state.EntityManager;
        DropEndedMarks(entityManager);
        if (_markedQuery.IsEmpty) return;
        if (_playerQuery.IsEmpty) return;

        Entity playerEntity = _playerQuery.GetSingletonEntity();
        int activeSquad = entityManager.GetComponentData<PlayerMinionGroupsData>(playerEntity).assignmentGroupIndex;
        float3 playerPosition = entityManager.GetComponentData<LocalTransform>(playerEntity).Position;
        float orderRange = entityManager.GetComponentData<PlayerCombatSettings>(playerEntity).onFootOrderRange;

        NativeArray<Entity> markedEntities = _markedQuery.ToEntityArray(Allocator.Temp);
        for (int markedIndex = 0; markedIndex < markedEntities.Length; markedIndex++)
        {
            Entity markedEntity = markedEntities[markedIndex];
            if (!entityManager.IsComponentEnabled<ParryMarked>(markedEntity)) continue;
            if (!_alreadyOrderedMarks.Add(markedEntity)) continue;
            if (activeSquad < 1) continue;
            if (entityManager.HasComponent<Dead>(markedEntity) && entityManager.IsComponentEnabled<Dead>(markedEntity)) continue;

            OrderActiveSquadOntoTarget(entityManager, markedEntity, activeSquad, playerPosition, orderRange);
        }
        markedEntities.Dispose();
    }

    private void DropEndedMarks(EntityManager entityManager)
    {
        if (_alreadyOrderedMarks.IsEmpty) return;
        NativeArray<Entity> orderedEntities = _alreadyOrderedMarks.ToNativeArray(Allocator.Temp);
        for (int orderedIndex = 0; orderedIndex < orderedEntities.Length; orderedIndex++)
        {
            Entity orderedEntity = orderedEntities[orderedIndex];
            bool markStillActive = entityManager.Exists(orderedEntity)
                && entityManager.HasComponent<ParryMarked>(orderedEntity)
                && entityManager.IsComponentEnabled<ParryMarked>(orderedEntity);
            if (!markStillActive) _alreadyOrderedMarks.Remove(orderedEntity);
        }
        orderedEntities.Dispose();
    }

    private void OrderActiveSquadOntoTarget(EntityManager entityManager, Entity targetEntity, int activeSquad, float3 playerPosition, float orderRange)
    {
        NativeArray<Entity> minions = _squadMinionQuery.ToEntityArray(Allocator.Temp);
        NativeArray<SquadMember> members = _squadMinionQuery.ToComponentDataArray<SquadMember>(Allocator.Temp);
        NativeArray<LocalTransform> transforms = _squadMinionQuery.ToComponentDataArray<LocalTransform>(Allocator.Temp);
        float orderRangeSquared = orderRange * orderRange;

        for (int minionIndex = 0; minionIndex < minions.Length; minionIndex++)
        {
            if (members[minionIndex].squadIndex != activeSquad) continue;
            float2 offset = transforms[minionIndex].Position.xz - playerPosition.xz;
            if (math.lengthsq(offset) > orderRangeSquared) continue;

            Entity minion = minions[minionIndex];
            if (entityManager.HasComponent<Dead>(minion) && entityManager.IsComponentEnabled<Dead>(minion)) continue;
            if (entityManager.HasComponent<MinionStandingOrder>(minion)
                && entityManager.GetComponentData<MinionStandingOrder>(minion).type == StandingOrderType.HoldPosition) continue;

            entityManager.SetComponentData(minion, new OnMinionAttackCommand { targetEntity = targetEntity });
            entityManager.SetComponentEnabled<OnMinionAttackCommand>(minion, true);
            if (entityManager.HasComponent<PlayerUnitBrain>(minion))
                entityManager.SetComponentEnabled<PlayerUnitBrain>(minion, true);
        }

        minions.Dispose();
        members.Dispose();
        transforms.Dispose();
    }
}
