using Unity.Mathematics;

public static class PlayerCombatRules
{
    private const float PlanarEpsilonSquared = 1e-6f;
    private const float SamePositionDistance = 1e-4f;

    // float.MaxValue = rejected (out of range or outside the cone). Lower is better.
    public static float ScoreAssistTarget(in float3 origin, in float3 aimDirection, in float3 candidatePosition, float range, float halfAngleDegrees)
    {
        float2 toCandidate = candidatePosition.xz - origin.xz;
        float distance = math.length(toCandidate);
        if (distance > range)
        {
            return float.MaxValue;
        }

        float2 aimPlanar = aimDirection.xz;
        if (math.lengthsq(aimPlanar) < PlanarEpsilonSquared)
        {
            return distance;
        }

        float angleDegrees = distance < SamePositionDistance ? 0f : PlanarAngleDegrees(aimPlanar, toCandidate);
        if (angleDegrees > halfAngleDegrees)
        {
            return float.MaxValue;
        }

        // Off-axis targets pay up to half the range, so a slightly nearer off-axis one can still lose.
        return distance + (angleDegrees / halfAngleDegrees) * range * 0.5f;
    }

    // 0 -> 1 -> 2 -> 3 -> 1; an expired chain window restarts at 1.
    public static byte NextComboStep(byte currentStep, float chainWindowRemaining)
    {
        if (currentStep == 0 || chainWindowRemaining <= 0f || currentStep >= 3)
        {
            return 1;
        }
        return (byte)(currentStep + 1);
    }

    public static bool IsParryActive(float parryElapsed, float windowSeconds)
    {
        return parryElapsed >= 0f && parryElapsed <= windowSeconds;
    }

    public static bool IsInFrontArc(in float3 defenderPosition, in float3 defenderForward, in float3 attackerPosition, float halfAngleDegrees)
    {
        float2 toAttacker = attackerPosition.xz - defenderPosition.xz;
        if (math.length(toAttacker) < SamePositionDistance)
        {
            return true;
        }

        float2 forwardPlanar = defenderForward.xz;
        if (math.lengthsq(forwardPlanar) < PlanarEpsilonSquared)
        {
            return true;
        }

        return PlanarAngleDegrees(forwardPlanar, toAttacker) <= halfAngleDegrees;
    }

    public static float RifleLinesHalfAngle(float chargeElapsed, float startHalfAngleDegrees, float closeSeconds)
    {
        if (closeSeconds <= 0f)
        {
            return 0f;
        }
        return startHalfAngleDegrees * (1f - math.saturate(chargeElapsed / closeSeconds));
    }

    public static bool IsRiflePowerShot(float currentHalfAngleDegrees, float powerMaxHalfAngleDegrees, float angleToTargetDegrees)
    {
        return currentHalfAngleDegrees <= powerMaxHalfAngleDegrees && angleToTargetDegrees <= powerMaxHalfAngleDegrees;
    }

    public static int RoundsToReload(int magazineSize, int loaded, int reserve)
    {
        return math.max(0, math.min(magazineSize - loaded, reserve));
    }

    private static float PlanarAngleDegrees(float2 from, float2 to)
    {
        float cosine = math.dot(math.normalize(from), math.normalize(to));
        return math.degrees(math.acos(math.clamp(cosine, -1f, 1f)));
    }
}
