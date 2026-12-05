using System.Collections.Generic;
using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace StitchPunk.Tests
{
    [TestFixture]
    public sealed class RailGraphQueryTests
    {
        private BlobAssetReference<RoadGraphBlob> graphBlob;
        private BlobAssetReference<RailStationsBlob> stationsBlob;

        [SetUp]
        public void CreateBlobs()
        {
            List<Vector3[]> polylines = new List<Vector3[]>
            {
                SampleLine(new Vector3(0f, 0f, 0f), new Vector3(200f, 0f, 0f)),
                SampleLine(new Vector3(100f, 0f, 0f), new Vector3(100f, 0f, 150f)),
                SampleLine(new Vector3(500f, 0f, 500f), new Vector3(600f, 0f, 500f))
            };
            List<Vector3> stationPositions = new List<Vector3>
            {
                new Vector3(0f, 0f, 0f),
                new Vector3(200f, 0f, 0f),
                new Vector3(100f, 0f, 150f),
                new Vector3(500f, 0f, 500f)
            };
            List<string> displayNames = new List<string> { "West", "East", "North", "Remote" };
            List<float> platformLengths = new List<float> { 20f, 20f, 20f, 20f };

            RailGraphData graphData = TerrainRailGraphBuilder.Build(polylines, stationPositions);
            graphBlob = TerrainRailGraphBlobFactory.BuildGraphBlob(graphData.roadGraph);
            stationsBlob = TerrainRailGraphBlobFactory.BuildStationsBlob(stationPositions, graphData.stationNodeIndices, displayNames, platformLengths);
        }

        [TearDown]
        public void DisposeBlobs()
        {
            if (graphBlob.IsCreated)
            {
                graphBlob.Dispose();
            }
            if (stationsBlob.IsCreated)
            {
                stationsBlob.Dispose();
            }
        }

        [Test]
        public void Route_ThroughTheJunction_PassesWithinTwoMetresOfIt()
        {
            NativeList<float3> waypoints = new NativeList<float3>(Allocator.Temp);
            try
            {
                bool found = RailGraphQuery.TryFindRoute(ref graphBlob.Value, ref stationsBlob.Value, 0, 2, ref waypoints);

                Assert.IsTrue(found);
                bool passesJunction = false;
                for (int waypointIndex = 0; waypointIndex < waypoints.Length; waypointIndex++)
                {
                    if (math.distance(waypoints[waypointIndex], new float3(100f, 0f, 0f)) <= 2f)
                    {
                        passesJunction = true;
                    }
                }
                Assert.IsTrue(passesJunction);
            }
            finally
            {
                waypoints.Dispose();
            }
        }

        [Test]
        public void Route_AlongTheMainLine_IsFound()
        {
            NativeList<float3> waypoints = new NativeList<float3>(Allocator.Temp);
            try
            {
                Assert.IsTrue(RailGraphQuery.TryFindRoute(ref graphBlob.Value, ref stationsBlob.Value, 0, 1, ref waypoints));
            }
            finally
            {
                waypoints.Dispose();
            }
        }

        [Test]
        public void Route_ToAStationOnADisconnectedLine_ReturnsFalse()
        {
            NativeList<float3> waypoints = new NativeList<float3>(Allocator.Temp);
            try
            {
                Assert.IsFalse(RailGraphQuery.TryFindRoute(ref graphBlob.Value, ref stationsBlob.Value, 0, 3, ref waypoints));
            }
            finally
            {
                waypoints.Dispose();
            }
        }

        [Test]
        public void Route_FromAStationToItself_ReturnsTrue()
        {
            NativeList<float3> waypoints = new NativeList<float3>(Allocator.Temp);
            try
            {
                Assert.IsTrue(RailGraphQuery.TryFindRoute(ref graphBlob.Value, ref stationsBlob.Value, 1, 1, ref waypoints));
            }
            finally
            {
                waypoints.Dispose();
            }
        }

        [Test]
        public void Route_WithAnOutOfRangeStationIndex_ReturnsFalse()
        {
            NativeList<float3> waypoints = new NativeList<float3>(Allocator.Temp);
            try
            {
                Assert.IsFalse(RailGraphQuery.TryFindRoute(ref graphBlob.Value, ref stationsBlob.Value, 0, 99, ref waypoints));
                Assert.IsFalse(RailGraphQuery.TryFindRoute(ref graphBlob.Value, ref stationsBlob.Value, -1, 1, ref waypoints));
            }
            finally
            {
                waypoints.Dispose();
            }
        }

        private static Vector3[] SampleLine(Vector3 start, Vector3 end)
        {
            int segmentCount = Mathf.Max(1, Mathf.CeilToInt(Vector3.Distance(start, end)));
            Vector3[] points = new Vector3[segmentCount + 1];
            for (int pointIndex = 0; pointIndex <= segmentCount; pointIndex++)
            {
                points[pointIndex] = Vector3.Lerp(start, end, (float)pointIndex / segmentCount);
            }
            return points;
        }
    }
}
