using Unity.Mathematics;

// Pure maths of the Dollhouse View (DollhouseView_System.md), kept free of Unity objects so it tests without a World.
public static class DollhouseViewMath
{
    private const float ParallelAxisEpsilon = 1e-8f;

    public static bool CapsuleTouchesBounds(float3 capsuleStart, float3 capsuleEnd, float radiusMetres, Unity.Mathematics.AABB bounds)
    {
        float3 grownMinimum = bounds.Min - radiusMetres;
        float3 grownMaximum = bounds.Max + radiusMetres;
        float3 direction = capsuleEnd - capsuleStart;
        float enterFraction = 0f;
        float exitFraction = 1f;

        for (int axisIndex = 0; axisIndex < 3; axisIndex++)
        {
            float startOnAxis = capsuleStart[axisIndex];
            float directionOnAxis = direction[axisIndex];
            float minimumOnAxis = grownMinimum[axisIndex];
            float maximumOnAxis = grownMaximum[axisIndex];

            if (math.abs(directionOnAxis) < ParallelAxisEpsilon)
            {
                if (startOnAxis < minimumOnAxis || startOnAxis > maximumOnAxis)
                {
                    return false;
                }
                continue;
            }

            float fractionAtMinimum = (minimumOnAxis - startOnAxis) / directionOnAxis;
            float fractionAtMaximum = (maximumOnAxis - startOnAxis) / directionOnAxis;
            enterFraction = math.max(enterFraction, math.min(fractionAtMinimum, fractionAtMaximum));
            exitFraction = math.min(exitFraction, math.max(fractionAtMinimum, fractionAtMaximum));
            if (enterFraction > exitFraction)
            {
                return false;
            }
        }
        return true;
    }

    public static bool PointIsInsideBounds(float3 point, Unity.Mathematics.AABB bounds)
    {
        return math.all(point >= bounds.Min) && math.all(point <= bounds.Max);
    }

    // Moves shown01 towards 0 (shouldBeHidden) or 1 by unscaledDeltaSeconds / ConstGameData.CameraView.DOLLHOUSE_FADE_SECONDS; lands exactly on 0 or 1, never past.
    public static float StepFadeTowardsTarget(float shown01, bool shouldBeHidden, float unscaledDeltaSeconds)
    {
        float clampedShown01 = math.min(1f, math.max(0f, shown01));
        if (unscaledDeltaSeconds <= 0f)
        {
            return clampedShown01;
        }
        float stepSize = unscaledDeltaSeconds / ConstGameData.CameraView.DOLLHOUSE_FADE_SECONDS;
        if (shouldBeHidden)
        {
            return math.max(0f, clampedShown01 - stepSize);
        }
        return math.min(1f, clampedShown01 + stepSize);
    }
}
