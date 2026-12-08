using System;
using DotsMovementToolkit;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

// Outrage per district from witnessed violence by the player's side; past the threshold the humans nearby form a mob.
[UpdateInGroup(typeof(CombatReactionSystemGroup))]
[UpdateAfter(typeof(HouseholdWitnessSystem))]
public partial struct MobFormationSystem : ISystem
{
    private struct RecruitCandidate : IComparable<RecruitCandidate>
    {
        public Entity unitEntity;
        public float distanceSquared;

        public int CompareTo(RecruitCandidate other)
        {
            return distanceSquared.CompareTo(other.distanceSquared);
        }
    }

    private EntityQuery districtQuery;
    private EntityQuery recruitableUnitQuery;
    private EntityQuery pendingJoinQuery;
    private EntityQuery enabledMemberQuery;
    private int frameCounter;

    public void OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<SimulationTierSettings>();
        state.RequireForUpdate<District>();

        districtQuery = state.GetEntityQuery(
            ComponentType.ReadOnly<District>(), ComponentType.ReadWrite<DistrictOutrage>(), ComponentType.ReadOnly<LocalTransform>());
        recruitableUnitQuery = new EntityQueryBuilder(Allocator.Temp)
            .WithAll<MobJoinRequest, MobMember, Faction, LocalTransform>()
            .WithOptions(EntityQueryOptions.IgnoreComponentEnabledState)
            .Build(ref state);
        pendingJoinQuery = state.GetEntityQuery(ComponentType.ReadOnly<MobJoinRequest>());
        enabledMemberQuery = state.GetEntityQuery(ComponentType.ReadOnly<MobMember>());
    }

    public void OnUpdate(ref SystemState state)
    {
        frameCounter++;
        EntityManager entityManager = state.EntityManager;
        SimulationTierSettings settings = SystemAPI.GetSingleton<SimulationTierSettings>();
        Entity settingsEntity = SystemAPI.GetSingletonEntity<SimulationTierSettings>();

        NativeArray<Entity> districtEntities = districtQuery.ToEntityArray(Allocator.Temp);

        if (SystemAPI.TryGetSingleton(out WitnessEvents witnessEvents) && witnessEvents.events.IsCreated)
        {
            AddOutrageFromWitnessedViolence(entityManager, settings, districtEntities, witnessEvents);
        }
        FormMobsInOutragedDistricts(entityManager, settings, districtEntities);
        JoinPendingRequests(entityManager, settingsEntity, districtEntities);
        RefreshLargestMemberCounts(entityManager, districtEntities);
    }

    private void AddOutrageFromWitnessedViolence(EntityManager entityManager, SimulationTierSettings settings, NativeArray<Entity> districtEntities, WitnessEvents witnessEvents)
    {
        for (int eventIndex = 0; eventIndex < witnessEvents.events.Length; eventIndex++)
        {
            WitnessEvent witnessEvent = witnessEvents.events[eventIndex];
            if (!IsPlayerSide(entityManager, witnessEvent.attacker)) continue;

            for (int districtIndex = 0; districtIndex < districtEntities.Length; districtIndex++)
            {
                Entity districtEntity = districtEntities[districtIndex];
                District district = entityManager.GetComponentData<District>(districtEntity);
                float3 centre = entityManager.GetComponentData<LocalTransform>(districtEntity).Position;
                if (math.distancesq(centre.xz, witnessEvent.position.xz) > district.radiusMetres * district.radiusMetres) continue;

                DistrictOutrage districtOutrage = entityManager.GetComponentData<DistrictOutrage>(districtEntity);
                districtOutrage.outrage = MobRules.OutrageAfterIncident(
                    districtOutrage.outrage, witnessEvent.wasLethal, settings.outragePerKill, settings.outragePerHit);
                districtOutrage.lastIncidentPosition = witnessEvent.position;
                entityManager.SetComponentData(districtEntity, districtOutrage);
                break;
            }
        }
    }

    private static bool IsPlayerSide(EntityManager entityManager, Entity attacker)
    {
        if (attacker == Entity.Null || !entityManager.Exists(attacker)) return false;
        if (entityManager.HasComponent<Player>(attacker)) return true;
        return entityManager.HasComponent<PlayerUnitBrain>(attacker) && entityManager.IsComponentEnabled<PlayerUnitBrain>(attacker);
    }

    private static bool MobHordeIsAlive(EntityManager entityManager, Entity mobHordeEntity)
    {
        return mobHordeEntity != Entity.Null && entityManager.Exists(mobHordeEntity) && entityManager.HasComponent<Horde>(mobHordeEntity);
    }

    private void FormMobsInOutragedDistricts(EntityManager entityManager, SimulationTierSettings settings, NativeArray<Entity> districtEntities)
    {
        for (int districtIndex = 0; districtIndex < districtEntities.Length; districtIndex++)
        {
            Entity districtEntity = districtEntities[districtIndex];
            DistrictOutrage districtOutrage = entityManager.GetComponentData<DistrictOutrage>(districtEntity);
            if (districtOutrage.outrage < settings.mobFormsAtOutrage) continue;
            if (MobHordeIsAlive(entityManager, districtOutrage.mobHordeEntity)) continue;

            districtOutrage.mobHordeEntity = HordeUtils.CreateHorde(entityManager, districtOutrage.lastIncidentPosition);
            districtOutrage.largestMemberCount = 0;
            districtOutrage.secondsPlayerHasBeenOutside = 0f;
            entityManager.SetComponentData(districtEntity, districtOutrage);

            RecruitNearestUnits(entityManager, settings, districtEntity, districtOutrage.lastIncidentPosition);
        }
    }

    private void RecruitNearestUnits(EntityManager entityManager, SimulationTierSettings settings, Entity districtEntity, float3 incidentPosition)
    {
        NativeArray<Entity> unitEntities = recruitableUnitQuery.ToEntityArray(Allocator.Temp);
        NativeList<RecruitCandidate> candidates = new NativeList<RecruitCandidate>(unitEntities.Length, Allocator.Temp);
        float recruitRadiusSquared = settings.mobRecruitRadiusMetres * settings.mobRecruitRadiusMetres;

        for (int unitIndex = 0; unitIndex < unitEntities.Length; unitIndex++)
        {
            Entity unitEntity = unitEntities[unitIndex];
            float distanceSquared = math.distancesq(entityManager.GetComponentData<LocalTransform>(unitEntity).Position, incidentPosition);
            if (distanceSquared > recruitRadiusSquared) continue;

            uint factionBit = 1u << (int)entityManager.GetComponentData<Faction>(unitEntity).factionType;
            if ((settings.mobJoinFactionMask & factionBit) == 0u) continue;
            if (entityManager.HasComponent<Immortal>(unitEntity)) continue;
            if (IsEnabled<Dead>(entityManager, unitEntity)) continue;
            if (IsEnabled<PlayerUnitBrain>(entityManager, unitEntity)) continue;
            if (entityManager.IsComponentEnabled<MobMember>(unitEntity)) continue;
            if (entityManager.IsComponentEnabled<MobJoinRequest>(unitEntity)) continue;

            candidates.Add(new RecruitCandidate { unitEntity = unitEntity, distanceSquared = distanceSquared });
        }

        candidates.Sort();
        int recruitCount = math.min(candidates.Length, settings.maximumMobSize);
        for (int candidateIndex = 0; candidateIndex < recruitCount; candidateIndex++)
        {
            Entity unitEntity = candidates[candidateIndex].unitEntity;
            entityManager.SetComponentData(unitEntity, new MobJoinRequest { districtEntity = districtEntity });
            entityManager.SetComponentEnabled<MobJoinRequest>(unitEntity, true);
        }
    }

    private static bool IsEnabled<TComponent>(EntityManager entityManager, Entity unitEntity)
        where TComponent : unmanaged, IComponentData, IEnableableComponent
    {
        return entityManager.HasComponent<TComponent>(unitEntity) && entityManager.IsComponentEnabled<TComponent>(unitEntity);
    }

    private void JoinPendingRequests(EntityManager entityManager, Entity settingsEntity, NativeArray<Entity> districtEntities)
    {
        NativeArray<Entity> requestingUnits = pendingJoinQuery.ToEntityArray(Allocator.Temp);
        if (requestingUnits.Length == 0) return;

        NativeArray<Entity> weaponPrefabs = default;
        if (entityManager.HasBuffer<MobImprovisedWeapon>(settingsEntity))
        {
            NativeArray<MobImprovisedWeapon> weaponEntries = entityManager.GetBuffer<MobImprovisedWeapon>(settingsEntity).AsNativeArray();
            weaponPrefabs = new NativeArray<Entity>(weaponEntries.Length, Allocator.Temp);
            for (int weaponIndex = 0; weaponIndex < weaponEntries.Length; weaponIndex++)
            {
                weaponPrefabs[weaponIndex] = weaponEntries[weaponIndex].itemPrefab;
            }
        }

        for (int requestIndex = 0; requestIndex < requestingUnits.Length; requestIndex++)
        {
            Entity unitEntity = requestingUnits[requestIndex];
            Entity districtEntity = entityManager.GetComponentData<MobJoinRequest>(unitEntity).districtEntity;
            entityManager.SetComponentEnabled<MobJoinRequest>(unitEntity, false);

            if (districtEntity == Entity.Null || !entityManager.Exists(districtEntity) || !entityManager.HasComponent<DistrictOutrage>(districtEntity)) continue;
            Entity hordeEntity = entityManager.GetComponentData<DistrictOutrage>(districtEntity).mobHordeEntity;
            if (!MobHordeIsAlive(entityManager, hordeEntity)) continue;

            JoinMob(entityManager, unitEntity, districtEntity, hordeEntity, weaponPrefabs);
        }
    }

    private void JoinMob(EntityManager entityManager, Entity unitEntity, Entity districtEntity, Entity hordeEntity, NativeArray<Entity> weaponPrefabs)
    {
        UnitType unitTypeBeforeMob = entityManager.HasComponent<UnitData>(unitEntity)
            ? entityManager.GetComponentData<UnitData>(unitEntity).unitType
            : UnitType.MobMember;

        if (entityManager.HasComponent<SwapBrainRequest>(unitEntity))
        {
            entityManager.SetComponentData(unitEntity, new SwapBrainRequest { newUnit = UnitType.MobMember });
            entityManager.SetComponentEnabled<SwapBrainRequest>(unitEntity, true);
        }
        // SwapBrainJob only matches a unit whose ActionInterruptRequest is enabled too (its EnabledRefRW filters the query).
        if (entityManager.HasComponent<ActionInterruptRequest>(unitEntity))
        {
            entityManager.SetComponentEnabled<ActionInterruptRequest>(unitEntity, true);
        }
        if (entityManager.HasComponent<TierPromotionRequest>(unitEntity))
        {
            entityManager.SetComponentData(unitEntity, new TierPromotionRequest { reason = TierPromotionReason.HostileNearPlayer });
            entityManager.SetComponentEnabled<TierPromotionRequest>(unitEntity, true);
        }
        if (entityManager.HasBuffer<AttackFaction>(unitEntity))
        {
            DynamicBuffer<AttackFaction> attackFactions = entityManager.GetBuffer<AttackFaction>(unitEntity);
            bool alreadyAttacksPlayer = false;
            for (int factionIndex = 0; factionIndex < attackFactions.Length; factionIndex++)
            {
                if (attackFactions[factionIndex].faction == FactionType.Player) alreadyAttacksPlayer = true;
            }
            if (!alreadyAttacksPlayer) attackFactions.Add(new AttackFaction { faction = FactionType.Player });
        }

        HordeUtils.JoinHorde(entityManager, unitEntity, hordeEntity);

        bool wasGivenWeapon = false;
        if (weaponPrefabs.IsCreated && weaponPrefabs.Length > 0)
        {
            Unity.Mathematics.Random random = new Unity.Mathematics.Random((uint)(unitEntity.Index + frameCounter * 7919 + 1));
            Entity chosenPrefab = weaponPrefabs[random.NextInt(0, weaponPrefabs.Length)];
            wasGivenWeapon = MobWeaponUtils.TryGiveImprovisedWeapon(entityManager, unitEntity, chosenPrefab);
        }

        entityManager.SetComponentData(unitEntity, new MobMember
        {
            districtEntity = districtEntity,
            unitTypeBeforeMob = unitTypeBeforeMob,
            wasGivenWeapon = wasGivenWeapon
        });
        entityManager.SetComponentEnabled<MobMember>(unitEntity, true);
    }

    private void RefreshLargestMemberCounts(EntityManager entityManager, NativeArray<Entity> districtEntities)
    {
        NativeArray<Entity> memberEntities = enabledMemberQuery.ToEntityArray(Allocator.Temp);
        for (int districtIndex = 0; districtIndex < districtEntities.Length; districtIndex++)
        {
            Entity districtEntity = districtEntities[districtIndex];
            DistrictOutrage districtOutrage = entityManager.GetComponentData<DistrictOutrage>(districtEntity);
            if (!MobHordeIsAlive(entityManager, districtOutrage.mobHordeEntity)) continue;

            int livingMemberCount = 0;
            for (int memberIndex = 0; memberIndex < memberEntities.Length; memberIndex++)
            {
                Entity memberEntity = memberEntities[memberIndex];
                if (entityManager.GetComponentData<MobMember>(memberEntity).districtEntity != districtEntity) continue;
                if (IsEnabled<Dead>(entityManager, memberEntity)) continue;
                livingMemberCount++;
            }

            districtOutrage.largestMemberCount = math.max(districtOutrage.largestMemberCount, livingMemberCount);
            entityManager.SetComponentData(districtEntity, districtOutrage);
        }
    }
}
