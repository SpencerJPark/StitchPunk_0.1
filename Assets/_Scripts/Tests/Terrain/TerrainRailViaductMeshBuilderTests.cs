using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace StitchPunk.Tests
{
    [TestFixture]
    public sealed class TerrainRailViaductMeshBuilderTests
    {
        private const float HalfBedWidthMetres = 1.5f;
        private const float SideFaceDepthMetres = 0.6f;
        private const float PierWidthMetres = 1f;
        private static readonly Vector3 MeshOrigin = new Vector3(10f, 1f, 5f);

        private readonly List<Mesh> createdMeshes = new List<Mesh>();

        [TearDown]
        public void DestroyCreatedMeshes()
        {
            for (int meshIndex = 0; meshIndex < createdMeshes.Count; meshIndex++)
            {
                UnityEngine.Object.DestroyImmediate(createdMeshes[meshIndex]);
            }
            createdMeshes.Clear();
        }

        // 6 m dip from x=20 to x=40 that gets deeper along the way so every pier has its own ground height.
        private static float DippingGround(float worldX, float worldZ)
        {
            if (worldX < 20f || worldX > 40f) return 0f;
            return -6f - (worldX - 20f) * 0.1f;
        }

        private static Vector3[] BuildFlatDeckAlongX()
        {
            Vector3[] deckPoints = new Vector3[61];
            for (int pointIndex = 0; pointIndex < deckPoints.Length; pointIndex++)
            {
                deckPoints[pointIndex] = new Vector3(pointIndex, 0f, 0f);
            }
            return deckPoints;
        }

        private static List<TerrainViaductSpan> PlanSpans(Vector3[] deckPoints)
        {
            return TerrainRailViaductPlanner.Plan(deckPoints, DippingGround, 4f, 12f);
        }

        private static TerrainRailViaductInput BuildInput(Vector3[] deckPoints, List<TerrainViaductSpan> spans, Rect tileRect)
        {
            TerrainRailViaductInput input = new TerrainRailViaductInput();
            input.deckPointsWorld = deckPoints;
            input.spans = spans;
            input.halfBedWidthMetres = HalfBedWidthMetres;
            input.sideFaceDepthMetres = SideFaceDepthMetres;
            input.pierWidthMetres = PierWidthMetres;
            input.tileRectXZ = tileRect;
            input.groundHeightAt = DippingGround;
            return input;
        }

        private Mesh BuildMesh(TerrainRailViaductInput input, List<Vector3> colliderCentres, List<Vector3> colliderSizes)
        {
            Mesh mesh = TerrainRailViaductMeshBuilder.Build(input, MeshOrigin, colliderCentres, colliderSizes);
            if (mesh != null)
            {
                createdMeshes.Add(mesh);
            }
            return mesh;
        }

        private static Rect WholeLineRect()
        {
            return new Rect(-100f, -100f, 300f, 200f);
        }

        [Test]
        public void LineOverSixMetreDip_GetsOneSpanAndABuiltMesh()
        {
            Vector3[] deckPoints = BuildFlatDeckAlongX();
            List<TerrainViaductSpan> spans = PlanSpans(deckPoints);
            Assert.AreEqual(1, spans.Count);

            Mesh mesh = BuildMesh(BuildInput(deckPoints, spans, WholeLineRect()), null, null);
            Assert.IsNotNull(mesh);
            Assert.Greater(mesh.vertexCount, 0);
        }

        [Test]
        public void DeckHeightAtArc_InterpolatesLinearlyAndClamps()
        {
            Vector3[] flatDeck = BuildFlatDeckAlongX();
            Assert.AreEqual(0f, TerrainRailViaductMeshBuilder.DeckHeightAtArc(flatDeck, 30f), 1e-4f);

            Vector3[] slopedDeck = new Vector3[11];
            for (int pointIndex = 0; pointIndex < slopedDeck.Length; pointIndex++)
            {
                slopedDeck[pointIndex] = new Vector3(pointIndex, pointIndex * 0.5f, 0f);
            }
            Assert.AreEqual(2.25f, TerrainRailViaductMeshBuilder.DeckHeightAtArc(slopedDeck, 4.5f), 1e-4f);
            Assert.AreEqual(0f, TerrainRailViaductMeshBuilder.DeckHeightAtArc(slopedDeck, -5f), 1e-4f);
            Assert.AreEqual(5f, TerrainRailViaductMeshBuilder.DeckHeightAtArc(slopedDeck, 100f), 1e-4f);
        }

        [Test]
        public void EveryPierColumn_RunsFromGroundToJustUnderTheDeck()
        {
            Vector3[] deckPoints = BuildFlatDeckAlongX();
            List<TerrainViaductSpan> spans = PlanSpans(deckPoints);
            List<Vector3> colliderCentres = new List<Vector3>();
            List<Vector3> colliderSizes = new List<Vector3>();
            Mesh mesh = BuildMesh(BuildInput(deckPoints, spans, WholeLineRect()), colliderCentres, colliderSizes);

            Assert.AreEqual(spans[0].pierBasePositions.Count, colliderCentres.Count);
            Assert.AreEqual(colliderCentres.Count, colliderSizes.Count);

            Vector3[] vertices = mesh.vertices;
            for (int pierIndex = 0; pierIndex < spans[0].pierBasePositions.Count; pierIndex++)
            {
                Vector3 pierBase = spans[0].pierBasePositions[pierIndex];
                float lowestY = float.MaxValue;
                float highestY = float.MinValue;
                int columnVertexCount = 0;
                for (int vertexIndex = 0; vertexIndex < vertices.Length; vertexIndex++)
                {
                    Vector3 worldVertex = vertices[vertexIndex] + MeshOrigin;
                    bool insideColumn = Mathf.Abs(worldVertex.x - pierBase.x) <= PierWidthMetres * 0.5f + 1e-3f
                        && Mathf.Abs(worldVertex.z - pierBase.z) <= PierWidthMetres * 0.5f + 1e-3f;
                    if (!insideColumn) continue;
                    columnVertexCount++;
                    lowestY = Mathf.Min(lowestY, worldVertex.y);
                    highestY = Mathf.Max(highestY, worldVertex.y);
                }

                Assert.AreEqual(16, columnVertexCount, "pier " + pierIndex);
                Assert.AreEqual(DippingGround(pierBase.x, pierBase.z) + TerrainTileCreator.GroundTopHeight, lowestY, 1e-3f);
                Assert.AreEqual(0f + TerrainTileCreator.GroundTopHeight - SideFaceDepthMetres, highestY, 1e-3f);
            }
        }

        [Test]
        public void SideFaceVertices_StayInsideTheSpan()
        {
            Vector3[] deckPoints = BuildFlatDeckAlongX();
            List<TerrainViaductSpan> spans = PlanSpans(deckPoints);
            Mesh mesh = BuildMesh(BuildInput(deckPoints, spans, WholeLineRect()), null, null);

            Vector3[] vertices = mesh.vertices;
            int sideVertexCount = 0;
            for (int vertexIndex = 0; vertexIndex < vertices.Length; vertexIndex++)
            {
                Vector3 worldVertex = vertices[vertexIndex] + MeshOrigin;
                if (Mathf.Abs(worldVertex.z) < HalfBedWidthMetres - 1e-3f) continue;
                sideVertexCount++;
                Assert.GreaterOrEqual(worldVertex.x, spans[0].startArcMetres - 1f);
                Assert.LessOrEqual(worldVertex.x, spans[0].endArcMetres + 1f);
            }
            Assert.Greater(sideVertexCount, 0);
        }

        [Test]
        public void AdjacentTiles_SplitTheLineWithNoGapAndNoDoubleDraw()
        {
            Vector3[] deckPoints = BuildFlatDeckAlongX();
            List<TerrainViaductSpan> spans = PlanSpans(deckPoints);

            List<Vector3> wholeCentres = new List<Vector3>();
            Mesh wholeMesh = BuildMesh(BuildInput(deckPoints, spans, new Rect(0f, -10f, 60f, 20f)), wholeCentres, null);

            List<Vector3> westCentres = new List<Vector3>();
            List<Vector3> eastCentres = new List<Vector3>();
            Mesh westMesh = BuildMesh(BuildInput(deckPoints, spans, new Rect(0f, -10f, 30f, 20f)), westCentres, null);
            Mesh eastMesh = BuildMesh(BuildInput(deckPoints, spans, new Rect(30f, -10f, 30f, 20f)), eastCentres, null);

            Assert.IsNotNull(westMesh);
            Assert.IsNotNull(eastMesh);
            Assert.AreEqual(wholeMesh.vertexCount, westMesh.vertexCount + eastMesh.vertexCount);
            Assert.AreEqual(wholeCentres.Count, westCentres.Count + eastCentres.Count);

            int pierOnBoundaryCount = 0;
            for (int centreIndex = 0; centreIndex < westCentres.Count; centreIndex++)
            {
                if (Mathf.Abs(westCentres[centreIndex].x - 30f) < 1e-3f) pierOnBoundaryCount++;
            }
            Assert.AreEqual(0, pierOnBoundaryCount);
            for (int centreIndex = 0; centreIndex < eastCentres.Count; centreIndex++)
            {
                if (Mathf.Abs(eastCentres[centreIndex].x - 30f) < 1e-3f) pierOnBoundaryCount++;
            }
            Assert.AreEqual(1, pierOnBoundaryCount);
        }

        [Test]
        public void NoSpan_ReturnsNull()
        {
            Vector3[] deckPoints = BuildFlatDeckAlongX();
            Mesh mesh = BuildMesh(BuildInput(deckPoints, new List<TerrainViaductSpan>(), WholeLineRect()), null, null);
            Assert.IsNull(mesh);
        }

        [Test]
        public void SpanOutsideTheTileRect_ReturnsNull()
        {
            Vector3[] deckPoints = BuildFlatDeckAlongX();
            List<TerrainViaductSpan> spans = PlanSpans(deckPoints);
            Mesh mesh = BuildMesh(BuildInput(deckPoints, spans, new Rect(200f, 200f, 50f, 50f)), null, null);
            Assert.IsNull(mesh);
        }

        [Test]
        public void SideFaceWinding_PointsOutwardFromTheLine()
        {
            Vector3[] deckPoints = BuildFlatDeckAlongX();
            List<TerrainViaductSpan> spans = PlanSpans(deckPoints);
            Mesh mesh = BuildMesh(BuildInput(deckPoints, spans, WholeLineRect()), null, null);

            Vector3[] vertices = mesh.vertices;
            int[] triangles = mesh.triangles;
            int leftTriangleCount = 0;
            int rightTriangleCount = 0;
            for (int triangleStart = 0; triangleStart < triangles.Length; triangleStart += 3)
            {
                Vector3 cornerA = vertices[triangles[triangleStart]] + MeshOrigin;
                Vector3 cornerB = vertices[triangles[triangleStart + 1]] + MeshOrigin;
                Vector3 cornerC = vertices[triangles[triangleStart + 2]] + MeshOrigin;
                Vector3 windingNormal = Vector3.Cross(cornerB - cornerA, cornerC - cornerA).normalized;

                bool onLeftPlane = Mathf.Abs(cornerA.z - HalfBedWidthMetres) < 1e-3f
                    && Mathf.Abs(cornerB.z - HalfBedWidthMetres) < 1e-3f
                    && Mathf.Abs(cornerC.z - HalfBedWidthMetres) < 1e-3f;
                bool onRightPlane = Mathf.Abs(cornerA.z + HalfBedWidthMetres) < 1e-3f
                    && Mathf.Abs(cornerB.z + HalfBedWidthMetres) < 1e-3f
                    && Mathf.Abs(cornerC.z + HalfBedWidthMetres) < 1e-3f;

                // The line runs along +X, so its left perpendicular is +Z.
                if (onLeftPlane)
                {
                    leftTriangleCount++;
                    Assert.Greater(windingNormal.z, 0.99f);
                }
                if (onRightPlane)
                {
                    rightTriangleCount++;
                    Assert.Less(windingNormal.z, -0.99f);
                }
            }
            Assert.Greater(leftTriangleCount, 0);
            Assert.Greater(rightTriangleCount, 0);
        }

        [Test]
        public void DeckHeightsAreLinearBetweenSpanEndsAndOutsideUntouched()
        {
            Vector3[] deckPoints = new Vector3[7];
            float[] heights = { 5f, 5f, 2f, 9f, 3f, 4f, 7f };
            for (int pointIndex = 0; pointIndex < deckPoints.Length; pointIndex++)
            {
                deckPoints[pointIndex] = new Vector3(pointIndex * 2f, heights[pointIndex], 0f);
            }

            TerrainViaductSpan span = new TerrainViaductSpan();
            span.startArcMetres = 2f;
            span.endArcMetres = 8f;
            List<TerrainViaductSpan> spans = new List<TerrainViaductSpan> { span };

            TerrainRoadBaker.MakeDeckHeightsLinearAcrossSpans(deckPoints, spans);

            Assert.AreEqual(5f, deckPoints[0].y, 0.0001f);
            Assert.AreEqual(5f, deckPoints[1].y, 0.0001f);
            Assert.AreEqual(5f - 2f / 3f, deckPoints[2].y, 0.0001f);
            Assert.AreEqual(5f - 4f / 3f, deckPoints[3].y, 0.0001f);
            Assert.AreEqual(3f, deckPoints[4].y, 0.0001f);
            Assert.AreEqual(4f, deckPoints[5].y, 0.0001f);
            Assert.AreEqual(7f, deckPoints[6].y, 0.0001f);
        }
    }
}
