using System.Collections.Generic;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;

namespace StitchPunk.Tests
{
    [TestFixture]
    public sealed class TerrainSurfaceTileMeshBuilderTests
    {
        // Off the 1 m grid, so the ramp's sides cut through the middle of a cell piece of the south edge.
        private const float RampCentreX = 0.3f;
        private const float RampHalfWidth = 3f;

        private TerrainTileData tileData;
        private Mesh tileMesh;
        private int crackCatcherTriangleCount;

        [SetUp]
        public void SetUp()
        {
            tileData = ScriptableObject.CreateInstance<TerrainTileData>();
            tileData.coordinate = new Vector2Int(0, 0);
            tileData.EnsureHeightArrays();

            List<TerrainSurfacePlateauInput> plateaus = new List<TerrainSurfacePlateauInput>
            {
                new TerrainSurfacePlateauInput
                {
                    outlineWorld = new[] { new float2(-10f, -10f), new float2(10f, -10f), new float2(10f, 10f), new float2(-10f, 10f) },
                    heightMetres = 6f, parentIndex = -1, ledgeMetres = 3f, stableId = 0
                }
            };
            List<TerrainSurfaceRampInput> ramps = new List<TerrainSurfaceRampInput>
            {
                new TerrainSurfaceRampInput
                {
                    plateauIndex = 0, edgePointWorld = new float2(RampCentreX, -10f), outwardDirection = new float2(0f, -1f),
                    widthMetres = 6f, runMetres = 12f, protrudes = true
                }
            };
            TerrainSurfaceField field = TerrainSurfaceField.Build(plateaus, ramps);
            TerrainSurfaceTileBuild build = TerrainSurfaceTileMeshBuilder.Build(tileData, field, 0f);
            tileMesh = build.tileMesh;
            crackCatcherTriangleCount = build.crackCatcherTriangleCount;
        }

        [TearDown]
        public void TearDown()
        {
            if (tileMesh != null) Object.DestroyImmediate(tileMesh);
            if (tileData != null) Object.DestroyImmediate(tileData);
        }

        [Test]
        public void WallCoversTheEdgeBeyondANarrowRamp()
        {
            Vector3[] vertices = tileMesh.vertices;
            int[] wallIndices = tileMesh.GetIndices(1);
            List<Vector2> southEdgeQuadSpans = new List<Vector2>();
            // Each quad adds 4 own vertices and 6 indices; its first triangle starts at the quad's first vertex.
            for (int indexOffset = 0; indexOffset + 5 < wallIndices.Length; indexOffset += 6)
            {
                int firstVertex = Mathf.Min(wallIndices[indexOffset], Mathf.Min(wallIndices[indexOffset + 1], wallIndices[indexOffset + 2]));
                Vector3 quadStart = vertices[firstVertex];
                Vector3 quadEnd = vertices[firstVertex + 1];
                bool onSouthEdgeLine = Mathf.Abs(quadStart.z - -10f) < 0.01f && Mathf.Abs(quadEnd.z - -10f) < 0.01f;
                if (onSouthEdgeLine) southEdgeQuadSpans.Add(new Vector2(Mathf.Min(quadStart.x, quadEnd.x), Mathf.Max(quadStart.x, quadEnd.x)));
            }

            // Wall beside the ramp, none across its mouth: a length sum alone lets a missing piece and a wrong one cancel.
            for (float sampleX = -9.95f; sampleX < 10f; sampleX += 0.1f)
            {
                float distanceFromRampSide = Mathf.Abs(Mathf.Abs(sampleX - RampCentreX) - RampHalfWidth);
                if (distanceFromRampSide < 0.06f) continue;
                bool wallExpected = Mathf.Abs(sampleX - RampCentreX) > RampHalfWidth;
                bool wallFound = false;
                foreach (Vector2 span in southEdgeQuadSpans)
                    if (sampleX >= span.x && sampleX <= span.y) wallFound = true;
                Assert.AreEqual(wallExpected, wallFound, "south edge at x = " + sampleX.ToString("F2"));
            }
        }

        [Test]
        public void GroundIsWatertight()
        {
            Vector3[] vertices = tileMesh.vertices;
            int[] groundIndices = tileMesh.GetIndices(0);
            float projectedAreaSquareMetres = 0f;
            for (int indexOffset = 0; indexOffset + 2 < groundIndices.Length; indexOffset += 3)
            {
                Vector3 cornerA = vertices[groundIndices[indexOffset]];
                Vector3 cornerB = vertices[groundIndices[indexOffset + 1]];
                Vector3 cornerC = vertices[groundIndices[indexOffset + 2]];
                float signedArea = ((cornerB.x - cornerA.x) * (cornerC.z - cornerA.z) - (cornerB.z - cornerA.z) * (cornerC.x - cornerA.x)) * 0.5f;
                // Winding is clockwise seen from above for an upward normal in Unity, so upward triangles have negative signed area.
                Assert.LessOrEqual(signedArea, 1e-6f, "downward-facing ground triangle");
                projectedAreaSquareMetres += Mathf.Abs(signedArea);
            }
            // Each crack-catcher quad is exactly 1 m^2 projected (two 0.5 m^2 triangles).
            projectedAreaSquareMetres -= crackCatcherTriangleCount * 0.5f;
            Assert.AreEqual(100f * 100f, projectedAreaSquareMetres, 0.05f);
        }
    }
}
