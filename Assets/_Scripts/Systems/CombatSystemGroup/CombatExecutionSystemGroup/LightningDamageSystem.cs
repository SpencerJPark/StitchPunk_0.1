using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

// Weather_System.md 3.3: a ground strike (wasRodCatch == 0) damages and stuns every alive unit in its radius
// and may raise corpses in it as feral undead. Runs before AttackRequestSystem for the same reason as
// HazardZoneSystem: the synchronous DamageBus.raw write must not overlap the parallel melee enqueue job.
[BurstCompile]
[UpdateInGroup(typeof(CombatExecutionSystemGroup))]
[UpdateBefore(typeof(AttackRequestSystem))]
public partial struct LightningDamageSystem : ISystem
{
    private const uint CORPSE_RISE_SEED_SALT = 0x5713u;

    private ComponentLookup<Dead> deadLookup;
    private ComponentLookup<StunnedState> stunnedLookup;

    [BurstCompile]
    public void OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<DamageBus>();
        state.RequireForUpdate<WeatherLibrary>();
        state.RequireForUpdate<LightningStrike>();

        deadLookup = state.GetComponentLookup<Dead>(true);
        stunnedLookup = state.GetComponentLookup<StunnedState>(true);
    }

    [BurstCompile]
    public void OnUpdate(ref SystemState state)
    {
        deadLookup.Update(ref state);
        stunnedLookup.Update(ref state);

        BlobAssetReference<WeatherLibraryBlob> library = SystemAPI.GetSingleton<WeatherLibrary>().library;
        NativeQueue<DamageEvent> damageQueue = SystemAPI.GetSingleton<DamageBus>().raw;
        EntityCommandBuffer commandBuffer = new EntityCommandBuffer(Allocator.Temp);

        foreach (RefRO<LightningStrike> strikeRef in SystemAPI.Query<RefRO<LightningStrike>>())
        {
            LightningStrike strike = strikeRef.ValueRO;
            // A rod catch hurts no one.
            if (strike.wasRodCatch != 0)
                continue;

            float radius = library.Value.strikeDamageRadiusMetres;

            foreach ((RefRO<LocalTransform> transform, Entity entity) in
                SystemAPI.Query<RefRO<LocalTransform>>().WithAll<Health, UnitData>().WithEntityAccess())
            {
                if (EntityUtils.IsDead(in deadLookup, entity))
                    continue;
                float3 unitPosition = transform.ValueRO.Position;
                if (!IsWithinStrikeRadius(strike.position, unitPosition, radius))
                    continue;

                damageQueue.Enqueue(new DamageEvent
                {
                    targetEntity    = entity,
                    sourceEntity    = Entity.Null,
                    damageSource    = DamageSource.Lightning,
                    damageAmount    = library.Value.strikeDamage,
                    distance        = HorizontalDistance(strike.position, unitPosition),
                    ragdollForce    = library.Value.strikeRagdollForce,
                    launchForceY    = library.Value.strikeLaunchForceY,
                    launchForceX    = library.Value.strikeLaunchForceX,
                    damageBehaviour = DamageBehaviour.SinlgeTarget,
                    sourcePosition  = strike.position,
                    range           = 0f,
                });

                QueueStun(ref commandBuffer, entity, library.Value.strikeStunSeconds);
            }

            // One seeded stream per strike, drawn once per corpse in query order, keeps the rolls deterministic.
            Random random = Random.CreateFromIndex(math.hash(new uint2((uint)strike.strikeSequence, CORPSE_RISE_SEED_SALT)));
            foreach ((RefRO<LocalTransform> transform, Entity corpseEntity) in
                SystemAPI.Query<RefRO<LocalTransform>>()
                    .WithAll<Dead, UnitData>()
                    .WithDisabled<ReviveRequest>()
                    .WithEntityAccess())
            {
                if (!IsWithinStrikeRadius(strike.position, transform.ValueRO.Position, radius))
                    continue;
                if (random.NextFloat() >= library.Value.corpseRiseChance01)
                    continue;

                commandBuffer.SetComponent(corpseEntity, new ReviveRequest { risesFeral = true });
                commandBuffer.SetComponentEnabled<ReviveRequest>(corpseEntity, true);
            }
        }

        commandBuffer.Playback(state.EntityManager);
        commandBuffer.Dispose();
    }

    public static bool IsWithinStrikeRadius(float3 strikePosition, float3 unitPosition, float radius)
    {
        float deltaX = unitPosition.x - strikePosition.x;
        float deltaZ = unitPosition.z - strikePosition.z;
        return deltaX * deltaX + deltaZ * deltaZ <= radius * radius;
    }

    private static float HorizontalDistance(float3 strikePosition, float3 unitPosition)
    {
        float deltaX = unitPosition.x - strikePosition.x;
        float deltaZ = unitPosition.z - strikePosition.z;
        return math.sqrt(deltaX * deltaX + deltaZ * deltaZ);
    }

    private void QueueStun(ref EntityCommandBuffer commandBuffer, Entity unitEntity, float stunSeconds)
    {
        if (stunSeconds <= 0f)
            return;
        StunnedState stunnedState = new StunnedState { duration = stunSeconds };
        if (stunnedLookup.HasComponent(unitEntity))
        {
            commandBuffer.SetComponent(unitEntity, stunnedState);
            commandBuffer.SetComponentEnabled<StunnedState>(unitEntity, true);
        }
        else
        {
            commandBuffer.AddComponent(unitEntity, stunnedState);
        }
    }
}
