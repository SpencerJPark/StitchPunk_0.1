using System;
using System.Collections.Generic;
using UnityEngine;

// layers: 0 Dirt, 1 Grass, 2 Forest, 3 Stone (TerrainSplatLayer order)
[Serializable]
public struct TerrainEdgePairOverride
{
    public int upperLayer;
    public int lowerLayer;
    [Tooltip("Same 8x4 atlas layout (128 px cells) as the grass, forest and stone edge atlases.")]
    public Texture2D atlas;
    [Tooltip("The drawn 16-case sheet the atlas was baked from, kept so it can be baked again.")]
    public Texture2D drawnSheet;
}

[Serializable]
public struct TerrainEdgeAdjacencyRule
{
    public int layerA;
    public int layerB;
    public int bufferLayer;
    public int bufferWidthCorners;
}

[CreateAssetMenu(menuName = "Stitch Punk/Terrain/Edge Pair Table")]
public class TerrainEdgePairTable : ScriptableObject
{
    public const int MaxPairOverrides = 3;
    const int HighestLayerIndex = 3;

    public List<TerrainEdgePairOverride> pairOverrides = new List<TerrainEdgePairOverride>();
    public List<TerrainEdgeAdjacencyRule> adjacencyRules = new List<TerrainEdgeAdjacencyRule>();
    public int minIslandCorners = 3;
    public int minHoleCorners = 3;

    void OnValidate()
    {
        if (pairOverrides.Count > MaxPairOverrides)
        {
            Debug.LogWarning("TerrainEdgePairTable '" + name + "' has more than " + MaxPairOverrides + " pair overrides; the extra entries are ignored.", this);
        }

        for (int overrideIndex = 0; overrideIndex < pairOverrides.Count; overrideIndex++)
        {
            TerrainEdgePairOverride pairOverride = pairOverrides[overrideIndex];
            pairOverride.upperLayer = Mathf.Clamp(pairOverride.upperLayer, 0, HighestLayerIndex);
            pairOverride.lowerLayer = Mathf.Clamp(pairOverride.lowerLayer, 0, HighestLayerIndex);
            pairOverrides[overrideIndex] = pairOverride;
        }

        for (int ruleIndex = 0; ruleIndex < adjacencyRules.Count; ruleIndex++)
        {
            TerrainEdgeAdjacencyRule rule = adjacencyRules[ruleIndex];
            rule.layerA = Mathf.Clamp(rule.layerA, 0, HighestLayerIndex);
            rule.layerB = Mathf.Clamp(rule.layerB, 0, HighestLayerIndex);
            rule.bufferLayer = Mathf.Clamp(rule.bufferLayer, 0, HighestLayerIndex);
            rule.bufferWidthCorners = Mathf.Max(1, rule.bufferWidthCorners);
            adjacencyRules[ruleIndex] = rule;
        }
    }
}
