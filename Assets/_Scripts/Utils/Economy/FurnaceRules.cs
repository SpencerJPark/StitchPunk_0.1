public static class FurnaceRules
{
    public static float SecondsPerWood(in WorkstationFurnace furnace)
    {
        switch (furnace.burnRate)
        {
            case FurnaceBurnRate.High:   return furnace.highRateSecondsPerWood;
            case FurnaceBurnRate.Medium: return furnace.mediumRateSecondsPerWood;
            default:                     return furnace.lowRateSecondsPerWood;
        }
    }

    public static FurnaceBurnRate NextBurnRate(FurnaceBurnRate burnRate)
    {
        switch (burnRate)
        {
            case FurnaceBurnRate.Low:    return FurnaceBurnRate.Medium;
            case FurnaceBurnRate.Medium: return FurnaceBurnRate.High;
            default:                     return FurnaceBurnRate.Low;
        }
    }
}
