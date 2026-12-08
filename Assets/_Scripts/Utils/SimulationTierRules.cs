using Unity.Mathematics;

public static class SimulationTierRules
{
    private const float PinnedBandOffset = 0f;
    private const float TargetingPlayerBandOffset = 1_000_000f;
    private const float InFightBandOffset = 2_000_000f;
    private const float PlainBandOffset = 3_000_000f;
    private const float LargestDistanceInsideBand = 999_999f;

    public static float RadiusScaleForStrategicMix(float strategicMix01, float mixAtWhichRadiiReachZero)
    {
        if (mixAtWhichRadiiReachZero <= 0f)
        {
            return strategicMix01 <= 0f ? 1f : 0f;
        }
        return math.saturate(1f - strategicMix01 / mixAtWhichRadiiReachZero);
    }

    public static SimulationTier WantedTier(float distanceMetres, SimulationTier currentTier,
        float fullRadiusMetres, float puppetRadiusMetres, float dropRadiusMultiplier)
    {
        float fullLimit = currentTier == SimulationTier.Full
            ? fullRadiusMetres * dropRadiusMultiplier
            : fullRadiusMetres;
        float puppetLimit = currentTier != SimulationTier.Crowd
            ? puppetRadiusMetres * dropRadiusMultiplier
            : puppetRadiusMetres;

        // Strict less-than: a radius of 0 (far view) admits nobody, even at distance 0.
        if (distanceMetres < fullLimit)
        {
            return SimulationTier.Full;
        }
        if (distanceMetres < puppetLimit)
        {
            return SimulationTier.Puppet;
        }
        return SimulationTier.Crowd;
    }

    public static float FullSlotRank(bool isPinned, bool isTargetingPlayer, bool isInFight, float distanceMetres)
    {
        float bandOffset = isPinned ? PinnedBandOffset
            : isTargetingPlayer ? TargetingPlayerBandOffset
            : isInFight ? InFightBandOffset
            : PlainBandOffset;
        return bandOffset + math.min(distanceMetres, LargestDistanceInsideBand);
    }

    public static float BrainCostWeight(int totalConsiderationCount, int largestTotalConsiderationCount,
        float minimumBrainCostWeight)
    {
        if (largestTotalConsiderationCount <= 0)
        {
            return 1f;
        }
        float share = math.saturate((float)totalConsiderationCount / largestTotalConsiderationCount);
        return math.max(minimumBrainCostWeight, share);
    }
}
