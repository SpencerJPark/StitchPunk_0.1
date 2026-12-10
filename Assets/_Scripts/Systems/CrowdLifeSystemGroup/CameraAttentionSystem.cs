using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

public struct CameraAttentionDamageSample
{
    public double atElapsedSeconds;
    public int damageAmount;
    public Entity attacker;
}

[BurstCompile]
[UpdateInGroup(typeof(CrowdLifeSystemGroup))]
public partial struct CameraAttentionSystem : ISystem
{
    private const float TalkArrivalDistanceMetres = 3f;

    private FixedList512Bytes<CameraAttentionDamageSample> playerDamageWindow;
    private FixedList512Bytes<CameraAttentionDamageSample> caravanDamageWindow;
    private ComponentLookup<Player> playerLookup;
    private ComponentLookup<Caravan> caravanLookup;
    private ComponentLookup<TravellingCaravan> travellingCaravanLookup;
    private ComponentLookup<Health> healthLookup;

    [BurstCompile]
    public void OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<SimulationTierSettings>();
        playerLookup = state.GetComponentLookup<Player>(true);
        caravanLookup = state.GetComponentLookup<Caravan>(true);
        travellingCaravanLookup = state.GetComponentLookup<TravellingCaravan>(true);
        healthLookup = state.GetComponentLookup<Health>(true);
    }

    [BurstCompile]
    public void OnUpdate(ref SystemState state)
    {
        playerLookup.Update(ref state);
        caravanLookup.Update(ref state);
        travellingCaravanLookup.Update(ref state);
        healthLookup.Update(ref state);

        SimulationTierSettings settings = SystemAPI.GetSingleton<SimulationTierSettings>();
        double elapsedSeconds = SystemAPI.Time.ElapsedTime;
        double oldestAllowedSeconds = elapsedSeconds - settings.cameraPullInDamageWindowSeconds;
        DropExpiredSamples(ref playerDamageWindow, oldestAllowedSeconds);
        DropExpiredSamples(ref caravanDamageWindow, oldestAllowedSeconds);

        EntityCommandBuffer commandBuffer = new EntityCommandBuffer(Allocator.Temp);
        Entity playerEntity = Entity.Null;
        Entity caravanEntity = Entity.Null;
        bool playerGotSample = false;
        bool caravanGotSample = false;

        if (SystemAPI.TryGetSingleton<WitnessEvents>(out WitnessEvents witnessEvents) && witnessEvents.events.IsCreated)
        {
            for (int eventIndex = 0; eventIndex < witnessEvents.events.Length; eventIndex++)
            {
                WitnessEvent witnessEvent = witnessEvents.events[eventIndex];
                CameraAttentionDamageSample sample = new CameraAttentionDamageSample
                {
                    atElapsedSeconds = elapsedSeconds,
                    damageAmount = witnessEvent.damageAmount,
                    attacker = witnessEvent.attacker
                };
                if (playerLookup.HasComponent(witnessEvent.victim))
                {
                    AddSample(ref playerDamageWindow, sample);
                    playerEntity = witnessEvent.victim;
                    playerGotSample = true;
                }
                // Only the player's caravan pulls the camera in; an NPC wagon being hit is somebody else's trouble.
                else if (caravanLookup.HasComponent(witnessEvent.victim) && !travellingCaravanLookup.HasComponent(witnessEvent.victim))
                {
                    AddSample(ref caravanDamageWindow, sample);
                    caravanEntity = witnessEvent.victim;
                    caravanGotSample = true;
                }
            }
        }

        if (settings.pullInOnAttack)
        {
            if (playerGotSample)
                RequestWhenDamageIsEnough(ref playerDamageWindow, playerEntity, CameraAttentionReason.PlayerAttacked, settings, ref commandBuffer);
            if (caravanGotSample)
                RequestWhenDamageIsEnough(ref caravanDamageWindow, caravanEntity, CameraAttentionReason.CaravanAttacked, settings, ref commandBuffer);
        }

        // The nav focus where the scene has one (terrain worlds), else the player.
        bool foundFocus = false;
        float3 focusPosition = float3.zero;
        foreach (RefRO<LocalTransform> focusTransform in SystemAPI.Query<RefRO<LocalTransform>>().WithAll<TerrainNavFocus>())
        {
            focusPosition = focusTransform.ValueRO.Position;
            foundFocus = true;
            break;
        }
        if (!foundFocus)
        {
            foreach (RefRO<LocalTransform> playerTransform in SystemAPI.Query<RefRO<LocalTransform>>().WithAll<Player>())
            {
                focusPosition = playerTransform.ValueRO.Position;
                foundFocus = true;
                break;
            }
        }
        if (foundFocus)
        {
            foreach ((RefRW<UnitSimulationTier> unitTier, RefRO<LocalTransform> unitTransform, Entity unitEntity)
                in SystemAPI.Query<RefRW<UnitSimulationTier>, RefRO<LocalTransform>>().WithEntityAccess())
            {
                if (unitTier.ValueRO.lastPromotionReason != TierPromotionReason.ApproachingPlayerToTalk)
                    continue;

                if (unitTier.ValueRO.promotionHoldSecondsRemaining <= 0f)
                {
                    unitTier.ValueRW.lastPromotionReason = TierPromotionReason.None;
                    continue;
                }

                if (math.distance(unitTransform.ValueRO.Position, focusPosition) > TalkArrivalDistanceMetres)
                    continue;

                unitTier.ValueRW.lastPromotionReason = TierPromotionReason.None;
                if (settings.pullInOnTalkApproach)
                    CreateRequest(ref commandBuffer, unitEntity, CameraAttentionReason.TalkApproachArrived);
            }
        }

        commandBuffer.Playback(state.EntityManager);
        commandBuffer.Dispose();
    }

    private static void DropExpiredSamples(ref FixedList512Bytes<CameraAttentionDamageSample> window, double oldestAllowedSeconds)
    {
        for (int sampleIndex = window.Length - 1; sampleIndex >= 0; sampleIndex--)
        {
            if (window[sampleIndex].atElapsedSeconds < oldestAllowedSeconds)
                window.RemoveAt(sampleIndex);
        }
    }

    private static void AddSample(ref FixedList512Bytes<CameraAttentionDamageSample> window, CameraAttentionDamageSample sample)
    {
        if (window.Length >= window.Capacity)
            window.RemoveAt(0);
        window.Add(sample);
    }

    private void RequestWhenDamageIsEnough(
        ref FixedList512Bytes<CameraAttentionDamageSample> window,
        Entity victim,
        CameraAttentionReason reason,
        in SimulationTierSettings settings,
        ref EntityCommandBuffer commandBuffer)
    {
        if (!healthLookup.HasComponent(victim))
            return;

        int summedDamage = 0;
        for (int sampleIndex = 0; sampleIndex < window.Length; sampleIndex++)
            summedDamage += window[sampleIndex].damageAmount;

        float damageNeeded = settings.cameraPullInDamageFractionOfMaxHealth * healthLookup[victim].healthAmountMax;
        if (summedDamage < damageNeeded)
            return;

        Entity latestAttacker = window[window.Length - 1].attacker;
        window.Clear();
        CreateRequest(ref commandBuffer, latestAttacker, reason);
    }

    private static void CreateRequest(ref EntityCommandBuffer commandBuffer, Entity focusUnit, CameraAttentionReason reason)
    {
        Entity requestEntity = commandBuffer.CreateEntity();
        commandBuffer.AddComponent(requestEntity, new CameraAttentionRequest { focusUnit = focusUnit, reason = reason });
    }
}
