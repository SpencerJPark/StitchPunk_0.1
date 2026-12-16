using Unity.Burst;
using Unity.Entities;

// Smelter turns 1 ore + 1 wood from its own hopper into 1 scrap per cycle, faster with electricity (CampPower_System.md CP-D9).
// It never touches the ledger.
[BurstCompile]
[UpdateInGroup(typeof(BuildingsSystemGroup))]
public partial struct SmelterSystem : ISystem
{
    private ComponentLookup<PowerConsumer> _powerConsumerLookup;

    [BurstCompile]
    public void OnCreate(ref SystemState state)
    {
        _powerConsumerLookup = state.GetComponentLookup<PowerConsumer>(false);
    }

    [BurstCompile]
    public void OnUpdate(ref SystemState state)
    {
        _powerConsumerLookup.Update(ref state);
        state.Dependency = new SmelterCycleJob
        {
            powerConsumerLookup = _powerConsumerLookup,
            deltaTime = SystemAPI.Time.DeltaTime
        }.Schedule(state.Dependency);
    }

    [BurstCompile]
    private partial struct SmelterCycleJob : IJobEntity
    {
        public ComponentLookup<PowerConsumer> powerConsumerLookup;
        public float deltaTime;

        private void Execute(Entity smelterEntity, ref Smelter smelter, ref ResourceNode outputPile)
        {
            bool canSmelt = smelter.oreInHopper >= 1
                            && smelter.woodInHopper >= 1
                            && outputPile.remaining < ConstGameData.Gathering.SMELTER_OUTPUT_CAP;
            float speed = 1f;
            if (powerConsumerLookup.TryGetComponent(smelterEntity, out PowerConsumer powerConsumer))
            {
                powerConsumer.wantsPower = canSmelt;
                powerConsumerLookup[smelterEntity] = powerConsumer;
                if (powerConsumer.isPowered) speed = ConstGameData.Power.POWERED_SMELTER_SPEED;
            }

            if (!canSmelt)
            {
                smelter.cycleTimer = 0f;
                return;
            }

            smelter.cycleTimer += deltaTime * speed;
            if (smelter.cycleTimer < ConstGameData.Gathering.SMELTER_CYCLE_SECONDS) return;

            smelter.cycleTimer -= ConstGameData.Gathering.SMELTER_CYCLE_SECONDS;
            smelter.oreInHopper -= 1;
            smelter.woodInHopper -= 1;
            outputPile.remaining += 1;
        }
    }
}
