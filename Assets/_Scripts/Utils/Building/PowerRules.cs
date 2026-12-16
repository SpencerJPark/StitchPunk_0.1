using Unity.Entities;
using Unity.Mathematics;

// How much each generator makes and each building draws (CampPower_System.md). Electricity a minute. Burst-callable.
public static class PowerRules
{
    public const int POWER_USE_COUNT = 2;

    public static float WoodGeneratorPerMinute =>
        ConstGameData.Power.WOOD_GENERATOR_ELECTRICITY_PER_WOOD * 60f / ConstGameData.Power.WOOD_GENERATOR_SECONDS_PER_WOOD;

    public static float WindTurbinePerMinute(float windStrength)
    {
        float windShare01 = math.saturate(math.unlerp(ConstGameData.Power.WIND_TOO_WEAK_BELOW, ConstGameData.Power.WIND_FULL_FROM, windStrength));
        return windShare01 * ConstGameData.Power.WIND_TURBINE_PER_MINUTE_IN_A_STORM;
    }

    public static float FullOutputPerMinute(GeneratorKind kind)
    {
        switch (kind)
        {
            case GeneratorKind.Wind:  return ConstGameData.Power.WIND_TURBINE_PER_MINUTE_IN_A_STORM;
            case GeneratorKind.Water: return ConstGameData.Power.WATER_WHEEL_PER_MINUTE;
            default:                  return WoodGeneratorPerMinute;
        }
    }

    public static float DrawPerMinute(PowerUse use)
    {
        return use == PowerUse.BodyCooler ? ConstGameData.Power.BODY_COOLER_PER_MINUTE : ConstGameData.Power.SMELTER_PER_MINUTE;
    }

    // What its zombie carries goes in the hopper, so taking it off the job loses nothing. The hopper may briefly sit above its cap.
    public static void ReleaseGeneratorWorker(ref GeneratorFuel fuel)
    {
        fuel.woodInHopper += fuel.woodWithWorker;
        fuel.woodWithWorker = 0;
        fuel.worker = Entity.Null;
    }

    public static bool HasFuel(in GeneratorFuel fuel) => !fuel.isSwitchedOff && (fuel.woodInHopper > 0 || fuel.burnSecondsLeft > 0f);

    public static WireProblem FindWireProblem(Entity firstNode, float3 firstPosition, Entity secondNode, float3 secondPosition)
    {
        if (firstNode == secondNode) return WireProblem.SameBuilding;
        if (math.distance(firstPosition.xz, secondPosition.xz) > ConstGameData.Power.LONGEST_WIRE_METRES) return WireProblem.TooFar;
        return secondNode == Entity.Null ? WireProblem.NothingThere : WireProblem.None;
    }

    // Seconds until the next body is lost while a cooler has no power.
    public static float SecondsUntilNextBodySpoils(float warmSeconds)
    {
        return math.max(ConstGameData.Power.COOLER_STAYS_COLD_SECONDS + ConstGameData.Power.COOLER_SECONDS_PER_SPOILED_BODY - warmSeconds, 0f);
    }
}
