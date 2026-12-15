using Unity.Mathematics;

// Felling a tree (OpenWorldSlice OS-D30), shared by the zombie gather job, the player's hold E and TreeFellingSystem.
// Burst-callable: no managed state.
public static class TreeFellingRules
{
    // Adds chop progress; on the chop that completes it, the tree starts toppling away from the chopper and its wood moves
    // out of the node (remaining 0 = stump) into woodForLogs. Returns true only on that completing chop.
    public static bool AddChopAndStartToppleWhenChoppedThrough(
        ref TreeFelling treeFelling, ref ResourceNode resourceNode, float addedChopWood, float3 treePosition, float3 chopperPosition)
    {
        if (treeFelling.phase != TreeFellingPhase.Standing || resourceNode.remaining <= 0)
            return false;

        treeFelling.choppedWood += addedChopWood;
        if (treeFelling.choppedWood < resourceNode.remaining)
            return false;

        treeFelling.phase = TreeFellingPhase.Toppling;
        treeFelling.toppleElapsedSeconds = 0f;
        treeFelling.fallDirection = PlanarFallDirectionAwayFromChopper(treePosition, chopperPosition);
        treeFelling.woodForLogs = resourceNode.remaining;
        resourceNode.remaining = 0;
        return true;
    }

    // Fraction of the way through the chop, for the progress bar.
    public static float ChopFraction(in TreeFelling treeFelling, int remaining)
    {
        if (treeFelling.phase != TreeFellingPhase.Standing)
            return 1f;
        if (remaining <= 0)
            return 0f;
        return math.saturate(treeFelling.choppedWood / remaining);
    }

    public static float3 PlanarFallDirectionAwayFromChopper(float3 treePosition, float3 chopperPosition)
    {
        float2 awayFromChopper = treePosition.xz - chopperPosition.xz;
        if (math.lengthsq(awayFromChopper) < 1e-6f)
            return new float3(1f, 0f, 0f);
        float2 planarDirection = math.normalize(awayFromChopper);
        return new float3(planarDirection.x, 0f, planarDirection.y);
    }

    // Ease-in, like a real fall: slow off the stump, fastest as it lands.
    public static float ToppleAngleRadians(float toppleElapsedSeconds, float toppleDurationSeconds)
    {
        float progress = toppleDurationSeconds <= 0f ? 1f : math.saturate(toppleElapsedSeconds / toppleDurationSeconds);
        return progress * progress * math.PI * 0.5f;
    }

    // Rotates an upright part about its own base, tipping its up axis toward fallDirection.
    public static float4x4 ToppledMatrix(float4x4 restingLocalToWorld, float3 fallDirection, float angleRadians)
    {
        float3 tipAxis = math.normalizesafe(math.cross(math.up(), fallDirection), new float3(0f, 0f, -1f));
        float3x3 tipRotation = new float3x3(quaternion.AxisAngle(tipAxis, angleRadians));
        float4x4 toppled = restingLocalToWorld;
        toppled.c0 = new float4(math.mul(tipRotation, restingLocalToWorld.c0.xyz), restingLocalToWorld.c0.w);
        toppled.c1 = new float4(math.mul(tipRotation, restingLocalToWorld.c1.xyz), restingLocalToWorld.c1.w);
        toppled.c2 = new float4(math.mul(tipRotation, restingLocalToWorld.c2.xyz), restingLocalToWorld.c2.w);
        return toppled;
    }

    // Seeded by where the tree stands, so the same tree always breaks the same way.
    public static uint TreeSeed(float3 treePosition)
    {
        uint seed = math.hash(new int3((int)math.round(treePosition.x * 10f), (int)math.round(treePosition.y * 10f), (int)math.round(treePosition.z * 10f)));
        return seed == 0u ? 1u : seed;
    }

    public static int LogCount(uint treeSeed)
    {
        Random random = new Random(treeSeed);
        return random.NextInt(ConstGameData.Gathering.TREE_MINIMUM_LOG_COUNT, ConstGameData.Gathering.TREE_MAXIMUM_LOG_COUNT + 1);
    }

    // Even split, the remainder going to the first logs: 10 over 3 = 4/3/3. A log is never empty while wood is left to give.
    public static int WoodForLog(int totalWood, int logCount, int logIndex)
    {
        if (logCount <= 0 || totalWood <= 0)
            return 0;
        int share = totalWood / logCount;
        return logIndex < totalWood % logCount ? share + 1 : share;
    }

    // Fewer logs than wood would leave empty logs; a tree with 1 wood drops 1 log.
    public static int LogCountForWood(uint treeSeed, int totalWood)
    {
        return math.max(1, math.min(LogCount(treeSeed), totalWood));
    }

    // Logs sit evenly along the fallen trunk, the first a step out from the stump.
    public static float3 LogPosition(float3 treePosition, float3 fallDirection, float trunkLengthMetres, int logIndex, int logCount)
    {
        float distanceAlongTrunk = trunkLengthMetres * (logIndex + 1) / (logCount + 1);
        return treePosition + fallDirection * distanceAlongTrunk;
    }

    // Lengthwise along the trunk, turned a little per log.
    public static quaternion LogRotation(float3 fallDirection, uint treeSeed, int logIndex)
    {
        Random random = new Random(math.hash(new uint2(treeSeed, (uint)logIndex + 1u)));
        float jitterRadians = math.radians(random.NextFloat(-ConstGameData.Gathering.LOG_YAW_JITTER_DEGREES, ConstGameData.Gathering.LOG_YAW_JITTER_DEGREES));
        quaternion alongTrunk = quaternion.LookRotationSafe(fallDirection, math.up());
        return math.mul(quaternion.RotateY(jitterRadians), alongTrunk);
    }
}
