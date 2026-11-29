#if UNITY_EDITOR
using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

public struct TerrainWaterBodyStamp
{
    public Vector3 boundsMin, boundsMax;
    public float waterLevelMetres, deepBlocksBelowDepthMetres;
}

public static class TerrainWaterBodyBuilder
{
    private const int SamplesPerSide = TerrainTileData.HeightSamplesPerSide;
    private const float TileSizeMetres = TerrainTileData.TileSizeMetres;
    private const float MinimumWaterDepthMetres = 0.02f;
    private const float CellSizeMetres = 2f;
    private const float UvMetresPerUnit = 10f;
    private const byte Covered = 255;
    private const float ShoreDistanceClampMetres = 6f;

    public static Bounds BoundsOf(TerrainWaterBodyStamp body)
    {
        Bounds bounds = new Bounds();
        bounds.SetMinMax(body.boundsMin, body.boundsMax);
        return bounds;
    }

    // Only ever sets texels to 255; a river may already have written the same masks.
    public static void RasteriseSurfaceMasks(
        TerrainWaterBodyStamp body,
        Vector2Int tileCoordinate,
        int resolution,
        float[] groundHeights,
        byte[] shallowOut,
        byte[] deepOut)
    {
        float tileMinX = tileCoordinate.x * TileSizeMetres - TileSizeMetres * 0.5f;
        float tileMinZ = tileCoordinate.y * TileSizeMetres - TileSizeMetres * 0.5f;
        float texelSizeMetres = TileSizeMetres / resolution;

        for (int row = 0; row < resolution; row++)
        {
            float worldZ = tileMinZ + (row + 0.5f) * texelSizeMetres;
            if (worldZ < body.boundsMin.z || worldZ > body.boundsMax.z)
            {
                continue;
            }

            for (int column = 0; column < resolution; column++)
            {
                float worldX = tileMinX + (column + 0.5f) * texelSizeMetres;
                if (worldX < body.boundsMin.x || worldX > body.boundsMax.x)
                {
                    continue;
                }

                float ground = SampleGroundBilinear(groundHeights, worldX - tileMinX, worldZ - tileMinZ);
                float depth = body.waterLevelMetres - ground;
                if (depth <= MinimumWaterDepthMetres)
                {
                    continue;
                }

                int texelIndex = row * resolution + column;
                if (depth > body.deepBlocksBelowDepthMetres)
                {
                    deepOut[texelIndex] = Covered;
                }
                else
                {
                    shallowOut[texelIndex] = Covered;
                }
            }
        }
    }

    public static Mesh BuildSurfaceMeshForTile(
        TerrainWaterBodyStamp body,
        Vector2Int tileCoordinate,
        float[] groundHeights,
        float surfaceOffsetMetres)
    {
        float tileMinX = tileCoordinate.x * TileSizeMetres - TileSizeMetres * 0.5f;
        float tileMinZ = tileCoordinate.y * TileSizeMetres - TileSizeMetres * 0.5f;
        float halfTile = TileSizeMetres * 0.5f;
        int cellsPerSide = Mathf.RoundToInt(TileSizeMetres / CellSizeMetres);
        float surfaceY = body.waterLevelMetres + surfaceOffsetMetres;

        List<Vector3> vertices = new List<Vector3>();
        List<Vector3> normals = new List<Vector3>();
        List<Vector2> uvs = new List<Vector2>();
        List<Vector2> shoreUvs = new List<Vector2>();
        List<int> triangles = new List<int>();
        List<float2[]> shorePolygonsWorld = CollectShorePolygonsWorld(groundHeights, body.waterLevelMetres, tileMinX, tileMinZ);
        int cornersPerSide = Mathf.RoundToInt(TileSizeMetres / CellSizeMetres) + 1;
        float[] shoreDistanceCache = new float[cornersPerSide * cornersPerSide];
        for (int cacheIndex = 0; cacheIndex < shoreDistanceCache.Length; cacheIndex++)
        {
            shoreDistanceCache[cacheIndex] = float.NaN;
        }

        for (int cellZ = 0; cellZ < cellsPerSide; cellZ++)
        {
            float localMinZ = cellZ * CellSizeMetres;
            float localMaxZ = localMinZ + CellSizeMetres;
            float cellCenterWorldZ = tileMinZ + localMinZ + CellSizeMetres * 0.5f;
            if (cellCenterWorldZ < body.boundsMin.z || cellCenterWorldZ > body.boundsMax.z)
            {
                continue;
            }

            for (int cellX = 0; cellX < cellsPerSide; cellX++)
            {
                float localMinX = cellX * CellSizeMetres;
                float localMaxX = localMinX + CellSizeMetres;
                float cellCenterWorldX = tileMinX + localMinX + CellSizeMetres * 0.5f;
                if (cellCenterWorldX < body.boundsMin.x || cellCenterWorldX > body.boundsMax.x)
                {
                    continue;
                }

                if (!CellHasAnyGroundBelowLevel(groundHeights, localMinX, localMinZ, body.waterLevelMetres))
                {
                    continue;
                }

                int firstVertex = vertices.Count;
                AddCornerVertex(shorePolygonsWorld, vertices, normals, uvs, shoreUvs, shoreDistanceCache, groundHeights, body.waterLevelMetres, localMinX, localMinZ, surfaceY, tileMinX, tileMinZ, halfTile);
                AddCornerVertex(shorePolygonsWorld, vertices, normals, uvs, shoreUvs, shoreDistanceCache, groundHeights, body.waterLevelMetres, localMinX, localMaxZ, surfaceY, tileMinX, tileMinZ, halfTile);
                AddCornerVertex(shorePolygonsWorld, vertices, normals, uvs, shoreUvs, shoreDistanceCache, groundHeights, body.waterLevelMetres, localMaxX, localMaxZ, surfaceY, tileMinX, tileMinZ, halfTile);
                AddCornerVertex(shorePolygonsWorld, vertices, normals, uvs, shoreUvs, shoreDistanceCache, groundHeights, body.waterLevelMetres, localMaxX, localMinZ, surfaceY, tileMinX, tileMinZ, halfTile);

                triangles.Add(firstVertex);
                triangles.Add(firstVertex + 1);
                triangles.Add(firstVertex + 2);
                triangles.Add(firstVertex);
                triangles.Add(firstVertex + 2);
                triangles.Add(firstVertex + 3);
            }
        }

        if (triangles.Count == 0)
        {
            return null;
        }

        Mesh mesh = new Mesh();
        mesh.name = "Water_" + tileCoordinate.x + "_" + tileCoordinate.y;
        mesh.indexFormat = vertices.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16;
        mesh.SetVertices(vertices);
        mesh.SetNormals(normals);
        mesh.SetUVs(0, uvs);
        mesh.SetUVs(1, shoreUvs);
        mesh.SetTriangles(triangles, 0);
        mesh.RecalculateBounds();
        return mesh;
    }

    // Plateau outlines are world-space and seam-free; the tile ground grid is not. Built once per mesh bake.
    private static List<float2[]> CollectShorePolygonsWorld(
        float[] groundHeights, float waterLevelMetres, float tileMinX, float tileMinZ)
    {
        List<float2[]> shorePolygons = new List<float2[]>();
        List<TerrainPlateau> plateaus = TerrainSurfaceTileAssembly.FindLoadedPlateaus();
        if (plateaus.Count == 0)
        {
            return shorePolygons;
        }

        List<TerrainSurfacePlateauInput> plateauInputs = new List<TerrainSurfacePlateauInput>();
        List<TerrainSurfaceRampInput> rampInputs = new List<TerrainSurfaceRampInput>();
        TerrainPlateau.CollectSurfaceInputs(plateaus, plateauInputs, rampInputs);
        float2 rectMin = new float2(tileMinX, tileMinZ);
        float2 rectMax = new float2(tileMinX + TileSizeMetres, tileMinZ + TileSizeMetres);
        TerrainSurfaceField field = TerrainSurfaceField.BuildForRect(
            plateauInputs, rampInputs, rectMin, rectMax, ShoreDistanceClampMetres + 2f);

        for (int plateauIndex = 0; plateauIndex < field.PlateauCount; plateauIndex++)
        {
            if (!field.IsPlateauActive(plateauIndex))
            {
                continue;
            }

            IReadOnlyList<float2> outline = field.ResolvedOutline(plateauIndex);
            if (outline.Count < 3)
            {
                continue;
            }

            float2[] outlineCopy = new float2[outline.Count];
            float2 centroid = float2.zero;
            for (int pointIndex = 0; pointIndex < outline.Count; pointIndex++)
            {
                outlineCopy[pointIndex] = outline[pointIndex];
                centroid += outline[pointIndex];
            }
            centroid /= outline.Count;

            // groundHeights already carries plateau offsets; remove the one at the sample point to get bare terrain.
            float2 samplePoint = math.clamp(centroid, rectMin, rectMax);
            float bareGround = SampleGroundBilinear(groundHeights, samplePoint.x - tileMinX, samplePoint.y - tileMinZ)
                - field.Sample(samplePoint).offsetMetres;
            if (bareGround + field.ChainOffsetMetres(plateauIndex) > waterLevelMetres)
            {
                shorePolygons.Add(outlineCopy);
            }
        }
        return shorePolygons;
    }

    // Negative inside, positive outside, magnitude is the distance to the nearest edge.
    private static float SignedDistanceToPolygon(float2[] polygon, float2 point)
    {
        float nearestSquared = float.MaxValue;
        bool inside = false;
        for (int pointIndex = 0, previousIndex = polygon.Length - 1; pointIndex < polygon.Length; previousIndex = pointIndex++)
        {
            float2 edgeStart = polygon[previousIndex];
            float2 edgeEnd = polygon[pointIndex];
            float2 edge = edgeEnd - edgeStart;
            float edgeLengthSquared = math.dot(edge, edge);
            float along = edgeLengthSquared > 0f ? math.saturate(math.dot(point - edgeStart, edge) / edgeLengthSquared) : 0f;
            nearestSquared = math.min(nearestSquared, math.lengthsq(point - (edgeStart + edge * along)));

            if ((edgeStart.y > point.y) != (edgeEnd.y > point.y)
                && point.x < (edgeEnd.x - edgeStart.x) * (point.y - edgeStart.y) / (edgeEnd.y - edgeStart.y) + edgeStart.x)
            {
                inside = !inside;
            }
        }
        float distance = math.sqrt(nearestSquared);
        return inside ? -distance : distance;
    }

    private static float CombineWithShorePolygons(float gridSignedDistance, List<float2[]> shorePolygonsWorld, float2 vertexWorld)
    {
        if (shorePolygonsWorld == null || shorePolygonsWorld.Count == 0)
        {
            return gridSignedDistance;
        }

        float polygonSigned = ShoreDistanceClampMetres;
        for (int polygonIndex = 0; polygonIndex < shorePolygonsWorld.Count; polygonIndex++)
        {
            float signed = SignedDistanceToPolygon(shorePolygonsWorld[polygonIndex], vertexWorld);
            if (signed < 0f)
            {
                polygonSigned = Mathf.Max(signed, -ShoreDistanceClampMetres);
                if (polygonSigned < 0f)
                {
                    break;
                }
            }
            else if (signed < polygonSigned)
            {
                polygonSigned = signed;
            }
        }
        polygonSigned = Mathf.Clamp(polygonSigned, -ShoreDistanceClampMetres, ShoreDistanceClampMetres);
        return Mathf.Abs(polygonSigned) < Mathf.Abs(gridSignedDistance) ? polygonSigned : gridSignedDistance;
    }

    private static void AddCornerVertex(
        List<float2[]> shorePolygonsWorld,
        List<Vector3> vertices,
        List<Vector3> normals,
        List<Vector2> uvs,
        List<Vector2> shoreUvs,
        float[] shoreDistanceCache,
        float[] groundHeights,
        float waterLevelMetres,
        float localFromMinX,
        float localFromMinZ,
        float surfaceY,
        float tileMinX,
        float tileMinZ,
        float halfTile)
    {
        // Corners sit on even metres, so the cache is indexed by cell corner.
        int cornersPerSide = Mathf.RoundToInt(TileSizeMetres / CellSizeMetres) + 1;
        int cornerIndex = Mathf.RoundToInt(localFromMinZ / CellSizeMetres) * cornersPerSide
            + Mathf.RoundToInt(localFromMinX / CellSizeMetres);
        if (float.IsNaN(shoreDistanceCache[cornerIndex]))
        {
            float gridDistance = ComputeSignedShoreDistanceMetres(
                groundHeights, waterLevelMetres, localFromMinX, localFromMinZ);
            shoreDistanceCache[cornerIndex] = CombineWithShorePolygons(
                gridDistance, shorePolygonsWorld, new float2(tileMinX + localFromMinX, tileMinZ + localFromMinZ));
        }
        shoreUvs.Add(new Vector2(shoreDistanceCache[cornerIndex], 1f));

        vertices.Add(new Vector3(localFromMinX - halfTile, surfaceY, localFromMinZ - halfTile));
        normals.Add(Vector3.up);
        uvs.Add(new Vector2(
            (tileMinX + localFromMinX) / UvMetresPerUnit,
            (tileMinZ + localFromMinZ) / UvMetresPerUnit));
    }

    // Positive over water, negative over land. Samples outside the tile are skipped, so a shore
    // just beyond the tile edge reads as the clamp value (seam limitation).
    private static float ComputeSignedShoreDistanceMetres(
        float[] groundHeights,
        float waterLevelMetres,
        float metresFromMinX,
        float metresFromMinZ)
    {
        bool vertexIsLand = SampleGroundBilinear(groundHeights, metresFromMinX, metresFromMinZ) > waterLevelMetres;
        int lastIndex = SamplesPerSide - 1;
        int windowRadius = Mathf.CeilToInt(ShoreDistanceClampMetres);
        int centreX = Mathf.RoundToInt(metresFromMinX);
        int centreZ = Mathf.RoundToInt(metresFromMinZ);
        float nearestSquared = float.MaxValue;

        for (int sampleZ = Mathf.Max(centreZ - windowRadius, 0); sampleZ <= Mathf.Min(centreZ + windowRadius, lastIndex); sampleZ++)
        {
            for (int sampleX = Mathf.Max(centreX - windowRadius, 0); sampleX <= Mathf.Min(centreX + windowRadius, lastIndex); sampleX++)
            {
                bool sampleIsLand = groundHeights[sampleZ * SamplesPerSide + sampleX] > waterLevelMetres;
                if (sampleIsLand == vertexIsLand)
                {
                    continue;
                }

                float deltaX = sampleX - metresFromMinX;
                float deltaZ = sampleZ - metresFromMinZ;
                nearestSquared = Mathf.Min(nearestSquared, deltaX * deltaX + deltaZ * deltaZ);
            }
        }

        float distance = nearestSquared == float.MaxValue
            ? ShoreDistanceClampMetres
            : Mathf.Max(Mathf.Sqrt(nearestSquared) - 0.5f, 0f);
        distance = Mathf.Min(distance, ShoreDistanceClampMetres);
        return vertexIsLand ? -distance : distance;
    }

    // Corners alone miss a bite narrower than the cell; ground is 1 m spaced so test all 3 x 3 samples.
    private static bool CellHasAnyGroundBelowLevel(float[] groundHeights, float localMinX, float localMinZ, float waterLevelMetres)
    {
        for (int stepZ = 0; stepZ <= 2; stepZ++)
        {
            for (int stepX = 0; stepX <= 2; stepX++)
            {
                if (SampleGroundBilinear(groundHeights, localMinX + stepX, localMinZ + stepZ) < waterLevelMetres)
                {
                    return true;
                }
            }
        }
        return false;
    }

    // Offsets are metres from the tile's min corner; the array is 1 m spaced, index = sz * 101 + sx.
    private static float SampleGroundBilinear(float[] groundHeights, float metresFromMinX, float metresFromMinZ)
    {
        int lastIndex = SamplesPerSide - 1;
        float clampedX = Mathf.Clamp(metresFromMinX, 0f, lastIndex);
        float clampedZ = Mathf.Clamp(metresFromMinZ, 0f, lastIndex);
        int sampleX = Mathf.Min(Mathf.FloorToInt(clampedX), lastIndex - 1);
        int sampleZ = Mathf.Min(Mathf.FloorToInt(clampedZ), lastIndex - 1);
        float fractionX = clampedX - sampleX;
        float fractionZ = clampedZ - sampleZ;

        float lowerLeft = groundHeights[sampleZ * SamplesPerSide + sampleX];
        float lowerRight = groundHeights[sampleZ * SamplesPerSide + sampleX + 1];
        float upperLeft = groundHeights[(sampleZ + 1) * SamplesPerSide + sampleX];
        float upperRight = groundHeights[(sampleZ + 1) * SamplesPerSide + sampleX + 1];
        return Mathf.Lerp(
            Mathf.Lerp(lowerLeft, lowerRight, fractionX),
            Mathf.Lerp(upperLeft, upperRight, fractionX),
            fractionZ);
    }
}
#endif
