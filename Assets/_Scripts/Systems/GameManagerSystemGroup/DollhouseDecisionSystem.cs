using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

[BurstCompile]
[UpdateInGroup(typeof(GameManagerSystemGroup))]
[UpdateAfter(typeof(CameraVisibilitySystem))]
public partial struct DollhouseDecisionSystem : ISystem
{
    private ComponentLookup<BuildingInterior> buildingInteriorLookup;

    [BurstCompile]
    public void OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<DollhousePiece>();
        state.RequireForUpdate<Player>();

        buildingInteriorLookup = state.GetComponentLookup<BuildingInterior>(true);
    }

    [BurstCompile]
    public void OnUpdate(ref SystemState state)
    {
        Entity playerEntity = SystemAPI.GetSingletonEntity<Player>();
        float3 playerPosition = SystemAPI.GetComponent<LocalTransform>(playerEntity).Position;

        // Absent in test worlds: treated as off.
        PlayerViewCorridor playerViewCorridor = default;
        bool corridorIsOn = false;
        if (SystemAPI.HasComponent<PlayerViewCorridor>(playerEntity)
            && SystemAPI.IsComponentEnabled<PlayerViewCorridor>(playerEntity))
        {
            playerViewCorridor = SystemAPI.GetComponent<PlayerViewCorridor>(playerEntity);
            corridorIsOn = true;
        }

        buildingInteriorLookup.Update(ref state);

        state.Dependency = new DollhouseDecisionJob
        {
            buildingInteriorLookup = buildingInteriorLookup,
            corridorIsOn = corridorIsOn,
            playerViewCorridor = playerViewCorridor,
            playerPosition = playerPosition,
        }.ScheduleParallel(state.Dependency);
    }
}

// WithPresent: an EnabledRef parameter alone only visits entities where the component is already enabled,
// so a hidden piece could never be shown again.
[BurstCompile]
[WithPresent(typeof(DollhouseHidden))]
public partial struct DollhouseDecisionJob : IJobEntity
{
    [ReadOnly] public ComponentLookup<BuildingInterior> buildingInteriorLookup;
    public bool corridorIsOn;
    public PlayerViewCorridor playerViewCorridor;
    public float3 playerPosition;

    public void Execute(in DollhousePiece dollhousePiece, in LocalToWorld pieceLocalToWorld, EnabledRefRW<DollhouseHidden> dollhouseHiddenEnabled)
    {
        bool shouldBeHidden;
        if (dollhousePiece.interiorOwner == Entity.Null)
        {
            shouldBeHidden = corridorIsOn
                && DollhouseViewMath.CapsuleTouchesBounds(
                    playerViewCorridor.viewerPosition,
                    playerViewCorridor.playerChestPosition,
                    playerViewCorridor.radiusMetres,
                    Unity.Mathematics.AABB.Transform(pieceLocalToWorld.Value, dollhousePiece.localBounds));
        }
        else
        {
            shouldBeHidden = buildingInteriorLookup.TryGetComponent(dollhousePiece.interiorOwner, out BuildingInterior buildingInterior)
                && DollhouseViewMath.PointIsInsideBounds(playerPosition, buildingInterior.worldBounds);
        }

        if (shouldBeHidden != dollhouseHiddenEnabled.ValueRO)
            dollhouseHiddenEnabled.ValueRW = shouldBeHidden;
    }
}
