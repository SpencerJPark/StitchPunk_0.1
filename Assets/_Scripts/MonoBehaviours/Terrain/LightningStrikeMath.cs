using UnityEngine;
using MathRandom = Unity.Mathematics.Random;

// Pure placement and thunder numbers for WorldAtmosphereDriver's lightning; random values come in so tests can pin them.
public static class LightningStrikeMath
{
    public const float SpeedOfSoundMetresPerSecond = 343f;

    public const int MainChannelSubdivisionLevels = 5;
    public const int ForkSubdivisionLevels = 3;
    public const int MainChannelPointCount = (1 << MainChannelSubdivisionLevels) + 1;
    public const int ForkPointCount = (1 << ForkSubdivisionLevels) + 1;
    public const int MinForkCount = 2;
    public const int MaxForkCount = 3;
    public const int MaxPolylineCount = 1 + MaxForkCount;
    public const int MaxPointCount = MainChannelPointCount + MaxForkCount * ForkPointCount;

    public static Vector3 StrikePointAroundFocus(Vector3 focusPosition, float radiusMetres, float angleRandom01, float distanceRandom01)
    {
        float angleRadians = angleRandom01 * 2f * Mathf.PI;
        // Square root spreads strikes evenly over the disc instead of bunching them at the focus.
        float distanceMetres = Mathf.Max(0f, radiusMetres) * Mathf.Sqrt(Mathf.Clamp01(distanceRandom01));
        return focusPosition + new Vector3(Mathf.Cos(angleRadians) * distanceMetres, 0f, Mathf.Sin(angleRadians) * distanceMetres);
    }

    public static float ThunderDelaySeconds(float distanceMetres)
    {
        return Mathf.Max(0f, distanceMetres) / SpeedOfSoundMetresPerSecond;
    }

    // Full volume inside fullVolumeWithinMetres, then inverse-distance, faded linearly to silence at silentBeyondMetres.
    public static float ThunderVolume01(float distanceMetres, float fullVolumeWithinMetres, float silentBeyondMetres)
    {
        float safeFullVolumeMetres = Mathf.Max(0.01f, fullVolumeWithinMetres);
        if (distanceMetres <= safeFullVolumeMetres)
        {
            return 1f;
        }
        if (distanceMetres >= silentBeyondMetres)
        {
            return 0f;
        }
        float inverseDistanceVolume = safeFullVolumeMetres / distanceMetres;
        float fadeToSilence = Mathf.Clamp01((silentBeyondMetres - distanceMetres) / Mathf.Max(0.01f, silentBeyondMetres - safeFullVolumeMetres));
        return inverseDistanceVolume * fadeToSilence;
    }

    // Main channel from the cloud (polyline 0, point 0) to groundPoint (its last point), then MinForkCount..MaxForkCount forks; returns the polyline count.
    public static int BuildBoltPolylines(Vector3 groundPoint, float cloudHeightMetres, Vector3 screenSidewaysAxis, ref MathRandom random,
        Vector3[] points, int[] polylineFirstPoint, int[] polylinePointCount)
    {
        Vector3 sidewaysAxis = HorizontalUnitOrRight(screenSidewaysAxis);
        float leanMetres = ConstGameData.Weather.LIGHTNING_MAX_LEAN_FRACTION_OF_CLOUD_HEIGHT * cloudHeightMetres * Mathf.Sqrt(random.NextFloat());
        // Lean toward or away from the camera: a sideways lean tilts the channel across the screen, and sideways kinks then slide along it unseen.
        Vector3 depthAxis = Vector3.Cross(sidewaysAxis, Vector3.up);
        Vector3 leanOffset = depthAxis * ((random.NextBool() ? 1f : -1f) * leanMetres) + sidewaysAxis * (random.NextFloat(-1f, 1f) * ConstGameData.Weather.LIGHTNING_SIDEWAYS_LEAN_FRACTION * leanMetres);
        Vector3 cloudPoint = groundPoint + Vector3.up * cloudHeightMetres + leanOffset;
        FillJaggedPolyline(points, 0, MainChannelSubdivisionLevels, cloudPoint, groundPoint, ConstGameData.Weather.LIGHTNING_CHANNEL_ROUGHNESS, sidewaysAxis, ref random);
        polylineFirstPoint[0] = 0;
        polylinePointCount[0] = MainChannelPointCount;

        int forkCount = random.NextInt(MinForkCount, MaxForkCount + 1);
        int nextFreePoint = MainChannelPointCount;
        for (int forkIndex = 0; forkIndex < forkCount; forkIndex++)
        {
            float rootWithinLowestFraction = forkIndex == 0 ? ConstGameData.Weather.LIGHTNING_FIRST_FORK_ROOT_WITHIN_LOWEST_FRACTION : ConstGameData.Weather.LIGHTNING_FORK_ROOTS_WITHIN_LOWEST_FRACTION;
            int rootPointIndex = ForkRootPointIndex(MainChannelPointCount, rootWithinLowestFraction, random.NextFloat());
            Vector3 rootPoint = points[rootPointIndex];
            float forkLengthMetres = random.NextFloat(ConstGameData.Weather.LIGHTNING_FORK_MIN_LENGTH_FRACTION_OF_CLOUD_HEIGHT, ConstGameData.Weather.LIGHTNING_FORK_MAX_LENGTH_FRACTION_OF_CLOUD_HEIGHT) * cloudHeightMetres;
            Vector3 forkEndPoint = ForkEndPoint(rootPoint, groundPoint.y, forkLengthMetres, sidewaysAxis, random.NextFloat(), random.NextFloat());
            FillJaggedPolyline(points, nextFreePoint, ForkSubdivisionLevels, rootPoint, forkEndPoint, ConstGameData.Weather.LIGHTNING_CHANNEL_ROUGHNESS, sidewaysAxis, ref random);
            polylineFirstPoint[1 + forkIndex] = nextFreePoint;
            polylinePointCount[1 + forkIndex] = ForkPointCount;
            nextFreePoint += ForkPointCount;
        }
        return 1 + forkCount;
    }

    // Midpoint displacement: every level splits each segment and pushes its midpoint sideways by roughness x that segment's length.
    // Offsets are horizontal, so point heights stay evenly spaced from start to end (point i sits i / segments of the way down).
    public static void FillJaggedPolyline(Vector3[] points, int firstIndex, int subdivisionLevels, Vector3 startPoint, Vector3 endPoint,
        float roughness, Vector3 sidewaysAxis, ref MathRandom random)
    {
        int segmentCount = 1 << subdivisionLevels;
        points[firstIndex] = startPoint;
        points[firstIndex + segmentCount] = endPoint;
        for (int spanLength = segmentCount; spanLength > 1; spanLength /= 2)
        {
            int halfSpanLength = spanLength / 2;
            for (int spanStart = 0; spanStart < segmentCount; spanStart += spanLength)
            {
                Vector3 spanStartPoint = points[firstIndex + spanStart];
                Vector3 spanEndPoint = points[firstIndex + spanStart + spanLength];
                float offsetMetres = Vector3.Distance(spanStartPoint, spanEndPoint) * roughness * random.NextFloat(0.4f, 1f);
                Vector3 horizontalOffset = ScreenFacingOffset(sidewaysAxis, offsetMetres, ref random);
                points[firstIndex + spanStart + halfSpanLength] = (spanStartPoint + spanEndPoint) * 0.5f + horizontalOffset;
            }
        }
    }

    // A point of a main channel ordered cloud (0) to ground (last) that lies within its lowest heightFraction; never the ground point or the one above it.
    public static int ForkRootPointIndex(int mainPointCount, float lowestHeightFraction, float random01)
    {
        int groundPointIndex = mainPointCount - 1;
        int highestAllowedIndex = Mathf.Max(1, groundPointIndex - 2);
        int lowestAllowedIndex = Mathf.CeilToInt((1f - Mathf.Clamp01(lowestHeightFraction)) * groundPointIndex);
        lowestAllowedIndex = Mathf.Clamp(lowestAllowedIndex, 1, highestAllowedIndex);
        int allowedCount = highestAllowedIndex - lowestAllowedIndex + 1;
        return lowestAllowedIndex + Mathf.Min(Mathf.FloorToInt(Mathf.Clamp01(random01) * allowedCount), allowedCount - 1);
    }

    // sideRandom01 below 0.5 forks to one side of the screen, above it to the other; never straight toward or away from the camera.
    public static Vector3 ForkEndPoint(Vector3 rootPoint, float groundHeight, float lengthMetres, Vector3 sidewaysAxis, float sideRandom01, float downAngleRandom01)
    {
        Vector3 safeSidewaysAxis = HorizontalUnitOrRight(sidewaysAxis);
        Vector3 depthAxis = Vector3.Cross(safeSidewaysAxis, Vector3.up);
        float side = sideRandom01 < 0.5f ? -1f : 1f;
        float depthLean = (Mathf.Abs(sideRandom01 - 0.5f) * 4f - 1f) * ConstGameData.Weather.LIGHTNING_DEPTH_OFFSET_FRACTION;
        Vector3 forkDirection = (safeSidewaysAxis * side + depthAxis * depthLean).normalized;
        float downAngleRadians = Mathf.Lerp(ConstGameData.Weather.LIGHTNING_FORK_MIN_DOWN_ANGLE_DEGREES, ConstGameData.Weather.LIGHTNING_FORK_MAX_DOWN_ANGLE_DEGREES, Mathf.Clamp01(downAngleRandom01)) * Mathf.Deg2Rad;
        float horizontalMetres = Mathf.Cos(downAngleRadians) * lengthMetres;
        Vector3 endPoint = rootPoint + forkDirection * horizontalMetres + Vector3.down * (Mathf.Sin(downAngleRadians) * lengthMetres);
        endPoint.y = Mathf.Max(endPoint.y, groundHeight);
        return endPoint;
    }

    static Vector3 ScreenFacingOffset(Vector3 sidewaysAxis, float offsetMetres, ref MathRandom random)
    {
        Vector3 depthAxis = Vector3.Cross(sidewaysAxis, Vector3.up);
        float side = random.NextBool() ? 1f : -1f;
        return sidewaysAxis * (side * offsetMetres) + depthAxis * (random.NextFloat(-1f, 1f) * ConstGameData.Weather.LIGHTNING_DEPTH_OFFSET_FRACTION * offsetMetres);
    }

    static Vector3 HorizontalUnitOrRight(Vector3 axis)
    {
        Vector3 horizontal = new Vector3(axis.x, 0f, axis.z);
        return horizontal.sqrMagnitude > 1e-6f ? horizontal.normalized : Vector3.right;
    }
}
