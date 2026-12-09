using DotsAnimationToolkit;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

// Budgets real ragdolls: a death past DeathTierConfig.maxLiveRagdolls (or one the toolkit refused for want of a
// pose row) is marked BakedDeath so RagdollLaunchInitSystem skips it, and gets a baked death clip when one exists.
[UpdateInGroup(typeof(HealthSystemGroup))]
[UpdateAfter(typeof(DeathSystem))]
[UpdateBefore(typeof(RagdollLaunchInitSystem))]
public partial struct DeathTierSelectionSystem : ISystem
{
    private const int DEFAULT_MAX_LIVE_RAGDOLLS = 32;
    private const int DIRECTION_COUNT = 8;
    private const int VARIANT_COUNT = 3;

    public void OnCreate(ref SystemState state)
    {
        if (!SystemAPI.HasSingleton<DeathTierConfig>())
        {
            Entity configEntity = state.EntityManager.CreateEntity();
            state.EntityManager.AddComponentData(configEntity, new DeathTierConfig { maxLiveRagdolls = DEFAULT_MAX_LIVE_RAGDOLLS });
        }
    }

    public void OnUpdate(ref SystemState state)
    {
        // Revived: hand the unit a clean slate for its next death. Only units whose DeathTierDecided is on are
        // visited (BakedDeath is only ever switched on for those); visiting every living unit cost 0.5 ms a frame.
        foreach ((EnabledRefRW<DeathTierDecided> deathTierDecidedEnabled, EnabledRefRW<BakedDeath> bakedDeathEnabled) in
            SystemAPI.Query<EnabledRefRW<DeathTierDecided>, EnabledRefRW<BakedDeath>>().WithPresent<BakedDeath>().WithDisabled<Dead>())
        {
            deathTierDecidedEnabled.ValueRW = false;
            bakedDeathEnabled.ValueRW = false;
        }

        EntityQuery deadUnitQuery = SystemAPI.QueryBuilder()
            .WithAll<Dead, Health, LocalTransform>()
            .WithPresent<RagdollActor, BakedDeath, DeathTierDecided>()
            .Build();
        if (deadUnitQuery.IsEmpty) return;
        state.CompleteDependency();

        int maxLiveRagdolls = SystemAPI.GetSingleton<DeathTierConfig>().maxLiveRagdolls;
        int liveRagdollCount = 0;
        foreach ((EnabledRefRO<RagdollActor> ragdollActorEnabled, Entity unitEntity) in
            SystemAPI.Query<EnabledRefRO<RagdollActor>>().WithPresent<RagdollActor>().WithEntityAccess())
        {
            if (!ragdollActorEnabled.ValueRO) continue;
            if (SystemAPI.HasComponent<RagdollFrozen>(unitEntity) && SystemAPI.IsComponentEnabled<RagdollFrozen>(unitEntity)) continue;
            liveRagdollCount++;
        }

        NativeArray<Entity> deadUnits = deadUnitQuery.ToEntityArray(Allocator.Temp);
        deadUnits.Sort();
        for (int unitIndex = 0; unitIndex < deadUnits.Length; unitIndex++)
        {
            Entity unitEntity = deadUnits[unitIndex];
            if (SystemAPI.IsComponentEnabled<BakedDeath>(unitEntity)) continue;
            bool ragdollIsOn = SystemAPI.IsComponentEnabled<RagdollActor>(unitEntity);

            if (!SystemAPI.IsComponentEnabled<DeathTierDecided>(unitEntity))
            {
                SystemAPI.SetComponentEnabled<DeathTierDecided>(unitEntity, true);
                if (ragdollIsOn) continue; // already knocked down by something else: not ours to budget
                if (liveRagdollCount < maxLiveRagdolls)
                {
                    liveRagdollCount++;
                    continue;
                }
                SendToBakedTier(ref state, unitEntity);
                continue;
            }

            // Decided earlier and the real ragdoll is not running: the toolkit refused it for want of a pose row.
            bool ragdollRefused = !ragdollIsOn
                && SystemAPI.HasComponent<MergedRig>(unitEntity)
                && SystemAPI.HasComponent<ActorPoseRow>(unitEntity)
                && SystemAPI.GetComponent<ActorPoseRow>(unitEntity).row < 0;
            if (ragdollRefused) SendToBakedTier(ref state, unitEntity);
        }
        deadUnits.Dispose();
    }

    private void SendToBakedTier(ref SystemState state, Entity unitEntity)
    {
        SystemAPI.SetComponentEnabled<BakedDeath>(unitEntity, true);

        if (!SystemAPI.HasBuffer<AnimationCommand>(unitEntity)) return;
        RemoveQueuedDeathAnimation(ref state, unitEntity);

        if (!SystemAPI.HasBuffer<BakedDeathClipKey>(unitEntity)
            || !SystemAPI.HasComponent<AnimationCommandPending>(unitEntity)) return;

        Health health = SystemAPI.GetComponent<Health>(unitEntity);
        float3 pushDirection = SystemAPI.GetComponent<LocalTransform>(unitEntity).Position - health.killSourcePosition;
        // Counter-clockwise seen from above is toward -Z, so Z is negated.
        float pushAngle = math.atan2(-pushDirection.z, pushDirection.x);
        int directionIndex = (int)math.round(pushAngle / (math.PI * 2f / DIRECTION_COUNT));
        directionIndex = ((directionIndex % DIRECTION_COUNT) + DIRECTION_COUNT) % DIRECTION_COUNT;

        Random variantRandom = Random.CreateFromIndex(math.hash(new int2(unitEntity.Index, (int)state.GlobalSystemVersion)));
        int variantIndex = variantRandom.NextInt(0, VARIANT_COUNT);

        DynamicBuffer<BakedDeathClipKey> clipKeys = SystemAPI.GetBuffer<BakedDeathClipKey>(unitEntity);
        int clipIndex = directionIndex * VARIANT_COUNT + variantIndex;
        if (clipIndex >= clipKeys.Length || clipKeys[clipIndex].animationKey == 0) return;

        DynamicBuffer<AnimationCommand> animationCommands = SystemAPI.GetBuffer<AnimationCommand>(unitEntity);
        PlaybackApi.PlayAnimation(ref animationCommands,
            SystemAPI.GetComponentLookup<AnimationCommandPending>().GetEnabledRefRW<AnimationCommandPending>(unitEntity), clipKeys[clipIndex].animationKey);
    }

    // DeathSystem queued the unit's Death animation this frame, and that animation's ragdoll trigger would start the
    // real ragdoll the budget just refused.
    private void RemoveQueuedDeathAnimation(ref SystemState state, Entity unitEntity)
    {
        if (!SystemAPI.HasComponent<UnitData>(unitEntity)
            || !SystemAPI.TryGetSingleton<UnitDataLibrary>(out UnitDataLibrary unitDataLibrary)) return;
        int unitIndex = unitDataLibrary.library.Value.FindByUnitType(SystemAPI.GetComponent<UnitData>(unitEntity).unitType);
        if (unitIndex < 0) return;
        uint deathAnimationKey = AIUtils.GetAnimationKeyByAction(ref unitDataLibrary.library.Value.units[unitIndex], ActionType.Death);
        if (deathAnimationKey == 0) return;

        DynamicBuffer<AnimationCommand> animationCommands = SystemAPI.GetBuffer<AnimationCommand>(unitEntity);
        for (int commandIndex = animationCommands.Length - 1; commandIndex >= 0; commandIndex--)
        {
            AnimationCommand command = animationCommands[commandIndex];
            if (command.kind == CommandKind.PlayAnimation && command.animationKey == deathAnimationKey)
                animationCommands.RemoveAt(commandIndex);
        }
    }
}
