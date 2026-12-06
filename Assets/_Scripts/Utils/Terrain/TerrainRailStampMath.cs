using System.Collections.Generic;
using UnityEngine;

public static class TerrainRailStampMath
{
    private const float CrossingMergeDistanceMetres = 6f;

    // Points exactly on a span edge stay in the neighbouring run so adjacent bed stamps meet the span.
    public static List<Vector3[]> SplitPointsOutsideSpans(Vector3[] points, IReadOnlyList<TerrainViaductSpan> spans)
    {
        List<Vector3[]> runs = new List<Vector3[]>();
        if (points == null)
        {
            return runs;
        }
        if (spans == null || spans.Count == 0)
        {
            runs.Add(points);
            return runs;
        }

        List<Vector3> currentRun = new List<Vector3>();
        float previousArcMetres = 0f;
        for (int pointIndex = 0; pointIndex < points.Length; pointIndex++)
        {
            float arcMetres = previousArcMetres;
            if (pointIndex > 0)
            {
                float deltaX = points[pointIndex].x - points[pointIndex - 1].x;
                float deltaZ = points[pointIndex].z - points[pointIndex - 1].z;
                arcMetres += Mathf.Sqrt(deltaX * deltaX + deltaZ * deltaZ);
            }

            bool strictlyInsideSpan = false;
            bool spanFitsBetweenPreviousAndThisPoint = false;
            for (int spanIndex = 0; spanIndex < spans.Count; spanIndex++)
            {
                TerrainViaductSpan span = spans[spanIndex];
                if (arcMetres > span.startArcMetres && arcMetres < span.endArcMetres)
                {
                    strictlyInsideSpan = true;
                }
                if (pointIndex > 0
                    && span.endArcMetres > span.startArcMetres
                    && span.startArcMetres >= previousArcMetres
                    && span.endArcMetres <= arcMetres)
                {
                    spanFitsBetweenPreviousAndThisPoint = true;
                }
            }

            if (spanFitsBetweenPreviousAndThisPoint || strictlyInsideSpan)
            {
                FlushRun(currentRun, runs);
            }
            if (!strictlyInsideSpan)
            {
                currentRun.Add(points[pointIndex]);
            }
            previousArcMetres = arcMetres;
        }
        FlushRun(currentRun, runs);
        return runs;
    }

    private static void FlushRun(List<Vector3> currentRun, List<Vector3[]> runs)
    {
        if (currentRun.Count >= 2)
        {
            runs.Add(currentRun.ToArray());
        }
        currentRun.Clear();
    }

    public static List<Vector3> FindLevelCrossings(Vector3[] railPoints, Vector3[] roadPoints, float maxDistanceXZ)
    {
        List<Vector3> crossings = new List<Vector3>();
        if (railPoints == null || roadPoints == null || railPoints.Length == 0)
        {
            return crossings;
        }

        float maxDistanceSquared = maxDistanceXZ * maxDistanceXZ;
        float mergeDistanceSquared = CrossingMergeDistanceMetres * CrossingMergeDistanceMetres;
        for (int roadIndex = 0; roadIndex < roadPoints.Length; roadIndex++)
        {
            int nearestRailIndex = -1;
            float nearestDistanceSquared = float.MaxValue;
            for (int railIndex = 0; railIndex < railPoints.Length; railIndex++)
            {
                float distanceSquared = DistanceSquaredXZ(railPoints[railIndex], roadPoints[roadIndex]);
                if (distanceSquared < nearestDistanceSquared)
                {
                    nearestDistanceSquared = distanceSquared;
                    nearestRailIndex = railIndex;
                }
            }
            if (nearestRailIndex < 0 || nearestDistanceSquared > maxDistanceSquared)
            {
                continue;
            }

            Vector3 candidate = railPoints[nearestRailIndex];
            bool mergedIntoExisting = false;
            for (int crossingIndex = 0; crossingIndex < crossings.Count; crossingIndex++)
            {
                if (DistanceSquaredXZ(crossings[crossingIndex], candidate) < mergeDistanceSquared)
                {
                    mergedIntoExisting = true;
                    break;
                }
            }
            if (!mergedIntoExisting)
            {
                crossings.Add(candidate);
            }
        }
        return crossings;
    }

    public static void FlattenRoadPointsToRailGrade(Vector3[] roadPoints, IReadOnlyList<Vector3> crossings, float halfBedWidthMetres)
    {
        if (roadPoints == null || crossings == null || crossings.Count == 0)
        {
            return;
        }

        float halfBedWidthSquared = halfBedWidthMetres * halfBedWidthMetres;
        for (int roadIndex = 0; roadIndex < roadPoints.Length; roadIndex++)
        {
            int nearestCrossingIndex = -1;
            float nearestDistanceSquared = float.MaxValue;
            for (int crossingIndex = 0; crossingIndex < crossings.Count; crossingIndex++)
            {
                float distanceSquared = DistanceSquaredXZ(roadPoints[roadIndex], crossings[crossingIndex]);
                if (distanceSquared < nearestDistanceSquared)
                {
                    nearestDistanceSquared = distanceSquared;
                    nearestCrossingIndex = crossingIndex;
                }
            }
            if (nearestCrossingIndex >= 0 && nearestDistanceSquared <= halfBedWidthSquared)
            {
                roadPoints[roadIndex].y = crossings[nearestCrossingIndex].y;
            }
        }
    }

    private static float DistanceSquaredXZ(Vector3 first, Vector3 second)
    {
        float deltaX = first.x - second.x;
        float deltaZ = first.z - second.z;
        return deltaX * deltaX + deltaZ * deltaZ;
    }
}
