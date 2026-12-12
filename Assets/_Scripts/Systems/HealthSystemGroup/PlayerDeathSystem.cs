using DotsAnimationToolkit;
using DotsMovementToolkit;
using Unity.Collections;
using Unity.Entities;
using Unity.Transforms;
using UnityEngine;

// Not Burst: Debug.Log. Runs before DeathSystem so Dead never stays enabled on the player (no pooling, no ragdoll).
// 0 hearts is always death (PC-D3): no knockout, no wake-up; game over follows after deathToGameOverSeconds.
[UpdateInGroup(typeof(HealthSystemGroup))]
[UpdateBefore(typeof(DeathSystem))]
public partial struct PlayerDeathSystem : ISystem
{
    private const float FallbackDeathToGameOverSeconds = 1.5f;

    public void OnUpdate(ref SystemState state)
    {
        if (!SystemAPI.TryGetSingletonEntity<Player>(out Entity player))
            return;
        EntityManager entityManager = state.EntityManager;
        if (!entityManager.HasComponent<Health>(player) || !entityManager.HasComponent<PlayerDeath>(player))
            return;

        // Damage enables Dead for the player too; PlayerDeath replaces it, so always clear it.
        if (entityManager.HasComponent<Dead>(player) && entityManager.IsComponentEnabled<Dead>(player))
            entityManager.SetComponentEnabled<Dead>(player, false);

        if (entityManager.IsComponentEnabled<PlayerDeath>(player))
        {
            // Heals (food, HealRequest) don't check for death; pin the hearts at zero so the HUD can't show life.
            Health deadHealth = entityManager.GetComponentData<Health>(player);
            if (deadHealth.healthAmount != 0)
            {
                deadHealth.healthAmount = 0;
                entityManager.SetComponentData(player, deadHealth);
            }
            TickDeathTowardsGameOver(ref state, player);
            return;
        }

        if (entityManager.GetComponentData<Health>(player).healthAmount > 0)
            return;

        BeginPlayerDeath(ref state, player);
    }

    private void BeginPlayerDeath(ref SystemState state, Entity player)
    {
        EntityManager entityManager = state.EntityManager;
        entityManager.SetComponentData(player, new PlayerDeath { elapsed = 0f });
        entityManager.SetComponentEnabled<PlayerDeath>(player, true);

        SwitchOffPlayerControl(ref state, player);
        PlayDeathClipIfTheUnitHasOne(ref state, player);

        EntityCommandBuffer entityCommandBuffer = SystemAPI.GetSingleton<EndSimulationEntityCommandBufferSystem.Singleton>()
            .CreateCommandBuffer(state.WorldUnmanaged);
        SoundUtil.PlayOn(ref entityCommandBuffer, SoundType.Death, player);

        Debug.Log("[PlayerDeath] Player died; game over follows.");
    }

    private void SwitchOffPlayerControl(ref SystemState state, Entity player)
    {
        EntityManager entityManager = state.EntityManager;
        if (entityManager.HasComponent<MovePlayerInput>(player))
            entityManager.SetComponentEnabled<MovePlayerInput>(player, false);

        if (entityManager.HasComponent<WorkstationMounted>(player)
            && entityManager.IsComponentEnabled<WorkstationMounted>(player))
            entityManager.SetComponentEnabled<WorkstationMounted>(player, false);

        if (entityManager.HasComponent<Movement>(player) && entityManager.HasComponent<LocalTransform>(player))
        {
            Movement movement = entityManager.GetComponentData<Movement>(player);
            movement.isMoving = false;
            movement.targetPosition = entityManager.GetComponentData<LocalTransform>(player).Position;
            entityManager.SetComponentData(player, movement);
        }
    }

    // Same clip lookup as DeathJob: the unit blob's Death action clip plus its face clip, both optional (0).
    private void PlayDeathClipIfTheUnitHasOne(ref SystemState state, Entity player)
    {
        EntityManager entityManager = state.EntityManager;
        if (!SystemAPI.TryGetSingleton<UnitDataLibrary>(out UnitDataLibrary unitDataLibrary)
            || !unitDataLibrary.library.IsCreated
            || !entityManager.HasComponent<UnitData>(player)
            || !entityManager.HasBuffer<AnimationCommand>(player)
            || !entityManager.HasComponent<AnimationCommandPending>(player))
            return;

        UnitData unitData = entityManager.GetComponentData<UnitData>(player);
        int unitIndex = unitDataLibrary.library.Value.FindByUnitType(unitData.unitType);
        if (unitIndex < 0)
            return;

        ref UnitDataBlob unitBlob = ref unitDataLibrary.library.Value.units[unitIndex];
        uint deathAnimationKey = AIUtils.GetAnimationKeyByAction(ref unitBlob, ActionType.Death);
        uint deathFaceAnimationKey = AIUtils.GetFaceAnimationKeyByAction(ref unitBlob, ActionType.Death);
        if (deathAnimationKey == 0 && deathFaceAnimationKey == 0)
            return;

        DynamicBuffer<AnimationCommand> animationCommands = SystemAPI.GetBuffer<AnimationCommand>(player);
        ComponentLookup<AnimationCommandPending> animationCommandPendingLookup =
            SystemAPI.GetComponentLookup<AnimationCommandPending>(false);
        if (deathAnimationKey != 0)
            PlaybackApi.PlayAnimation(
                ref animationCommands,
                animationCommandPendingLookup.GetEnabledRefRW<AnimationCommandPending>(player),
                deathAnimationKey);
        if (deathFaceAnimationKey != 0)
            PlaybackApi.PlayAnimation(
                ref animationCommands,
                animationCommandPendingLookup.GetEnabledRefRW<AnimationCommandPending>(player),
                deathFaceAnimationKey);
    }

    private void TickDeathTowardsGameOver(ref SystemState state, Entity player)
    {
        EntityManager entityManager = state.EntityManager;
        if (entityManager.HasComponent<MovePlayerInput>(player) && entityManager.IsComponentEnabled<MovePlayerInput>(player))
            entityManager.SetComponentEnabled<MovePlayerInput>(player, false);

        float deathToGameOverSeconds = FallbackDeathToGameOverSeconds;
        if (entityManager.HasComponent<PlayerCombatSettings>(player))
        {
            float authoredSeconds = entityManager.GetComponentData<PlayerCombatSettings>(player).deathToGameOverSeconds;
            if (authoredSeconds > 0f)
                deathToGameOverSeconds = authoredSeconds;
        }

        PlayerDeath playerDeath = entityManager.GetComponentData<PlayerDeath>(player);
        bool wasBeforeGameOver = playerDeath.elapsed < deathToGameOverSeconds;
        playerDeath.elapsed += SystemAPI.Time.DeltaTime;
        entityManager.SetComponentData(player, playerDeath);

        // Crossing the threshold, not being past it, so game over is raised exactly once.
        if (wasBeforeGameOver && playerDeath.elapsed >= deathToGameOverSeconds)
            RaiseGameOverForPlayerDeath(ref state);
    }

    private void RaiseGameOverForPlayerDeath(ref SystemState state)
    {
        EntityManager entityManager = state.EntityManager;
        // The singleton is baked disabled, so a plain singleton query would throw.
        EntityQuery gameOverQuery = SystemAPI.QueryBuilder()
            .WithPresent<CampLoopGameOver>()
            .Build();
        using (NativeArray<Entity> gameOverEntities = gameOverQuery.ToEntityArray(Allocator.Temp))
        {
            if (gameOverEntities.Length == 0 || entityManager.IsComponentEnabled<CampLoopGameOver>(gameOverEntities[0]))
                return;
            entityManager.SetComponentData(gameOverEntities[0], new CampLoopGameOver { reason = GameOverReason.PlayerDied });
            entityManager.SetComponentEnabled<CampLoopGameOver>(gameOverEntities[0], true);
        }
        Debug.Log("[PlayerDeath] Game over: the player died.");
    }
}
