using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

// A household member who sees the player or a minion kill one of the family turns hostile for good.
[BurstCompile]
[UpdateInGroup(typeof(CombatReactionSystemGroup))]
[UpdateAfter(typeof(DamageEventSystem))]
public partial struct HouseholdWitnessSystem : ISystem
{
    private ComponentLookup<Player> playerLookup;
    private ComponentLookup<PlayerUnitBrain> playerUnitBrainLookup;
    private ComponentLookup<HouseholdMember> householdMemberLookup;
    private ComponentLookup<Dead> deadLookup;
    private ComponentLookup<HouseholdGrudge> householdGrudgeLookup;
    private ComponentLookup<TierPromotionRequest> tierPromotionRequestLookup;
    private BufferLookup<AttackFaction> attackFactionLookup;

    public void OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<SimulationTierSettings>();
        state.RequireForUpdate<WitnessEvents>();
        playerLookup = state.GetComponentLookup<Player>(true);
        playerUnitBrainLookup = state.GetComponentLookup<PlayerUnitBrain>(true);
        householdMemberLookup = state.GetComponentLookup<HouseholdMember>(true);
        deadLookup = state.GetComponentLookup<Dead>(true);
        householdGrudgeLookup = state.GetComponentLookup<HouseholdGrudge>();
        tierPromotionRequestLookup = state.GetComponentLookup<TierPromotionRequest>();
        attackFactionLookup = state.GetBufferLookup<AttackFaction>();
    }

    private const float GrudgeHostilityCheckIntervalSeconds = 1f;
    private float secondsSinceGrudgeHostilityCheck;

    // A brain swap (zombify, a mob forming or disbanding) rebuilds AttackFaction from the unit library; a grudge outlives it.
    private void KeepGrudgeHoldersHostile(ref SystemState state)
    {
        secondsSinceGrudgeHostilityCheck += SystemAPI.Time.DeltaTime;
        if (secondsSinceGrudgeHostilityCheck < GrudgeHostilityCheckIntervalSeconds)
        {
            return;
        }
        secondsSinceGrudgeHostilityCheck = 0f;

        foreach (DynamicBuffer<AttackFaction> attackFactions in SystemAPI.Query<DynamicBuffer<AttackFaction>>().WithAll<HouseholdGrudge>())
        {
            bool alreadyAttacksPlayer = false;
            for (int factionIndex = 0; factionIndex < attackFactions.Length; factionIndex++)
            {
                if (attackFactions[factionIndex].faction == FactionType.Player)
                {
                    alreadyAttacksPlayer = true;
                    break;
                }
            }
            if (!alreadyAttacksPlayer)
            {
                attackFactions.Add(new AttackFaction { faction = FactionType.Player });
            }
        }
    }

    public void OnUpdate(ref SystemState state)
    {
        KeepGrudgeHoldersHostile(ref state);

        Entity witnessEventsEntity = SystemAPI.GetSingletonEntity<WitnessEvents>();
        WitnessEvents witnessEvents = state.EntityManager.GetComponentData<WitnessEvents>(witnessEventsEntity);
        if (!witnessEvents.events.IsCreated || witnessEvents.events.Length == 0)
        {
            return;
        }

        playerLookup.Update(ref state);
        playerUnitBrainLookup.Update(ref state);
        householdMemberLookup.Update(ref state);
        deadLookup.Update(ref state);
        householdGrudgeLookup.Update(ref state);
        tierPromotionRequestLookup.Update(ref state);
        attackFactionLookup.Update(ref state);

        float witnessRadiusMetres = SystemAPI.GetSingleton<SimulationTierSettings>().householdWitnessRadiusMetres;
        float witnessRadiusSquared = witnessRadiusMetres * witnessRadiusMetres;
        NativeList<Entity> witnesses = new NativeList<Entity>(Allocator.Temp);

        for (int eventIndex = 0; eventIndex < witnessEvents.events.Length; eventIndex++)
        {
            WitnessEvent witnessEvent = witnessEvents.events[eventIndex];
            if (!witnessEvent.wasLethal || witnessEvent.attacker == Entity.Null)
            {
                continue;
            }
            if (!AttackerIsPlayerSide(witnessEvent.attacker))
            {
                continue;
            }
            if (!householdMemberLookup.HasComponent(witnessEvent.victim))
            {
                continue;
            }
            int victimHouseholdId = householdMemberLookup[witnessEvent.victim].householdId;
            if (victimHouseholdId == 0)
            {
                continue;
            }

            foreach ((RefRO<HouseholdMember> householdMember, RefRO<LocalTransform> localTransform, Entity memberEntity)
                in SystemAPI.Query<RefRO<HouseholdMember>, RefRO<LocalTransform>>().WithEntityAccess())
            {
                if (memberEntity == witnessEvent.victim || householdMember.ValueRO.householdId != victimHouseholdId)
                {
                    continue;
                }
                if (math.distancesq(localTransform.ValueRO.Position, witnessEvent.position) > witnessRadiusSquared)
                {
                    continue;
                }
                if (deadLookup.HasComponent(memberEntity) && deadLookup.IsComponentEnabled(memberEntity))
                {
                    continue;
                }
                if (playerUnitBrainLookup.HasComponent(memberEntity) && playerUnitBrainLookup.IsComponentEnabled(memberEntity))
                {
                    continue;
                }
                witnesses.Add(memberEntity);
            }
        }

        for (int witnessIndex = 0; witnessIndex < witnesses.Length; witnessIndex++)
        {
            Entity witnessEntity = witnesses[witnessIndex];
            if (householdGrudgeLookup.HasComponent(witnessEntity))
            {
                householdGrudgeLookup.SetComponentEnabled(witnessEntity, true);
            }
            if (attackFactionLookup.HasBuffer(witnessEntity))
            {
                DynamicBuffer<AttackFaction> attackFactions = attackFactionLookup[witnessEntity];
                bool alreadyAttacksPlayer = false;
                for (int factionIndex = 0; factionIndex < attackFactions.Length; factionIndex++)
                {
                    if (attackFactions[factionIndex].faction == FactionType.Player)
                    {
                        alreadyAttacksPlayer = true;
                        break;
                    }
                }
                if (!alreadyAttacksPlayer)
                {
                    attackFactions.Add(new AttackFaction { faction = FactionType.Player });
                }
            }
            if (tierPromotionRequestLookup.HasComponent(witnessEntity))
            {
                tierPromotionRequestLookup[witnessEntity] = new TierPromotionRequest { reason = TierPromotionReason.TookDamage };
                tierPromotionRequestLookup.SetComponentEnabled(witnessEntity, true);
            }
        }

        witnesses.Dispose();
    }

    private bool AttackerIsPlayerSide(Entity attacker)
    {
        if (playerLookup.HasComponent(attacker))
        {
            return true;
        }
        return playerUnitBrainLookup.HasComponent(attacker) && playerUnitBrainLookup.IsComponentEnabled(attacker);
    }
}
