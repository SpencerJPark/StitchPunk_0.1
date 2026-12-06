using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace StitchPunk.Tests
{
    [TestFixture]
    public sealed class TerrainRailMeshBuilderTests
    {
        private const float GaugeMetres = 1.435f;
        private const float RailStripWidthMetres = 0.1f;

        private TerrainRoadRibbonStyle style;
        private List<Mesh> createdMeshes;

        [SetUp]
        public void CreateStyleAndMeshList()
        {
            style = ScriptableObject.CreateInstance<TerrainRoadRibbonStyle>();
            createdMeshes = new List<Mesh>();
        }

        [TearDown]
        public void DestroyStyleAndMeshes()
        {
            UnityEngine.Object.DestroyImmediate(style);
            for (int meshIndex = 0; meshIndex < createdMeshes.Count; meshIndex++)
            {
                if (createdMeshes[meshIndex] != null)
                {
                    UnityEngine.Object.DestroyImmediate(createdMeshes[meshIndex]);
                }
            }
        }

        [Test]
        public void StraightLine_EmitsOneSleeperPerSpacingStartingAtArcZeroAndStoppingBeforeTheEnd()
        {
            Mesh mesh = BuildMesh(CreateLine(0f, 40f, 40f), new Rect(-5f, -5f, 60f, 10f), out int sleeperCount, out int vertexCount);

            Assert.IsNotNull(mesh);
            Assert.AreEqual(50, sleeperCount);
            Assert.AreEqual(vertexCount, mesh.vertexCount);
        }

        [Test]
        public void SubmeshesSplitBedSleepersAndRailStrips_EachNonEmptyAndOwningItsOwnVertices()
        {
            Mesh mesh = BuildMesh(CreateLine(0f, 40f, 10f), new Rect(-5f, -5f, 60f, 10f), out int sleeperCount, out int vertexCount);

            Assert.AreEqual(TerrainRailMeshBuilder.SubmeshCount, mesh.subMeshCount);
            Color32[] colours = mesh.colors32;
            int[] sleeperIndices = mesh.GetTriangles(TerrainRailMeshBuilder.SleeperSubmeshIndex);
            int[] railStripIndices = mesh.GetTriangles(TerrainRailMeshBuilder.RailStripSubmeshIndex);
            Assert.IsNotEmpty(mesh.GetTriangles(TerrainRailMeshBuilder.BedSubmeshIndex));
            Assert.IsNotEmpty(sleeperIndices);
            Assert.IsNotEmpty(railStripIndices);
            for (int indexPosition = 0; indexPosition < sleeperIndices.Length; indexPosition++)
            {
                Assert.IsFalse(IsRailColour(colours[sleeperIndices[indexPosition]]));
            }
            for (int indexPosition = 0; indexPosition < railStripIndices.Length; indexPosition++)
            {
                Assert.IsTrue(IsRailColour(colours[railStripIndices[indexPosition]]));
            }
        }

        [Test]
        public void RailStrips_SitAtHalfGaugeEitherSideOfTheLine()
        {
            Mesh mesh = BuildMesh(CreateLine(0f, 40f, 10f), new Rect(-5f, -5f, 60f, 10f), out int sleeperCount, out int vertexCount);

            float minimumZ = float.MaxValue;
            float maximumZ = float.MinValue;
            Vector3[] vertices = mesh.vertices;
            Color32[] colours = mesh.colors32;
            for (int vertexIndex = 0; vertexIndex < vertices.Length; vertexIndex++)
            {
                if (!IsRailColour(colours[vertexIndex]))
                {
                    continue;
                }
                minimumZ = Mathf.Min(minimumZ, vertices[vertexIndex].z);
                maximumZ = Mathf.Max(maximumZ, vertices[vertexIndex].z);
            }

            float expectedOuter = GaugeMetres * 0.5f + RailStripWidthMetres * 0.5f;
            Assert.AreEqual(-expectedOuter, minimumZ, 1e-3f);
            Assert.AreEqual(expectedOuter, maximumZ, 1e-3f);
        }

        [Test]
        public void AdjacentTiles_TogetherDrawExactlyWhatOneBigTileDraws()
        {
            Vector3[] line = CreateLine(10f, 90f, 10f);
            BuildMesh(line, new Rect(0f, -5f, 100f, 10f), out int wholeSleepers, out int wholeVertices);
            BuildMesh(line, new Rect(0f, -5f, 50f, 10f), out int leftSleepers, out int leftVertices);
            BuildMesh(line, new Rect(50f, -5f, 50f, 10f), out int rightSleepers, out int rightVertices);

            Assert.AreEqual(wholeSleepers, leftSleepers + rightSleepers);
            Assert.AreEqual(CountRailQuads(line, new Rect(0f, -5f, 100f, 10f)),
                CountRailQuads(line, new Rect(0f, -5f, 50f, 10f)) + CountRailQuads(line, new Rect(50f, -5f, 50f, 10f)));
            Assert.AreEqual(16, CountRailQuads(line, new Rect(0f, -5f, 100f, 10f)));
        }

        [Test]
        public void LineOutsideTheTile_ReturnsNull()
        {
            Mesh mesh = BuildMesh(CreateLine(0f, 40f, 10f), new Rect(500f, 500f, 50f, 50f), out int sleeperCount, out int vertexCount);

            Assert.IsNull(mesh);
            Assert.AreEqual(0, sleeperCount);
            Assert.AreEqual(0, vertexCount);
        }

        [Test]
        public void SleeperTriangle_FacesUp()
        {
            Mesh mesh = BuildMesh(CreateLine(0f, 40f, 40f), new Rect(-5f, -5f, 60f, 10f), out int sleeperCount, out int vertexCount);

            Vector3[] vertices = mesh.vertices;
            Color32[] colours = mesh.colors32;
            int[] triangles = mesh.triangles;
            bool foundSleeperTriangle = false;
            for (int triangleStart = 0; triangleStart < triangles.Length; triangleStart += 3)
            {
                if (!IsSleeperColour(colours[triangles[triangleStart]]))
                {
                    continue;
                }
                Vector3 first = vertices[triangles[triangleStart]];
                Vector3 second = vertices[triangles[triangleStart + 1]];
                Vector3 third = vertices[triangles[triangleStart + 2]];
                Vector3 faceNormal = Vector3.Cross(second - first, third - first);
                Assert.Greater(faceNormal.y, 0f);
                foundSleeperTriangle = true;
                break;
            }
            Assert.IsTrue(foundSleeperTriangle);
        }

        private int CountRailQuads(Vector3[] line, Rect tileRect)
        {
            Mesh mesh = BuildMesh(line, tileRect, out int sleeperCount, out int vertexCount);
            if (mesh == null)
            {
                return 0;
            }
            int railVertexCount = 0;
            Color32[] colours = mesh.colors32;
            for (int vertexIndex = 0; vertexIndex < colours.Length; vertexIndex++)
            {
                if (IsRailColour(colours[vertexIndex]))
                {
                    railVertexCount++;
                }
            }
            return railVertexCount / 4;
        }

        private Mesh BuildMesh(Vector3[] line, Rect tileRect, out int sleeperCount, out int vertexCount)
        {
            TerrainRailMeshInput input = new TerrainRailMeshInput
            {
                deckPointsWorld = line,
                bedWidthMetres = 3.2f,
                gaugeMetres = GaugeMetres,
                railStripWidthMetres = RailStripWidthMetres,
                sleeperSpacingMetres = 0.8f,
                sleeperLengthMetres = 2.4f,
                sleeperWidthMetres = 0.25f,
                style = style,
                tileRectXZ = tileRect,
                groundHeightAt = (worldX, worldZ) => 0f
            };
            Mesh mesh = TerrainRailMeshBuilder.Build(input, Vector3.zero, out sleeperCount, out vertexCount);
            if (mesh != null)
            {
                createdMeshes.Add(mesh);
            }
            return mesh;
        }

        private static Vector3[] CreateLine(float startX, float endX, float stepMetres)
        {
            List<Vector3> points = new List<Vector3>();
            for (float pointX = startX; pointX < endX - 1e-4f; pointX += stepMetres)
            {
                points.Add(new Vector3(pointX, 0f, 0f));
            }
            points.Add(new Vector3(endX, 0f, 0f));
            return points.ToArray();
        }

        private static bool IsRailColour(Color32 colour)
        {
            return colour.r == 150 && colour.g == 150 && colour.b == 155;
        }

        private static bool IsSleeperColour(Color32 colour)
        {
            return colour.r == 60 && colour.g == 40 && colour.b == 25;
        }
    }
}
