#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;

public static class TerrainBiomeGroundRules
{
    // A patch is about half a noise wavelength, so the frequency is half the reciprocal of the patch size.
    private const float FrequencyPerPatch = 0.5f;
    private const float MinimumShareToEmitRule = 0.0005f;
    private const float UnboundedHeightMetres = 100000f;
    private const int CumulativeTableGridSize = 127;
    private const float CumulativeTableGridSpacing = 0.37f;
    private const float NeverPassesThreshold = 2f;

    private static readonly Lazy<float[]> SortedNoise01Samples = new Lazy<float[]>(BuildSortedNoise01Samples);

    public static List<TerrainBiomeRule> RulesOf(TerrainBiome biome)
    {
        if (biome == null) return new List<TerrainBiomeRule>();
        if (biome.exactGroundRules != null && biome.exactGroundRules.Count > 0)
            return new List<TerrainBiomeRule>(biome.exactGroundRules);
        return FromMix(biome.groundMix);
    }

    public static List<TerrainBiomeRule> FromMix(TerrainBiomeGroundMix mix)
    {
        TerrainSplatLayer[] layersInRuleOrder = { TerrainSplatLayer.Grass, TerrainSplatLayer.Forest, TerrainSplatLayer.Stone, TerrainSplatLayer.Special1 };
        float[] shares =
        {
            Mathf.Max(0f, mix.grassShare01),
            Mathf.Max(0f, mix.forestShare01),
            Mathf.Max(0f, mix.stoneShare01),
            Mathf.Max(0f, mix.special1Share01)
        };

        float shareTotal = shares[0] + shares[1] + shares[2] + shares[3];
        if (shareTotal > 1f)
        {
            for (int shareIndex = 0; shareIndex < shares.Length; shareIndex++) shares[shareIndex] /= shareTotal;
        }

        // Later rules override earlier ones, so each rule must pass more often than its share to leave that share after being overridden.
        float[] passProbabilities = new float[shares.Length];
        float probabilityNoLaterRulePasses = 1f;
        for (int ruleIndex = shares.Length - 1; ruleIndex >= 0; ruleIndex--)
        {
            float passProbability = probabilityNoLaterRulePasses > 0f ? shares[ruleIndex] / probabilityNoLaterRulePasses : 0f;
            passProbability = Mathf.Clamp01(passProbability);
            passProbabilities[ruleIndex] = passProbability;
            probabilityNoLaterRulePasses *= 1f - passProbability;
        }

        float noiseFrequency = 1f / Mathf.Max(mix.patchSizeMetres, 1f) * FrequencyPerPatch;
        List<TerrainBiomeRule> rules = new List<TerrainBiomeRule>();
        for (int ruleIndex = 0; ruleIndex < shares.Length; ruleIndex++)
        {
            if (shares[ruleIndex] <= MinimumShareToEmitRule) continue;

            bool isLaidAsFields = layersInRuleOrder[ruleIndex] == TerrainSplatLayer.Special1 && mix.special1FieldWidthMetres > 0f;
            if (isLaidAsFields)
            {
                // A field's value is uniform in 0..1, and only the ground inside a field can pass, so the threshold makes up for the tracks.
                float shareInsideAField = TerrainFieldPattern.ShareOfGroundInsideAField(mix.special1FieldWidthMetres);
                float shareOfFieldsPlanted = shareInsideAField > 0f ? passProbabilities[ruleIndex] / shareInsideAField : 0f;
                rules.Add(new TerrainBiomeRule
                {
                    layer = TerrainSplatLayer.Special1,
                    heightRange = new UnityEngine.Vector2(-UnboundedHeightMetres, UnboundedHeightMetres),
                    slopeRangeDegrees = new UnityEngine.Vector2(0f, 90f),
                    noiseThreshold = Mathf.Max(0f, 1f - shareOfFieldsPlanted),
                    weight = 1f,
                    fieldWidthMetres = mix.special1FieldWidthMetres
                });
                continue;
            }

            rules.Add(new TerrainBiomeRule
            {
                layer = layersInRuleOrder[ruleIndex],
                heightRange = new UnityEngine.Vector2(-UnboundedHeightMetres, UnboundedHeightMetres),
                slopeRangeDegrees = new UnityEngine.Vector2(0f, 90f),
                noiseFrequency = noiseFrequency,
                noiseThreshold = NoiseThresholdForShare(passProbabilities[ruleIndex]),
                weight = 1f
            });
        }
        return rules;
    }

    public static float NoiseThresholdForShare(float share01)
    {
        if (share01 >= 1f) return 0f;
        if (share01 <= 0f) return NeverPassesThreshold;

        float[] sortedSamples = SortedNoise01Samples.Value;
        int sampleIndex = Mathf.RoundToInt((1f - share01) * (sortedSamples.Length - 1));
        return sortedSamples[sampleIndex];
    }

    private static float[] BuildSortedNoise01Samples()
    {
        float[] samples = new float[CumulativeTableGridSize * CumulativeTableGridSize];
        float2 gridOffset = new float2(0.1234f, 0.5678f);
        int writeIndex = 0;
        for (int gridZ = 0; gridZ < CumulativeTableGridSize; gridZ++)
        {
            for (int gridX = 0; gridX < CumulativeTableGridSize; gridX++)
            {
                float2 samplePosition = new float2(gridX, gridZ) * CumulativeTableGridSpacing + gridOffset;
                samples[writeIndex++] = noise.snoise(samplePosition) * 0.5f + 0.5f;
            }
        }
        Array.Sort(samples);
        return samples;
    }
}
#endif
