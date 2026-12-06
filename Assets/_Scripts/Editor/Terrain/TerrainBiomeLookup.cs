#if UNITY_EDITOR
using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;

public struct TerrainBiomeSample
{
    public TerrainBiome biome;
    public TerrainBiome neighbourBiome;
    public float neighbourWeight01;
    public float metresToBorder;
}

public static class TerrainBiomeLookup
{
    // Called per texel from worker threads: biomes are compared by reference only, never with Unity's == (it asks the engine whether the object is alive).

    public const float BiomeCellMetres = 100f;
    public const float BiomeBlendBandMetres = 24f;
    public const float BorderWarpMetres = 18f;
    public const float BorderWarpWavelengthMetres = 70f;

    private const float CellNoiseFrequency = 0.2f;
    private const float CellNoiseContrast = 1.8f;
    private const float SecondOctaveFrequencyScale = 2.7f;
    private const float SecondOctaveAmplitudeScale = 0.35f;

    private static readonly float2 WarpOffsetX = new float2(17.3f, 41.7f);
    private static readonly float2 WarpOffsetZ = new float2(83.1f, 5.9f);
    private static readonly float2 WarpSecondOctaveOffsetX = new float2(123.4f, 56.2f);
    private static readonly float2 WarpSecondOctaveOffsetZ = new float2(9.7f, 201.5f);

    public static Vector2Int CellOf(Vector2 worldXZ)
    {
        return new Vector2Int(
            Mathf.FloorToInt(worldXZ.x / BiomeCellMetres + 0.5f),
            Mathf.FloorToInt(worldXZ.y / BiomeCellMetres + 0.5f));
    }

    // Replaced whole by TerrainWorldMapAssets, read from worker threads, never mutated.
    public static Dictionary<Vector2Int, TerrainBiome> WorldMapBiomeOverrides;

    public static TerrainBiome CellBiome(IReadOnlyList<TerrainBiome> biomes, int seed, Vector2Int cell)
    {
        Dictionary<Vector2Int, TerrainBiome> overrides = WorldMapBiomeOverrides;
        if (overrides != null && overrides.TryGetValue(cell, out TerrainBiome paintedBiome) && !ReferenceEquals(paintedBiome, null))
        {
            return paintedBiome;
        }

        if (biomes == null)
        {
            return null;
        }

        int nonNullCount = 0;
        for (int biomeIndex = 0; biomeIndex < biomes.Count; biomeIndex++)
        {
            if (!ReferenceEquals(biomes[biomeIndex], null))
            {
                nonNullCount++;
            }
        }
        if (nonNullCount == 0)
        {
            return null;
        }

        float2 seedOffset = CreateSeedOffset(seed);
        float noise01 = noise.snoise(new float2(cell.x, cell.y) * CellNoiseFrequency + seedOffset) * 0.5f + 0.5f;
        // Simplex noise bunches around 0.5, which would starve the first and last biome; stretch it back out.
        float contrasted01 = math.saturate((noise01 - 0.5f) * CellNoiseContrast + 0.5f);
        int pickedIndex = math.clamp((int)math.floor(contrasted01 * nonNullCount), 0, nonNullCount - 1);

        int nonNullSeen = 0;
        for (int biomeIndex = 0; biomeIndex < biomes.Count; biomeIndex++)
        {
            if (ReferenceEquals(biomes[biomeIndex], null))
            {
                continue;
            }
            if (nonNullSeen == pickedIndex)
            {
                return biomes[biomeIndex];
            }
            nonNullSeen++;
        }
        return null;
    }

    public static Vector2 WarpedPosition(int seed, Vector2 worldXZ)
    {
        float2 seedOffset = CreateSeedOffset(seed);
        float2 position = new float2(worldXZ.x, worldXZ.y) + seedOffset;
        float frequency = 1f / BorderWarpWavelengthMetres;
        float secondFrequency = frequency * SecondOctaveFrequencyScale;
        float secondAmplitude = BorderWarpMetres * SecondOctaveAmplitudeScale;

        float warpX = noise.snoise(position * frequency + WarpOffsetX) * BorderWarpMetres
            + noise.snoise(position * secondFrequency + WarpSecondOctaveOffsetX) * secondAmplitude;
        float warpZ = noise.snoise(position * frequency + WarpOffsetZ) * BorderWarpMetres
            + noise.snoise(position * secondFrequency + WarpSecondOctaveOffsetZ) * secondAmplitude;

        return new Vector2(worldXZ.x + warpX, worldXZ.y + warpZ);
    }

    public static TerrainBiomeSample BiomeAt(IReadOnlyList<TerrainBiome> biomes, int seed, Vector2 worldXZ)
    {
        TerrainBiomeSample sample = default;
        sample.metresToBorder = float.MaxValue;

        Vector2 warped = WarpedPosition(seed, worldXZ);
        Vector2Int cell = CellOf(warped);
        TerrainBiome ownBiome = CellBiome(biomes, seed, cell);
        if (ReferenceEquals(ownBiome, null))
        {
            return sample;
        }
        sample.biome = ownBiome;

        float cellMinX = cell.x * BiomeCellMetres - BiomeCellMetres * 0.5f;
        float cellMaxX = cellMinX + BiomeCellMetres;
        float cellMinZ = cell.y * BiomeCellMetres - BiomeCellMetres * 0.5f;
        float cellMaxZ = cellMinZ + BiomeCellMetres;

        float nearestMetres = float.MaxValue;
        TerrainBiome nearestBiome = null;
        for (int offsetZ = -1; offsetZ <= 1; offsetZ++)
        {
            for (int offsetX = -1; offsetX <= 1; offsetX++)
            {
                if (offsetX == 0 && offsetZ == 0)
                {
                    continue;
                }
                TerrainBiome neighbour = CellBiome(biomes, seed, new Vector2Int(cell.x + offsetX, cell.y + offsetZ));
                if (ReferenceEquals(neighbour, null) || ReferenceEquals(neighbour, ownBiome))
                {
                    continue;
                }

                float distanceX = offsetX == 0 ? 0f : (offsetX > 0 ? cellMaxX - warped.x : warped.x - cellMinX);
                float distanceZ = offsetZ == 0 ? 0f : (offsetZ > 0 ? cellMaxZ - warped.y : warped.y - cellMinZ);
                float metres = Mathf.Sqrt(distanceX * distanceX + distanceZ * distanceZ);
                if (metres < nearestMetres)
                {
                    nearestMetres = metres;
                    nearestBiome = neighbour;
                }
            }
        }

        if (!ReferenceEquals(nearestBiome, null) && nearestMetres < BiomeBlendBandMetres)
        {
            sample.neighbourBiome = nearestBiome;
            sample.metresToBorder = nearestMetres;
            sample.neighbourWeight01 = 0.5f * (1f - math.saturate(nearestMetres / BiomeBlendBandMetres));
        }
        return sample;
    }

    // An integer hash, not the generator's float idiom: seed * 12.9898f loses the last digits of a large seed, so 20261132 and 20261133 gave the same map.
    private static float2 CreateSeedOffset(int seed)
    {
        uint hashed = math.hash(new int2(seed, 0x51ED270B));
        return new float2((hashed & 0xFFFF) / 65535f, (hashed >> 16) / 65535f) * 1000f;
    }
}
#endif
