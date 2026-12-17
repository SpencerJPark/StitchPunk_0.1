using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;
using Unity.Transforms;

/// <summary>
/// Finds the nearest targetable entity within range of the player each frame.
/// Enables Target on the player when found, disables it when nothing is in range.
/// </summary>
[UpdateInGroup(typeof(PlayerInputSystemGroup))]
public partial struct PlayerTargetingSystem : ISystem
{

    [BurstCompile]
    public void OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<Player>();
    }

    [BurstCompile]
    public void OnUpdate(ref SystemState state)
    {
        EntityQuery playerQuery = SystemAPI.QueryBuilder()
            .WithAll<Player, LocalTransform>()
            .WithPresent<Target>()
            .Build();
        if (playerQuery.IsEmptyIgnoreFilter) return;
        Entity playerEntity = playerQuery.GetSingletonEntity();

        // Single-threaded so chunks are visited in query order and ties resolve as the old main-thread loop did.
        NativeReference<NearestCandidate> nearestCandidate = new NativeReference<NearestCandidate>(state.WorldUpdateAllocator);
        nearestCandidate.Value = new NearestCandidate { entity = Entity.Null, distanceSquared = float.MaxValue };

        JobHandle scanHandle = new ScanForNearestInteractableJob
        {
            playerEntity = playerEntity,
            transformLookup = SystemAPI.GetComponentLookup<LocalTransform>(true),
            reachLookup = SystemAPI.GetComponentLookup<PlayerInteractableReach>(true),
            bodySackLookup = SystemAPI.GetComponentLookup<BodySack>(true),
            deadLookup = SystemAPI.GetComponentLookup<Dead>(true),
            factionLookup = SystemAPI.GetComponentLookup<Faction>(true),
            nearestCandidate = nearestCandidate,
            rangeSq = ConstGameData.Player.PLAYER_TARGETING_RANGE_METRES * ConstGameData.Player.PLAYER_TARGETING_RANGE_METRES,
        }.Schedule(state.Dependency);

        state.Dependency = new WriteTargetJob
        {
            playerEntity = playerEntity,
            nearestCandidate = nearestCandidate,
            targetLookup = SystemAPI.GetComponentLookup<Target>(false),
        }.Schedule(scanHandle);
    }

    [BurstCompile]
    public void OnDestroy(ref SystemState state) { }

    private struct NearestCandidate
    {
        public Entity entity;
        public float distanceSquared;
    }

    [BurstCompile]
    [WithAll(typeof(PlayerInteractable))]
    private partial struct ScanForNearestInteractableJob : IJobEntity
    {
        public Entity playerEntity;
        [ReadOnly] public ComponentLookup<LocalTransform> transformLookup;
        [ReadOnly] public ComponentLookup<PlayerInteractableReach> reachLookup;
        [ReadOnly] public ComponentLookup<BodySack> bodySackLookup;
        [ReadOnly] public ComponentLookup<Dead> deadLookup;
        [ReadOnly] public ComponentLookup<Faction> factionLookup;
        public NativeReference<NearestCandidate> nearestCandidate;
        public float rangeSq;

        public void Execute(Entity candidateEntity, in LocalTransform candidateTransform)
        {
            float3 playerPos = transformLookup[playerEntity].Position;

            float distSq;
            if (reachLookup.TryGetComponent(candidateEntity, out PlayerInteractableReach reach))
            {
                // Range to the capsule's surface, so a 10 m caravan is reachable from anywhere along its side.
                float3 segmentStart = candidateTransform.TransformPoint(reach.localSegmentStart);
                float3 segmentEnd = candidateTransform.TransformPoint(reach.localSegmentEnd);
                float distanceToSurface = math.max(0f,
                    PlanarDistanceToSegment(playerPos, segmentStart, segmentEnd) - reach.radius);
                distSq = distanceToSurface * distanceToSurface;
            }
            else
            {
                float3 toCandidate = candidateTransform.Position - playerPos;
                toCandidate.y = 0f;
                distSq = math.lengthsq(toCandidate);
            }

            if (distSq > rangeSq) return;
            // A caravan is measured from its surface, so next to one it would always beat the body at the player's feet.
            const float BodyFirstSquared = ConstGameData.Player.BODY_TARGETED_FIRST_WITHIN_METRES * ConstGameData.Player.BODY_TARGETED_FIRST_WITHIN_METRES;
            if (distSq <= BodyFirstSquared && IsBodyOrSack(candidateEntity)) distSq -= BodyFirstSquared;

            if (distSq < nearestCandidate.Value.distanceSquared)
            {
                nearestCandidate.Value = new NearestCandidate { entity = candidateEntity, distanceSquared = distSq };
            }
        }

        // Not the player's own fallen zombies: nothing can be done with one, so it must not stand in the way.
        private bool IsBodyOrSack(Entity candidateEntity)
        {
            if (bodySackLookup.HasComponent(candidateEntity)) return true;
            return deadLookup.HasComponent(candidateEntity) && deadLookup.IsComponentEnabled(candidateEntity)
                && !(factionLookup.TryGetComponent(candidateEntity, out Faction faction) && faction.factionType == FactionType.Player);
        }

        private static float PlanarDistanceToSegment(float3 point, float3 segmentStart, float3 segmentEnd)
        {
            float2 segment = segmentEnd.xz - segmentStart.xz;
            float segmentLengthSquared = math.lengthsq(segment);
            float alongSegment = segmentLengthSquared > 0.0001f
                ? math.saturate(math.dot(point.xz - segmentStart.xz, segment) / segmentLengthSquared)
                : 0f;
            return math.distance(point.xz, segmentStart.xz + segment * alongSegment);
        }
    }

    [BurstCompile]
    private struct WriteTargetJob : IJob
    {
        public Entity playerEntity;
        [ReadOnly] public NativeReference<NearestCandidate> nearestCandidate;
        public ComponentLookup<Target> targetLookup;

        public void Execute()
        {
            Entity bestTarget = nearestCandidate.Value.entity;
            if (bestTarget != Entity.Null)
            {
                targetLookup[playerEntity] = new Target { entity = bestTarget };
                targetLookup.SetComponentEnabled(playerEntity, true);
            }
            else
            {
                targetLookup.SetComponentEnabled(playerEntity, false);
            }
        }
    }
}
