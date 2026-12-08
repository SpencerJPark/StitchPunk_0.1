using DotsMovementToolkit;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

[UpdateInGroup(typeof(CrowdLifeSystemGroup))]
[UpdateAfter(typeof(MobSteeringSystem))]
public partial struct MobDisbandSystem : ISystem
{
    public void OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<SimulationTierSettings>();
        state.RequireForUpdate<District>();
    }

    public void OnUpdate(ref SystemState state)
    {
        EntityManager entityManager = state.EntityManager;
        SimulationTierSettings settings = SystemAPI.GetSingleton<SimulationTierSettings>();
        float deltaTime = SystemAPI.Time.DeltaTime;

        bool playerFound = TryGetPlayerPosition(ref state, out float3 playerPosition);

        NativeList<Entity> districtEntities = new NativeList<Entity>(Allocator.Temp);
        foreach ((RefRO<DistrictOutrage> outrage, Entity districtEntity) in SystemAPI.Query<RefRO<DistrictOutrage>>().WithAll<District>().WithEntityAccess())
        {
            Entity hordeEntity = outrage.ValueRO.mobHordeEntity;
            if (hordeEntity != Entity.Null && entityManager.Exists(hordeEntity))
            {
                districtEntities.Add(districtEntity);
            }
        }
        if (districtEntities.Length == 0)
        {
            return;
        }

        EntityQuery memberQuery = SystemAPI.QueryBuilder().WithAll<MobMember>().Build();
        NativeArray<Entity> memberEntities = memberQuery.ToEntityArray(Allocator.Temp);
        NativeArray<MobMember> memberData = memberQuery.ToComponentDataArray<MobMember>(Allocator.Temp);

        NativeList<Entity> districtMembers = new NativeList<Entity>(Allocator.Temp);
        for (int districtIndex = 0; districtIndex < districtEntities.Length; districtIndex++)
        {
            Entity districtEntity = districtEntities[districtIndex];
            District district = entityManager.GetComponentData<District>(districtEntity);
            DistrictOutrage outrage = entityManager.GetComponentData<DistrictOutrage>(districtEntity);

            districtMembers.Clear();
            int aliveCount = 0;
            for (int memberIndex = 0; memberIndex < memberEntities.Length; memberIndex++)
            {
                if (memberData[memberIndex].districtEntity != districtEntity)
                {
                    continue;
                }
                districtMembers.Add(memberEntities[memberIndex]);
                if (!IsDead(entityManager, memberEntities[memberIndex]))
                {
                    aliveCount++;
                }
            }

            outrage.largestMemberCount = math.max(outrage.largestMemberCount, aliveCount);

            float3 districtCentre = entityManager.GetComponentData<LocalTransform>(districtEntity).Position;
            float2 offsetFromCentre = playerPosition.xz - districtCentre.xz;
            bool playerIsOutside = !playerFound || math.lengthsq(offsetFromCentre) > district.radiusMetres * district.radiusMetres;
            outrage.secondsPlayerHasBeenOutside = playerIsOutside ? outrage.secondsPlayerHasBeenOutside + deltaTime : 0f;

            bool shouldDisband =
                outrage.secondsPlayerHasBeenOutside >= settings.mobDisbandAfterPlayerOutsideSeconds
                || MobRules.ShouldBreak(aliveCount, outrage.largestMemberCount, settings.mobBreakWhenFractionDead)
                || (outrage.largestMemberCount > 0 && aliveCount == 0);

            if (!shouldDisband)
            {
                entityManager.SetComponentData(districtEntity, outrage);
                continue;
            }

            for (int disbandIndex = 0; disbandIndex < districtMembers.Length; disbandIndex++)
            {
                ReleaseMember(entityManager, districtMembers[disbandIndex]);
            }

            Entity hordeEntity = outrage.mobHordeEntity;
            HordeUtils.DisbandHorde(entityManager, hordeEntity);
            if (entityManager.Exists(hordeEntity))
            {
                entityManager.DestroyEntity(hordeEntity);
            }

            outrage.outrage = 0f;
            outrage.mobHordeEntity = Entity.Null;
            outrage.largestMemberCount = 0;
            outrage.secondsPlayerHasBeenOutside = 0f;
            entityManager.SetComponentData(districtEntity, outrage);
        }
    }

    private static bool IsDead(EntityManager entityManager, Entity unitEntity)
    {
        return entityManager.HasComponent<Dead>(unitEntity) && entityManager.IsComponentEnabled<Dead>(unitEntity);
    }

    private static void ReleaseMember(EntityManager entityManager, Entity memberEntity)
    {
        MobMember mobMember = entityManager.GetComponentData<MobMember>(memberEntity);
        bool isAlive = !IsDead(entityManager, memberEntity);

        entityManager.SetComponentEnabled<MobMember>(memberEntity, false);
        if (!isAlive)
        {
            return;
        }

        if (entityManager.HasComponent<SwapBrainRequest>(memberEntity))
        {
            entityManager.SetComponentData(memberEntity, new SwapBrainRequest { newUnit = mobMember.unitTypeBeforeMob });
            entityManager.SetComponentEnabled<SwapBrainRequest>(memberEntity, true);
        }
        // SwapBrainJob only matches a unit whose ActionInterruptRequest is enabled too (its EnabledRefRW filters the query).
        if (entityManager.HasComponent<ActionInterruptRequest>(memberEntity))
        {
            entityManager.SetComponentEnabled<ActionInterruptRequest>(memberEntity, true);
        }

        bool holdsGrudge = entityManager.HasComponent<HouseholdGrudge>(memberEntity)
            && entityManager.IsComponentEnabled<HouseholdGrudge>(memberEntity);
        if (!holdsGrudge && entityManager.HasBuffer<AttackFaction>(memberEntity))
        {
            DynamicBuffer<AttackFaction> attackFactions = entityManager.GetBuffer<AttackFaction>(memberEntity);
            for (int factionIndex = attackFactions.Length - 1; factionIndex >= 0; factionIndex--)
            {
                if (attackFactions[factionIndex].faction == FactionType.Player)
                {
                    attackFactions.RemoveAt(factionIndex);
                }
            }
        }

        HordeUtils.LeaveHorde(entityManager, memberEntity);

        if (mobMember.wasGivenWeapon)
        {
            MobWeaponUtils.RemoveHeldWeapon(entityManager, memberEntity);
            mobMember.wasGivenWeapon = false;
            entityManager.SetComponentData(memberEntity, mobMember);
        }
    }

    private bool TryGetPlayerPosition(ref SystemState state, out float3 playerPosition)
    {
        EntityQuery focusQuery = SystemAPI.QueryBuilder().WithAll<TerrainNavFocus, LocalTransform>().Build();
        if (!focusQuery.IsEmpty)
        {
            playerPosition = focusQuery.ToComponentDataArray<LocalTransform>(Allocator.Temp)[0].Position;
            return true;
        }

        EntityQuery playerQuery = SystemAPI.QueryBuilder().WithAll<Player, LocalTransform>().Build();
        if (!playerQuery.IsEmpty)
        {
            playerPosition = playerQuery.ToComponentDataArray<LocalTransform>(Allocator.Temp)[0].Position;
            return true;
        }

        playerPosition = float3.zero;
        return false;
    }
}
