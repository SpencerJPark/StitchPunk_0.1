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
                SendFarMembersAlongTheSharedField(ref state, districtEntity, playerPosition);
            }
        }

        districtEntities.Dispose();
    }

    // Same distance at which MovementCommands.RunApproach lets a mob member path on its own again.
    private const float MembersCloseInAloneWithinMetres = 8f;

    // A horde's flow field only moves the members that ask to follow it, so every far member asks, for the same target (one shared field).
    private void SendFarMembersAlongTheSharedField(ref SystemState state, Entity districtEntity, float3 playerPosition)
    {
        EntityManager entityManager = state.EntityManager;
        NativeList<Entity> farMembers = new NativeList<Entity>(Allocator.Temp);
        foreach ((RefRO<MobMember> mobMember, RefRO<LocalTransform> memberTransform, Entity memberEntity) in
            SystemAPI.Query<RefRO<MobMember>, RefRO<LocalTransform>>().WithEntityAccess())
        {
            if (mobMember.ValueRO.districtEntity != districtEntity)
                continue;
            if (math.distance(memberTransform.ValueRO.Position.xz, playerPosition.xz) <= MembersCloseInAloneWithinMetres)
                continue;
            farMembers.Add(memberEntity);
        }

        for (int memberIndex = 0; memberIndex < farMembers.Length; memberIndex++)
        {
            Entity memberEntity = farMembers[memberIndex];
            if (!entityManager.HasComponent<PathRequest>(memberEntity))
                continue;
            if (entityManager.HasComponent<Dead>(memberEntity) && entityManager.IsComponentEnabled<Dead>(memberEntity))
                continue;
            entityManager.SetComponentData(memberEntity, new PathRequest
            {
                targetPosition = playerPosition,
                requestedMode = PathfindingMode.FlowField,
                stoppingDistance = 0f,
            });
            entityManager.SetComponentEnabled<PathRequest>(memberEntity, true);
        }
        farMembers.Dispose();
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
