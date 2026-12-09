using DotsMovementToolkit;
using Unity.Burst;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

// Applies horizontal (X/Z) throw velocity each frame; UnitGravitySystem owns Y.
// Stops and re-enables PlayerInteractable when UnitGravitySystem reports isGrounded.
[BurstCompile]
[UpdateInGroup(typeof(ThrownItemSystemGroup))]
public partial struct ThrownItemSystem : ISystem
{
    private EntityQuery itemsInFlightQuery;

    [BurstCompile]
    public void OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<GameSceneTag>();
        itemsInFlightQuery = SystemAPI.QueryBuilder().WithAll<ThrownItemRequest, Gravity>().Build();
    }

    [BurstCompile]
    public void OnUpdate(ref SystemState state)
    {
        // The loop writes LocalTransform, which stops the main thread for the crowd's move jobs: only pay that
        // while something is in flight. Kept on the main thread so the enabled bit is never written by a job,
        // which would make ThrownItemHitSystem's own "anything in flight?" check wait instead.
        if (itemsInFlightQuery.IsEmpty)
            return;

        float deltaTime = SystemAPI.Time.DeltaTime;

        foreach ((RefRW<LocalTransform> transform, RefRW<ThrownItemRequest> thrownItem, RefRO<Gravity> gravity,
                     EnabledRefRW<ThrownItemRequest> thrownItemRequestEnabled,
                     EnabledRefRW<PlayerInteractable> playerInteractableEnabled) in
                 SystemAPI.Query<
                         RefRW<LocalTransform>,
                         RefRW<ThrownItemRequest>,
                         RefRO<Gravity>,
                         EnabledRefRW<ThrownItemRequest>,
                         EnabledRefRW<PlayerInteractable>>()
                     .WithPresent<PlayerInteractable>())
        {
            if (gravity.ValueRO.isGrounded)
            {
                thrownItem.ValueRW.velocity = float3.zero;
                thrownItemRequestEnabled.ValueRW = false;
                playerInteractableEnabled.ValueRW = true;
                continue;
            }

            float3 horizontalVelocity = new float3(thrownItem.ValueRO.velocity.x, 0f, thrownItem.ValueRO.velocity.z);
            transform.ValueRW.Position += horizontalVelocity * deltaTime;
        }
    }
}
