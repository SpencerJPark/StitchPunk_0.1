using DotsMovementToolkit;
using Unity.Entities;

// Takes a zombie out of the player's army and back into it, for one handed to a client or put up for sale.
public static class ArmyMembership
{
    // The inverse of PlayerMinionSpawnInitSystem, plus leaving the squad. UtilityBrain is already off for player units, so it does not wander.
    public static void Leave(EntityManager entityManager, Entity unitEntity)
    {
        HordeUtils.LeaveHorde(entityManager, unitEntity);
        GatherOrderWriter.EndGather(entityManager, unitEntity);
        entityManager.SetComponentEnabled<Minion>(unitEntity, false);
        if (entityManager.HasComponent<PlayerUnitBrain>(unitEntity))
            entityManager.SetComponentEnabled<PlayerUnitBrain>(unitEntity, false);
        if (entityManager.HasComponent<Selected>(unitEntity))
            entityManager.SetComponentEnabled<Selected>(unitEntity, false);
        if (entityManager.HasComponent<ActionInterruptRequest>(unitEntity))
            entityManager.SetComponentEnabled<ActionInterruptRequest>(unitEntity, true);
    }

    public static void Rejoin(EntityManager entityManager, Entity unitEntity)
    {
        entityManager.SetComponentEnabled<Minion>(unitEntity, true);
        if (entityManager.HasComponent<PlayerUnitBrain>(unitEntity))
            entityManager.SetComponentEnabled<PlayerUnitBrain>(unitEntity, true);
        if (entityManager.HasComponent<MinionStandingOrder>(unitEntity))
            entityManager.SetComponentData(unitEntity, new MinionStandingOrder { type = StandingOrderType.None });
        if (entityManager.HasComponent<SquadMember>(unitEntity))
            entityManager.SetComponentData(unitEntity, new SquadMember { squadIndex = 0 });
    }
}
