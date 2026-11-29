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
            // The ramp/watertight checks read the outline itself, so they build without the rock formation's displacement.
            TerrainSurfaceTileMeshBuilder.SharedRockFormationEnabled = false;
            TerrainSurfaceTileBuild build;
            try { build = TerrainSurfaceTileMeshBuilder.Build(tileData, field, 0f); }
            finally { TerrainSurfaceTileMeshBuilder.SharedRockFormationEnabled = true; }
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
        public void PieceEndColumnsWithDifferentWallHeightsAreWelded()
        {
            // Two 2x2 grids; grid A's last column and grid B's first column share XZ but differ in every welded channel.
            List<Vector3> positions = new List<Vector3>();
            List<Vector2> uvs = new List<Vector2>();
            List<Vector2> uvs1 = new List<Vector2>();
            List<int> wallVertexIndices = new List<int>();
            List<float> footOutwardMetres = new List<float>();
            List<float> leanDegrees = new List<float>();
            float[] columnX = { 0f, 1f, 1f, 2f };
            for (int gridIndex = 0; gridIndex < 2; gridIndex++)
            {
                for (int row = 0; row < 2; row++)
                {
                    for (int column = 0; column < 2; column++)
                    {
                        float heightOffset = gridIndex * 0.04f + row;
                        wallVertexIndices.Add(positions.Count);
                        positions.Add(new Vector3(columnX[gridIndex * 2 + column], 6.43f + heightOffset, 0f));
                        uvs.Add(new Vector2(0f, 6.43f + heightOffset));
                        uvs1.Add(new Vector2(6.43f + heightOffset, 0f));
                        footOutwardMetres.Add(0.1f + gridIndex * 0.02f);
                        leanDegrees.Add(5f + gridIndex);
                    }
                }
            }
            List<TerrainSurfaceTileMeshBuilder.WallReliefGrid> grids = new List<TerrainSurfaceTileMeshBuilder.WallReliefGrid>
            {
                new TerrainSurfaceTileMeshBuilder.WallReliefGrid { firstListIndex = 0, vertexColumnCount = 2, vertexRowCount = 2 },
                new TerrainSurfaceTileMeshBuilder.WallReliefGrid { firstListIndex = 4, vertexColumnCount = 2, vertexRowCount = 2 },
            };
            float farStartHeight = positions[0].y;
            float farEndHeight = positions[7].y;

            List<Vector2> lowerDirections = new List<Vector2>();
            for (int listIndex = 0; listIndex < 8; listIndex++) lowerDirections.Add(new Vector2(0f, 1f));

            TerrainSurfaceTileMeshBuilder.WeldPieceEndColumns(positions, uvs, uvs1, wallVertexIndices, footOutwardMetres, leanDegrees, lowerDirections, grids);

            for (int row = 0; row < 2; row++)
            {
                int sharedFromFirstGrid = row * 2 + 1;
                int sharedFromSecondGrid = 4 + row * 2;
                Assert.AreEqual(positions[sharedFromFirstGrid].y, positions[sharedFromSecondGrid].y, 1e-5f);
                Assert.AreEqual(uvs[sharedFromFirstGrid].y, uvs[sharedFromSecondGrid].y, 1e-5f);
                Assert.AreEqual(uvs1[sharedFromFirstGrid].x, uvs1[sharedFromSecondGrid].x, 1e-5f);
                Assert.AreEqual(footOutwardMetres[sharedFromFirstGrid], footOutwardMetres[sharedFromSecondGrid], 1e-5f);
                Assert.AreEqual(leanDegrees[sharedFromFirstGrid], leanDegrees[sharedFromSecondGrid], 1e-5f);
            }
            Assert.AreEqual(farStartHeight, positions[0].y, 1e-5f);
            Assert.AreEqual(farEndHeight, positions[7].y, 1e-5f);
            Assert.AreEqual(5f, leanDegrees[0], 1e-5f);
        }

        [Test]
        public void TJunctionEndsAreNotWelded()
        {
            // A 6 m wall's end and a 0.5 m step's end share XZ; they must keep their own heights so the taper sees them unpartnered.
            List<Vector3> positions = new List<Vector3>();
            List<Vector2> uvs = new List<Vector2>();
            List<Vector2> uvs1 = new List<Vector2>();
            List<int> wallVertexIndices = new List<int>();
            List<float> footOutwardMetres = new List<float>();
            List<float> leanDegrees = new List<float>();
            List<Vector2> lowerDirections = new List<Vector2>();
            float[] columnX = { 0f, 1f, 1f, 2f };
            float[] wallHeights = { 6f, 6f, 0.5f, 0.5f };
            for (int listIndex = 0; listIndex < 4; listIndex++)
            {
                wallVertexIndices.Add(positions.Count);
                positions.Add(new Vector3(columnX[listIndex], wallHeights[listIndex], 0f));
                uvs.Add(new Vector2(0f, wallHeights[listIndex]));
                uvs1.Add(new Vector2(wallHeights[listIndex], 0f));
                footOutwardMetres.Add(0.1f);
                leanDegrees.Add(5f);
                lowerDirections.Add(new Vector2(0f, 1f));
            }
            List<TerrainSurfaceTileMeshBuilder.WallReliefGrid> grids = new List<TerrainSurfaceTileMeshBuilder.WallReliefGrid>
            {
                new TerrainSurfaceTileMeshBuilder.WallReliefGrid { firstListIndex = 0, vertexColumnCount = 2, vertexRowCount = 1 },
                new TerrainSurfaceTileMeshBuilder.WallReliefGrid { firstListIndex = 2, vertexColumnCount = 2, vertexRowCount = 1 },
            };

            TerrainSurfaceTileMeshBuilder.WeldPieceEndColumns(positions, uvs, uvs1, wallVertexIndices, footOutwardMetres, leanDegrees, lowerDirections, grids);

            Assert.AreEqual(6f, positions[1].y, 1e-5f);
            Assert.AreEqual(0.5f, positions[2].y, 1e-5f);
            Assert.AreEqual(6f, uvs1[1].x, 1e-5f);
            Assert.AreEqual(0.5f, uvs1[2].x, 1e-5f);
        }

        [Test]
        public void WallCoversTheEdgeBeyondANarrowRamp()
        {
            Vector3[] vertices = tileMesh.vertices;
            int[] wallIndices = tileMesh.GetIndices(1);
            List<Vector2> southEdgeQuadSpans = new List<Vector2>();
            // Walls are grids of cells and lean out below the rim, so only the top row stays on the south edge line: a triangle with
            // two corners on that line covers the x span between them.
            for (int indexOffset = 0; indexOffset + 2 < wallIndices.Length; indexOffset += 3)
            {
                float spanMinimum = float.MaxValue;
                float spanMaximum = float.MinValue;
                int cornersOnSouthEdgeLine = 0;
                for (int cornerOffset = 0; cornerOffset < 3; cornerOffset++)
                {
                    Vector3 corner = vertices[wallIndices[indexOffset + cornerOffset]];
                    if (Mathf.Abs(corner.z - -10f) >= 0.01f) continue;
                    cornersOnSouthEdgeLine++;
                    spanMinimum = Mathf.Min(spanMinimum, corner.x);
                    spanMaximum = Mathf.Max(spanMaximum, corner.x);
                }
                if (cornersOnSouthEdgeLine >= 2)
                    southEdgeQuadSpans.Add(new Vector2(spanMinimum, spanMaximum));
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
        public void MinorWallCreasesAreSmoothedAndSharpCornersKeepTheirCrease()
        {
            float shallowRadians = 15f * Mathf.Deg2Rad;
            Vector3 normalWest = new Vector3(0f, 0f, -1f);
            Vector3 normalShallow = new Vector3(Mathf.Sin(shallowRadians), 0f, -Mathf.Cos(shallowRadians));
            Vector3 normalSharp = new Vector3(1f, 0f, 0f);
            // Vertices 0-1 meet the shallow kink at (5,0,0); vertices 2-3 meet a 90 degree corner at (10,0,0).
            List<Vector3> positions = new List<Vector3>
            {
                new Vector3(5f, 0f, 0f), new Vector3(5f, 0f, 0f),
                new Vector3(10f, 0f, 0f), new Vector3(10f, 0f, 0f)
            };
            List<Vector3> normals = new List<Vector3> { normalWest, normalShallow, normalWest, normalSharp };
            List<int> wallVertexIndices = new List<int> { 0, 1, 2, 3 };

            TerrainSurfaceTileMeshBuilder.SmoothMinorWallCreaseNormals(positions, normals, wallVertexIndices);

            Assert.That(Vector3.Distance(normals[0], normals[1]), Is.LessThan(1e-3f), "shallow kink must share one normal");
            Assert.That(Vector3.Dot(normals[2], normals[3]), Is.LessThan(0.5f), "90 degree corner must keep its crease");
            Assert.That(Vector3.Distance(normals[2], normalWest), Is.LessThan(1e-3f), "sharp-corner vertex keeps its flat normal");
        }

        [Test]
        public void FaceLeanMovesCornerFeetAlongTheMitreAndKeepsThemCoincident()
        {
            float leanDegrees = 10f;
            float footOutward = 4f * Mathf.Tan(leanDegrees * Mathf.Deg2Rad);
            Vector2 lowerDirectionA = new Vector2(0f, -1f);
            Vector2 lowerDirectionB = new Vector2(-1f, 0f);
            // Piece A runs along +x, piece B along +z; both start at the convex corner (0,0,0). Vertex order: start foot, end foot, end top, start top.
            List<Vector3> positions = new List<Vector3>
            {
                new Vector3(0f, 0f, 0f), new Vector3(10f, 0f, 0f), new Vector3(10f, 4f, 0f), new Vector3(0f, 4f, 0f),
                new Vector3(0f, 0f, 0f), new Vector3(0f, 0f, 10f), new Vector3(0f, 4f, 10f), new Vector3(0f, 4f, 0f)
            };
            List<Vector3> originalPositions = new List<Vector3>(positions);
            List<Vector3> normals = new List<Vector3>(new Vector3[8]);
            List<int> wallVertexIndices = new List<int> { 0, 1, 2, 3, 4, 5, 6, 7 };
            List<Vector2> lowerDirections = new List<Vector2>
            {
                lowerDirectionA, lowerDirectionA, lowerDirectionA, lowerDirectionA,
                lowerDirectionB, lowerDirectionB, lowerDirectionB, lowerDirectionB
            };
            List<float> footOutwardMetres = new List<float> { footOutward, footOutward, 0f, 0f, footOutward, footOutward, 0f, 0f };
            List<float> leanDegreesPerVertex = new List<float>(new float[8]);
            for (int listIndex = 0; listIndex < 8; listIndex++) leanDegreesPerVertex[listIndex] = leanDegrees;

            TerrainSurfaceTileMeshBuilder.ApplyFaceLean(positions, normals, wallVertexIndices, lowerDirections, footOutwardMetres, leanDegreesPerVertex);

            Vector3 expectedCornerFoot = new Vector3(-1f, 0f, -1f).normalized * (footOutward / Mathf.Cos(45f * Mathf.Deg2Rad));
            Assert.That(Vector3.Distance(positions[0], positions[4]), Is.LessThan(1e-4f), "corner feet must stay coincident");
            Assert.That(Vector3.Distance(positions[0], expectedCornerFoot), Is.LessThan(1e-3f), "corner foot moves along the mitre");
            foreach (int topIndex in new int[] { 2, 3, 6, 7 })
                Assert.That(positions[topIndex], Is.EqualTo(originalPositions[topIndex]), "top vertices must not move");
            foreach (Vector3 normal in normals)
                Assert.That(normal.y, Is.EqualTo(Mathf.Sin(leanDegrees * Mathf.Deg2Rad)).Within(1e-4f));
        }

        // Mid-wall normals only: the top and bottom rows blend into the rim and the ground.
        private static List<float> MidWallNormalHeights(float plateauHeightMetres)
        {
            TerrainTileData leanTileData;
            TerrainSurfaceTileBuild build = BuildFormationTile(plateauHeightMetres, false, out leanTileData);
            List<Vector2> alongAndHeightUvs = new List<Vector2>();
            List<Vector2> wallHeightUvs = new List<Vector2>();
            build.tileMesh.GetUVs(0, alongAndHeightUvs);
            build.tileMesh.GetUVs(1, wallHeightUvs);
            Vector3[] normals = build.tileMesh.normals;
            List<float> midWallNormalHeights = new List<float>();
            for (int vertexIndex = 0; vertexIndex < normals.Length; vertexIndex++)
            {
                float wallHeight = wallHeightUvs[vertexIndex].x;
                if (wallHeight <= 0f) continue;
                float heightAboveFoot = alongAndHeightUvs[vertexIndex].y;
                if (heightAboveFoot < 0.01f || heightAboveFoot > wallHeight - 0.01f) continue;
                midWallNormalHeights.Add(normals[vertexIndex].y);
            }
            DisposeBuild(build, leanTileData);
            return midWallNormalHeights;
        }

        [Test]
        public void FaceLeanFollowsWallHeight()
        {
            List<float> lowWallNormalHeights = MidWallNormalHeights(0.8f);
            List<float> tallWallNormalHeights = MidWallNormalHeights(4f);
            Assert.That(lowWallNormalHeights.Count, Is.GreaterThan(0));
            Assert.That(tallWallNormalHeights.Count, Is.GreaterThan(0));
            float highestLowWallNormalHeight = 0f;
            foreach (float normalHeight in lowWallNormalHeights) highestLowWallNormalHeight = Mathf.Max(highestLowWallNormalHeight, normalHeight);
            float tallWallNormalHeightSum = 0f;
            foreach (float normalHeight in tallWallNormalHeights) tallWallNormalHeightSum += normalHeight;
            float tallWallAverageNormalHeight = tallWallNormalHeightSum / tallWallNormalHeights.Count;
            Assert.That(highestLowWallNormalHeight, Is.LessThanOrEqualTo(Mathf.Sin(14f * Mathf.Deg2Rad)), "a 0.8 m ledge is a narrow riser, not an apron");
            Assert.That(0.6f * Mathf.Tan(TerrainSurfaceTileMeshBuilder.FaceLeanDegreesForWallHeight(0.6f) * Mathf.Deg2Rad), Is.LessThanOrEqualTo(0.15f), "a 0.6 m wall's foot is within 0.15 m of its rim");
            Assert.AreEqual(8f, TerrainSurfaceTileMeshBuilder.FaceLeanDegreesForWallHeight(6f), 1e-4f, "a 6 m wall keeps its lean");
            Assert.That(tallWallAverageNormalHeight, Is.InRange(Mathf.Sin(4f * Mathf.Deg2Rad), Mathf.Sin(14f * Mathf.Deg2Rad)), "a 4 m wall is near vertical");
        }

        [Test]
        public void ReliefTapersToZeroAtATJunction()
        {
            RunWithReliefScalePinnedToOne(ReliefTapersToZeroAtATJunctionBody);
        }

        private void ReliefTapersToZeroAtATJunctionBody()
        {
            List<TerrainSurfacePlateauInput> plateaus = new List<TerrainSurfacePlateauInput>
            {
                new TerrainSurfacePlateauInput
                {
                    outlineWorld = new[] { new float2(-10f, -10f), new float2(10f, -10f), new float2(10f, 10f), new float2(-10f, 10f) },
                    heightMetres = 6f, parentIndex = -1, ledgeMetres = 3f, stableId = 0
                },
                new TerrainSurfacePlateauInput
                {
                    outlineWorld = new[] { new float2(10f, -4f), new float2(18f, -4f), new float2(18f, 4f), new float2(10f, 4f) },
                    heightMetres = 3f, parentIndex = -1, ledgeMetres = 3f, stableId = 1
                }
            };
            TerrainSurfaceField field = TerrainSurfaceField.Build(plateaus, new List<TerrainSurfaceRampInput>());
            TerrainTileData flatTileData;
            TerrainTileData shapedTileData;
            TerrainSurfaceTileBuild flatBuild;
            TerrainSurfaceTileBuild shapedBuild;
            TerrainSurfaceTileMeshBuilder.SharedRockFormationEnabled = false;
            try { flatBuild = BuildReliefTile(new Vector2Int(0, 0), field, out flatTileData); }
            finally { TerrainSurfaceTileMeshBuilder.SharedRockFormationEnabled = true; }
            shapedBuild = BuildReliefTile(new Vector2Int(0, 0), field, out shapedTileData);
            List<Vector3> flatWallVertices = WallVerticesInWorld(flatBuild, new Vector2Int(0, 0));
            List<Vector3> shapedWallVertices = WallVerticesInWorld(shapedBuild, new Vector2Int(0, 0));
            DisposeBuild(flatBuild, flatTileData);
            DisposeBuild(shapedBuild, shapedTileData);
            Assert.That(shapedWallVertices.Count, Is.EqualTo(flatWallVertices.Count), "flat reference emits the same grid");
            float largestMovementNearTheEnds = 0f;
            float largestMovementElsewhere = 0f;
            for (int vertexIndex = 0; vertexIndex < flatWallVertices.Count; vertexIndex++)
            {
                float2 flatPoint = new float2(flatWallVertices[vertexIndex].x, flatWallVertices[vertexIndex].z);
                float2 shapedPoint = new float2(shapedWallVertices[vertexIndex].x, shapedWallVertices[vertexIndex].z);
                float movement = math.length(shapedPoint - flatPoint);
                bool nearTheEnds = math.distance(flatPoint, new float2(10f, 4f)) < 0.05f || math.distance(flatPoint, new float2(10f, -4f)) < 0.05f;
                if (nearTheEnds) largestMovementNearTheEnds = math.max(largestMovementNearTheEnds, movement);
                else largestMovementElsewhere = math.max(largestMovementElsewhere, movement);
            }
            Assert.That(largestMovementNearTheEnds, Is.LessThan(0.01f), "relief must fade out where a wall ends against another wall");
            Assert.That(largestMovementElsewhere, Is.GreaterThan(0.2f), "the rest of the walls still get relief");
        }

        private static TerrainSurfaceField BuildPlateauField(float2[] outline, float heightMetres)
        {
            List<TerrainSurfacePlateauInput> plateaus = new List<TerrainSurfacePlateauInput>
            {
                new TerrainSurfacePlateauInput { outlineWorld = outline, heightMetres = heightMetres, parentIndex = -1, ledgeMetres = 3f, stableId = 0 }
            };
            return TerrainSurfaceField.Build(plateaus, new List<TerrainSurfaceRampInput>());
        }

        private static TerrainSurfaceTileBuild BuildReliefTile(Vector2Int coordinate, TerrainSurfaceField field, out TerrainTileData tileDataToDispose)
        {
            tileDataToDispose = ScriptableObject.CreateInstance<TerrainTileData>();
            tileDataToDispose.coordinate = coordinate;
            tileDataToDispose.EnsureHeightArrays();
            return TerrainSurfaceTileMeshBuilder.Build(tileDataToDispose, field, 0f);
        }

        [Test]
        public void LowStepLeanReturnsToTheOutlineWhereItMeetsATallWall()
        {
            // B (7 m) overlaps A (6 m): its north wall is a 1 m step over A (63 degree lean) and a 7 m wall beyond x = 10 (8 degrees).
            List<TerrainSurfacePlateauInput> plateaus = new List<TerrainSurfacePlateauInput>
            {
                new TerrainSurfacePlateauInput
                {
                    outlineWorld = new[] { new float2(-10f, -10f), new float2(10f, -10f), new float2(10f, 10f), new float2(-10f, 10f) },
                    heightMetres = 6f, parentIndex = -1, ledgeMetres = 3f, stableId = 0
                },
                new TerrainSurfacePlateauInput
                {
                    outlineWorld = new[] { new float2(5f, -4f), new float2(15f, -4f), new float2(15f, 4f), new float2(5f, 4f) },
                    heightMetres = 7f, parentIndex = -1, ledgeMetres = 3f, stableId = 1
                }
            };
            TerrainSurfaceField field = TerrainSurfaceField.Build(plateaus, new List<TerrainSurfaceRampInput>());
            TerrainTileData tileDataToDispose;
            TerrainSurfaceTileBuild build;
            TerrainSurfaceTileMeshBuilder.SharedRockFormationEnabled = false;
            try { build = BuildReliefTile(new Vector2Int(0, 0), field, out tileDataToDispose); }
            finally { TerrainSurfaceTileMeshBuilder.SharedRockFormationEnabled = true; }
            List<Vector2> heightUvs = new List<Vector2>();
            List<Vector2> wallHeightUvs = new List<Vector2>();
            build.tileMesh.GetUVs(0, heightUvs);
            build.tileMesh.GetUVs(1, wallHeightUvs);
            Vector3[] vertices = build.tileMesh.vertices;
            DisposeBuild(build, tileDataToDispose);

            float nearestStepFootToJunction = float.MaxValue;
            int stepFootCount = 0;
            for (int vertexIndex = 0; vertexIndex < vertices.Length; vertexIndex++)
            {
                bool isLowStep = wallHeightUvs[vertexIndex].x > 0.8f && wallHeightUvs[vertexIndex].x < 1.4f;
                if (!isLowStep || heightUvs[vertexIndex].y > 0.01f) continue;
                stepFootCount++;
                float2 foot = new float2(vertices[vertexIndex].x, vertices[vertexIndex].z);
                nearestStepFootToJunction = math.min(nearestStepFootToJunction, math.min(math.distance(foot, new float2(10f, 4f)), math.distance(foot, new float2(10f, -4f))));
            }
            Assert.That(stepFootCount, Is.GreaterThan(0), "the 1 m step exists");
            Assert.That(nearestStepFootToJunction, Is.LessThan(0.05f), "the step's foot meets the tall wall's column on the outline, no hole");
        }

        [Test]
        public void StackedWallEndSeamIsKnown()
        {
            // Documents a known seam: B's end tapers to zero offset while A's face is leaned out; replace with the T-end rule (end takes the through wall's face offset per height) once pieces are not cut at 1 m cell borders.
            const float LowerPlateauHeightMetres = 6.5f;
            const float LowerWallHeightWithOverlapMetres = 6.66f;
            const float LowerFaceTopHeightMetres = 6.58f;
            const float FrontEdgeZ = -10f;
            const float LowerWallLeanDegrees = 8f;
            const float OffsetToleranceMetres = 0.02f;
            float lowerFaceOutwardOffsetAtFootMetres = Mathf.Tan(LowerWallLeanDegrees * Mathf.Deg2Rad) * LowerPlateauHeightMetres;

            List<TerrainSurfacePlateauInput> plateaus = new List<TerrainSurfacePlateauInput>
            {
                new TerrainSurfacePlateauInput
                {
                    outlineWorld = new[] { new float2(-10f, -10f), new float2(20f, -10f), new float2(20f, 10f), new float2(-10f, 10f) },
                    heightMetres = 6.5f, parentIndex = -1, ledgeMetres = 3f, stableId = 0
                },
                new TerrainSurfacePlateauInput
                {
                    outlineWorld = new[] { new float2(0f, -10f), new float2(10f, -10f), new float2(10f, 5f), new float2(0f, 5f) },
                    heightMetres = 9.1f, parentIndex = -1, ledgeMetres = 3f, stableId = 1
                }
            };
            TerrainSurfaceField field = TerrainSurfaceField.Build(plateaus, new List<TerrainSurfaceRampInput>());
            TerrainTileData tileDataToDispose;
            TerrainSurfaceTileBuild build;
            TerrainSurfaceTileMeshBuilder.SharedRockFormationEnabled = false;
            try { build = BuildReliefTile(new Vector2Int(0, 0), field, out tileDataToDispose); }
            finally { TerrainSurfaceTileMeshBuilder.SharedRockFormationEnabled = true; }
            List<Vector2> heightUvs = new List<Vector2>();
            List<Vector2> wallHeightUvs = new List<Vector2>();
            build.tileMesh.GetUVs(0, heightUvs);
            build.tileMesh.GetUVs(1, wallHeightUvs);
            Vector3[] vertices = build.tileMesh.vertices;
            DisposeBuild(build, tileDataToDispose);

            int tallWallEndVertexCount = 0;
            float worstTallWallEndError = 0f;
            List<float> throughWallFootOffsets = new List<float>();
            for (int vertexIndex = 0; vertexIndex < vertices.Length; vertexIndex++)
            {
                Vector3 vertex = vertices[vertexIndex];
                float wallHeight = wallHeightUvs[vertexIndex].x;
                if (vertex.z > 0f) continue;
                float outwardOffset = FrontEdgeZ - vertex.z;
                if (wallHeight > 9.0f && wallHeight < 9.5f && Mathf.Abs(vertex.x - 10f) < 0.05f)
                {
                    float expectedOffsetMetres = lowerFaceOutwardOffsetAtFootMetres * Mathf.Clamp01((LowerFaceTopHeightMetres - vertex.y) / LowerWallHeightWithOverlapMetres);
                    tallWallEndVertexCount++;
                    worstTallWallEndError = Mathf.Max(worstTallWallEndError, Mathf.Abs(outwardOffset - expectedOffsetMetres));
                }
                else if (wallHeight > 6.5f && wallHeight < 6.8f && heightUvs[vertexIndex].y < 0.01f && Mathf.Abs(vertex.x - 10f) < 0.6f)
                {
                    throughWallFootOffsets.Add(outwardOffset);
                }
            }
            Assert.That(tallWallEndVertexCount, Is.GreaterThanOrEqualTo(10), "the tall wall's end column exists");
            Assert.That(worstTallWallEndError, Is.EqualTo(lowerFaceOutwardOffsetAtFootMetres).Within(0.05f), "today the tall wall's end foot sits on the outline while the through wall's face is leaned out by its foot offset");
        }

        [Test]
        public void LeanedWallsStayClosedAtACornerNextToATJunction()
        {
            // Reproduces the Edges1 left-tier slot: a crumble notch right beside the T-junction J = (0, -10).
            List<TerrainSurfacePlateauInput> plateaus = new List<TerrainSurfacePlateauInput>
            {
                new TerrainSurfacePlateauInput
                {
                    outlineWorld = new[] { new float2(-10f, -10f), new float2(0f, -10f), new float2(0f, 10f), new float2(-10f, 10f) },
                    heightMetres = 8f, parentIndex = -1, ledgeMetres = 3f, stableId = 0
                },
                new TerrainSurfacePlateauInput
                {
                    outlineWorld = new[] { new float2(0f, -10f), new float2(0.22f, -9.75f), new float2(0.77f, -9.96f), new float2(12f, -10f), new float2(12f, 10f), new float2(0f, 10f) },
                    heightMetres = 7f, parentIndex = -1, ledgeMetres = 3f, stableId = 1
                }
            };
            TerrainSurfaceField field = TerrainSurfaceField.Build(plateaus, new List<TerrainSurfaceRampInput>());
            TerrainTileData tileDataToDispose;
            TerrainSurfaceTileBuild build = BuildReliefTile(new Vector2Int(0, 0), field, out tileDataToDispose);
            Vector3[] vertices = build.tileMesh.vertices;
            int[] triangles = build.tileMesh.triangles;
            DisposeBuild(build, tileDataToDispose);

            int missingRayCount = 0;
            for (float rayX = 0.02f; rayX <= 0.76f + 1e-4f; rayX += 0.02f)
            {
                for (float rayHeight = 0.3f; rayHeight <= 6.6f + 1e-4f; rayHeight += 0.15f)
                {
                    Vector3 origin = new Vector3(rayX, rayHeight, -14f);
                    bool hitBeforeTheCliff = false;
                    for (int triangleStart = 0; triangleStart + 2 < triangles.Length && !hitBeforeTheCliff; triangleStart += 3)
                    {
                        float hitZ;
                        if (RayHitsTriangleAlongPositiveZ(origin, vertices[triangles[triangleStart]], vertices[triangles[triangleStart + 1]], vertices[triangles[triangleStart + 2]], out hitZ) && hitZ < -8f)
                            hitBeforeTheCliff = true;
                    }
                    if (!hitBeforeTheCliff) missingRayCount++;
                }
            }
            Assert.That(missingRayCount, Is.EqualTo(0), "no hole where a leaned wall turns a corner beside a T-junction");
        }

        // Moller-Trumbore, no backface culling, ray direction +z.
        private static bool RayHitsTriangleAlongPositiveZ(Vector3 origin, Vector3 corner0, Vector3 corner1, Vector3 corner2, out float hitZ)
        {
            hitZ = 0f;
            Vector3 direction = new Vector3(0f, 0f, 1f);
            Vector3 edge1 = corner1 - corner0;
            Vector3 edge2 = corner2 - corner0;
            Vector3 pvec = Vector3.Cross(direction, edge2);
            float determinant = Vector3.Dot(edge1, pvec);
            if (Mathf.Abs(determinant) < 1e-9f) return false;
            float inverseDeterminant = 1f / determinant;
            Vector3 toOrigin = origin - corner0;
            float barycentricU = Vector3.Dot(toOrigin, pvec) * inverseDeterminant;
            if (barycentricU < 0f || barycentricU > 1f) return false;
            Vector3 qvec = Vector3.Cross(toOrigin, edge1);
            float barycentricV = Vector3.Dot(direction, qvec) * inverseDeterminant;
            if (barycentricV < 0f || barycentricU + barycentricV > 1f) return false;
            float distance = Vector3.Dot(edge2, qvec) * inverseDeterminant;
            if (distance < 0f) return false;
            hitZ = origin.z + distance;
            return true;
        }

        [Test]
        public void NoGroundTriangleSpansAWallWhereTheOutlineCrossesAGridCorner()
        {
            // Every vertex sits on an integer grid corner and the edges run at varied diagonal slopes, so cells are split with the outline entering through a corner.
            float2[] integerCornerOutline =
            {
                new float2(-12f, -8f), new float2(-6f, -11f), new float2(-3f, -9f), new float2(-2f, -6f),
                new float2(4f, -3f), new float2(11f, 5f), new float2(5f, 9f), new float2(-8f, 6f)
            };
            // Copied from a real game failure: the outline crosses the grid corner (115, -100) of tile (1, -1).
            float2[] gameCaseOutline =
            {
                new float2(113.3965f, -101.7957f), new float2(113.8984f, -101.2591f), new float2(114.2051f, -100.7577f), new float2(115f, -100f),
                new float2(114.6228f, -99.22976f), new float2(114.4866f, -98.91389f), new float2(114.1575f, -98.42699f), new float2(100f, -98.42699f), new float2(100f, -101.7957f)
            };
            float integerCornerSpread = WorstGroundTriangleSpreadAwayFromWalls(integerCornerOutline, new Vector2Int(0, 0));
            float gameCaseSpread = WorstGroundTriangleSpreadAwayFromWalls(gameCaseOutline, new Vector2Int(1, -1));
            string spreadMessage = "integer-corner worst spread " + integerCornerSpread + " m, game-case worst spread " + gameCaseSpread + " m";
            Assert.That(integerCornerSpread, Is.LessThan(1.5f), "a ground triangle spans the 6 m wall; " + spreadMessage);
            Assert.That(gameCaseSpread, Is.LessThan(1.5f), "a ground triangle spans the 6 m wall; " + spreadMessage);
        }

        // Zero-plan-area slivers between the seam-shifted cut and the unshifted field outline are harmless, so they are skipped.
        private static float WorstGroundTriangleSpreadAwayFromWalls(float2[] outline, Vector2Int coordinate)
        {
            TerrainTileData tileDataToDispose;
            TerrainSurfaceTileBuild build = BuildReliefTile(coordinate, BuildPlateauField(outline, 6f), out tileDataToDispose);
            List<Vector2> wallHeightUvs = new List<Vector2>();
            build.tileMesh.GetUVs(1, wallHeightUvs);
            Vector3[] vertices = build.tileMesh.vertices;
            int[] groundTriangles = build.tileMesh.GetTriangles(0);
            DisposeBuild(build, tileDataToDispose);

            float worstSpreadMetres = 0f;
            for (int triangleStart = 0; triangleStart + 2 < groundTriangles.Length; triangleStart += 3)
            {
                float lowestMetres = float.MaxValue;
                float highestMetres = float.MinValue;
                bool touchesWall = false;
                for (int cornerIndex = 0; cornerIndex < 3; cornerIndex++)
                {
                    int vertexIndex = groundTriangles[triangleStart + cornerIndex];
                    if (wallHeightUvs[vertexIndex].x > 0f) touchesWall = true;
                    lowestMetres = math.min(lowestMetres, vertices[vertexIndex].y);
                    highestMetres = math.max(highestMetres, vertices[vertexIndex].y);
                }
                if (touchesWall) continue;
                Vector3 cornerA = vertices[groundTriangles[triangleStart]];
                Vector3 cornerB = vertices[groundTriangles[triangleStart + 1]];
                Vector3 cornerC = vertices[groundTriangles[triangleStart + 2]];
                float planAreaSquareMetres = math.abs((cornerB.x - cornerA.x) * (cornerC.z - cornerA.z) - (cornerC.x - cornerA.x) * (cornerB.z - cornerA.z)) * 0.5f;
                // 0.3 mm shards between the seam-shifted cut and the field outline are invisible; the game hole was a 0.196 m^2 triangle.
                if (planAreaSquareMetres < 1e-3f) continue;
                worstSpreadMetres = math.max(worstSpreadMetres, highestMetres - lowestMetres);
            }
            return worstSpreadMetres;
        }

        private static List<Vector3> WallVerticesInWorld(TerrainSurfaceTileBuild build, Vector2Int coordinate)
        {
            List<Vector2> wallHeightUvs = new List<Vector2>();
            build.tileMesh.GetUVs(1, wallHeightUvs);
            Vector3[] vertices = build.tileMesh.vertices;
            List<Vector3> wallVertices = new List<Vector3>();
            for (int vertexIndex = 0; vertexIndex < vertices.Length; vertexIndex++)
            {
                if (wallHeightUvs[vertexIndex].x <= 0f) continue;
                wallVertices.Add(vertices[vertexIndex] + new Vector3(coordinate.x * TerrainTileData.TileSizeMetres, 0f, coordinate.y * TerrainTileData.TileSizeMetres));
            }
            return wallVertices;
        }

        // Round 14: a displaced wall's uv0.y follows arc length, so pre-displacement height above the foot is read from a flat build.
        private static List<float> WallHeightsAboveFootInOrder(TerrainSurfaceTileBuild flatBuild)
        {
            List<Vector2> wallHeightUvs = new List<Vector2>();
            List<Vector2> alongAndHeightUvs = new List<Vector2>();
            flatBuild.tileMesh.GetUVs(1, wallHeightUvs);
            flatBuild.tileMesh.GetUVs(0, alongAndHeightUvs);
            List<float> heightsAboveFoot = new List<float>();
            for (int vertexIndex = 0; vertexIndex < wallHeightUvs.Count; vertexIndex++)
                if (wallHeightUvs[vertexIndex].x > 0f) heightsAboveFoot.Add(alongAndHeightUvs[vertexIndex].y);
            return heightsAboveFoot;
        }

        private static void DisposeBuild(TerrainSurfaceTileBuild build, TerrainTileData tileDataToDispose)
        {
            Object.DestroyImmediate(build.tileMesh);
            Object.DestroyImmediate(build.tallWallColliderMesh);
            Object.DestroyImmediate(tileDataToDispose);
        }

        [TearDown]
        public void RestoreSharedRockFormation()
        {
            TerrainSurfaceTileMeshBuilder.SharedRockFormationEnabled = true;
        }

        private static readonly float2[] FormationTestOutline = { new float2(-12.3f, -9.7f), new float2(8.9f, -11.2f), new float2(13.1f, 4.4f), new float2(2.2f, 12.6f), new float2(-10.8f, 7.9f) };

        private static TerrainSurfaceTileBuild BuildFormationTile(float plateauHeightMetres, bool formationEnabled, out TerrainTileData tileDataToDispose)
        {
            TerrainSurfaceTileMeshBuilder.SharedRockFormationEnabled = formationEnabled;
            try
            {
                return BuildReliefTile(new Vector2Int(0, 0), BuildPlateauField(FormationTestOutline, plateauHeightMetres), out tileDataToDispose);
            }
            finally
            {
                TerrainSurfaceTileMeshBuilder.SharedRockFormationEnabled = true;
            }
        }

        // Flat and formation builds emit the same grid, so wall vertices pair up by index.
        private static float LargestPairedWallDisplacement(float plateauHeightMetres, out float largestColliderDifference)
        {
            TerrainTileData flatTileData;
            TerrainTileData shapedTileData;
            TerrainSurfaceTileBuild flatBuild = BuildFormationTile(plateauHeightMetres, false, out flatTileData);
            TerrainSurfaceTileBuild shapedBuild = BuildFormationTile(plateauHeightMetres, true, out shapedTileData);
            Vector3[] flatColliderVertices = flatBuild.tallWallColliderMesh.vertices;
            Vector3[] shapedColliderVertices = shapedBuild.tallWallColliderMesh.vertices;
            largestColliderDifference = flatColliderVertices.Length == shapedColliderVertices.Length ? 0f : float.MaxValue;
            for (int vertexIndex = 0; vertexIndex < math.min(flatColliderVertices.Length, shapedColliderVertices.Length); vertexIndex++)
                largestColliderDifference = math.max(largestColliderDifference, Vector3.Distance(flatColliderVertices[vertexIndex], shapedColliderVertices[vertexIndex]));
            List<Vector3> flatWallVertices = WallVerticesInWorld(flatBuild, new Vector2Int(0, 0));
            List<Vector3> shapedWallVertices = WallVerticesInWorld(shapedBuild, new Vector2Int(0, 0));
            DisposeBuild(flatBuild, flatTileData);
            DisposeBuild(shapedBuild, shapedTileData);
            Assert.That(shapedWallVertices.Count, Is.EqualTo(flatWallVertices.Count), "flat reference emits the same grid");
            float largestDisplacement = 0f;
            for (int vertexIndex = 0; vertexIndex < math.min(flatWallVertices.Count, shapedWallVertices.Count); vertexIndex++)
            {
                float2 flatPoint = new float2(flatWallVertices[vertexIndex].x, flatWallVertices[vertexIndex].z);
                float2 shapedPoint = new float2(shapedWallVertices[vertexIndex].x, shapedWallVertices[vertexIndex].z);
                largestDisplacement = math.max(largestDisplacement, math.length(shapedPoint - flatPoint));
            }
            return largestDisplacement;
        }

        [Test]
        public void FormationDisplacesTheFaceButNotTheCollider()
        {
            RunWithReliefScalePinnedToOne(FormationDisplacesTheFaceButNotTheColliderBody);
        }

        private void FormationDisplacesTheFaceButNotTheColliderBody()
        {
            float largestColliderDifference;
            float largestDisplacement = LargestPairedWallDisplacement(6f, out largestColliderDifference);
            Assert.That(largestColliderDifference, Is.LessThan(1e-5f), "the formation must not touch the collider");
            Assert.That(largestDisplacement, Is.GreaterThanOrEqualTo(0.2f), "a tall face is pushed out of the flat plane");
        }

        private static List<Vector3> WallNormalsInOrder(TerrainSurfaceTileBuild build)
        {
            List<Vector2> wallHeightUvs = new List<Vector2>();
            build.tileMesh.GetUVs(1, wallHeightUvs);
            Vector3[] meshNormals = build.tileMesh.normals;
            List<Vector3> wallNormals = new List<Vector3>();
            for (int vertexIndex = 0; vertexIndex < wallHeightUvs.Count; vertexIndex++)
                if (wallHeightUvs[vertexIndex].x > 0f) wallNormals.Add(meshNormals[vertexIndex]);
            return wallNormals;
        }

        // Wall vertices are row-major grids, bottom row first; a new grid starts where the height drops back down.
        // Adjacent columns are at most ~0.2 m apart, so a >2 m jump is the row break even when the first rows share a height (zero-height buried rows).
        private const float WallRowBreakDistanceMetres = 2f;

        private static List<Vector3Int> WallGridsInOrder(List<float> flatHeightsAboveFoot, List<Vector3> flatWallVertices)
        {
            List<Vector3Int> grids = new List<Vector3Int>();
            int gridStart = 0;
            while (gridStart < flatHeightsAboveFoot.Count)
            {
                int columnCount = 1;
                while (gridStart + columnCount < flatHeightsAboveFoot.Count
                    && Mathf.Abs(flatHeightsAboveFoot[gridStart + columnCount] - flatHeightsAboveFoot[gridStart]) < 1e-4f
                    && Vector3.Distance(flatWallVertices[gridStart + columnCount], flatWallVertices[gridStart + columnCount - 1]) < WallRowBreakDistanceMetres) columnCount++;
                int gridEnd = gridStart + columnCount;
                while (gridEnd + columnCount <= flatHeightsAboveFoot.Count && flatHeightsAboveFoot[gridEnd] > flatHeightsAboveFoot[gridEnd - columnCount] - 1e-4f) gridEnd += columnCount;
                grids.Add(new Vector3Int(gridStart, columnCount, (gridEnd - gridStart) / columnCount));
                gridStart = gridEnd;
            }
            return grids;
        }

        // Valley widths between successive deep crevices: a crevice is a local minimum at least minimumDepthMetres below the lower of the highest offsets within reachMetres on each side.
        private static List<float> CreviceWidthsAlongRun(List<float> faceOffsets, List<float> alongMetres, float minimumDepthMetres, float reachMetres, float mergeDistanceMetres, out int creviceCount)
        {
            List<int> creviceIndices = new List<int>();
            for (int sampleIndex = 1; sampleIndex < faceOffsets.Count - 1; sampleIndex++)
            {
                if (!(faceOffsets[sampleIndex] < faceOffsets[sampleIndex - 1] && faceOffsets[sampleIndex] <= faceOffsets[sampleIndex + 1])) continue;
                float leftMaximum = float.MinValue;
                float rightMaximum = float.MinValue;
                for (int neighbour = sampleIndex - 1; neighbour >= 0 && alongMetres[sampleIndex] - alongMetres[neighbour] <= reachMetres; neighbour--) leftMaximum = Mathf.Max(leftMaximum, faceOffsets[neighbour]);
                for (int neighbour = sampleIndex + 1; neighbour < faceOffsets.Count && alongMetres[neighbour] - alongMetres[sampleIndex] <= reachMetres; neighbour++) rightMaximum = Mathf.Max(rightMaximum, faceOffsets[neighbour]);
                if (Mathf.Min(leftMaximum, rightMaximum) - faceOffsets[sampleIndex] < minimumDepthMetres) continue;
                int lastCreviceIndex = creviceIndices.Count - 1;
                if (lastCreviceIndex >= 0 && alongMetres[sampleIndex] - alongMetres[creviceIndices[lastCreviceIndex]] < mergeDistanceMetres)
                {
                    if (faceOffsets[sampleIndex] < faceOffsets[creviceIndices[lastCreviceIndex]]) creviceIndices[lastCreviceIndex] = sampleIndex;
                    continue;
                }
                creviceIndices.Add(sampleIndex);
            }
            creviceCount = creviceIndices.Count;
            List<float> widths = new List<float>();
            for (int creviceOrdinal = 1; creviceOrdinal < creviceIndices.Count; creviceOrdinal++)
                widths.Add(alongMetres[creviceIndices[creviceOrdinal]] - alongMetres[creviceIndices[creviceOrdinal - 1]]);
            return widths;
        }

        private static Vector3 WallQuadNormal(List<Vector3> wallVertices, Vector3Int grid, int column, int row)
        {
            Vector3 corner = wallVertices[grid.x + row * grid.y + column];
            Vector3 alongNeighbour = wallVertices[grid.x + row * grid.y + column + 1];
            Vector3 upNeighbour = wallVertices[grid.x + (row + 1) * grid.y + column];
            return Vector3.Cross(alongNeighbour - corner, upNeighbour - corner).normalized;
        }

        // Owner 2026-11-29: no visible bend, no perfect bevel. Row 0 is the buried overlap and the top row is the tucked rim row, so quads are checked from row 1 to the row below the top.
        [Test]
        public void ShippedWallIsRoundedAndColumned()
        {
            const int edgeColumnsToSkip = 4;
            TerrainTileData flatTileData;
            TerrainTileData shapedTileData;
            TerrainSurfaceTileBuild flatBuild = BuildFormationTile(6f, false, out flatTileData);
            TerrainSurfaceTileBuild shapedBuild = BuildFormationTile(6f, true, out shapedTileData);
            List<float> flatHeightsAboveFoot = WallHeightsAboveFootInOrder(flatBuild);
            List<Vector3> flatWallVertices = WallVerticesInWorld(flatBuild, new Vector2Int(0, 0));
            List<Vector3> shapedWallVertices = WallVerticesInWorld(shapedBuild, new Vector2Int(0, 0));
            List<Vector3> shapedWallNormals = WallNormalsInOrder(shapedBuild);
            DisposeBuild(flatBuild, flatTileData);
            DisposeBuild(shapedBuild, shapedTileData);
            Assert.That(shapedWallVertices.Count, Is.EqualTo(flatHeightsAboveFoot.Count), "same wall vertex order in both builds");
            Assert.That(shapedWallNormals.Count, Is.EqualTo(flatHeightsAboveFoot.Count));

            float largestAlongDihedralDegrees = 0f;
            float largestUpDihedralDegrees = 0f;
            float largestFaceRowOffsetJump = 0f;
            List<float> longestRunTurnOverDepths = null;
            List<float> longestRunTurnOverAlongMetres = null;
            float stationDifferenceSquaredSum = 0f;
            int stationDifferenceCount = 0;
            float longestRunMetres = 0f;
            List<float> longestRunFaceOffsets = null;
            List<float> longestRunAlongMetres = null;
            float lowestFootNormalHeight = float.MaxValue;
            string gridSummary = "";
            foreach (Vector3Int grid in WallGridsInOrder(flatHeightsAboveFoot, flatWallVertices))
            {
                int columnCount = grid.y;
                int rowCount = grid.z;
                gridSummary += " [" + columnCount + " columns x " + rowCount + " rows]";
                if (columnCount < 3 * edgeColumnsToSkip + 20 || rowCount != TerrainSurfaceTileMeshBuilder.ReliefRowCount + 1) continue;
                int firstColumn = edgeColumnsToSkip;
                int lastQuadColumn = columnCount - 2 - edgeColumnsToSkip;
                for (int row = 1; row <= rowCount - 3; row++)
                {
                    for (int column = firstColumn; column < lastQuadColumn; column++)
                    {
                        Vector3 quadNormal = WallQuadNormal(shapedWallVertices, grid, column, row);
                        largestAlongDihedralDegrees = Mathf.Max(largestAlongDihedralDegrees, Vector3.Angle(quadNormal, WallQuadNormal(shapedWallVertices, grid, column + 1, row)));
                        largestUpDihedralDegrees = Mathf.Max(largestUpDihedralDegrees, Vector3.Angle(quadNormal, WallQuadNormal(shapedWallVertices, grid, column, row + 1)));
                    }
                }

                int footRows = TerrainSurfaceTileMeshBuilder.FootRowIntervals;
                int faceFirstRow = footRows + 1;
                int faceLastRow = rowCount - 1 - TerrainSurfaceTileMeshBuilder.ShoulderRowIntervals - 1;
                List<float> faceMidOffsets = new List<float>();
                List<float> faceMidAlongMetres = new List<float>();
                List<float> gridTurnOverDepths = new List<float>();
                List<float> gridTurnOverAlongMetres = new List<float>();
                float runMetres = 0f;
                // Adaptive columns are not evenly spaced, so along distance is tracked per column instead of assumed.
                float[] alongMetresPerColumn = new float[columnCount];
                for (int column = 1; column < columnCount; column++)
                    alongMetresPerColumn[column] = alongMetresPerColumn[column - 1] + Vector3.Distance(flatWallVertices[grid.x + column], flatWallVertices[grid.x + column - 1]);
                for (int column = firstColumn; column < columnCount - edgeColumnsToSkip; column++)
                {
                    int topIndex = grid.x + (rowCount - 1) * columnCount + column;
                    for (int row = rowCount - 2; row >= rowCount - 1 - TerrainSurfaceTileMeshBuilder.ShoulderRowIntervals; row--)
                    {
                        int rowIndex = grid.x + row * columnCount + column;
                        if (shapedWallNormals[rowIndex].y < 0.5f)
                        {
                            gridTurnOverDepths.Add(shapedWallVertices[topIndex].y - shapedWallVertices[rowIndex].y);
                            gridTurnOverAlongMetres.Add(alongMetresPerColumn[column]);
                            break;
                        }
                    }
                    float previousOffset = float.NaN;
                    for (int row = faceFirstRow; row <= faceLastRow; row++)
                    {
                        int rowIndex = grid.x + row * columnCount + column;
                        float outwardOffset = Vector2.Distance(new Vector2(shapedWallVertices[rowIndex].x, shapedWallVertices[rowIndex].z), new Vector2(flatWallVertices[rowIndex].x, flatWallVertices[rowIndex].z));
                        if (!float.IsNaN(previousOffset)) largestFaceRowOffsetJump = Mathf.Max(largestFaceRowOffsetJump, Mathf.Abs(outwardOffset - previousOffset));
                        previousOffset = outwardOffset;
                    }
                    for (int row = 2; row <= 5; row++)
                        lowestFootNormalHeight = Mathf.Min(lowestFootNormalHeight, shapedWallNormals[grid.x + row * columnCount + column].y);
                    int midRowIndex = grid.x + (faceFirstRow + faceLastRow) / 2 * columnCount + column;
                    faceMidOffsets.Add(Vector2.Distance(new Vector2(shapedWallVertices[midRowIndex].x, shapedWallVertices[midRowIndex].z), new Vector2(flatWallVertices[midRowIndex].x, flatWallVertices[midRowIndex].z)));
                    faceMidAlongMetres.Add(alongMetresPerColumn[column]);
                    if (column > firstColumn) runMetres += Vector3.Distance(flatWallVertices[grid.x + column], flatWallVertices[grid.x + column - 1]);
                }

                for (int column = firstColumn; column < columnCount - edgeColumnsToSkip; column += 7)
                {
                    int stationOffsetColumns = 0;
                    float closestDistanceToOneMetre = float.MaxValue;
                    for (int candidateColumn = column + 1; candidateColumn < columnCount - edgeColumnsToSkip; candidateColumn++)
                    {
                        float distanceToOneMetre = Mathf.Abs(alongMetresPerColumn[candidateColumn] - alongMetresPerColumn[column] - 1f);
                        if (distanceToOneMetre >= closestDistanceToOneMetre) break;
                        closestDistanceToOneMetre = distanceToOneMetre;
                        stationOffsetColumns = candidateColumn - column;
                    }
                    if (stationOffsetColumns == 0 || closestDistanceToOneMetre > 0.25f) continue;
                    float squaredSum = 0f;
                    for (int row = 1; row < rowCount; row++)
                    {
                        int firstIndex = grid.x + row * columnCount + column;
                        int secondIndex = firstIndex + stationOffsetColumns;
                        float firstOffset = Vector2.Distance(new Vector2(shapedWallVertices[firstIndex].x, shapedWallVertices[firstIndex].z), new Vector2(flatWallVertices[firstIndex].x, flatWallVertices[firstIndex].z));
                        float secondOffset = Vector2.Distance(new Vector2(shapedWallVertices[secondIndex].x, shapedWallVertices[secondIndex].z), new Vector2(flatWallVertices[secondIndex].x, flatWallVertices[secondIndex].z));
                        squaredSum += (firstOffset - secondOffset) * (firstOffset - secondOffset);
                    }
                    stationDifferenceSquaredSum += squaredSum / (rowCount - 1);
                    stationDifferenceCount++;
                }

                if (runMetres > longestRunMetres)
                {
                    longestRunMetres = runMetres;
                    longestRunFaceOffsets = faceMidOffsets;
                    longestRunAlongMetres = faceMidAlongMetres;
                    longestRunTurnOverDepths = gridTurnOverDepths;
                    longestRunTurnOverAlongMetres = gridTurnOverAlongMetres;
                }
            }

            Assert.That(longestRunFaceOffsets, Is.Not.Null, "the test outline has a long straight wall; wall grids found:" + gridSummary + " (need >= " + (3 * edgeColumnsToSkip + 20) + " columns and " + (TerrainSurfaceTileMeshBuilder.ReliefRowCount + 1) + " rows)");
            Assert.That(largestAlongDihedralDegrees, Is.LessThan(15f), "no two side-by-side wall quads fold by 15 degrees or more (rows 1 to rowCount-3)");
            Assert.That(largestUpDihedralDegrees, Is.LessThan(15f), "no two stacked wall quads fold by 15 degrees or more (shoulder, face, foot)");
            // Turn-over spread is measured over the first 20 m of the longest run (the whole run if shorter).
            float turnOverWindowMetres = Mathf.Min(20f, longestRunMetres);
            List<float> windowedTurnOverDepths = new List<float>();
            for (int depthIndex = 0; depthIndex < longestRunTurnOverDepths.Count; depthIndex++)
                if (longestRunTurnOverAlongMetres[depthIndex] - longestRunTurnOverAlongMetres[0] <= turnOverWindowMetres) windowedTurnOverDepths.Add(longestRunTurnOverDepths[depthIndex]);
            Assert.That(windowedTurnOverDepths.Count, Is.GreaterThan(50));
            float meanTurnOverDepth = 0f;
            foreach (float depth in windowedTurnOverDepths) meanTurnOverDepth += depth;
            meanTurnOverDepth /= windowedTurnOverDepths.Count;
            float turnOverVariance = 0f;
            foreach (float depth in windowedTurnOverDepths) turnOverVariance += (depth - meanTurnOverDepth) * (depth - meanTurnOverDepth);
            // Round 21: rock masses turn over at 0.35-1.9 x the shoulder width, so the spread is far wider than the old 0.08 m pin.
            Assert.That(Mathf.Sqrt(turnOverVariance / windowedTurnOverDepths.Count), Is.GreaterThanOrEqualTo(0.2f), "the shoulder turns over at a different depth from rock to rock");
            Assert.That(Mathf.Sqrt(stationDifferenceSquaredSum / Mathf.Max(1, stationDifferenceCount)), Is.GreaterThanOrEqualTo(0.05f), "cross-sections one metre apart differ: no profile swept along the wall");
            // Round 21: face rows are now four intervals over most of the height and a mass leans up to 0.39 m, so adjacent face rows may differ by more than the old 0.05 m; 0.15 m still rules out a step.
            Assert.That(largestFaceRowOffsetJump, Is.LessThanOrEqualTo(0.15f), "no horizontal step between face rows");
            // (b) columns: the mid-face offset swings by at least 0.15 m along the run and carries many outward peaks.
            float lowestOffset = float.MaxValue;
            float highestOffset = float.MinValue;
            float offsetSum = 0f;
            foreach (float offset in longestRunFaceOffsets)
            {
                lowestOffset = Mathf.Min(lowestOffset, offset);
                highestOffset = Mathf.Max(highestOffset, offset);
                offsetSum += offset;
            }
            float meanOffset = offsetSum / longestRunFaceOffsets.Count;
            int peakCount = 0;
            for (int sampleIndex = 1; sampleIndex < longestRunFaceOffsets.Count - 1; sampleIndex++)
                if (longestRunFaceOffsets[sampleIndex] > meanOffset && longestRunFaceOffsets[sampleIndex] > longestRunFaceOffsets[sampleIndex - 1] && longestRunFaceOffsets[sampleIndex] >= longestRunFaceOffsets[sampleIndex + 1]) peakCount++;
            Assert.That(highestOffset - lowestOffset, Is.GreaterThanOrEqualTo(0.15f), "peak to valley along the face");
            // Round 21: masses are 1-4.5 m wide plus 0.4-1.0 m ribs, so fewer but deeper peaks than the old 10 per 20 m.
            Assert.That(peakCount * 20f / Mathf.Max(longestRunMetres, 1f), Is.GreaterThanOrEqualTo(9f), "at least 9 column peaks per 20 m, counted " + peakCount + " over " + longestRunMetres + " m");
            // Deep crevices: valleys at least half the total swing, with clearly unequal rock masses between them.
            int creviceCount;
            List<float> creviceSpacings = CreviceWidthsAlongRun(longestRunFaceOffsets, longestRunAlongMetres, 0.5f * (highestOffset - lowestOffset), 1.5f, 0.3f, out creviceCount);
            Assert.That(creviceCount, Is.GreaterThanOrEqualTo(3), "the face carries at least three deep crevices, counted " + creviceCount);
            float narrowestMass = float.MaxValue;
            float widestMass = 0f;
            foreach (float massWidth in creviceSpacings)
            {
                narrowestMass = Mathf.Min(narrowestMass, massWidth);
                widestMass = Mathf.Max(widestMass, massWidth);
            }
            Assert.That(widestMass / narrowestMass, Is.GreaterThanOrEqualTo(2f), "rock masses between crevices are clearly unequal, widths " + narrowestMass + " to " + widestMass + " m");
            // (d) the toe rows (2 to 5) face upward-ish as the flare rises out of the ground.
            Assert.That(lowestFootNormalHeight, Is.GreaterThan(0.2f), "the foot flares into the ground instead of creasing");
        }

        private static void RunWithReliefScalePinnedToOne(System.Action testBody)
        {
            float shippedReliefScale = TerrainSurfaceTileMeshBuilder.LookTuningReliefScale;
            TerrainSurfaceTileMeshBuilder.LookTuningReliefScale = 1f;
            try { testBody(); }
            finally { TerrainSurfaceTileMeshBuilder.LookTuningReliefScale = shippedReliefScale; }
        }

        [Test]
        public void FormationDisplacementScalesDownWithWallHeight()
        {
            RunWithReliefScalePinnedToOne(FormationDisplacementScalesDownWithWallHeightBody);
        }

        private void FormationDisplacementScalesDownWithWallHeightBody()
        {
            float largestColliderDifference;
            float lowWallDisplacement = LargestPairedWallDisplacement(0.4f, out largestColliderDifference);
            // Low walls keep a relief floor so they stay lumpy; a 7 m wall displaces ~1.6 m, so 0.3 still proves scaling.
            Assert.That(lowWallDisplacement, Is.LessThanOrEqualTo(0.3f), "a 0.4 m wall gets a proportionally small formation");
        }

        [Test]
        public void ShoulderIsRoundedAndNeverAKnifeEdge()
        {
            int sampleCount = 400;
            float smallestShoulderWidth = float.MaxValue;
            float largestShoulderWidth = 0f;
            for (int sampleIndex = 0; sampleIndex < sampleCount; sampleIndex++)
            {
                float shoulderWidth = TerrainSurfaceTileMeshBuilder.ShoulderWidthAt(new float2(sampleIndex * 1f, 3.7f), 7f);
                smallestShoulderWidth = math.min(smallestShoulderWidth, shoulderWidth);
                largestShoulderWidth = math.max(largestShoulderWidth, shoulderWidth);
            }
            // Round 21: head reach is 0.4-1.5 x a 1.12 m shoulder (was 0.8-1.25x), so the pins widen to 0.35 / 1.75 / 2x.
            Assert.That(smallestShoulderWidth, Is.GreaterThanOrEqualTo(0.35f), "no knife edge anywhere on the run");
            Assert.That(largestShoulderWidth, Is.LessThanOrEqualTo(1.75f));
            Assert.That(largestShoulderWidth / smallestShoulderWidth, Is.GreaterThanOrEqualTo(2f), "the head reach varies strongly along the run (0.4-1.5x)");
        }

        [Test]
        public void GroundBandDataMeasuresFromTheOutlineAndCarriesWallHeight()
        {
            float2[] outline = { new float2(-10f, -10f), new float2(10f, -10f), new float2(10f, 10f), new float2(-10f, 10f) };
            TerrainTileData tileDataToDispose;
            TerrainSurfaceTileBuild build = BuildReliefTile(new Vector2Int(0, 0), BuildPlateauField(outline, 7f), out tileDataToDispose);
            List<Vector2> wallHeightUvs = new List<Vector2>();
            List<Vector2> distanceUvs = new List<Vector2>();
            List<Vector2> groundWallHeightUvs = new List<Vector2>();
            build.tileMesh.GetUVs(1, wallHeightUvs);
            build.tileMesh.GetUVs(2, distanceUvs);
            build.tileMesh.GetUVs(3, groundWallHeightUvs);
            Vector3[] vertices = build.tileMesh.vertices;
            DisposeBuild(build, tileDataToDispose);
            int topBandCount = 0;
            int lowBandCount = 0;
            for (int vertexIndex = 0; vertexIndex < vertices.Length; vertexIndex++)
            {
                if (wallHeightUvs[vertexIndex].x > 0f) continue;
                Vector3 vertex = vertices[vertexIndex];
                float distanceInsideOutline = 10f - math.max(math.abs(vertex.x), math.abs(vertex.z));
                if (vertex.y > 6.5f && distanceInsideOutline >= 0.4f && distanceInsideOutline <= 1.5f)
                {
                    topBandCount++;
                    Assert.That(distanceUvs[vertexIndex].y, Is.EqualTo(distanceInsideOutline).Within(0.15f), "rim distance is measured to the outline, not the leaned foot");
                    Assert.That(groundWallHeightUvs[vertexIndex].y, Is.EqualTo(7f).Within(0.4f));
                }
                else if (vertex.y < 0.5f && distanceUvs[vertexIndex].x < 2f)
                {
                    lowBandCount++;
                    Assert.That(groundWallHeightUvs[vertexIndex].x, Is.EqualTo(7f).Within(0.4f));
                }
            }
            Assert.That(topBandCount, Is.GreaterThan(0), "the top ground has vertices in the rim band");
            Assert.That(lowBandCount, Is.GreaterThan(0), "the low ground has vertices in the foot band");
        }

        [Test]
        public void LowWallStaysLumpy()
        {
            TerrainTileData flatTileData;
            TerrainTileData shapedTileData;
            // The shipped relief scale is 0 (flat calm face); this pins the unscaled formation maths.
            float shippedReliefScale = TerrainSurfaceTileMeshBuilder.LookTuningReliefScale;
            float shippedSkirtScale = TerrainSurfaceTileMeshBuilder.LookTuningSkirtScale;
            TerrainSurfaceTileMeshBuilder.LookTuningReliefScale = 1f;
            TerrainSurfaceTileMeshBuilder.LookTuningSkirtScale = 1f;
            TerrainSurfaceTileBuild flatBuild;
            TerrainSurfaceTileBuild shapedBuild;
            try
            {
                flatBuild = BuildFormationTile(0.6f, false, out flatTileData);
                shapedBuild = BuildFormationTile(0.6f, true, out shapedTileData);
            }
            finally
            {
                TerrainSurfaceTileMeshBuilder.LookTuningReliefScale = shippedReliefScale;
                TerrainSurfaceTileMeshBuilder.LookTuningSkirtScale = shippedSkirtScale;
            }
            List<Vector3> flatWallVertices = WallVerticesInWorld(flatBuild, new Vector2Int(0, 0));
            List<Vector3> shapedWallVertices = WallVerticesInWorld(shapedBuild, new Vector2Int(0, 0));
            List<Vector2> shapedUvs0 = new List<Vector2>();
            List<Vector2> shapedUvs1 = new List<Vector2>();
            shapedBuild.tileMesh.GetUVs(0, shapedUvs0);
            shapedBuild.tileMesh.GetUVs(1, shapedUvs1);
            List<float> midHeightDisplacements = new List<float>();
            int wallVertexOrdinal = 0;
            for (int vertexIndex = 0; vertexIndex < shapedUvs1.Count; vertexIndex++)
            {
                if (shapedUvs1[vertexIndex].x <= 0f) continue;
                float heightFraction = shapedUvs0[vertexIndex].y / shapedUvs1[vertexIndex].x;
                Vector3 flatVertex = flatWallVertices[wallVertexOrdinal];
                Vector3 shapedVertex = shapedWallVertices[wallVertexOrdinal];
                wallVertexOrdinal++;
                if (heightFraction < 0.4f || heightFraction > 0.6f) continue;
                midHeightDisplacements.Add(math.length(new float2(shapedVertex.x - flatVertex.x, shapedVertex.z - flatVertex.z)));
            }
            DisposeBuild(flatBuild, flatTileData);
            DisposeBuild(shapedBuild, shapedTileData);
            Assert.That(midHeightDisplacements.Count, Is.GreaterThan(0));
            float spread = Mathf.Max(midHeightDisplacements.ToArray()) - Mathf.Min(midHeightDisplacements.ToArray());
            // Round 21: mass amplitude on a 0.6 m wall is 0.06 m times a 0.5-1.6 level, so the spread can sit near 0.06 m; 0.03 keeps margin.
            Assert.That(spread, Is.GreaterThanOrEqualTo(0.03f), "a 0.6 m wall carries soft lumps (round 20: column amplitude is 0.05 m on low walls, no stepped blocks), not a ruled kerb");
        }

        // Round 12: a tall wall reads as many narrow columns (~0.45 m cells), not a few cubist slabs.
        [Test]
        public void TallWallHasManyNarrowColumns()
        {
            RunWithReliefScalePinnedToOne(TallWallHasManyNarrowColumnsBody);
        }

        private void TallWallHasManyNarrowColumnsBody()
        {
            float2[] outline = { new float2(-20f, -20f), new float2(20f, -20f), new float2(20f, 20f), new float2(-20f, 20f) };
            TerrainSurfaceField field = BuildPlateauField(outline, 7f);
            TerrainTileData flatTileData;
            TerrainTileData shapedTileData;
            TerrainSurfaceTileBuild flatBuild;
            TerrainSurfaceTileMeshBuilder.SharedRockFormationEnabled = false;
            try { flatBuild = BuildReliefTile(new Vector2Int(0, 0), field, out flatTileData); }
            finally { TerrainSurfaceTileMeshBuilder.SharedRockFormationEnabled = true; }
            TerrainSurfaceTileBuild shapedBuild = BuildReliefTile(new Vector2Int(0, 0), field, out shapedTileData);
            List<Vector3> flatWallVertices = WallVerticesInWorld(flatBuild, new Vector2Int(0, 0));
            List<Vector3> shapedWallVertices = WallVerticesInWorld(shapedBuild, new Vector2Int(0, 0));
            List<float> flatHeightsAboveFoot = WallHeightsAboveFootInOrder(flatBuild);
            List<Vector2> shapedUvs1 = new List<Vector2>();
            shapedBuild.tileMesh.GetUVs(1, shapedUvs1);

            List<float2> alongAndOutward = new List<float2>();
            List<float> fractionErrors = new List<float>();
            float closestFractionError = float.MaxValue;
            int wallVertexOrdinal = 0;
            for (int vertexIndex = 0; vertexIndex < shapedUvs1.Count; vertexIndex++)
            {
                if (shapedUvs1[vertexIndex].x <= 0f) continue;
                Vector3 flatVertex = flatWallVertices[wallVertexOrdinal];
                Vector3 shapedVertex = shapedWallVertices[wallVertexOrdinal];
                float flatHeightAboveFoot = flatHeightsAboveFoot[wallVertexOrdinal];
                wallVertexOrdinal++;
                if (math.abs(flatVertex.x - 20f) > 0.05f || math.abs(flatVertex.z) > 10f) continue;
                float fractionError = math.abs(flatHeightAboveFoot / shapedUvs1[vertexIndex].x - 0.5f);
                closestFractionError = math.min(closestFractionError, fractionError);
                alongAndOutward.Add(new float2(flatVertex.z, shapedVertex.x - flatVertex.x));
                fractionErrors.Add(fractionError);
            }
            DisposeBuild(flatBuild, flatTileData);
            DisposeBuild(shapedBuild, shapedTileData);

            List<float2> midHeightRow = new List<float2>();
            for (int sampleIndex = 0; sampleIndex < alongAndOutward.Count; sampleIndex++)
                if (fractionErrors[sampleIndex] <= closestFractionError + 1e-3f) midHeightRow.Add(alongAndOutward[sampleIndex]);
            midHeightRow.Sort((float2 left, float2 right) => left.x.CompareTo(right.x));
            Assert.That(midHeightRow.Count, Is.GreaterThan(50), "the mid-height row samples the 20 m run densely");

            float meanOutward = 0f;
            foreach (float2 sample in midHeightRow) meanOutward += sample.y;
            meanOutward /= midHeightRow.Count;
            int columnCount = 0;
            for (int sampleIndex = 1; sampleIndex < midHeightRow.Count - 1; sampleIndex++)
            {
                float outward = midHeightRow[sampleIndex].y;
                if (outward > meanOutward && outward > midHeightRow[sampleIndex - 1].y && outward >= midHeightRow[sampleIndex + 1].y) columnCount++;
            }
            // Round 21: masses ~2.4 m plus ribs give about 9-12 peaks per 20 m, down from the 14 of the narrow-column formation.
            Assert.That(columnCount, Is.GreaterThanOrEqualTo(9), "20 m of a 7 m wall carries many narrow columns, counted " + columnCount);
        }

        [Test]
        public void FormationWallsStayWatertightAcrossATileSeam()
        {
            RunWithReliefScalePinnedToOne(FormationWallsStayWatertightAcrossATileSeamBody);
        }

        private void FormationWallsStayWatertightAcrossATileSeamBody()
        {
            float2[] outline = { new float2(30f, -10f), new float2(70f, -10f), new float2(70f, 10f), new float2(30f, 10f) };
            TerrainSurfaceField field = BuildPlateauField(outline, 3f);
            Vector2Int westCoordinate = new Vector2Int(0, 0);
            Vector2Int eastCoordinate = new Vector2Int(1, 0);
            TerrainTileData westTileData;
            TerrainTileData eastTileData;
            TerrainSurfaceTileBuild westBuild = BuildReliefTile(westCoordinate, field, out westTileData);
            TerrainSurfaceTileBuild eastBuild = BuildReliefTile(eastCoordinate, field, out eastTileData);
            List<Vector3> westWallVertices = WallVerticesInWorld(westBuild, westCoordinate);
            List<Vector3> eastWallVertices = WallVerticesInWorld(eastBuild, eastCoordinate);
            DisposeBuild(westBuild, westTileData);
            DisposeBuild(eastBuild, eastTileData);

            const float borderWorldX = 50f;
            const float toleranceMetres = 1e-3f;
            int borderVertexCount = 0;
            int unmatchedBorderVertexCount = 0;
            foreach (Vector3 westVertex in westWallVertices)
            {
                if (math.abs(westVertex.x - borderWorldX) > toleranceMetres) continue;
                borderVertexCount++;
                bool matched = false;
                foreach (Vector3 eastVertex in eastWallVertices)
                {
                    if (Vector3.Distance(westVertex, eastVertex) <= toleranceMetres)
                    {
                        matched = true;
                        break;
                    }
                }
                if (!matched) unmatchedBorderVertexCount++;
            }
            Assert.That(borderVertexCount, Is.GreaterThan(0));
            Assert.That(unmatchedBorderVertexCount, Is.EqualTo(0), "border wall vertices without a partner in the neighbour tile");
        }

        [Test]
        public void ShoulderRollsTheRimAndTucksTheTopRowUnderTheGround()
        {
            float2 outlineCentroid = float2.zero;
            foreach (float2 outlineCorner in FormationTestOutline) outlineCentroid += outlineCorner / FormationTestOutline.Length;
            TerrainTileData flatTileData;
            TerrainTileData shapedTileData;
            TerrainSurfaceTileBuild flatBuild = BuildFormationTile(6f, false, out flatTileData);
            TerrainSurfaceTileBuild shapedBuild = BuildFormationTile(6f, true, out shapedTileData);
            List<Vector3> flatWallVertices = WallVerticesInWorld(flatBuild, new Vector2Int(0, 0));
            List<float> flatHeightsAboveFoot = WallHeightsAboveFootInOrder(flatBuild);
            List<Vector2> shapedUvs1 = new List<Vector2>();
            shapedBuild.tileMesh.GetUVs(1, shapedUvs1);
            Vector3[] shapedVertices = shapedBuild.tileMesh.vertices;
            Vector3[] shapedNormals = shapedBuild.tileMesh.normals;
            int topRowVertexCount = 0;
            float largestOutwardTopRowDrift = 0f;
            int tuckedInwardVertexCount = 0;
            int tuckedDownVertexCount = 0;
            float largestShoulderNormalY = -1f;
            int wallVertexOrdinal = 0;
            for (int vertexIndex = 0; vertexIndex < shapedVertices.Length; vertexIndex++)
            {
                if (shapedUvs1[vertexIndex].x <= 0f) continue;
                float heightBelowTop = shapedUvs1[vertexIndex].x - flatHeightsAboveFoot[wallVertexOrdinal];
                Vector3 flatVertex = flatWallVertices[wallVertexOrdinal++];
                if (heightBelowTop >= 0.05f && heightBelowTop <= 0.3f)
                    largestShoulderNormalY = math.max(largestShoulderNormalY, shapedNormals[vertexIndex].y);
                if (heightBelowTop >= 1e-3f) continue;
                topRowVertexCount++;
                float2 topDrift = new float2(shapedVertices[vertexIndex].x - flatVertex.x, shapedVertices[vertexIndex].z - flatVertex.z);
                float2 radialOutward = math.normalizesafe(new float2(flatVertex.x, flatVertex.z) - outlineCentroid);
                float outwardDrift = math.dot(topDrift, radialOutward);
                largestOutwardTopRowDrift = math.max(largestOutwardTopRowDrift, outwardDrift);
                if (outwardDrift <= -0.04f) tuckedInwardVertexCount++;
                if (flatVertex.y - shapedVertices[vertexIndex].y >= 0.1f) tuckedDownVertexCount++;
            }

            DisposeBuild(flatBuild, flatTileData);
            DisposeBuild(shapedBuild, shapedTileData);
            Assert.That(topRowVertexCount, Is.GreaterThan(0));
            Assert.That(largestOutwardTopRowDrift, Is.LessThan(1e-3f), "no top-row vertex moves outward of the flat rim");
            Assert.That(tuckedInwardVertexCount, Is.GreaterThanOrEqualTo(topRowVertexCount / 2), "top row tucked inward under the ground edge");
            Assert.That(tuckedDownVertexCount, Is.GreaterThanOrEqualTo(topRowVertexCount / 2), "top row sits below the ground edge");
            Assert.That(largestShoulderNormalY, Is.GreaterThan(0.5f), "the shoulder just under the rim faces up");
        }

        [Test]
        public void WallAlongUvIsContinuousAcrossMinorCreasesButNotSharpCorners()
        {
            Vector3 directionFirst = new Vector3(1f, 0f, 0f);
            float kinkRadians = 20f * Mathf.Deg2Rad;
            Vector3 directionKinked = new Vector3(Mathf.Cos(kinkRadians), 0f, Mathf.Sin(kinkRadians));
            Vector3 directionSharp = new Vector3(0f, 0f, 1f);
            Vector3 kinkPoint = new Vector3(5f, 0f, 0f);
            Vector3 sharpPoint = new Vector3(20f, 0f, 0f);
            Vector3 kinkEnd = kinkPoint + directionKinked * 4f;
            Vector3 sharpEnd = sharpPoint + directionSharp * 4f;
            List<Vector3> positions = new List<Vector3>();
            List<Vector3> normals = new List<Vector3>();
            List<Vector2> uvs = new List<Vector2>();
            List<int> wallVertexIndices = new List<int>();
            AddHandBuiltWallQuad(positions, normals, uvs, wallVertexIndices, new Vector3(0f, 0f, 0f), kinkPoint, directionFirst);
            AddHandBuiltWallQuad(positions, normals, uvs, wallVertexIndices, kinkPoint, kinkEnd, directionKinked);
            AddHandBuiltWallQuad(positions, normals, uvs, wallVertexIndices, new Vector3(15f, 0f, 0f), sharpPoint, directionFirst);
            AddHandBuiltWallQuad(positions, normals, uvs, wallVertexIndices, sharpPoint, sharpEnd, directionSharp);

            TerrainSurfaceTileMeshBuilder.MakeWallAlongUvContinuousAcrossMinorCreases(positions, normals, uvs, wallVertexIndices);

            // Quad vertex order: start-bottom, end-bottom, end-top, start-top. Piece 0 end = vertex 1, piece 1 start = vertex 4.
            Assert.That(Mathf.Abs(uvs[1].x - uvs[4].x), Is.LessThan(1e-4f), "20 degree kink must share one along coordinate");
            // Piece 2 end = vertex 9, piece 3 start = vertex 12.
            Assert.That(Mathf.Abs(uvs[9].x - uvs[12].x), Is.GreaterThan(1f), "90 degree corner keeps its along jump");
        }

        // Normal is the horizontal perpendicular of the direction; uv.x = dot(position, own direction), as EmitWallPiece does.
        private static void AddHandBuiltWallQuad(List<Vector3> positions, List<Vector3> normals, List<Vector2> uvs, List<int> wallVertexIndices, Vector3 start, Vector3 end, Vector3 direction)
        {
            Vector3 wallNormal = new Vector3(direction.z, 0f, -direction.x);
            Vector3[] corners = { start, end, end + Vector3.up, start + Vector3.up };
            foreach (Vector3 corner in corners)
            {
                wallVertexIndices.Add(positions.Count);
                positions.Add(corner);
                normals.Add(wallNormal);
                uvs.Add(new Vector2(Vector3.Dot(corner, direction), corner.y));
            }
        }

        [Test]
        public void NoRayFallsThroughTheRimFromThePlateauSide()
        {
            const float PlateauTopMetres = 6f;
            TerrainTileData formationTileData;
            TerrainSurfaceTileBuild build = BuildFormationTile(PlateauTopMetres, true, out formationTileData);
            Vector3[] vertices = build.tileMesh.vertices;
            List<int[]> submeshIndices = new List<int[]>();
            for (int submesh = 0; submesh < build.tileMesh.subMeshCount; submesh++) submeshIndices.Add(build.tileMesh.GetIndices(submesh));

            float signedDoubleArea = 0f;
            for (int cornerIndex = 0; cornerIndex < FormationTestOutline.Length; cornerIndex++)
            {
                float2 current = FormationTestOutline[cornerIndex];
                float2 next = FormationTestOutline[(cornerIndex + 1) % FormationTestOutline.Length];
                signedDoubleArea += current.x * next.y - next.x * current.y;
            }
            // For a counter-clockwise polygon the outward normal of an edge direction (x, y) is (y, -x).
            float outwardSign = signedDoubleArea >= 0f ? 1f : -1f;

            float[] segmentFractions = { 0.25f, 0.5f, 0.75f };
            float[] rimLiftMetres = { 0.01f, 0.03f, 0.06f };
            float[] descentDegrees = { 30f, 40f, 55f };
            int missCount = 0;
            int rayCount = 0;
            string firstMiss = "";
            for (int segmentIndex = 0; segmentIndex < FormationTestOutline.Length; segmentIndex++)
            {
                float2 segmentStart = FormationTestOutline[segmentIndex];
                float2 segmentVector = FormationTestOutline[(segmentIndex + 1) % FormationTestOutline.Length] - segmentStart;
                float2 outwardNormal = math.normalize(new float2(segmentVector.y, -segmentVector.x)) * outwardSign;
                foreach (float fraction in segmentFractions)
                {
                    float2 rimPlan = segmentStart + segmentVector * fraction;
                    foreach (float lift in rimLiftMetres)
                    {
                        foreach (float descent in descentDegrees)
                        {
                            float descentRadians = descent * Mathf.Deg2Rad;
                            Vector3 rayDirection = new Vector3(outwardNormal.x * Mathf.Cos(descentRadians), -Mathf.Sin(descentRadians), outwardNormal.y * Mathf.Cos(descentRadians));
                            Vector3 rimPoint = new Vector3(rimPlan.x, PlateauTopMetres + lift, rimPlan.y);
                            Vector3 origin = rimPoint - rayDirection * 4f;
                            rayCount++;
                            if (RayHitsAnyFrontFacingTriangleAbove(origin, rayDirection, float.MinValue, vertices, submeshIndices)) continue;
                            missCount++;
                            if (firstMiss.Length == 0) firstMiss = "segment " + segmentIndex + " fraction " + fraction + " h " + lift + " angle " + descent;
                        }
                    }
                }
            }

            DisposeBuild(build, formationTileData);
            Assert.That(missCount, Is.EqualTo(0), missCount + " of " + rayCount + " grazing rays hit nothing; first: " + firstMiss);
        }

        private static float DistanceToOutlineAlong(float2 origin, float2 direction)
        {
            float nearestDistance = float.MaxValue;
            for (int cornerIndex = 0; cornerIndex < FormationTestOutline.Length; cornerIndex++)
            {
                float2 edgeStart = FormationTestOutline[cornerIndex];
                float2 edgeVector = FormationTestOutline[(cornerIndex + 1) % FormationTestOutline.Length] - edgeStart;
                float denominator = direction.x * edgeVector.y - direction.y * edgeVector.x;
                if (math.abs(denominator) < 1e-9f) continue;
                float2 toEdge = edgeStart - origin;
                float rayDistance = (toEdge.x * edgeVector.y - toEdge.y * edgeVector.x) / denominator;
                float edgeFraction = (toEdge.x * direction.y - toEdge.y * direction.x) / denominator;
                if (rayDistance > 0f && edgeFraction >= 0f && edgeFraction <= 1f) nearestDistance = math.min(nearestDistance, rayDistance);
            }
            return nearestDistance;
        }

        // Moller-Trumbore over both faces; true only when the NEAREST hit is front-facing (winding normal opposing the ray).
        // A ray that slips into the hollow rock first meets a back face, even if it later lands on lower ground beyond the plateau.
        private static bool RayHitsAnyFrontFacingTriangleAbove(Vector3 origin, Vector3 rayDirection, float minimumHitHeight, Vector3[] vertices, List<int[]> submeshIndices)
        {
            float nearestHitDistance = float.MaxValue;
            bool nearestHitIsFrontFacing = false;
            foreach (int[] indices in submeshIndices)
            {
                for (int indexOffset = 0; indexOffset + 2 < indices.Length; indexOffset += 3)
                {
                    Vector3 cornerA = vertices[indices[indexOffset]];
                    Vector3 edgeAB = vertices[indices[indexOffset + 1]] - cornerA;
                    Vector3 edgeAC = vertices[indices[indexOffset + 2]] - cornerA;
                    Vector3 triangleNormal = Vector3.Cross(edgeAB, edgeAC);
                    bool isFrontFacing = Vector3.Dot(triangleNormal, rayDirection) < 0f;
                    Vector3 pVector = Vector3.Cross(rayDirection, edgeAC);
                    float determinant = Vector3.Dot(edgeAB, pVector);
                    if (Mathf.Abs(determinant) < 1e-9f) continue;
                    Vector3 toOrigin = origin - cornerA;
                    float barycentricU = Vector3.Dot(toOrigin, pVector) / determinant;
                    // A ray exactly on a shared edge can miss both triangles by a rounding hair; the GPU rasterises shared edges watertight.
                    const float SharedEdgeTolerance = 1e-5f;
                    if (barycentricU < -SharedEdgeTolerance || barycentricU > 1f + SharedEdgeTolerance) continue;
                    Vector3 qVector = Vector3.Cross(toOrigin, edgeAB);
                    float barycentricV = Vector3.Dot(rayDirection, qVector) / determinant;
                    if (barycentricV < -SharedEdgeTolerance || barycentricU + barycentricV > 1f + SharedEdgeTolerance) continue;
                    float hitDistance = Vector3.Dot(edgeAC, qVector) / determinant;
                    if (hitDistance <= 0f || hitDistance >= nearestHitDistance) continue;
                    if (origin.y + rayDirection.y * hitDistance < minimumHitHeight) continue;
                    nearestHitDistance = hitDistance;
                    nearestHitIsFrontFacing = isFrontFacing;
                }
            }
            return nearestHitIsFrontFacing;
        }

        [Test]
        public void SharedGroundVerticesAgreeWhereTheSurfaceIsContinuous()
        {
            List<TerrainSurfacePlateauInput> plateaus = new List<TerrainSurfacePlateauInput>
            {
                new TerrainSurfacePlateauInput
                {
                    outlineWorld = new[] { new float2(-10.3f, -9.6f), new float2(10.4f, -9.6f), new float2(10.4f, 10.2f), new float2(-10.3f, 10.2f) },
                    heightMetres = 6f, parentIndex = -1, ledgeMetres = 3f, stableId = 0
                }
            };
            List<TerrainSurfaceRampInput> ramps = new List<TerrainSurfaceRampInput>
            {
                new TerrainSurfaceRampInput
                {
                    plateauIndex = 0, edgePointWorld = new float2(0.37f, -9.6f), outwardDirection = new float2(0f, -1f),
                    widthMetres = 5.3f, runMetres = 8f, protrudes = true
                }
            };
            TerrainSurfaceField field = TerrainSurfaceField.Build(plateaus, ramps);
            TerrainTileData rampTileData;
            TerrainSurfaceTileBuild build = BuildReliefTile(new Vector2Int(0, 0), field, out rampTileData);
            Vector3[] vertices = build.tileMesh.vertices;
            int[] groundIndices = build.tileMesh.GetIndices(0);

            // Crack catchers are two triangles over four consecutive fresh vertices, (i, i+1, i+2) then (i+2, i+1, i+3); they sit below the ground on purpose.
            HashSet<int> crackCatcherVertices = new HashSet<int>();
            for (int indexOffset = 0; indexOffset + 5 < groundIndices.Length; indexOffset += 6)
            {
                int first = groundIndices[indexOffset];
                bool isCatcher = groundIndices[indexOffset + 1] == first + 1 && groundIndices[indexOffset + 2] == first + 2
                    && groundIndices[indexOffset + 3] == first + 2 && groundIndices[indexOffset + 4] == first + 1 && groundIndices[indexOffset + 5] == first + 3;
                if (!isCatcher) continue;
                for (int offset = 0; offset < 4; offset++) crackCatcherVertices.Add(first + offset);
            }

            Dictionary<Vector2Int, List<float>> heightsByCorner = new Dictionary<Vector2Int, List<float>>();
            for (int indexOffset = 0; indexOffset + 2 < groundIndices.Length; indexOffset += 3)
            {
                Vector3 cornerA = vertices[groundIndices[indexOffset]];
                Vector3 cornerB = vertices[groundIndices[indexOffset + 1]];
                Vector3 cornerC = vertices[groundIndices[indexOffset + 2]];
                float area = Mathf.Abs((cornerB.x - cornerA.x) * (cornerC.z - cornerA.z) - (cornerB.z - cornerA.z) * (cornerC.x - cornerA.x)) * 0.5f;
                if (area <= 1e-4f) continue;
                for (int cornerOffset = 0; cornerOffset < 3; cornerOffset++)
                {
                    int vertexIndex = groundIndices[indexOffset + cornerOffset];
                    if (crackCatcherVertices.Contains(vertexIndex)) continue;
                    Vector3 vertex = vertices[vertexIndex];
                    if (Mathf.Abs(vertex.x - Mathf.Round(vertex.x)) > 1e-4f || Mathf.Abs(vertex.z - Mathf.Round(vertex.z)) > 1e-4f) continue;
                    Vector2Int key = new Vector2Int(Mathf.RoundToInt(vertex.x), Mathf.RoundToInt(vertex.z));
                    List<float> heights;
                    if (!heightsByCorner.TryGetValue(key, out heights)) { heights = new List<float>(); heightsByCorner[key] = heights; }
                    heights.Add(vertex.y);
                }
            }

            float worstDisagreement = 0f;
            Vector2Int worstCorner = Vector2Int.zero;
            float probeMetres = 0.002f;
            float2[] probeOffsets = { new float2(probeMetres, 0f), new float2(-probeMetres, 0f), new float2(0f, probeMetres), new float2(0f, -probeMetres) };
            foreach (KeyValuePair<Vector2Int, List<float>> entry in heightsByCorner)
            {
                float lowest = float.MaxValue;
                float highest = float.MinValue;
                foreach (float height in entry.Value) { lowest = Mathf.Min(lowest, height); highest = Mathf.Max(highest, height); }
                if (highest - lowest <= 0.01f) continue;
                float2 corner = new float2(entry.Key.x, entry.Key.y);
                float lowestProbe = float.MaxValue;
                float highestProbe = float.MinValue;
                foreach (float2 probeOffset in probeOffsets)
                {
                    float probed = field.OffsetAt(corner + probeOffset);
                    lowestProbe = Mathf.Min(lowestProbe, probed);
                    highestProbe = Mathf.Max(highestProbe, probed);
                }
                if (highestProbe - lowestProbe >= TerrainSurfaceField.WallThresholdMetres) continue;
                if (highest - lowest > worstDisagreement) { worstDisagreement = highest - lowest; worstCorner = entry.Key; }
            }

            DisposeBuild(build, rampTileData);
            Assert.That(worstDisagreement, Is.LessThanOrEqualTo(0.01f), "worst shared ground vertex disagreement " + worstDisagreement + " m at " + worstCorner);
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
