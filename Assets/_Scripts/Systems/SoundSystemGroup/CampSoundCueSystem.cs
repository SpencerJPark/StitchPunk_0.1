using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

// Fires that crackle while they burn, and coins changing hands. Watches state, like UnitSoundCueSystem.
[BurstCompile]
[UpdateInGroup(typeof(SoundSystemGroup))]
[UpdateBefore(typeof(VoiceSelectionSystem))]
public partial struct CampSoundCueSystem : ISystem
{
    private ComponentLookup<ResourceLedgerLink> _resourceLedgerLinkLookup;
    private Entity _purseHolder;
    private int _coinsLastFrame;

    [BurstCompile]
    public void OnCreate(ref SystemState state)
    {
        _resourceLedgerLinkLookup = state.GetComponentLookup<ResourceLedgerLink>(true);
    }

    [BurstCompile]
    public void OnUpdate(ref SystemState state)
    {
        _resourceLedgerLinkLookup.Update(ref state);

        state.Dependency = new FurnaceFireSoundJob().ScheduleParallel(state.Dependency);
        state.Dependency = new SmelterFireSoundJob().ScheduleParallel(state.Dependency);
        state.Dependency = new GeneratorFireSoundJob().ScheduleParallel(state.Dependency);

        if (!HaveCoinsChanged(ref state)) return;
        EntityCommandBuffer soundCommandBuffer = new EntityCommandBuffer(Allocator.Temp);
        SoundUtil.Play(ref soundCommandBuffer, SoundType.CoinClink, float3.zero);
        soundCommandBuffer.Playback(state.EntityManager);
        soundCommandBuffer.Dispose();
    }

    private bool HaveCoinsChanged(ref SystemState state)
    {
        if (!SystemAPI.TryGetSingletonEntity<Player>(out Entity playerEntity)) return false;
        Entity purseHolder = ResourceLedger.HolderOf(playerEntity, in _resourceLedgerLinkLookup);
        if (!SystemAPI.HasBuffer<ResourceStack>(purseHolder)) return false;

        DynamicBuffer<ResourceStack> stacks = SystemAPI.GetBuffer<ResourceStack>(purseHolder);
        int coins = ResourceLedger.Get(in stacks, ResourceType.Currency);
        // The caravan taking over the ledger is not a payment.
        bool coinsChanged = purseHolder == _purseHolder && coins != _coinsLastFrame;
        _purseHolder = purseHolder;
        _coinsLastFrame = coins;
        return coinsChanged;
    }

    [BurstCompile]
    [WithOptions(EntityQueryOptions.IgnoreComponentEnabledState)]
    private partial struct FurnaceFireSoundJob : IJobEntity
    {
        private void Execute(in WorkstationFurnace furnace, EnabledRefRW<LoopingSound> loopingSoundEnabled)
        {
            bool burns = furnace.isBurning && furnace.burnTimer > 0f && !furnace.hasNowhereToCharge;
            if (loopingSoundEnabled.ValueRO != burns) loopingSoundEnabled.ValueRW = burns;
        }
    }

    [BurstCompile]
    [WithOptions(EntityQueryOptions.IgnoreComponentEnabledState)]
    private partial struct SmelterFireSoundJob : IJobEntity
    {
        private void Execute(in Smelter smelter, EnabledRefRW<LoopingSound> loopingSoundEnabled)
        {
            bool burns = smelter.cycleTimer > 0f;
            if (loopingSoundEnabled.ValueRO != burns) loopingSoundEnabled.ValueRW = burns;
        }
    }

    [BurstCompile]
    [WithAll(typeof(GeneratorFuel))]
    [WithOptions(EntityQueryOptions.IgnoreComponentEnabledState)]
    private partial struct GeneratorFireSoundJob : IJobEntity
    {
        private void Execute(in PowerGenerator generator, EnabledRefRW<LoopingSound> loopingSoundEnabled)
        {
            bool burns = generator.currentPerMinute > 0f;
            if (loopingSoundEnabled.ValueRO != burns) loopingSoundEnabled.ValueRW = burns;
        }
    }
}
