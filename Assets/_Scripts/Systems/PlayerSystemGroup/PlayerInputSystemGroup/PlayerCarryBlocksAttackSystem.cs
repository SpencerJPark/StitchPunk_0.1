using Unity.Entities;

// Hands full: while the player carries a body, every attack press is dropped here, before the sword, gun, throw and parry systems read it.
// Main-thread, no [BurstCompile]: it posts toasts through the managed CommandFeedback queue.
[UpdateInGroup(typeof(PlayerInputSystemGroup), OrderFirst = true)]
public partial struct PlayerCarryBlocksAttackSystem : ISystem
{
    public void OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<Player>();
        state.RequireForUpdate<PlayerBodyCarry>();
    }

    public void OnUpdate(ref SystemState state)
    {
        EntityManager entityManager = state.EntityManager;
        Entity playerEntity = SystemAPI.GetSingletonEntity<Player>();
        if (!entityManager.HasComponent<PlayerBodyCarry>(playerEntity) || !entityManager.IsComponentEnabled<PlayerBodyCarry>(playerEntity)) return;

        bool triedToAttack = TakePress<OnAttackPlayerInput>(entityManager, playerEntity);
        triedToAttack |= TakePress<OnFirePressedPlayerInput>(entityManager, playerEntity);
        TakePress<AttackHeldPlayerInput>(entityManager, playerEntity);
        TakePress<OnAttackReleasedPlayerInput>(entityManager, playerEntity);
        TakePress<FireHeldPlayerInput>(entityManager, playerEntity);
        TakePress<OnFireReleasedPlayerInput>(entityManager, playerEntity);
        TakePress<ScopePlayerInput>(entityManager, playerEntity);
        TakePress<OnParryPlayerInput>(entityManager, playerEntity);

        if (triedToAttack) CommandFeedback.Post("Put the body down first [G]");
    }

    private static bool TakePress<TInput>(EntityManager entityManager, Entity playerEntity)
        where TInput : unmanaged, IComponentData, IEnableableComponent
    {
        if (!entityManager.HasComponent<TInput>(playerEntity) || !entityManager.IsComponentEnabled<TInput>(playerEntity)) return false;
        entityManager.SetComponentEnabled<TInput>(playerEntity, false);
        return true;
    }
}
