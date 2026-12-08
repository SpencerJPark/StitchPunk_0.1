using DotsMovementToolkit;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Physics;
using Unity.Transforms;

// Hostile units body-block the walking player; a roll passes straight through them (PlayerRoll_System
// RL-O6/RL-D10). Physics layers can't do this: enemies and minions share the Units layer and the player's
// collider ignores it entirely. So after UnitMoverSystem has moved the player, push them back out of any
// hostile in range, capped per frame so a roll that ends inside an enemy eases out instead of snapping.
[BurstCompile]
[UpdateInGroup(typeof(MovementExecutionSystemGroup))]
[UpdateAfter(typeof(UnitMoverSystem))]
public partial struct PlayerBodyBlockSystem : ISystem
{
    [BurstCompile]
    public void OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<Player>();
        state.RequireForUpdate<PhysicsWorldSingleton>();
    }

    [BurstCompile]
    public void OnUpdate(ref SystemState state)
    {
        float deltaTime = SystemAPI.Time.DeltaTime;
        if (deltaTime <= 0f) return;

        // A job chained behind UnitMoverJob, so the push still lands this frame (MT-D2) without the main thread
        // stopping for the whole crowd's move.
        state.Dependency = new PlayerBodyBlockJob
        {
            deltaTime = deltaTime,
            collisionWorld = SystemAPI.GetSingleton<PhysicsWorldSingleton>().CollisionWorld,
            deadLookup = SystemAPI.GetComponentLookup<Dead>(true),
            attackFactionLookup = SystemAPI.GetBufferLookup<AttackFaction>(true),
        }.Schedule(state.Dependency);
    }
}

[BurstCompile]
[WithAll(typeof(Player))]
[WithDisabled(typeof(PlayerRoll))]
public partial struct PlayerBodyBlockJob : IJobEntity
{
    // TagManager layer "Units", the layer every unit root's capsule is baked on.
    private const int UNITS_PHYSICS_LAYER = 6;
    // Roughly a unit capsule's mid-height, so the overlap sphere meets the capsule, not the floor.
    private const float OVERLAP_HEIGHT = 0.9f;

    public float deltaTime;
    [ReadOnly] public CollisionWorld collisionWorld;
    [ReadOnly] public ComponentLookup<Dead> deadLookup;
    [ReadOnly] public BufferLookup<AttackFaction> attackFactionLookup;

    public void Execute(Entity playerEntity, ref LocalTransform playerTransform, in PlayerRollSettings rollSettings,
        in PhysicsCollider playerCollider)
    {
        if (EntityUtils.IsDead(in deadLookup, playerEntity)) return;

        float blockRadius = rollSettings.bodyBlockRadius;
        if (blockRadius <= 0f) return;

        CollisionFilter unitsOnlyFilter = new CollisionFilter
        {
            BelongsTo = ~0u,
            CollidesWith = 1u << UNITS_PHYSICS_LAYER,
        };
        float3 playerPosition = playerTransform.Position;
        NativeList<DistanceHit> nearbyUnitHits = new NativeList<DistanceHit>(16, Allocator.Temp);
        collisionWorld.OverlapSphere(playerPosition + new float3(0f, OVERLAP_HEIGHT, 0f), blockRadius,
            ref nearbyUnitHits, unitsOnlyFilter);

        float3 totalPushOut = float3.zero;
        for (int hitIndex = 0; hitIndex < nearbyUnitHits.Length; hitIndex++)
        {
            DistanceHit unitHit = nearbyUnitHits[hitIndex];
            if (unitHit.Entity == playerEntity) continue;
            if (!UnitIsHostileToPlayer(unitHit.Entity)) continue;

            // The body's pose, not LocalTransform: this job already holds LocalTransform read-write.
            float3 unitPosition = collisionWorld.Bodies[unitHit.RigidBodyIndex].WorldFromBody.pos;
            float3 awayFromUnit = playerPosition - unitPosition;
            awayFromUnit.y = 0f;
            float centreDistance = math.length(awayFromUnit);
            if (centreDistance >= blockRadius) continue;

            // Standing exactly on the unit's centre: back out the way the player came from.
            float3 pushDirection = centreDistance > 0.0001f
                ? awayFromUnit / centreDistance
                : -math.normalizesafe(new float3(playerTransform.Forward().x, 0f, playerTransform.Forward().z),
                    new float3(0f, 0f, -1f));
            totalPushOut += pushDirection * (blockRadius - centreDistance);
        }
        nearbyUnitHits.Dispose();

        float pushLength = math.length(totalPushOut);
        if (pushLength < 0.0001f) return;

        float maxPushThisFrame = rollSettings.bodyBlockPushSpeed * deltaTime;
        if (pushLength > maxPushThisFrame)
            totalPushOut *= maxPushThisFrame / pushLength;

        // Cast with the player's own collider, which ignores units, so the push stops at walls.
        ColliderCastInput pushCast = new ColliderCastInput(playerCollider.Value, playerPosition,
            playerPosition + totalPushOut, playerTransform.Rotation);
        if (collisionWorld.CastCollider(pushCast, out ColliderCastHit wallHit))
            totalPushOut *= math.max(0f, wallHit.Fraction - 0.01f);

        playerTransform.Position = playerPosition + totalPushOut;
    }

    // Same test DamageEventSystem.SourceHostileToTarget uses, seen from the unit: it wants to attack the player.
    private bool UnitIsHostileToPlayer(Entity unitEntity)
    {
        if (EntityUtils.IsDead(in deadLookup, unitEntity)) return false;
        if (!attackFactionLookup.HasBuffer(unitEntity)) return false;

        DynamicBuffer<AttackFaction> attackFactions = attackFactionLookup[unitEntity];
        for (int factionIndex = 0; factionIndex < attackFactions.Length; factionIndex++)
        {
            if (attackFactions[factionIndex].faction == FactionType.Player)
                return true;
        }
        return false;
    }
}
