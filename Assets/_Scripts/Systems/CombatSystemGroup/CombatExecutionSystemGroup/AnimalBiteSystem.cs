using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

// Turns a landed bite into damage. Before AttackRequestSystem for the same reason as HazardZoneSystem: this writes the queue on the main thread.
[BurstCompile]
[UpdateInGroup(typeof(CombatExecutionSystemGroup))]
[UpdateBefore(typeof(AttackRequestSystem))]
public partial struct AnimalBiteSystem : ISystem
{
    [BurstCompile]
    public void OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<DamageBus>();
        state.RequireForUpdate<Animal>();
    }

    [BurstCompile]
    public void OnUpdate(ref SystemState state)
    {
        NativeQueue<DamageEvent> damageQueue = SystemAPI.GetSingleton<DamageBus>().raw;
        foreach ((RefRW<Animal> animal, RefRO<LocalTransform> transform, Entity entity) in
            SystemAPI.Query<RefRW<Animal>, RefRO<LocalTransform>>().WithEntityAccess())
        {
            Entity biteTarget = animal.ValueRO.biteTarget;
            if (biteTarget == Entity.Null) continue;
            animal.ValueRW.biteTarget = Entity.Null;
            if (!SystemAPI.HasComponent<LocalTransform>(biteTarget)) continue;

            float3 targetPosition = SystemAPI.GetComponent<LocalTransform>(biteTarget).Position;
            damageQueue.Enqueue(new DamageEvent
            {
                targetEntity = biteTarget,
                sourceEntity = entity,
                damageSource = DamageSource.Claw,
                damageAmount = ConstGameData.Wildlife.TraitsOf(animal.ValueRO.kind).biteDamage,
                distance = math.distance(targetPosition, transform.ValueRO.Position),
                ragdollForce = 1f,
                launchForceX = 2f,
                launchForceY = 1.5f,
                damageBehaviour = DamageBehaviour.SinlgeTarget,
                sourcePosition = transform.ValueRO.Position,
            });
        }
    }
}
