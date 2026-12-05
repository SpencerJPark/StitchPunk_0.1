using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;

public struct RailGraphData
{
    public RoadGraphData roadGraph;
    // One entry per input station; -1 when the station is farther than StationSnapMetres from every line.
    public List<int> stationNodeIndices;
}

// Pure: splits rail polylines at station positions so every station is a line end (and so a node), then reuses the road graph builder.
public static class TerrainRailGraphBuilder
{
    public const float StationSnapMetres = 6f;
    private const float EndReuseMetres = 0.5f;
    private const float DistinctPointEpsilonMetres = 1e-4f;

    private struct StationSplit
    {
        public int segment;
        public float fraction;
        public Vector3 point;
    }

    public static RailGraphData Build(IReadOnlyList<Vector3[]> railPolylines, IReadOnlyList<Vector3> stationPositions, float junctionMergeMetres = 2f)
    {
        int lineCount = railPolylines.Count;
        List<List<StationSplit>> splitsPerLine = new List<List<StationSplit>>();
        for (int lineIndex = 0; lineIndex < lineCount; lineIndex++)
        {
            splitsPerLine.Add(new List<StationSplit>());
        }

        for (int stationIndex = 0; stationIndex < stationPositions.Count; stationIndex++)
        {
            int bestLine = -1;
            StationSplit bestSplit = default;
            float bestDistance = StationSnapMetres;
            for (int lineIndex = 0; lineIndex < lineCount; lineIndex++)
            {
                Vector3[] polyline = railPolylines[lineIndex];
                for (int segmentIndex = 0; segmentIndex < polyline.Length - 1; segmentIndex++)
                {
                    float fraction = ProjectOntoSegmentXZ(stationPositions[stationIndex], polyline[segmentIndex], polyline[segmentIndex + 1], out Vector3 projected);
                    float distance = DistanceXZ(stationPositions[stationIndex], projected);
                    if (distance <= bestDistance)
                    {
                        bestDistance = distance;
                        bestLine = lineIndex;
                        bestSplit = new StationSplit { segment = segmentIndex, fraction = fraction, point = projected };
                    }
                }
            }

            if (bestLine >= 0)
            {
                splitsPerLine[bestLine].Add(bestSplit);
            }
        }

        List<Vector3[]> splitPolylines = new List<Vector3[]>();
        for (int lineIndex = 0; lineIndex < lineCount; lineIndex++)
        {
            SplitPolyline(railPolylines[lineIndex], splitsPerLine[lineIndex], splitPolylines);
        }

        RoadGraphData roadGraph = TerrainRoadGraphBuilder.Build(splitPolylines, 0.5f, junctionMergeMetres);

        List<int> stationNodeIndices = new List<int>();
        for (int stationIndex = 0; stationIndex < stationPositions.Count; stationIndex++)
        {
            int nearestNode = -1;
            float nearestDistance = StationSnapMetres;
            for (int nodeIndex = 0; nodeIndex < roadGraph.nodePositions.Count; nodeIndex++)
            {
                float3 nodePosition = roadGraph.nodePositions[nodeIndex];
                float distance = DistanceXZ(stationPositions[stationIndex], new Vector3(nodePosition.x, nodePosition.y, nodePosition.z));
                if (distance <= nearestDistance)
                {
                    nearestDistance = distance;
                    nearestNode = nodeIndex;
                }
            }
            stationNodeIndices.Add(nearestNode);
        }

        return new RailGraphData { roadGraph = roadGraph, stationNodeIndices = stationNodeIndices };
    }

    private static void SplitPolyline(Vector3[] polyline, List<StationSplit> splits, List<Vector3[]> output)
    {
        if (polyline.Length < 2)
        {
            return;
        }

        splits.Sort((StationSplit left, StationSplit right) =>
        {
            int segmentOrder = left.segment.CompareTo(right.segment);
            return segmentOrder != 0 ? segmentOrder : left.fraction.CompareTo(right.fraction);
        });

        Vector3 firstPoint = polyline[0];
        Vector3 lastPoint = polyline[polyline.Length - 1];
        List<Vector3> currentPiece = new List<Vector3>();
        currentPiece.Add(firstPoint);
        Vector3 previousSplitPoint = firstPoint;
        int nextPointIndex = 1;

        for (int splitIndex = 0; splitIndex < splits.Count; splitIndex++)
        {
            StationSplit split = splits[splitIndex];
            if (DistanceXZ(split.point, previousSplitPoint) < EndReuseMetres || DistanceXZ(split.point, lastPoint) < EndReuseMetres)
            {
                continue;
            }

            while (nextPointIndex <= split.segment)
            {
                AppendDistinct(currentPiece, polyline[nextPointIndex]);
                nextPointIndex++;
            }
            AppendDistinct(currentPiece, split.point);
            output.Add(currentPiece.ToArray());

            currentPiece = new List<Vector3>();
            currentPiece.Add(split.point);
            previousSplitPoint = split.point;
        }

        while (nextPointIndex < polyline.Length)
        {
            AppendDistinct(currentPiece, polyline[nextPointIndex]);
            nextPointIndex++;
        }
        output.Add(currentPiece.ToArray());
    }

    private static void AppendDistinct(List<Vector3> points, Vector3 point)
    {
        if (points.Count == 0 || Vector3.Distance(points[points.Count - 1], point) > DistinctPointEpsilonMetres)
        {
            points.Add(point);
        }
    }

    private static float ProjectOntoSegmentXZ(Vector3 position, Vector3 segmentStart, Vector3 segmentEnd, out Vector3 projected)
    {
        float deltaX = segmentEnd.x - segmentStart.x;
        float deltaZ = segmentEnd.z - segmentStart.z;
        float lengthSquared = deltaX * deltaX + deltaZ * deltaZ;
        float fraction = 0f;
        if (lengthSquared > 1e-9f)
        {
            fraction = ((position.x - segmentStart.x) * deltaX + (position.z - segmentStart.z) * deltaZ) / lengthSquared;
            fraction = Mathf.Clamp01(fraction);
        }
        projected = Vector3.Lerp(segmentStart, segmentEnd, fraction);
        return fraction;
    }

    private static float DistanceXZ(Vector3 first, Vector3 second)
    {
        float deltaX = first.x - second.x;
        float deltaZ = first.z - second.z;
        return Mathf.Sqrt(deltaX * deltaX + deltaZ * deltaZ);
    }
}
