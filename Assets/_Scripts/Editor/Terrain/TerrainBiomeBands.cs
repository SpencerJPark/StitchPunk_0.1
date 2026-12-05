#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;

public static class TerrainBiomeBands
{
    // A patch is about half a noise wavelength, so the frequency is half the reciprocal of the patch size.
    private const float FrequencyPerPatch = 0.5f;
    private const float UnboundedHeightMetres = 100000f;
    private const int CumulativeTableGridSize = 127;
    private const float CumulativeTableGridSpacing = 0.37f;
    private const int MaximumOctaves = 5;
    private const float OctavePositionOffset = 31.7f;
    private const float SeedOffsetRange = 1000f;

    private static readonly Dictionary<int, float[]> SortedSamplesByFbmSettings = new Dictionary<int, float[]>();
    private static readonly object SortedSamplesLock = new object();

    public struct RaisedBand
    {
        public float lower01;
        public float upper01;
        public float heightMetres;
        public TerrainBiomeNoiseShape shape;
    }

    // Equalised through the empirical CDF so the value is uniform on 0..1 and a band's width is exactly its share.
    public static float Noise01(TerrainBiomeNoiseShape shape, int worldSeed, float worldX, float worldZ)
    {
        int octaves = Mathf.Clamp(shape.octaves, 1, MaximumOctaves);
        float frequency = FrequencyPerPatch / Mathf.Max(shape.patchSizeMetres, 1f);
        float2 position = new float2(worldX / Mathf.Max(shape.stretchX, 0.1f), worldZ / Mathf.Max(shape.stretchZ, 0.1f)) * frequency;

        uint seedHash = MixSeedAndOffset(worldSeed, shape.seedOffset);
        float2 seedPositionOffset = new float2(
            (seedHash & 0xFFFFu) / 65536f * SeedOffsetRange,
            (seedHash >> 16) / 65536f * SeedOffsetRange);

        float rawNoise01 = RawFractalNoise01(octaves, shape.gain, position + seedPositionOffset);
        float[] sortedSamples = SortedSamplesFor(octaves, shape.gain);
        return EqualiseThroughSortedSamples(sortedSamples, rawNoise01);
    }

    public static bool HasBands(TerrainBiome biome)
    {
        if (biome == null) return false;
        if (biome.noiseStacks == null || biome.noiseStacks.Count == 0) return false;
        TerrainBiomeNoiseStack firstStack = biome.noiseStacks[0];
        return firstStack != null && firstStack.bands != null && firstStack.bands.Count > 0;
    }

    public static List<TerrainBiomeRule> ToGroundRules(TerrainBiome biome)
    {
        List<TerrainBiomeRule> rules = new List<TerrainBiomeRule>();
        if (!HasBands(biome)) return rules;

        TerrainBiomeNoiseStack stack = biome.noiseStacks[0];
        float[] upperBounds = BoundariesOf(stack);
        for (int bandIndex = 0; bandIndex < stack.bands.Count; bandIndex++)
        {
            TerrainBiomeBand band = stack.bands[bandIndex];
            if (band == null || band.outcome != TerrainBiomeBandOutcome.GroundLayer) continue;

            rules.Add(new TerrainBiomeRule
            {
                layer = band.groundLayer,
                heightRange = new Vector2(-UnboundedHeightMetres, UnboundedHeightMetres),
                slopeRangeDegrees = new Vector2(0f, 90f),
                noiseThreshold = bandIndex == 0 ? 0f : upperBounds[bandIndex - 1],
                weight = 1f,
                useStackNoise = true,
                stackNoise = stack.shape
            });
        }
        return rules;
    }

    public static float[] BoundariesOf(TerrainBiomeNoiseStack stack)
    {
        if (stack == null || stack.bands == null || stack.bands.Count == 0) return new float[0];

        float[] upperBounds = new float[stack.bands.Count];
        for (int bandIndex = 0; bandIndex < upperBounds.Length; bandIndex++)
        {
            TerrainBiomeBand band = stack.bands[bandIndex];
            upperBounds[bandIndex] = band == null ? 1f : Mathf.Clamp01(band.upperBound01);
        }
        Array.Sort(upperBounds);
        upperBounds[upperBounds.Length - 1] = 1f;
        return upperBounds;
    }

    public static int BandIndexAt(TerrainBiomeNoiseStack stack, float noise01)
    {
        float[] upperBounds = BoundariesOf(stack);
        for (int bandIndex = 0; bandIndex < upperBounds.Length; bandIndex++)
        {
            if (upperBounds[bandIndex] > noise01) return bandIndex;
        }
        return Mathf.Max(0, upperBounds.Length - 1);
    }

    public static List<RaisedBand> RaisedBands(TerrainBiome biome)
    {
        List<RaisedBand> raisedBands = new List<RaisedBand>();
        if (!HasBands(biome)) return raisedBands;

        TerrainBiomeNoiseStack stack = biome.noiseStacks[0];
        float[] upperBounds = BoundariesOf(stack);
        for (int bandIndex = 0; bandIndex < stack.bands.Count; bandIndex++)
        {
            TerrainBiomeBand band = stack.bands[bandIndex];
            if (band == null || band.outcome != TerrainBiomeBandOutcome.RaisedGround || band.raisedHeightMetres <= 0f) continue;

            raisedBands.Add(new RaisedBand
            {
                lower01 = bandIndex == 0 ? 0f : upperBounds[bandIndex - 1],
                upper01 = upperBounds[bandIndex],
                heightMetres = band.raisedHeightMetres,
                shape = stack.shape
            });
        }
        return raisedBands;
    }

    public static float[] MeasureShares(TerrainBiomeNoiseStack stack, int worldSeed, float areaMetres, float sampleSpacingMetres)
    {
        float[] upperBounds = BoundariesOf(stack);
        float[] shares = new float[upperBounds.Length];
        if (upperBounds.Length == 0) return shares;

        float spacing = Mathf.Max(sampleSpacingMetres, 0.01f);
        int samplesPerSide = Mathf.Max(1, Mathf.FloorToInt(areaMetres / spacing));
        float firstSampleCoordinate = -areaMetres * 0.5f;
        int[] counts = new int[upperBounds.Length];
        for (int sampleZ = 0; sampleZ < samplesPerSide; sampleZ++)
        {
            for (int sampleX = 0; sampleX < samplesPerSide; sampleX++)
            {
                float noise01 = Noise01(stack.shape, worldSeed, firstSampleCoordinate + sampleX * spacing, firstSampleCoordinate + sampleZ * spacing);
                counts[BandIndexAt(stack, noise01)]++;
            }
        }

        float totalSamples = samplesPerSide * samplesPerSide;
        for (int bandIndex = 0; bandIndex < shares.Length; bandIndex++) shares[bandIndex] = counts[bandIndex] / totalSamples;
        return shares;
    }

    // Integer mixing: a float multiply like seed * 12.9898f loses the low digits of large seeds.
    private static uint MixSeedAndOffset(int worldSeed, int seedOffset)
    {
        unchecked
        {
            uint hash = (uint)worldSeed * 2654435761u;
            hash ^= (uint)seedOffset * 2246822519u + 374761393u;
            hash ^= hash >> 15;
            hash *= 2246822519u;
            hash ^= hash >> 13;
            hash *= 3266489917u;
            hash ^= hash >> 16;
            return hash;
        }
    }

    private static float RawFractalNoise01(int octaves, float gain, float2 position)
    {
        float amplitude = 1f;
        float amplitudeSum = 0f;
        float total = 0f;
        float2 octavePosition = position;
        for (int octave = 0; octave < octaves; octave++)
        {
            float octaveNoise01 = noise.snoise(octavePosition + new float2(octave * OctavePositionOffset)) * 0.5f + 0.5f;
            total += octaveNoise01 * amplitude;
            amplitudeSum += amplitude;
            amplitude *= gain;
            octavePosition *= 2f;
        }
        return amplitudeSum > 0f ? total / amplitudeSum : 0f;
    }

    private static float[] SortedSamplesFor(int octaves, float gain)
    {
        int key = octaves * 1000003 + Mathf.RoundToInt(gain * 1000f);
        lock (SortedSamplesLock)
        {
            float[] sortedSamples;
            if (!SortedSamplesByFbmSettings.TryGetValue(key, out sortedSamples))
            {
                sortedSamples = BuildSortedSamples(octaves, gain);
                SortedSamplesByFbmSettings[key] = sortedSamples;
            }
            return sortedSamples;
        }
    }

    private static float[] BuildSortedSamples(int octaves, float gain)
    {
        float[] samples = new float[CumulativeTableGridSize * CumulativeTableGridSize];
        float2 gridOffset = new float2(0.1234f, 0.5678f);
        int writeIndex = 0;
        for (int gridZ = 0; gridZ < CumulativeTableGridSize; gridZ++)
        {
            for (int gridX = 0; gridX < CumulativeTableGridSize; gridX++)
            {
                float2 samplePosition = new float2(gridX, gridZ) * CumulativeTableGridSpacing + gridOffset;
                samples[writeIndex++] = RawFractalNoise01(octaves, gain, samplePosition);
            }
        }
        Array.Sort(samples);
        return samples;
    }

    private static float EqualiseThroughSortedSamples(float[] sortedSamples, float rawNoise01)
    {
        int lowIndex = 0;
        int highIndex = sortedSamples.Length;
        while (lowIndex < highIndex)
        {
            int middleIndex = (lowIndex + highIndex) / 2;
            if (sortedSamples[middleIndex] < rawNoise01) lowIndex = middleIndex + 1;
            else highIndex = middleIndex;
        }

        if (lowIndex == 0) return 0f;
        if (lowIndex >= sortedSamples.Length) return 1f;

        float previousSample = sortedSamples[lowIndex - 1];
        float nextSample = sortedSamples[lowIndex];
        float blend = nextSample > previousSample ? (rawNoise01 - previousSample) / (nextSample - previousSample) : 0f;
        return (lowIndex - 1 + blend) / (sortedSamples.Length - 1);
    }
}
#endif
