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
        public void WallCoversTheEdgeBeyondANarrowRamp()
        {
            Vector3[] vertices = tileMesh.vertices;
            int[] wallIndices = tileMesh.GetIndices(1);
            List<Vector2> southEdgeQuadSpans = new List<Vector2>();
            // Walls are grids of cells; a triangle whose three corners lie on the south edge line covers its x span.
            for (int indexOffset = 0; indexOffset + 2 < wallIndices.Length; indexOffset += 3)
            {
                Vector3 cornerA = vertices[wallIndices[indexOffset]];
                Vector3 cornerB = vertices[wallIndices[indexOffset + 1]];
                Vector3 cornerC = vertices[wallIndices[indexOffset + 2]];
                bool onSouthEdgeLine = Mathf.Abs(cornerA.z - -10f) < 0.01f && Mathf.Abs(cornerB.z - -10f) < 0.01f && Mathf.Abs(cornerC.z - -10f) < 0.01f;
                if (onSouthEdgeLine)
                    southEdgeQuadSpans.Add(new Vector2(Mathf.Min(cornerA.x, Mathf.Min(cornerB.x, cornerC.x)), Mathf.Max(cornerA.x, Mathf.Max(cornerB.x, cornerC.x))));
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

        [Test]
        public void EveryWallOfALeanedPlateauLeans()
        {
            TerrainTileData leanTileData = ScriptableObject.CreateInstance<TerrainTileData>();
            leanTileData.coordinate = new Vector2Int(0, 0);
            leanTileData.EnsureHeightArrays();
            List<TerrainSurfacePlateauInput> plateaus = new List<TerrainSurfacePlateauInput>
            {
                new TerrainSurfacePlateauInput
                {
                    outlineWorld = new[] { new float2(-12.3f, -9.7f), new float2(8.9f, -11.2f), new float2(13.1f, 4.4f), new float2(2.2f, 12.6f), new float2(-10.8f, 7.9f) },
                    heightMetres = 2f, parentIndex = -1, ledgeMetres = 3f, stableId = 0, faceLeanDegrees = 40f
                }
            };
            TerrainSurfaceField field = TerrainSurfaceField.Build(plateaus, new List<TerrainSurfaceRampInput>());
            // Guards the crease-smoothing pass that flattened leaned normals; relief columns legitimately face sideways, so it is off here.
            TerrainSurfaceTileMeshBuilder.SharedRockFormationEnabled = false;
            TerrainSurfaceTileBuild build;
            try { build = TerrainSurfaceTileMeshBuilder.Build(leanTileData, field, 0f); }
            finally { TerrainSurfaceTileMeshBuilder.SharedRockFormationEnabled = true; }
            List<Vector2> wallHeightUvs = new List<Vector2>();
            build.tileMesh.GetUVs(1, wallHeightUvs);
            Vector3[] normals = build.tileMesh.normals;
            int wallVertexCount = 0;
            int unleanedWallVertexCount = 0;
            for (int vertexIndex = 0; vertexIndex < normals.Length; vertexIndex++)
            {
                if (wallHeightUvs[vertexIndex].x <= 0f) continue;
                wallVertexCount++;
                if (normals[vertexIndex].y < 0.3f) unleanedWallVertexCount++;
            }
            Object.DestroyImmediate(build.tileMesh);
            Object.DestroyImmediate(build.tallWallColliderMesh);
            Object.DestroyImmediate(leanTileData);
            Assert.That(wallVertexCount, Is.GreaterThan(0));
            Assert.That(unleanedWallVertexCount, Is.EqualTo(0), "wall vertices without the plateau's lean");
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
            float largestColliderDifference;
            float largestDisplacement = LargestPairedWallDisplacement(6f, out largestColliderDifference);
            Assert.That(largestColliderDifference, Is.LessThan(1e-5f), "the formation must not touch the collider");
            Assert.That(largestDisplacement, Is.GreaterThanOrEqualTo(0.2f), "a tall face is pushed out of the flat plane");
        }

        [Test]
        public void FormationDisplacementScalesDownWithWallHeight()
        {
            float largestColliderDifference;
            float lowWallDisplacement = LargestPairedWallDisplacement(0.4f, out largestColliderDifference);
            Assert.That(lowWallDisplacement, Is.LessThanOrEqualTo(0.2f), "a 0.4 m wall gets a proportionally small formation");
        }

        [Test]
        public void FormationWallsStayWatertightAcrossATileSeam()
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
        public void ShoulderRollsTheRimAndKeepsTheTopEdge()
        {
            TerrainTileData flatTileData;
            TerrainTileData shapedTileData;
            TerrainSurfaceTileBuild flatBuild = BuildFormationTile(6f, false, out flatTileData);
            TerrainSurfaceTileBuild shapedBuild = BuildFormationTile(6f, true, out shapedTileData);
            List<Vector3> flatWallVertices = WallVerticesInWorld(flatBuild, new Vector2Int(0, 0));
            List<Vector2> shapedUvs0 = new List<Vector2>();
            List<Vector2> shapedUvs1 = new List<Vector2>();
            shapedBuild.tileMesh.GetUVs(0, shapedUvs0);
            shapedBuild.tileMesh.GetUVs(1, shapedUvs1);
            Vector3[] shapedVertices = shapedBuild.tileMesh.vertices;
            Vector3[] shapedNormals = shapedBuild.tileMesh.normals;
            int topRowVertexCount = 0;
            float largestTopEdgeDrift = 0f;
            float largestShoulderNormalY = -1f;
            int wallVertexOrdinal = 0;
            for (int vertexIndex = 0; vertexIndex < shapedVertices.Length; vertexIndex++)
            {
                if (shapedUvs1[vertexIndex].x <= 0f) continue;
                Vector3 flatVertex = flatWallVertices[wallVertexOrdinal++];
                float heightBelowTop = shapedUvs1[vertexIndex].x - shapedUvs0[vertexIndex].y;
                if (heightBelowTop >= 0.05f && heightBelowTop <= 0.3f)
                    largestShoulderNormalY = math.max(largestShoulderNormalY, shapedNormals[vertexIndex].y);
                if (heightBelowTop >= 1e-3f) continue;
                topRowVertexCount++;
                float2 topDrift = new float2(shapedVertices[vertexIndex].x - flatVertex.x, shapedVertices[vertexIndex].z - flatVertex.z);
                largestTopEdgeDrift = math.max(largestTopEdgeDrift, math.length(topDrift));
            }

            DisposeBuild(flatBuild, flatTileData);
            DisposeBuild(shapedBuild, shapedTileData);
            Assert.That(topRowVertexCount, Is.GreaterThan(0));
            Assert.That(largestTopEdgeDrift, Is.LessThan(1e-3f), "the top row stays on the flat rim edge");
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
