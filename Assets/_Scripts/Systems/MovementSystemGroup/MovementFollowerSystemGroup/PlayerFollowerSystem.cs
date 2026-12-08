using DotsMovementToolkit;
using Unity.Burst;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

[BurstCompile]
[UpdateInGroup(typeof(MovementFollowerSystemGroup))]
partial struct PlayerMoveSystem : ISystem
{
    [BurstCompile]
    public void OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<Player>();
    }

    [BurstCompile]
    public void OnUpdate(ref SystemState state)
    {
        // A scene without the narrative singleton behaves as "no cutscene".
        bool cutsceneActive = SystemAPI.TryGetSingletonEntity<NarrativeEventTag>(out Entity narrativeEntity)
            && SystemAPI.IsComponentEnabled<CutsceneActiveTag>(narrativeEntity);

        // A job, not a main-thread loop: touching Movement here would stop the frame for the whole crowd's path jobs.
        state.Dependency = new PlayerMoveJob { cutsceneActive = cutsceneActive }.Schedule(state.Dependency);
    }
}

[BurstCompile]
[WithAll(typeof(Player))]
[WithOptions(EntityQueryOptions.IgnoreComponentEnabledState)]
partial struct PlayerMoveJob : IJobEntity
{
    public bool cutsceneActive;

    public void Execute(in LocalTransform transform, ref Movement unitMover, in MovePlayerInput moveInput,
        EnabledRefRO<MovePlayerInput> movePlayerInputEnabled, in PlayerActionMap actionMap,
        EnabledRefRO<AimPlayerInput> aimPlayerInputEnabled)
    {
        float3 currentPosition = transform.Position;

        // Movement is locked outside the player action map, during a cutscene, and while aiming.
        bool movementLocked = actionMap.activeActionMap != ActionMaps.Player
            || cutsceneActive
            || aimPlayerInputEnabled.ValueRO
            || !movePlayerInputEnabled.ValueRO;
        if (movementLocked)
        {
            unitMover.targetPosition = currentPosition;
            return;
        }

        float3 moveDirection = new float3(moveInput.moveInput.x, 0f, moveInput.moveInput.y);
        if (math.lengthsq(moveDirection) > 0.0001f)
            unitMover.targetPosition = currentPosition + math.normalize(moveDirection) * 50f;
        else
            unitMover.targetPosition = currentPosition;
    }
}
