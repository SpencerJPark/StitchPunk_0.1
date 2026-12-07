using System;
using System.Collections.Generic;
using UnityEngine;

public struct TerrainViaductSpan
{
    public float startArcMetres;
    public float endArcMetres;
    public List<Vector3> pierBasePositions;
}

public static class TerrainRailViaductPlanner
{
    // A span over water starts and ends this far back on dry ground, so the abutments never stand in the bank.
    public const float WaterSpanPadMetres = 6f;

    public static List<TerrainViaductSpan> Plan(
        IReadOnlyList<Vector3> deckPoints,
        Func<float, float, float> groundHeightAt,
        float dropThresholdMetres,
        float pierSpacingMetres)
    {
        return Plan(deckPoints, groundHeightAt, dropThresholdMetres, pierSpacingMetres, null, 0f);
    }

    // overWaterPerPoint (same length as deckPoints, or null) forces a span over every water run whatever the drop is.
    public static List<TerrainViaductSpan> Plan(
        IReadOnlyList<Vector3> deckPoints,
        Func<float, float, float> groundHeightAt,
        float dropThresholdMetres,
        float pierSpacingMetres,
        bool[] overWaterPerPoint,
        float waterPadMetres)
    {
        List<TerrainViaductSpan> spans = new List<TerrainViaductSpan>();
        if (deckPoints == null || deckPoints.Count < 2 || pierSpacingMetres <= 0f)
        {
            return spans;
        }

        int pointCount = deckPoints.Count;
        float[] cumulativeArcMetres = new float[pointCount];
        for (int pointIndex = 1; pointIndex < pointCount; pointIndex++)
        {
            float deltaX = deckPoints[pointIndex].x - deckPoints[pointIndex - 1].x;
            float deltaZ = deckPoints[pointIndex].z - deckPoints[pointIndex - 1].z;
            cumulativeArcMetres[pointIndex] = cumulativeArcMetres[pointIndex - 1]
                + Mathf.Sqrt(deltaX * deltaX + deltaZ * deltaZ);
        }

        bool[] paddedWater = PadWaterRuns(cumulativeArcMetres, overWaterPerPoint, waterPadMetres);

        int runStartIndex = -1;
        for (int pointIndex = 0; pointIndex <= pointCount; pointIndex++)
        {
            bool isHigh = pointIndex < pointCount
                && ((paddedWater != null && paddedWater[pointIndex])
                    || deckPoints[pointIndex].y - groundHeightAt(deckPoints[pointIndex].x, deckPoints[pointIndex].z) > dropThresholdMetres);

            if (isHigh)
            {
                if (runStartIndex < 0)
                {
                    runStartIndex = pointIndex;
                }
                continue;
            }

            if (runStartIndex >= 0 && pointIndex - runStartIndex >= 2)
            {
                spans.Add(BuildSpan(deckPoints, cumulativeArcMetres, runStartIndex, pointIndex - 1, groundHeightAt, pierSpacingMetres));
            }
            runStartIndex = -1;
        }

        return spans;
    }

    private static bool[] PadWaterRuns(float[] cumulativeArcMetres, bool[] overWaterPerPoint, float padMetres)
    {
        int pointCount = cumulativeArcMetres.Length;
        if (overWaterPerPoint == null || overWaterPerPoint.Length != pointCount)
        {
            return null;
        }

        bool[] padded = new bool[pointCount];
        for (int pointIndex = 0; pointIndex < pointCount; pointIndex++)
        {
            if (!overWaterPerPoint[pointIndex])
            {
                continue;
            }

            int neighbourIndex = pointIndex;
            while (neighbourIndex >= 0 && cumulativeArcMetres[pointIndex] - cumulativeArcMetres[neighbourIndex] <= padMetres)
            {
                padded[neighbourIndex--] = true;
            }
            neighbourIndex = pointIndex;
            while (neighbourIndex < pointCount && cumulativeArcMetres[neighbourIndex] - cumulativeArcMetres[pointIndex] <= padMetres)
            {
                padded[neighbourIndex++] = true;
            }
        }
        return padded;
    }

    private static TerrainViaductSpan BuildSpan(
        IReadOnlyList<Vector3> deckPoints,
        float[] cumulativeArcMetres,
        int firstIndex,
        int lastIndex,
        Func<float, float, float> groundHeightAt,
        float pierSpacingMetres)
    {
        float startArcMetres = cumulativeArcMetres[firstIndex];
        float endArcMetres = cumulativeArcMetres[lastIndex];
        float lengthMetres = endArcMetres - startArcMetres;

        // Shrinking the spacing evenly keeps every gap at or under the requested spacing.
        int pierCount = Mathf.CeilToInt(lengthMetres / pierSpacingMetres) + 1;
        List<Vector3> pierBasePositions = new List<Vector3>(pierCount);
        int segmentIndex = firstIndex;
        for (int pierIndex = 0; pierIndex < pierCount; pierIndex++)
        {
            float arcMetres = pierCount > 1
                ? startArcMetres + lengthMetres * pierIndex / (pierCount - 1)
                : startArcMetres;

            while (segmentIndex < lastIndex - 1 && cumulativeArcMetres[segmentIndex + 1] < arcMetres)
            {
                segmentIndex++;
            }

            float segmentLengthMetres = cumulativeArcMetres[segmentIndex + 1] - cumulativeArcMetres[segmentIndex];
            float blend = segmentLengthMetres > 0f
                ? Mathf.Clamp01((arcMetres - cumulativeArcMetres[segmentIndex]) / segmentLengthMetres)
                : 0f;
            Vector3 position = Vector3.Lerp(deckPoints[segmentIndex], deckPoints[segmentIndex + 1], blend);
            pierBasePositions.Add(new Vector3(position.x, groundHeightAt(position.x, position.z), position.z));
        }

        TerrainViaductSpan span = new TerrainViaductSpan();
        span.startArcMetres = startArcMetres;
        span.endArcMetres = endArcMetres;
        span.pierBasePositions = pierBasePositions;
        return span;
    }
}
