using System.Collections.Generic;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Splines;

// One per persistent subscene; bakes every TerrainRail and TerrainRailStation into the rail graph.
public class TerrainRailGraphAuthoring : MonoBehaviour
{
    private const float SampleSpacingMetres = 1f;

    [BakingVersion("stitchpunk", 1)]
    public class Baker : Baker<TerrainRailGraphAuthoring>
    {
        public override void Bake(TerrainRailGraphAuthoring authoring)
        {
            TerrainRail[] rails = Object.FindObjectsByType<TerrainRail>(FindObjectsInactive.Exclude);
            System.Array.Sort(rails, (TerrainRail left, TerrainRail right) => string.CompareOrdinal(left.name, right.name));
            TerrainRailStation[] stations = Object.FindObjectsByType<TerrainRailStation>(FindObjectsInactive.Exclude);
            System.Array.Sort(stations, (TerrainRailStation left, TerrainRailStation right) => string.CompareOrdinal(left.name, right.name));

            List<Vector3[]> railPolylines = new List<Vector3[]>(rails.Length);
            foreach (TerrainRail rail in rails)
            {
                DependsOn(rail);
                DependsOn(rail.Container);
                Vector3[] polyline = SampleRailWorldPolyline(rail);
                if (polyline.Length >= 2)
                {
                    railPolylines.Add(polyline);
                }
            }

            List<Vector3> stationPositions = new List<Vector3>(stations.Length);
            List<string> stationDisplayNames = new List<string>(stations.Length);
            List<float> stationPlatformLengths = new List<float>(stations.Length);
            foreach (TerrainRailStation station in stations)
            {
                DependsOn(station);
                stationPositions.Add(station.transform.position);
                stationDisplayNames.Add(station.displayName);
                stationPlatformLengths.Add(station.platformLengthMetres);
            }

            RailGraphData graphData = TerrainRailGraphBuilder.Build(railPolylines, stationPositions);

            BlobAssetReference<RoadGraphBlob> graphBlob = TerrainRailGraphBlobFactory.BuildGraphBlob(graphData.roadGraph);
            AddBlobAsset(ref graphBlob, out Unity.Entities.Hash128 graphBlobHash);
            BlobAssetReference<RailStationsBlob> stationsBlob = TerrainRailGraphBlobFactory.BuildStationsBlob(
                stationPositions, graphData.stationNodeIndices, stationDisplayNames, stationPlatformLengths);
            AddBlobAsset(ref stationsBlob, out Unity.Entities.Hash128 stationsBlobHash);

            AddComponent(GetEntity(TransformUsageFlags.None), new RailGraphSingleton { graph = graphBlob, stations = stationsBlob });
        }

        private static Vector3[] SampleRailWorldPolyline(TerrainRail rail)
        {
            SplineContainer container = rail.Container;
            List<Vector3> samples = new List<Vector3>();
            for (int splineIndex = 0; splineIndex < container.Splines.Count; splineIndex++)
            {
                float splineLength = container.CalculateLength(splineIndex);
                int segmentCount = Mathf.Max(1, Mathf.CeilToInt(splineLength / SampleSpacingMetres));
                for (int sampleIndex = 0; sampleIndex <= segmentCount; sampleIndex++)
                {
                    float normalizedTime = (float)sampleIndex / segmentCount;
                    // SplineContainer.EvaluatePosition already returns world space
                    float3 worldPosition = container.EvaluatePosition(splineIndex, normalizedTime);
                    samples.Add(worldPosition);
                }
            }

            return samples.ToArray();
        }
    }
}
