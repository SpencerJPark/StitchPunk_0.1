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
        private Mesh wallColliderMesh;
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
            wallColliderMesh = build.tallWallColliderMesh;
            crackCatcherTriangleCount = build.crackCatcherTriangleCount;
        }

        [TearDown]
        public void TearDown()
        {
            if (tileMesh != null) Object.DestroyImmediate(tileMesh);
            if (wallColliderMesh != null) Object.DestroyImmediate(wallColliderMesh);
            if (tileData != null) Object.DestroyImmediate(tileData);
        }

        [Test]
        public void WallColliderStopsAtTheRimSoAUnitOnTopCanWalkOffAnyEdge()
        {
            // The plateau is 6 m high on flat ground at 0. A unit's capsule starts 0.22 m above its feet, so anything standing
            // more than that above the rim fences the top in.
            Assert.IsNotNull(wallColliderMesh);
            float highestColliderPoint = float.MinValue;
            foreach (Vector3 colliderVertex in wallColliderMesh.vertices) highestColliderPoint = Mathf.Max(highestColliderPoint, colliderVertex.y);
            Assert.Greater(highestColliderPoint, 5.9f, "the collider must still reach the rim, or a unit below walks through the wall's head");
            Assert.Less(highestColliderPoint, 6f + 0.2f, "the wall collider rises above the rim and blocks the way off the plateau");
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
            Assert.AreEqual(TerrainSurfaceTileMeshBuilder.TallWallLeanDegrees, TerrainSurfaceTileMeshBuilder.FaceLeanDegreesForWallHeight(6f), 1e-4f, "a 6 m wall keeps its lean");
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
            Object.DestroyImmediate(build.transitionStripMesh);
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
            Assert.That(largestDisplacement, Is.GreaterThan(0.05f).And.LessThanOrEqualTo(TerrainRockReliefMap.AmplitudeMetres(6f) + 0.02f), "a tall face is pushed out of the flat plane, but never beyond the relief map amplitude");
        }

        [Test]
        // The block formation steps between blocks on purpose (the drawn cracks sit on those steps and the face is lit flat),
        // so the limit is the block edge's bend, not the old 15 degree limit of the pillar relief.
        public void WallBlockStepsStayUnderFortyFiveDegreesOnASixMetreWall()
        {
            Assert.That(TerrainRockReliefMap.IsLoaded, Is.True, "RockRelief_HeightLow.png must be readable");
            const float wallHeightMetres = 6f;
            const float wallLengthMetres = 20f;
            float columnSpacingMetres = TerrainSurfaceTileMeshBuilder.WallColumnSpacingPerMapMetre * TerrainRockReliefMap.UScaleForWallHeight(wallHeightMetres);
            float leanTangent = Mathf.Tan(TerrainSurfaceTileMeshBuilder.TallWallLeanDegrees * Mathf.Deg2Rad);
            int rowCount = TerrainSurfaceTileMeshBuilder.ReliefRowCount + 1;
            int columnCount = Mathf.CeilToInt(wallLengthMetres / columnSpacingMetres) + 1;
            float largestDihedralDegrees = 0f;
            float[] alongStartOffsets = { 0f, 3.7f };
            foreach (float alongStartOffset in alongStartOffsets)
            {
                Vector3[,] lattice = new Vector3[columnCount, rowCount];
                for (int column = 0; column < columnCount; column++)
                {
                    float along = alongStartOffset + column * columnSpacingMetres;
                    for (int rowFromFoot = 0; rowFromFoot < rowCount; rowFromFoot++)
                    {
                        float heightAboveFoot = TerrainSurfaceTileMeshBuilder.ReliefRowHeightAboveFootMetres(rowFromFoot, wallHeightMetres);
                        float outward = (wallHeightMetres - heightAboveFoot) * leanTangent
                            + TerrainRockReliefMap.SampleProtrusionMetres(along, heightAboveFoot, wallHeightMetres) * TerrainSurfaceTileMeshBuilder.LookTuningReliefScale;
                        lattice[column, rowFromFoot] = new Vector3(along, heightAboveFoot, outward);
                    }
                }
                for (int column = 0; column < columnCount - 1; column++)
                {
                    for (int rowFromFoot = 0; rowFromFoot < rowCount - 1; rowFromFoot++)
                    {
                        Vector3 quadNormal = LatticeQuadNormal(lattice, column, rowFromFoot);
                        if (column + 1 < columnCount - 1)
                            largestDihedralDegrees = Mathf.Max(largestDihedralDegrees, Vector3.Angle(quadNormal, LatticeQuadNormal(lattice, column + 1, rowFromFoot)));
                        if (rowFromFoot + 1 < rowCount - 1)
                            largestDihedralDegrees = Mathf.Max(largestDihedralDegrees, Vector3.Angle(quadNormal, LatticeQuadNormal(lattice, column, rowFromFoot + 1)));
                    }
                }
            }
            Assert.That(largestDihedralDegrees, Is.LessThan(45f), "no fold sharper than a block step between neighbouring quads, worst " + largestDihedralDegrees + " degrees");
        }

        private static Vector3 LatticeQuadNormal(Vector3[,] lattice, int column, int rowFromFoot)
        {
            Vector3 firstDiagonal = lattice[column + 1, rowFromFoot + 1] - lattice[column, rowFromFoot];
            Vector3 secondDiagonal = lattice[column, rowFromFoot + 1] - lattice[column + 1, rowFromFoot];
            return Vector3.Cross(firstDiagonal, secondDiagonal).normalized;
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
            float footWallDisplacement = LargestPairedWallDisplacement(0.6f, out largestColliderDifference);
            float tallWallDisplacement = LargestPairedWallDisplacement(6f, out largestColliderDifference);
            Assert.That(lowWallDisplacement, Is.LessThanOrEqualTo(0.30f), "a 0.4 m wall gets a proportionally small relief");
            Assert.That(tallWallDisplacement, Is.GreaterThan(lowWallDisplacement), "taller walls carry more relief");
            float leanAtFootMetres = 0.6f * Mathf.Tan(TerrainSurfaceTileMeshBuilder.TallWallLeanDegrees * Mathf.Deg2Rad);
            Assert.That(footWallDisplacement + leanAtFootMetres, Is.LessThanOrEqualTo(0.25f), "a 0.6 m wall stays within 0.25 m of the outline, lean included");
        }

        [Test]
        public void LowBlockStackedOnATallPlateauStaysANarrowRiser()
        {
            RunWithReliefScalePinnedToOne(LowBlockStackedOnATallPlateauStaysANarrowRiserBody);
        }

        private void LowBlockStackedOnATallPlateauStaysANarrowRiserBody()
        {
            List<TerrainSurfacePlateauInput> plateaus = new List<TerrainSurfacePlateauInput>
            {
                new TerrainSurfacePlateauInput
                {
                    outlineWorld = new[] { new float2(-20f, -20f), new float2(20f, -20f), new float2(20f, 20f), new float2(-20f, 20f) },
                    heightMetres = 4f, parentIndex = -1, ledgeMetres = 3f, stableId = 0
                },
                new TerrainSurfacePlateauInput
                {
                    outlineWorld = new[] { new float2(-3f, -3f), new float2(3f, -3f), new float2(3f, 3f), new float2(-3f, 3f) },
                    heightMetres = 4.8f, parentIndex = -1, ledgeMetres = 3f, stableId = 1
                }
            };
            TerrainSurfaceField field = TerrainSurfaceField.Build(plateaus, new List<TerrainSurfaceRampInput>());
            TerrainTileData tileDataToDispose;
            TerrainSurfaceTileBuild build = BuildReliefTile(new Vector2Int(0, 0), field, out tileDataToDispose);
            List<Vector2> wallHeightUvs = new List<Vector2>();
            build.tileMesh.GetUVs(1, wallHeightUvs);
            Vector3[] vertices = build.tileMesh.vertices;
            DisposeBuild(build, tileDataToDispose);

            int lowWallVertexCount = 0;
            for (int vertexIndex = 0; vertexIndex < vertices.Length; vertexIndex++)
            {
                // uv1.x is the wall's mesh height: the 0.8 m step plus the overlap buried at both ends.
                if (Mathf.Abs(wallHeightUvs[vertexIndex].x - (0.8f + 2f * TerrainSurfaceTileMeshBuilder.WallOverlapMetres)) > 0.05f) continue;
                lowWallVertexCount++;
                Vector3 vertex = vertices[vertexIndex];
                float outsideX = Mathf.Max(Mathf.Abs(vertex.x) - 3f, 0f);
                float outsideZ = Mathf.Max(Mathf.Abs(vertex.z) - 3f, 0f);
                float outwardDistance = Mathf.Sqrt(outsideX * outsideX + outsideZ * outsideZ);
                Assert.That(outwardDistance, Is.LessThanOrEqualTo(0.3f * 0.8f + 0.05f + 0.001f), "0.8 m riser run stays within 0.3 x height + 0.05 m");
                Assert.That(vertex.y, Is.GreaterThanOrEqualTo(4f - TerrainSurfaceTileMeshBuilder.WallOverlapMetres - 0.001f), "no vertex ends below its own foot");
            }
            Assert.That(lowWallVertexCount, Is.GreaterThan(0), "the 0.8 m wall exists");
        }

        [Test]
        public void CoincidentWallEndsOfVeryDifferentHeightDoNotShareOutwardOrRelief()
        {
            List<Vector3> outwardEntries = new List<Vector3>
            {
                new Vector3(1f, 0f, 0.8f),
                new Vector3(0f, 1f, 4f)
            };
            Vector2 lowSum = TerrainSurfaceTileMeshBuilder.SumOutwardWithinWallHeightTolerance(outwardEntries, 0.8f);
            Vector2 tallSum = TerrainSurfaceTileMeshBuilder.SumOutwardWithinWallHeightTolerance(outwardEntries, 4f);
            Assert.That(lowSum, Is.EqualTo(new Vector2(1f, 0f)), "the tall wall does not bend the low wall's outward");
            Assert.That(tallSum, Is.EqualTo(new Vector2(0f, 1f)));
            outwardEntries.Add(new Vector3(0f, 1f, 0.9f));
            Assert.That(TerrainSurfaceTileMeshBuilder.SumOutwardWithinWallHeightTolerance(outwardEntries, 0.8f), Is.EqualTo(new Vector2(1f, 1f)), "equal-height walls still share");

            List<Vector3> sharedEntries = new List<Vector3> { new Vector3(4f, 0.7f, 0.9f) };
            Vector2 reliefAndTaper;
            Assert.That(TerrainSurfaceTileMeshBuilder.TryFindSharedReliefAndTaper(sharedEntries, 0.8f, out reliefAndTaper), Is.False);
            Assert.That(TerrainSurfaceTileMeshBuilder.TryFindSharedReliefAndTaper(sharedEntries, 4.1f, out reliefAndTaper), Is.True);
            Assert.That(reliefAndTaper, Is.EqualTo(new Vector2(0.7f, 0.9f)));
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
            float largestDropBelowGroundEdgeMetres = float.MinValue;
            float largestRiseAboveGroundEdgeMetres = float.MinValue;
            float largestShoulderNormalY = -2f;
            float largestTopRowNormalY = -2f;
            int wallVertexOrdinal = 0;
            for (int vertexIndex = 0; vertexIndex < shapedVertices.Length; vertexIndex++)
            {
                if (shapedUvs1[vertexIndex].x <= 0f) continue;
                float heightBelowTop = shapedUvs1[vertexIndex].x - flatHeightsAboveFoot[wallVertexOrdinal];
                Vector3 flatVertex = flatWallVertices[wallVertexOrdinal++];
                // Rim cap rows lie on the top by design; this fixture is about the wall's own rows.
                if (shapedUvs1[vertexIndex].y >= TerrainSurfaceTileMeshBuilder.RimCapCodeBase - 0.5f) continue;
                // Top-zone rows are spaced 0.2 x zone depth (0.36 m on a 6 m wall), so the first row under the rim sits in this band; a sentinel result means no row was found, not a down-facing normal.
                if (heightBelowTop >= 0.05f && heightBelowTop <= 0.5f)
                    largestShoulderNormalY = math.max(largestShoulderNormalY, shapedNormals[vertexIndex].y);
                if (heightBelowTop >= 1e-3f) continue;
                largestTopRowNormalY = math.max(largestTopRowNormalY, shapedNormals[vertexIndex].y);
                topRowVertexCount++;
                float2 topDrift = new float2(shapedVertices[vertexIndex].x - flatVertex.x, shapedVertices[vertexIndex].z - flatVertex.z);
                float2 radialOutward = math.normalizesafe(new float2(flatVertex.x, flatVertex.z) - outlineCentroid);
                float outwardDrift = math.dot(topDrift, radialOutward);
                largestOutwardTopRowDrift = math.max(largestOutwardTopRowDrift, outwardDrift);
                // The flat reference's top row sits one overlap above the ground edge.
                float dropBelowGroundEdgeMetres = flatVertex.y - shapedVertices[vertexIndex].y - TerrainSurfaceTileMeshBuilder.WallOverlapMetres;
                largestDropBelowGroundEdgeMetres = math.max(largestDropBelowGroundEdgeMetres, dropBelowGroundEdgeMetres);
                largestRiseAboveGroundEdgeMetres = math.max(largestRiseAboveGroundEdgeMetres, -dropBelowGroundEdgeMetres);
            }

            DisposeBuild(flatBuild, flatTileData);
            DisposeBuild(shapedBuild, shapedTileData);
            Assert.That(topRowVertexCount, Is.GreaterThan(0));
            Assert.That(largestOutwardTopRowDrift, Is.LessThan(1e-3f), "no top-row vertex moves outward of the flat rim");
            Assert.That(largestDropBelowGroundEdgeMetres, Is.LessThanOrEqualTo(0f), "the wall's top row never sits under the top's edge: that slot shows as a floating top sheet from a low camera");
            Assert.That(largestRiseAboveGroundEdgeMetres, Is.LessThanOrEqualTo(0.02f), "the wall's top row stays within 2 cm of the top it meets");
            Assert.That(largestTopRowNormalY, Is.GreaterThan(0.5f), "the top row is blended toward the plateau's up normal");
            Assert.That(largestShoulderNormalY, Is.GreaterThan(0.1f), "the first row under the rim leans upward, never inverted or facing down");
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
            AssertSharedGroundVerticesAgree(false);
        }

        [Test]
        public void SharedGroundVerticesAgreeWhereTheSurfaceIsContinuousWithFlatBlockMerge()
        {
            AssertSharedGroundVerticesAgree(true);
        }

        private static void AssertSharedGroundVerticesAgree(bool mergeFlatBlocks)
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
            bool previousMerge = TerrainSurfaceTileMeshBuilder.MergeFlatBlocks;
            TerrainSurfaceTileBuild build;
            try
            {
                TerrainSurfaceTileMeshBuilder.MergeFlatBlocks = mergeFlatBlocks;
                build = BuildReliefTile(new Vector2Int(0, 0), field, out rampTileData);
            }
            finally
            {
                TerrainSurfaceTileMeshBuilder.MergeFlatBlocks = previousMerge;
            }
            Vector3[] vertices = build.tileMesh.vertices;
            int[] groundIndices = build.tileMesh.GetIndices(0);

            // Crack catchers are two triangles over four consecutive fresh vertices, (i, i+1, i+2) then (i+2, i+1, i+3); they sit below the ground on purpose.
            // Scanned at every triangle start: a merged fan adds an odd number of triangles, so catchers no longer sit on 6-index boundaries.
            HashSet<int> crackCatcherVertices = new HashSet<int>();
            for (int indexOffset = 0; indexOffset + 5 < groundIndices.Length; indexOffset += 3)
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

        private sealed class MergeComparisonBuild
        {
            public Mesh mergedMesh;
            public Mesh unmergedMesh;
            public List<RectInt> mergedRectangles;
            public string mergedTimings;
            public float meshOriginX;
            public float meshOriginZ;
        }

        // Builds the same tile twice, merge on then off; the caller owns and destroys both meshes.
        private static MergeComparisonBuild BuildWithAndWithoutMerge(TerrainTileData mergeTileData, TerrainSurfaceField mergeField)
        {
            MergeComparisonBuild comparison = new MergeComparisonBuild();
            bool previousMerge = TerrainSurfaceTileMeshBuilder.MergeFlatBlocks;
            bool previousFormation = TerrainSurfaceTileMeshBuilder.SharedRockFormationEnabled;
            try
            {
                TerrainSurfaceTileMeshBuilder.SharedRockFormationEnabled = false;
                TerrainSurfaceTileMeshBuilder.MergeFlatBlocks = true;
                TerrainSurfaceTileBuild mergedBuild = TerrainSurfaceTileMeshBuilder.Build(mergeTileData, mergeField, 0f);
                comparison.mergedMesh = mergedBuild.tileMesh;
                comparison.mergedRectangles = new List<RectInt>(TerrainSurfaceTileMeshBuilder.LastMergedRectangles);
                comparison.mergedTimings = TerrainSurfaceTileMeshBuilder.LastBuildStageTimings;
                if (mergedBuild.tallWallColliderMesh != null) Object.DestroyImmediate(mergedBuild.tallWallColliderMesh);
                TerrainSurfaceTileMeshBuilder.MergeFlatBlocks = false;
                TerrainSurfaceTileBuild unmergedBuild = TerrainSurfaceTileMeshBuilder.Build(mergeTileData, mergeField, 0f);
                comparison.unmergedMesh = unmergedBuild.tileMesh;
                if (unmergedBuild.tallWallColliderMesh != null) Object.DestroyImmediate(unmergedBuild.tallWallColliderMesh);
            }
            finally
            {
                TerrainSurfaceTileMeshBuilder.MergeFlatBlocks = previousMerge;
                TerrainSurfaceTileMeshBuilder.SharedRockFormationEnabled = previousFormation;
            }
            Vector2 minCorner = mergeTileData.WorldMinCorner();
            comparison.meshOriginX = minCorner.x - mergeTileData.coordinate.x * TerrainTileData.TileSizeMetres;
            comparison.meshOriginZ = minCorner.y - mergeTileData.coordinate.y * TerrainTileData.TileSizeMetres;
            return comparison;
        }

        private static TerrainTileData CreateMergeTestTile(bool hilly)
        {
            TerrainTileData mergeTileData = ScriptableObject.CreateInstance<TerrainTileData>();
            mergeTileData.coordinate = new Vector2Int(0, 0);
            mergeTileData.EnsureHeightArrays();
            if (hilly)
            {
                for (int sampleZ = 0; sampleZ < TerrainTileData.HeightSamplesPerSide; sampleZ++)
                    for (int sampleX = 0; sampleX < TerrainTileData.HeightSamplesPerSide; sampleX++)
                        mergeTileData.baseHeights[sampleZ * TerrainTileData.HeightSamplesPerSide + sampleX] = ((sampleX + sampleZ) % 2 == 0) ? 0f : 0.05f;
            }
            return mergeTileData;
        }

        private static TerrainSurfaceField BuildEmptySurfaceField()
        {
            return TerrainSurfaceField.Build(new List<TerrainSurfacePlateauInput>(), new List<TerrainSurfaceRampInput>());
        }

        private static void DestroyComparison(MergeComparisonBuild comparison, TerrainTileData mergeTileData)
        {
            if (comparison.mergedMesh != null) Object.DestroyImmediate(comparison.mergedMesh);
            if (comparison.unmergedMesh != null) Object.DestroyImmediate(comparison.unmergedMesh);
            Object.DestroyImmediate(mergeTileData);
        }

        [Test]
        public void MergingFlatBlocksCutsVertexCountOnAFlatTile()
        {
            TerrainTileData mergeTileData = CreateMergeTestTile(false);
            MergeComparisonBuild comparison = BuildWithAndWithoutMerge(mergeTileData, BuildEmptySurfaceField());
            int mergedVertexCount = comparison.mergedMesh.vertexCount;
            int unmergedVertexCount = comparison.unmergedMesh.vertexCount;
            DestroyComparison(comparison, mergeTileData);
            Assert.Less(mergedVertexCount, unmergedVertexCount / 2, "merged " + mergedVertexCount + " vs unmerged " + unmergedVertexCount);
            Assert.Less(mergedVertexCount, 30000);
        }

        [Test]
        public void MergingFlatBlocksChangesNothingOnAHillyTile()
        {
            TerrainTileData mergeTileData = CreateMergeTestTile(true);
            MergeComparisonBuild comparison = BuildWithAndWithoutMerge(mergeTileData, BuildEmptySurfaceField());
            int mergedVertexCount = comparison.mergedMesh.vertexCount;
            int unmergedVertexCount = comparison.unmergedMesh.vertexCount;
            int mergedRectangleCount = comparison.mergedRectangles.Count;
            DestroyComparison(comparison, mergeTileData);
            Assert.AreEqual(0, mergedRectangleCount);
            Assert.AreEqual(unmergedVertexCount, mergedVertexCount);
        }

        [Test]
        public void MergedRectangleEdgesHaveNoTJunctionAgainstTheUnmergedMesh()
        {
            TerrainTileData mergeTileData = CreateMergeTestTile(false);
            TerrainSurfaceField plateauField = BuildPlateauField(new[] { new float2(-30.3f, -30.6f), new float2(-19.4f, -30.6f), new float2(-19.4f, -19.7f), new float2(-30.3f, -19.7f) }, 3f);
            MergeComparisonBuild comparison = BuildWithAndWithoutMerge(mergeTileData, plateauField);
            Assert.Greater(comparison.mergedRectangles.Count, 0, "the flat region should merge");
            float worstDifference = 0f;
            Vector3[] mergedVertices = comparison.mergedMesh.vertices;
            int[] mergedIndices = comparison.mergedMesh.GetIndices(0);
            Vector3[] unmergedVertices = comparison.unmergedMesh.vertices;
            int[] unmergedIndices = comparison.unmergedMesh.GetIndices(0);
            int rectangleCountChecked = Mathf.Min(8, comparison.mergedRectangles.Count);
            for (int rectangleIndex = 0; rectangleIndex < rectangleCountChecked; rectangleIndex++)
            {
                RectInt rectangle = comparison.mergedRectangles[rectangleIndex];
                float minX = comparison.meshOriginX + rectangle.x;
                float minZ = comparison.meshOriginZ + rectangle.y;
                float maxX = minX + rectangle.width;
                float maxZ = minZ + rectangle.height;
                for (float alongX = minX; alongX <= maxX + 1e-4f; alongX += 0.5f)
                {
                    worstDifference = Mathf.Max(worstDifference, SampledHeightDifference(mergedVertices, mergedIndices, unmergedVertices, unmergedIndices, alongX, minZ));
                    worstDifference = Mathf.Max(worstDifference, SampledHeightDifference(mergedVertices, mergedIndices, unmergedVertices, unmergedIndices, alongX, maxZ));
                }
                for (float alongZ = minZ; alongZ <= maxZ + 1e-4f; alongZ += 0.5f)
                {
                    worstDifference = Mathf.Max(worstDifference, SampledHeightDifference(mergedVertices, mergedIndices, unmergedVertices, unmergedIndices, minX, alongZ));
                    worstDifference = Mathf.Max(worstDifference, SampledHeightDifference(mergedVertices, mergedIndices, unmergedVertices, unmergedIndices, maxX, alongZ));
                }
            }
            DestroyComparison(comparison, mergeTileData);
            Assert.LessOrEqual(worstDifference, 0.001f);
        }

        private static float SampledHeightDifference(Vector3[] mergedVertices, int[] mergedIndices, Vector3[] unmergedVertices, int[] unmergedIndices, float sampleX, float sampleZ)
        {
            float mergedHeight = HighestGroundHeightAt(mergedVertices, mergedIndices, sampleX, sampleZ);
            float unmergedHeight = HighestGroundHeightAt(unmergedVertices, unmergedIndices, sampleX, sampleZ);
            if (float.IsNaN(mergedHeight) || float.IsNaN(unmergedHeight)) return float.MaxValue;
            return Mathf.Abs(mergedHeight - unmergedHeight);
        }

        // The triangle containing the point (edges inclusive); NaN when none does, so a hole reads as a failure.
        private static float HighestGroundHeightAt(Vector3[] vertices, int[] indices, float sampleX, float sampleZ)
        {
            const float insideTolerance = -1e-4f;
            float highest = float.NaN;
            for (int indexOffset = 0; indexOffset + 2 < indices.Length; indexOffset += 3)
            {
                Vector3 cornerA = vertices[indices[indexOffset]];
                Vector3 cornerB = vertices[indices[indexOffset + 1]];
                Vector3 cornerC = vertices[indices[indexOffset + 2]];
                if (sampleX < Mathf.Min(cornerA.x, Mathf.Min(cornerB.x, cornerC.x)) - 1e-3f || sampleX > Mathf.Max(cornerA.x, Mathf.Max(cornerB.x, cornerC.x)) + 1e-3f) continue;
                if (sampleZ < Mathf.Min(cornerA.z, Mathf.Min(cornerB.z, cornerC.z)) - 1e-3f || sampleZ > Mathf.Max(cornerA.z, Mathf.Max(cornerB.z, cornerC.z)) + 1e-3f) continue;
                float determinant = (cornerB.z - cornerC.z) * (cornerA.x - cornerC.x) + (cornerC.x - cornerB.x) * (cornerA.z - cornerC.z);
                if (Mathf.Abs(determinant) < 1e-9f) continue;
                float weightA = ((cornerB.z - cornerC.z) * (sampleX - cornerC.x) + (cornerC.x - cornerB.x) * (sampleZ - cornerC.z)) / determinant;
                float weightB = ((cornerC.z - cornerA.z) * (sampleX - cornerC.x) + (cornerA.x - cornerC.x) * (sampleZ - cornerC.z)) / determinant;
                float weightC = 1f - weightA - weightB;
                if (weightA < insideTolerance || weightB < insideTolerance || weightC < insideTolerance) continue;
                float height = weightA * cornerA.y + weightB * cornerB.y + weightC * cornerC.y;
                if (float.IsNaN(highest) || height > highest) highest = height;
            }
            return highest;
        }

        private static HashSet<string> OuterRingTriangleKeys(Mesh mesh, float meshOriginX, float meshOriginZ)
        {
            HashSet<string> keys = new HashSet<string>();
            Vector3[] vertices = mesh.vertices;
            int[] indices = mesh.GetIndices(0);
            for (int indexOffset = 0; indexOffset + 2 < indices.Length; indexOffset += 3)
            {
                Vector3 cornerA = vertices[indices[indexOffset]];
                Vector3 cornerB = vertices[indices[indexOffset + 1]];
                Vector3 cornerC = vertices[indices[indexOffset + 2]];
                int cellX = Mathf.FloorToInt((cornerA.x + cornerB.x + cornerC.x) / 3f - meshOriginX);
                int cellZ = Mathf.FloorToInt((cornerA.z + cornerB.z + cornerC.z) / 3f - meshOriginZ);
                if (cellX != 0 && cellZ != 0 && cellX != 99 && cellZ != 99) continue;
                List<string> cornerKeys = new List<string>
                {
                    CornerKey(cornerA), CornerKey(cornerB), CornerKey(cornerC)
                };
                cornerKeys.Sort(System.StringComparer.Ordinal);
                keys.Add(string.Join("|", cornerKeys.ToArray()));
            }
            return keys;
        }

        private static string CornerKey(Vector3 corner)
        {
            return Mathf.RoundToInt(corner.x * 1000f) + "," + Mathf.RoundToInt(corner.y * 1000f) + "," + Mathf.RoundToInt(corner.z * 1000f);
        }

        [Test]
        public void MergingLeavesTheOuterRingTrianglesUntouched()
        {
            TerrainTileData mergeTileData = CreateMergeTestTile(false);
            MergeComparisonBuild comparison = BuildWithAndWithoutMerge(mergeTileData, BuildEmptySurfaceField());
            HashSet<string> mergedKeys = OuterRingTriangleKeys(comparison.mergedMesh, comparison.meshOriginX, comparison.meshOriginZ);
            HashSet<string> unmergedKeys = OuterRingTriangleKeys(comparison.unmergedMesh, comparison.meshOriginX, comparison.meshOriginZ);
            DestroyComparison(comparison, mergeTileData);
            Assert.Greater(unmergedKeys.Count, 0);
            Assert.IsTrue(mergedKeys.SetEquals(unmergedKeys));
        }

        [Test]
        public void BuildStageTimingsIncludeTheMergeStage()
        {
            TerrainTileData mergeTileData = CreateMergeTestTile(false);
            MergeComparisonBuild comparison = BuildWithAndWithoutMerge(mergeTileData, BuildEmptySurfaceField());
            string timings = comparison.mergedTimings;
            DestroyComparison(comparison, mergeTileData);
            StringAssert.Contains("merge=", timings);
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
