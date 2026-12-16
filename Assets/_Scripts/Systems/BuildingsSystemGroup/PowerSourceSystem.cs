using Unity.Burst;
using Unity.Entities;

// What wind and water give right now (CampPower_System.md CP-D3, CP-D4). A wood generator's output is PowerGridSystem's: it burns what is needed.
[BurstCompile]
[UpdateInGroup(typeof(BuildingsSystemGroup))]
public partial struct PowerSourceSystem : ISystem
{
    [BurstCompile]
    public void OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<PowerGenerator>();
    }

    [BurstCompile]
    public void OnUpdate(ref SystemState state)
    {
        float windStrength = SystemAPI.TryGetSingleton<WeatherState>(out WeatherState weather)
            ? weather.windStrength : ConstGameData.Power.WIND_WITHOUT_WEATHER;
        state.Dependency = new PowerSourceJob { windTurbinePerMinute = PowerRules.WindTurbinePerMinute(windStrength) }.Schedule(state.Dependency);
    }

    [BurstCompile]
    private partial struct PowerSourceJob : IJobEntity
    {
        public float windTurbinePerMinute;

        private void Execute(ref PowerGenerator generator)
        {
            if (generator.kind == GeneratorKind.Wind) generator.currentPerMinute = windTurbinePerMinute;
            else if (generator.kind == GeneratorKind.Water) generator.currentPerMinute = ConstGameData.Power.WATER_WHEEL_PER_MINUTE;
        }
    }
}
