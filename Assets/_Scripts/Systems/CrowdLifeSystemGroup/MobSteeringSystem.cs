using DotsMovementToolkit;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

// Keeps every mob's horde aimed at the player, and drains a district's outrage while it has no mob.
[UpdateInGroup(typeof(CrowdLifeSystemGroup))]
public partial struct MobSteeringSystem : ISystem
{
    private float secondsSinceLastTargetRefresh;

    public void OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<SimulationTierSettings>();
        state.RequireForUpdate<District>();
    }

    public void OnUpdate(ref SystemState state)
    {
        EntityManager entityManager = state.EntityManager;
        SimulationTierSettings settings = SystemAPI.GetSingleton<SimulationTierSettings>();
        float deltaSeconds = SystemAPI.Time.DeltaTime;

        secondsSinceLastTargetRefresh += deltaSeconds;
        bool refreshTargetsThisUpdate = secondsSinceLastTargetRefresh >= settings.mobTargetRefreshSeconds;
        if (refreshTargetsThisUpdate)
        {
            secondsSinceLastTargetRefresh = 0f;
        }

        // Collected first so the writes below never happen while a query iteration is open.
        NativeList<Entity> districtEntities = new NativeList<Entity>(Allocator.Temp);
        foreach ((RefRO<District> district, Entity districtEntity) in SystemAPI.Query<RefRO<District>>().WithEntityAccess())
        {
            districtEntities.Add(districtEntity);
        }

        float3 playerPosition = float3.zero;
        bool playerPositionFound = false;
        if (refreshTargetsThisUpdate)
        {
            playerPositionFound = TryFindPlayerPosition(ref state, out playerPosition);
        }

        for (int districtIndex = 0; districtIndex < districtEntities.Length; districtIndex++)
        {
            Entity districtEntity = districtEntities[districtIndex];
            if (!entityManager.HasComponent<DistrictOutrage>(districtEntity))
            {
                continue;
            }

            DistrictOutrage districtOutrage = entityManager.GetComponentData<DistrictOutrage>(districtEntity);
            bool districtHasMob = districtOutrage.mobHordeEntity != Entity.Null
                && entityManager.Exists(districtOutrage.mobHordeEntity);

            if (!districtHasMob)
            {
                districtOutrage.outrage = MobRules.OutrageAfterDecay(districtOutrage.outrage, deltaSeconds, settings.outrageDecayPerSecond);
                entityManager.SetComponentData(districtEntity, districtOutrage);
            }
            else if (refreshTargetsThisUpdate && playerPositionFound)
            {
                HordeUtils.SetHordeTarget(entityManager, districtOutrage.mobHordeEntity, playerPosition);
            }
        }

        districtEntities.Dispose();
    }

    private bool TryFindPlayerPosition(ref SystemState state, out float3 playerPosition)
    {
        foreach (RefRO<LocalTransform> focusTransform in SystemAPI.Query<RefRO<LocalTransform>>().WithAll<TerrainNavFocus>())
        {
            playerPosition = focusTransform.ValueRO.Position;
            return true;
        }

        foreach (RefRO<LocalTransform> playerTransform in SystemAPI.Query<RefRO<LocalTransform>>().WithAll<Player>())
        {
            playerPosition = playerTransform.ValueRO.Position;
            return true;
        }

        playerPosition = float3.zero;
        return false;
    }
}
