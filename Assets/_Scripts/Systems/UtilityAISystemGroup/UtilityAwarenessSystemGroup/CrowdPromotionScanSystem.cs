using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

[BurstCompile]
[UpdateInGroup(typeof(UtilityAwarenessSystemGroup))]
public partial struct CrowdPromotionScanSystem : ISystem
{
    // A talk approach walks for as long as the promotion hold lasts; the offer job is only scheduled inside that time.
    private const float TalkApproachWalkSeconds = 10f;

    private float secondsSinceLastScan;
    private uint scanCount;
    private float secondsUntilTalkApproachIsAllowed;
    private float secondsATalkApproachMayStillBeWalking;
    private BufferLookup<AttackFaction> attackFactionLookup;

    [BurstCompile]
    public void OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<SimulationTierSettings>();
        attackFactionLookup = state.GetBufferLookup<AttackFaction>(true);
    }

    [BurstCompile]
    public void OnUpdate(ref SystemState state)
    {
        Entity focusEntity = Entity.Null;
        float3 focusPosition = float3.zero;
        foreach ((RefRO<LocalTransform> focusTransform, Entity candidate)
            in SystemAPI.Query<RefRO<LocalTransform>>().WithAll<TerrainNavFocus>().WithEntityAccess())
        {
            focusEntity = candidate;
            focusPosition = focusTransform.ValueRO.Position;
            break;
        }
        // Scenes without terrain streaming have no nav focus; the player is the centre there.
        if (focusEntity == Entity.Null)
        {
            foreach ((RefRO<LocalTransform> playerTransform, Entity playerEntity)
                in SystemAPI.Query<RefRO<LocalTransform>>().WithAll<Player>().WithEntityAccess())
            {
                focusEntity = playerEntity;
                focusPosition = playerTransform.ValueRO.Position;
                break;
            }
        }
        if (focusEntity == Entity.Null) return;

        SimulationTierSettings settings = SystemAPI.GetSingleton<SimulationTierSettings>();

        float deltaTime = SystemAPI.Time.DeltaTime;
        secondsSinceLastScan += deltaTime;
        secondsUntilTalkApproachIsAllowed = math.max(0f, secondsUntilTalkApproachIsAllowed - deltaTime);
        secondsATalkApproachMayStillBeWalking = math.max(0f, secondsATalkApproachMayStillBeWalking - deltaTime);
        if (secondsSinceLastScan >= settings.crowdPromotionScanIntervalSeconds)
        {
            secondsSinceLastScan = 0f;
            scanCount++;
            attackFactionLookup.Update(ref state);

            // One roll a scan for the whole crowd, then a cooldown: a roll per unit pulled the far camera back
            // every few seconds with a crowd round the player (300 citizens, 2026-12-08).
            uint scanSeed = scanCount * 2654435761u;
            bool startsATalkApproach = secondsUntilTalkApproachIsAllowed <= 0f
                && Random.CreateFromIndex(scanSeed).NextFloat() < settings.talkApproachChancePerScan;
            if (startsATalkApproach)
            {
                secondsUntilTalkApproachIsAllowed = settings.talkApproachCooldownSeconds;
                secondsATalkApproachMayStillBeWalking = TalkApproachWalkSeconds;
            }

            state.Dependency = new CrowdPromotionScanJob
            {
                focusPosition = focusPosition,
                hostilePromotionRadiusMetres = settings.hostilePromotionRadiusMetres,
                talkApproachRadiusMetres = settings.talkApproachRadiusMetres,
                talkApproachesLeftThisScan = startsATalkApproach ? 1 : 0,
                attackFactionLookup = attackFactionLookup,
            }.Schedule(state.Dependency);
        }

        if (secondsATalkApproachMayStillBeWalking > 0f
            && SystemAPI.TryGetSingleton<BrainLibrary>(out BrainLibrary brainLibrary))
        {
            state.Dependency = new TalkApproachOfferJob
            {
                focusEntity = focusEntity,
                aiConfig = brainLibrary.blob,
            }.ScheduleParallel(state.Dependency);
        }
    }
}

[BurstCompile]
[WithAll(typeof(CrowdAgent))]
[WithPresent(typeof(TierPromotionRequest))]
[WithNone(typeof(Dead), typeof(AbstractSimulation))]
public partial struct CrowdPromotionScanJob : IJobEntity
{
    public float3 focusPosition;
    public float hostilePromotionRadiusMetres;
    public float talkApproachRadiusMetres;
    // Counted down inside the job: it runs single-threaded, so the first friendly unit in reach takes it.
    public int talkApproachesLeftThisScan;
    [ReadOnly] public BufferLookup<AttackFaction> attackFactionLookup;

    public void Execute(
        Entity entity,
        in LocalTransform localTransform,
        ref TierPromotionRequest tierPromotionRequest,
        EnabledRefRW<TierPromotionRequest> tierPromotionRequestEnabled)
    {
        if (tierPromotionRequestEnabled.ValueRO) return;

        float distanceToFocus = math.distance(localTransform.Position, focusPosition);

        bool isHostileToPlayer = false;
        if (attackFactionLookup.TryGetBuffer(entity, out DynamicBuffer<AttackFaction> attackFactions))
        {
            for (int index = 0; index < attackFactions.Length; index++)
            {
                if (attackFactions[index].faction == FactionType.Player)
                {
                    isHostileToPlayer = true;
                    break;
                }
            }
        }

        if (isHostileToPlayer)
        {
            if (distanceToFocus > hostilePromotionRadiusMetres) return;
            tierPromotionRequest.reason = TierPromotionReason.HostileNearPlayer;
            tierPromotionRequestEnabled.ValueRW = true;
            return;
        }

        if (talkApproachesLeftThisScan <= 0 || distanceToFocus > talkApproachRadiusMetres) return;
        talkApproachesLeftThisScan--;
        tierPromotionRequest.reason = TierPromotionReason.ApproachingPlayerToTalk;
        tierPromotionRequestEnabled.ValueRW = true;
    }
}

[BurstCompile]
[WithAll(typeof(UtilityBrain), typeof(ActionRequest))]
[WithDisabled(typeof(CutsceneActor))]
public partial struct TalkApproachOfferJob : IJobEntity
{
    public Entity focusEntity;
    [ReadOnly] public BlobAssetReference<BrainLibraryBlob> aiConfig;

    public void Execute(
        in UtilityBrain utilityBrain,
        in UnitSimulationTier unitSimulationTier,
        ref DynamicBuffer<UtilityActions> options)
    {
        // A promoted unit that rolled the talk approach walks up to the player; the camera system pulls in when it arrives.
        if (unitSimulationTier.lastPromotionReason != TierPromotionReason.ApproachingPlayerToTalk) return;
        if (unitSimulationTier.promotionHoldSecondsRemaining <= 0f) return;

        int defIndex = BrainBlobUtils.GetActionDefIndex(ref aiConfig.Value, utilityBrain.unitType, ActionType.Wander);
        if (defIndex < 0) return;

        options.Add(new UtilityActions
        {
            actionType = ActionType.Wander,
            actionDefIndex = defIndex,
            targetEntity = focusEntity,
            priority = AIPriorityTier.Ambient,
        });
    }
}
