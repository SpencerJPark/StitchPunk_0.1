using System.Collections.Generic;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;

namespace StitchPunk.Tests
{
    [TestFixture]
    public sealed class TerrainRailGraphBuilderTests
    {
        [Test]
        public void LinesWithEndsOneMetreApart_ShareOneNode()
        {
            RailGraphData graph = TerrainRailGraphBuilder.Build(
                new List<Vector3[]>
                {
                    Line(new Vector3(0f, 0f, 0f), new Vector3(50f, 0f, 0f)),
                    Line(new Vector3(51f, 0f, 0f), new Vector3(100f, 0f, 0f))
                },
                new List<Vector3>());

            Assert.AreEqual(3, graph.roadGraph.nodePositions.Count);
            Assert.AreEqual(2, graph.roadGraph.edges.Count);
        }

        [Test]
        public void StationMidLine_BecomesNode()
        {
            RailGraphData graph = TerrainRailGraphBuilder.Build(
                new List<Vector3[]> { Line(new Vector3(0f, 0f, 0f), new Vector3(100f, 0f, 0f)) },
                new List<Vector3> { new Vector3(50f, 0f, 2f) });

            Assert.AreEqual(3, graph.roadGraph.nodePositions.Count);
            Assert.AreEqual(2, graph.roadGraph.edges.Count);
            int stationNode = graph.stationNodeIndices[0];
            Assert.GreaterOrEqual(stationNode, 0);
            float3 nodePosition = graph.roadGraph.nodePositions[stationNode];
            Assert.Less(math.distance(nodePosition, new float3(50f, 0f, 0f)), 2f);
        }

        [Test]
        public void StationFarFromEveryLine_GetsMinusOne()
        {
            RailGraphData graph = TerrainRailGraphBuilder.Build(
                new List<Vector3[]> { Line(new Vector3(0f, 0f, 0f), new Vector3(100f, 0f, 0f)) },
                new List<Vector3> { new Vector3(50f, 0f, 50f) });

            Assert.AreEqual(-1, graph.stationNodeIndices[0]);
            Assert.AreEqual(2, graph.roadGraph.nodePositions.Count);
        }

        [Test]
        public void TwoStationsOnOneLine_SplitItIntoThreeEdges()
        {
            RailGraphData graph = TerrainRailGraphBuilder.Build(
                new List<Vector3[]> { Line(new Vector3(0f, 0f, 0f), new Vector3(100f, 0f, 0f)) },
                new List<Vector3> { new Vector3(70f, 0f, 0f), new Vector3(30f, 0f, 0f) });

            Assert.AreEqual(4, graph.roadGraph.nodePositions.Count);
            Assert.AreEqual(3, graph.roadGraph.edges.Count);
            Assert.GreaterOrEqual(graph.stationNodeIndices[0], 0);
            Assert.GreaterOrEqual(graph.stationNodeIndices[1], 0);
            Assert.AreNotEqual(graph.stationNodeIndices[0], graph.stationNodeIndices[1]);
        }

        private static Vector3[] Line(Vector3 start, Vector3 end)
        {
            return new Vector3[] { start, end };
        }
    }
}
