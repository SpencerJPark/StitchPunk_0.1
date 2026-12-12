using DotsAnimationToolkit;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using System.Collections.Generic;

public static class UnitBakingUtil
{
    public static void BakeRequirements<T>(Baker<T> baker, Entity entity, bool active, UnitSO unitSo)
        where T : UnityEngine.Component
    {
        baker.AddComponent(entity, new UtilityBrain { unitType = unitSo.unitType });
        baker.SetComponentEnabled<UtilityBrain>(entity, active);

        baker.AddBuffer<UtilityActions>(entity);
        baker.AddComponent<ActionRequest>(entity);
        baker.SetComponentEnabled<ActionRequest>(entity, active);
        // Every brain gets a ThinkRate (AF-D8); interval <= 0 keeps every-frame thinking.
        baker.AddComponent(entity, new ThinkRate { interval = unitSo.thinkInterval, timeUntilNextThink = -1f }); // -1 = stagger on first run
        baker.AddComponent(entity, new TacticsCooldown());
        if (unitSo.alertRadius > 0f)
            baker.AddComponent(entity, new RaiseAlarm { radius = unitSo.alertRadius });
        baker.AddComponent<AllyAlert>(entity);
        baker.SetComponentEnabled<AllyAlert>(entity, false);
        baker.AddComponent<AiThrowRequest>(entity);
        baker.SetComponentEnabled<AiThrowRequest>(entity, false);
        baker.AddComponent<RangedAim>(entity);
        baker.SetComponentEnabled<RangedAim>(entity, false);
        baker.AddComponent<AiShootRequest>(entity);
        baker.SetComponentEnabled<AiShootRequest>(entity, false);

        baker.AddComponent(entity, new Awareness { range = unitSo.awarenessRange });

        // UnitSO is the source of truth for brain-unit speeds. MovementAuthoring adds the
        // Movement component; UnitSpeedBakingSystem overwrites its values with these.
        baker.AddComponent(entity, new UnitSpeedBakingData
        {
            moveSpeed     = unitSo.moveSpeed,
            runSpeed      = unitSo.runSpeed,
            rotationSpeed = unitSo.rotationSpeed,
        });

        baker.AddComponent<AggressiveState>(entity);
        baker.SetComponentEnabled<AggressiveState>(entity, false);

        DynamicBuffer<Motivation> behaviourBuffer = baker.AddBuffer<Motivation>(entity);
        if (unitSo.motivations != null)
            PopulateBehaviours(behaviourBuffer, unitSo.motivations);

        if (unitSo.randomMotivations != null && unitSo.randomMotivations.Length > 0 && unitSo.randomMotivationsTotal > 0)
            PopulateRandomBehaviours(behaviourBuffer, unitSo.randomMotivations, unitSo.randomMotivationsTotal);

        if (unitSo.motivationDecayRates != null && unitSo.motivationDecayRates.Count > 0)
            ApplyDecayRates(behaviourBuffer, unitSo.motivationDecayRates);

        DynamicBuffer<AttackFaction> attackBuffer = baker.AddBuffer<AttackFaction>(entity);
        if (unitSo.attackFactions != null)
        {
            for (int i = 0; i < unitSo.attackFactions.Length; i++)
                attackBuffer.Add(new AttackFaction { faction = unitSo.attackFactions[i] });
        }

        if (unitSo.canBePlayerControlled)
        {
            AddPlayerControlled(baker, entity, false);
        }

        baker.AddComponent<ActionInterruptRequest>(entity);
        baker.SetComponentEnabled<ActionInterruptRequest>(entity, false);

        baker.AddComponent<CutsceneActor>(entity);
        baker.SetComponentEnabled<CutsceneActor>(entity, false);

        // RagdollLaunchInitSystem only writes a launch where this exists; pooled units need it baked, not added on death.
        baker.AddComponent<RagdollLaunch>(entity);
        baker.SetComponentEnabled<RagdollLaunch>(entity, false);

        baker.AddComponent<CutsceneMarkIssued>(entity);
        baker.SetComponentEnabled<CutsceneMarkIssued>(entity, false);

        baker.AddBuffer<MotivationChangeRequest>(entity);
        baker.AddBuffer<RecentWaypoint>(entity);
        baker.AddBuffer<RecentInteraction>(entity);

        baker.AddComponent<SwapBrainRequest>(entity);
        baker.SetComponentEnabled<SwapBrainRequest>(entity, false);

        baker.AddComponent<ZombifyRequest>(entity);
        baker.SetComponentEnabled<ZombifyRequest>(entity, false);


        baker.AddComponent<SocialInvite>(entity);
        baker.SetComponentEnabled<SocialInvite>(entity, false);
        

        DynamicBuffer<AvailableAttack> availableAttackBuffer = baker.AddBuffer<AvailableAttack>(entity);
        if (unitSo.attacks != null)
            foreach (AttackActionMapping mapping in unitSo.attacks)
                availableAttackBuffer.Add(new AvailableAttack { actionType = mapping.action, damageSource = mapping.attack });

        baker.AddComponent(entity, new StateMachine
        {
            action              = ActionType.Idle,
            activeBehavior      = BehaviorType.None,
            targetEntity        = Entity.Null,
            currentPhase        = BehaviorPhase.Execute,
            CurrentCommandIndex = 0,
            CommandTimer        = 0f,
            currentStance       = StanceType.Normal,
        });

        DynamicBuffer<PersonalityAttributes> personalityBuffer = baker.AddBuffer<PersonalityAttributes>(entity);
        // Deterministic: the per-instance roll happens at spawn (PersonalityRollPending), not in the baker.
        personalityBuffer.Add(new PersonalityAttributes { personality = PersonalityTypes.Bravery,     value = unitSo.bravery,         baseValue = unitSo.bravery,         variance = unitSo.braveryVariance });
        personalityBuffer.Add(new PersonalityAttributes { personality = PersonalityTypes.Friendly,    value = unitSo.socialAffinity,  baseValue = unitSo.socialAffinity,  variance = unitSo.socialAffinityVariance });
        personalityBuffer.Add(new PersonalityAttributes { personality = PersonalityTypes.Anger,       value = unitSo.temper,          baseValue = unitSo.temper,          variance = unitSo.temperVariance });
        personalityBuffer.Add(new PersonalityAttributes { personality = PersonalityTypes.Partier,     value = unitSo.vice,            baseValue = unitSo.vice,            variance = unitSo.viceVariance });
        personalityBuffer.Add(new PersonalityAttributes { personality = PersonalityTypes.Comedy,      value = unitSo.humour,          baseValue = unitSo.humour,          variance = unitSo.humourVariance });
        personalityBuffer.Add(new PersonalityAttributes { personality = PersonalityTypes.Resourceful, value = unitSo.resourcefulness, baseValue = unitSo.resourcefulness, variance = unitSo.resourcefulnessVariance });

        if (unitSo.hasLivingPersonality)
        {
            baker.AddComponent<PersonalityRollPending>(entity);
            baker.AddComponent(entity, new EmoteState());
            baker.AddComponent<Conversation>(entity);
            baker.SetComponentEnabled<Conversation>(entity, false);
            baker.AddComponent<Intoxication>(entity);
            baker.SetComponentEnabled<Intoxication>(entity, false);
            behaviourBuffer.Add(DefaultBehaviour(NeedType.Vice));
        }

        baker.AddComponent<AbstractSimulation>(entity);
        baker.SetComponentEnabled<AbstractSimulation>(entity, false);
        baker.AddComponent<AbstractSavedState>(entity);
        baker.AddComponent<AbstractRoute>(entity);
        baker.AddComponent<AbstractRestAnchor>(entity);
        baker.AddComponent<AbstractRouteCompleted>(entity);
        baker.SetComponentEnabled<AbstractRouteCompleted>(entity, false);
        baker.AddBuffer<AbstractRouteWaypoint>(entity);
        AddSimulationTierAndPopulationComponents(baker, entity, unitSo);
    }

    // Every brain unit carries the tier and population data so a pooled body can be any kind of person.
    private static void AddSimulationTierAndPopulationComponents<T>(Baker<T> baker, Entity entity, UnitSO unitSo)
        where T : UnityEngine.Component
    {
        baker.AddComponent(entity, new UnitSimulationTier
        {
            current = SimulationTier.Full,
            wanted = SimulationTier.Full,
            secondsWantedTierHasHeld = 0f,
            bakedThinkIntervalSeconds = unitSo.thinkInterval
        });
        baker.AddComponent<CrowdAgent>(entity);
        baker.SetComponentEnabled<CrowdAgent>(entity, false);
        baker.AddComponent<TierPromotionRequest>(entity);
        baker.SetComponentEnabled<TierPromotionRequest>(entity, false);
        baker.AddComponent<Citizen>(entity);
        baker.AddComponent<Resident>(entity);
        baker.AddComponent<HouseholdMember>(entity);
        baker.AddComponent<HouseholdGrudge>(entity);
        baker.SetComponentEnabled<HouseholdGrudge>(entity, false);
        baker.AddComponent<Indoors>(entity);
        baker.SetComponentEnabled<Indoors>(entity, false);
        baker.AddComponent<SpawnedForPopulationSlot>(entity);
        baker.AddComponent<MobMember>(entity);
        baker.SetComponentEnabled<MobMember>(entity, false);
        baker.AddComponent<MobJoinRequest>(entity);
        baker.SetComponentEnabled<MobJoinRequest>(entity, false);
    }

    public static void AddAction<TAuthoring, TTask>(Baker<TAuthoring> baker, Entity entity)
        where TAuthoring : UnityEngine.Component
        where TTask : unmanaged, IComponentData, IEnableableComponent
    {
        baker.AddComponent<TTask>(entity);
        baker.SetComponentEnabled<TTask>(entity, false);
    }

    public static void PopulateBehaviours(DynamicBuffer<Motivation> buffer, NeedType[] types)
    {
        for (int i = 0; i < types.Length; i++)
            buffer.Add(DefaultBehaviour(types[i]));
    }

    public static void PopulateRandomBehaviours(DynamicBuffer<Motivation> buffer, NeedType[] pool, int amount)
    {
        if (pool == null || pool.Length == 0 || amount <= 0)
            return;

        if (amount >= pool.Length)
        {
            for (int i = 0; i < pool.Length; i++)
                buffer.Add(DefaultBehaviour(pool[i]));
            return;
        }

        NeedType[] copy = new NeedType[pool.Length];
        System.Array.Copy(pool, copy, pool.Length);

        System.Random rng = new System.Random();
        for (int i = 0; i < amount; i++)
        {
            int swapIndex = rng.Next(i, copy.Length);
            NeedType temp = copy[i];
            copy[i] = copy[swapIndex];
            copy[swapIndex] = temp;
            buffer.Add(DefaultBehaviour(copy[i]));
        }
    }

    public static void PopulateRandomBehaviours(
        DynamicBuffer<Motivation> buffer,
        ref BlobArray<NeedType> pool,
        int amount,
        ref Random random)
    {
        int poolLength = pool.Length;
        if (poolLength == 0 || amount <= 0)
            return;

        if (amount >= poolLength)
        {
            for (int i = 0; i < poolLength; i++)
                buffer.Add(DefaultBehaviour(pool[i]));
            return;
        }

        NativeArray<NeedType> copy = new NativeArray<NeedType>(poolLength, Allocator.Temp);
        for (int i = 0; i < poolLength; i++)
            copy[i] = pool[i];

        for (int i = 0; i < amount; i++)
        {
            int swapIndex = random.NextInt(i, poolLength);
            NeedType temp = copy[i];
            copy[i] = copy[swapIndex];
            copy[swapIndex] = temp;
            buffer.Add(DefaultBehaviour(copy[i]));
        }

        copy.Dispose();
    }

    public static void ApplyDecayRates(DynamicBuffer<Motivation> buffer, List<MotivationDecayConfig> rates)
    {
        for (int i = 0; i < buffer.Length; i++)
        {
            Motivation motivation = buffer[i];
            for (int r = 0; r < rates.Count; r++)
            {
                if (rates[r].needType != motivation.needType)
                    continue;
                motivation.decayRate = rates[r].decayRate;
                buffer[i]            = motivation;
                break;
            }
        }
    }

    public static void AddPlayerControlled<T>(Baker<T> baker, Entity entity, bool startControlled)
        where T : UnityEngine.Component
    {
        baker.AddComponent<PlayerUnitBrain>(entity);
        baker.SetComponentEnabled<PlayerUnitBrain>(entity, startControlled);

        // Per-minion command slots — UnitSelectionManager fans commands out to selected minions;
        // MinionActionSelectionSystem consumes them one-shot (disables after emitting an option).
        baker.AddComponent<OnMinionMoveCommand>(entity);
        baker.SetComponentEnabled<OnMinionMoveCommand>(entity, false);
        baker.AddComponent<OnMinionAttackCommand>(entity);
        baker.SetComponentEnabled<OnMinionAttackCommand>(entity, false);
        baker.AddComponent<OnMinionInteractCommand>(entity);
        baker.SetComponentEnabled<OnMinionInteractCommand>(entity, false);
        baker.AddComponent<OnMinionFollowCommand>(entity);
        baker.SetComponentEnabled<OnMinionFollowCommand>(entity, false);
        baker.AddComponent<OnMinionDefendCommand>(entity);
        baker.SetComponentEnabled<OnMinionDefendCommand>(entity, false);
        baker.AddComponent<OnMinionStopCommand>(entity);
        baker.SetComponentEnabled<OnMinionStopCommand>(entity, false);
        baker.AddComponent<OnMinionReturnCommand>(entity);
        baker.SetComponentEnabled<OnMinionReturnCommand>(entity, false);
    }

    public static Motivation DefaultBehaviour(NeedType type)
    {
        return new Motivation
        {
            needType          = type,
            value             = 100f,
            decayRate         = 0f,
        };
    }
}
