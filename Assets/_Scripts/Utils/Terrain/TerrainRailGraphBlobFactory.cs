using System.Collections.Generic;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

public static class TerrainRailGraphBlobFactory
{
    public static BlobAssetReference<RoadGraphBlob> BuildGraphBlob(RoadGraphData graphData)
    {
        int nodeCount = graphData.nodePositions != null ? graphData.nodePositions.Count : 0;
        int edgeCount = graphData.edges != null ? graphData.edges.Count : 0;

        List<int>[] edgesPerNode = new List<int>[nodeCount];
        for (int nodeIndex = 0; nodeIndex < nodeCount; nodeIndex++)
        {
            edgesPerNode[nodeIndex] = new List<int>();
        }

        int totalPointCount = 0;
        int totalAdjacencyCount = 0;
        for (int edgeIndex = 0; edgeIndex < edgeCount; edgeIndex++)
        {
            RoadEdgeData edgeData = graphData.edges[edgeIndex];
            totalPointCount += edgeData.points.Length;
            edgesPerNode[edgeData.fromNode].Add(edgeIndex);
            totalAdjacencyCount++;
            if (edgeData.toNode != edgeData.fromNode)
            {
                edgesPerNode[edgeData.toNode].Add(edgeIndex);
                totalAdjacencyCount++;
            }
        }

        BlobBuilder builder = new BlobBuilder(Allocator.Temp);
        ref RoadGraphBlob root = ref builder.ConstructRoot<RoadGraphBlob>();
        BlobBuilderArray<RoadNode> nodes = builder.Allocate(ref root.nodes, nodeCount);
        BlobBuilderArray<RoadEdge> edges = builder.Allocate(ref root.edges, edgeCount);
        BlobBuilderArray<int> nodeEdgeIndices = builder.Allocate(ref root.nodeEdgeIndices, totalAdjacencyCount);
        BlobBuilderArray<float3> polylinePoints = builder.Allocate(ref root.polylinePoints, totalPointCount);

        int adjacencyCursor = 0;
        for (int nodeIndex = 0; nodeIndex < nodeCount; nodeIndex++)
        {
            List<int> touchingEdges = edgesPerNode[nodeIndex];
            nodes[nodeIndex] = new RoadNode
            {
                position = graphData.nodePositions[nodeIndex],
                firstEdgeIndex = adjacencyCursor,
                edgeCount = touchingEdges.Count
            };
            for (int touchingIndex = 0; touchingIndex < touchingEdges.Count; touchingIndex++)
            {
                nodeEdgeIndices[adjacencyCursor] = touchingEdges[touchingIndex];
                adjacencyCursor++;
            }
        }

        int pointCursor = 0;
        for (int edgeIndex = 0; edgeIndex < edgeCount; edgeIndex++)
        {
            RoadEdgeData edgeData = graphData.edges[edgeIndex];
            edges[edgeIndex] = new RoadEdge
            {
                fromNode = edgeData.fromNode,
                toNode = edgeData.toNode,
                firstPointIndex = pointCursor,
                pointCount = edgeData.points.Length,
                lengthMetres = edgeData.lengthMetres
            };
            for (int pointIndex = 0; pointIndex < edgeData.points.Length; pointIndex++)
            {
                polylinePoints[pointCursor] = edgeData.points[pointIndex];
                pointCursor++;
            }
        }

        BlobAssetReference<RoadGraphBlob> blob = builder.CreateBlobAssetReference<RoadGraphBlob>(Allocator.Persistent);
        builder.Dispose();
        return blob;
    }

    public static BlobAssetReference<RailStationsBlob> BuildStationsBlob(
        IReadOnlyList<Vector3> positions,
        IReadOnlyList<int> nodeIndices,
        IReadOnlyList<string> displayNames,
        IReadOnlyList<float> platformLengthsMetres)
    {
        int stationCount = positions.Count;
        BlobBuilder builder = new BlobBuilder(Allocator.Temp);
        ref RailStationsBlob root = ref builder.ConstructRoot<RailStationsBlob>();
        BlobBuilderArray<RailStationEntry> stations = builder.Allocate(ref root.stations, stationCount);
        for (int stationIndex = 0; stationIndex < stationCount; stationIndex++)
        {
            FixedString64Bytes displayName = default;
            displayName.CopyFromTruncated(displayNames[stationIndex] ?? string.Empty);
            stations[stationIndex] = new RailStationEntry
            {
                position = positions[stationIndex],
                nodeIndex = nodeIndices[stationIndex],
                displayName = displayName,
                platformLengthMetres = platformLengthsMetres[stationIndex]
            };
        }

        BlobAssetReference<RailStationsBlob> blob = builder.CreateBlobAssetReference<RailStationsBlob>(Allocator.Persistent);
        builder.Dispose();
        return blob;
    }
}
