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
    private const float TARGET_RANGE = 5f;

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
        EntityQuery candidateQuery = SystemAPI.QueryBuilder()
            .WithAll<LocalTransform, PlayerInteractable>()
            .Build();

        // The async gathers read transforms inside jobs, so the main thread never waits on transform writers here.
        NativeList<Entity> playerEntities = playerQuery.ToEntityListAsync(
            state.WorldUpdateAllocator, state.Dependency, out JobHandle playerEntitiesHandle);
        NativeList<Entity> candidateEntities = candidateQuery.ToEntityListAsync(
            state.WorldUpdateAllocator, state.Dependency, out JobHandle candidateEntitiesHandle);
        NativeList<LocalTransform> candidateTransforms = candidateQuery.ToComponentDataListAsync<LocalTransform>(
            state.WorldUpdateAllocator, state.Dependency, out JobHandle candidateTransformsHandle);

        JobHandle gatheredHandle = JobHandle.CombineDependencies(
            playerEntitiesHandle, candidateEntitiesHandle, candidateTransformsHandle);

        state.Dependency = new PickNearestInteractableJob
        {
            playerEntities = playerEntities,
            candidateEntities = candidateEntities,
            candidateTransforms = candidateTransforms,
            transformLookup = SystemAPI.GetComponentLookup<LocalTransform>(true),
            reachLookup = SystemAPI.GetComponentLookup<PlayerInteractableReach>(true),
            targetLookup = SystemAPI.GetComponentLookup<Target>(false),
            rangeSq = TARGET_RANGE * TARGET_RANGE,
        }.Schedule(JobHandle.CombineDependencies(state.Dependency, gatheredHandle));
    }

    [BurstCompile]
    public void OnDestroy(ref SystemState state) { }

    [BurstCompile]
    private struct PickNearestInteractableJob : IJob
    {
        [ReadOnly] public NativeList<Entity> playerEntities;
        [ReadOnly] public NativeList<Entity> candidateEntities;
        [ReadOnly] public NativeList<LocalTransform> candidateTransforms;
        [ReadOnly] public ComponentLookup<LocalTransform> transformLookup;
        [ReadOnly] public ComponentLookup<PlayerInteractableReach> reachLookup;
        public ComponentLookup<Target> targetLookup;
        public float rangeSq;

        public void Execute()
        {
            for (int playerIndex = 0; playerIndex < playerEntities.Length; playerIndex++)
            {
                Entity playerEntity = playerEntities[playerIndex];
                float3 playerPos = transformLookup[playerEntity].Position;

                Entity bestTarget = Entity.Null;
                float bestDistSq = float.MaxValue;

                for (int candidateIndex = 0; candidateIndex < candidateEntities.Length; candidateIndex++)
                {
                    Entity candidateEntity = candidateEntities[candidateIndex];
                    LocalTransform candidateTransform = candidateTransforms[candidateIndex];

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

                    if (distSq > rangeSq) continue;
                    if (distSq < bestDistSq)
                    {
                        bestDistSq = distSq;
                        bestTarget = candidateEntity;
                    }
                }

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
}
