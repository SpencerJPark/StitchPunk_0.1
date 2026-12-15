using Unity.Burst;
using Unity.Entities;

// Smelter turns 1 ore + 1 wood from its own hopper into 1 scrap per cycle. It never touches the ledger.
[BurstCompile]
[UpdateInGroup(typeof(BuildingsSystemGroup))]
public partial struct SmelterSystem : ISystem
{
    [BurstCompile]
    public void OnUpdate(ref SystemState state)
    {
        state.Dependency = new SmelterCycleJob
        {
            deltaTime = SystemAPI.Time.DeltaTime
        }.Schedule(state.Dependency);
    }

    [BurstCompile]
    private partial struct SmelterCycleJob : IJobEntity
    {
        public float deltaTime;

        private void Execute(ref Smelter smelter, ref ResourceNode outputPile)
        {
            bool canSmelt = smelter.oreInHopper >= 1
                            && smelter.woodInHopper >= 1
                            && outputPile.remaining < ConstGameData.Gathering.SMELTER_OUTPUT_CAP;
            if (!canSmelt)
            {
                smelter.cycleTimer = 0f;
                return;
            }

            smelter.cycleTimer += deltaTime;
            if (smelter.cycleTimer < ConstGameData.Gathering.SMELTER_CYCLE_SECONDS) return;

            smelter.cycleTimer -= ConstGameData.Gathering.SMELTER_CYCLE_SECONDS;
            smelter.oreInHopper -= 1;
            smelter.woodInHopper -= 1;
            outputPile.remaining += 1;
        }
    }
}
