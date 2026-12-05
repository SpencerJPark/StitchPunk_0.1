using System.Collections.Generic;
using UnityEngine;

[System.Serializable]
public struct TerrainBiomeSpawnable
{
    public GameObject prefab;
    [Min(0f), Tooltip("How many per 100 m x 100 m of ground this biome covers, before spacing and layers thin them out.")]
    public float densityPerHectare;
    [Tooltip("Ground it may stand on. Empty = any ground.")]
    public TerrainSplatLayer[] allowedLayers;
    [Min(0f)]
    public float minSpacingMetres;
    [Range(0f, 1f), Tooltip("0 = spread evenly, 1 = gathered into pockets with open ground between.")]
    public float clusterStrength01;
}

// Share of the biome's ground each slot covers; what is left over is dirt.
[System.Serializable]
public struct TerrainBiomeGroundMix
{
    [Range(0f, 1f)] public float grassShare01;
    [Range(0f, 1f)] public float forestShare01;
    [Range(0f, 1f)] public float stoneShare01;
    [Range(0f, 1f), Tooltip("The biome's own ground (wheat, sand). Needs a texture in the palette's Special 1 slot.")]
    public float special1Share01;
    [Min(1f), Tooltip("Rough width of one patch of ground, in metres.")]
    public float patchSizeMetres;
    [Min(0f), Tooltip("Above 0 the whole mix is laid as a patchwork of crop strips this wide (farmland): each strip is one of the shares, dirt is ploughed earth. 0 = noise patches.")]
    public float special1FieldWidthMetres;
}

[System.Serializable]
public struct TerrainBiomeLandformMix
{
    [Min(0f)] public float mesasPerSquareKilometre;
    [Min(0f)] public float tiersPerSquareKilometre;
    [Min(0f)] public float lowPlateausPerSquareKilometre;
    [Min(0f)] public float pondsPerSquareKilometre;
}

public enum TerrainBiomeBandOutcome
{
    GroundLayer,
    RaisedGround
}

[System.Serializable]
public struct TerrainBiomeNoiseShape
{
    [Min(1f), Tooltip("Rough width of one patch, in metres.")]
    public float patchSizeMetres;
    [Min(0.1f)] public float stretchX;
    [Min(0.1f)] public float stretchZ;
    [Range(1, 5)] public int octaves;
    [Range(0.1f, 0.9f)] public float gain;
    public int seedOffset;

    public static TerrainBiomeNoiseShape Default()
    {
        return new TerrainBiomeNoiseShape { patchSizeMetres = 60f, stretchX = 1f, stretchZ = 1f, octaves = 2, gain = 0.5f, seedOffset = 0 };
    }
}

[System.Serializable]
public class TerrainBiomeBand
{
    [Range(0f, 1f), Tooltip("Top of this band on the noise scale; the band starts where the one below it ends.")]
    public float upperBound01 = 1f;
    public TerrainBiomeBandOutcome outcome = TerrainBiomeBandOutcome.GroundLayer;
    public TerrainSplatLayer groundLayer = TerrainSplatLayer.Grass;
    [Min(0f)] public float raisedHeightMetres = 4f;
    [Tooltip("The next noise stack decides inside this band.")]
    public bool openToNextNoise;
}

// Bands are ascending by upperBound01 and the last one ends at 1. Only stack 0 is read by the generator today; later stacks are kept for 'open to the next noise'.
[System.Serializable]
public class TerrainBiomeNoiseStack
{
    public TerrainBiomeNoiseShape shape = TerrainBiomeNoiseShape.Default();
    public List<TerrainBiomeBand> bands = new List<TerrainBiomeBand>();

    public static TerrainBiomeNoiseStack CreateDefault()
    {
        TerrainBiomeNoiseStack stack = new TerrainBiomeNoiseStack();
        stack.bands.Add(new TerrainBiomeBand { upperBound01 = 0.25f, groundLayer = TerrainSplatLayer.Dirt });
        stack.bands.Add(new TerrainBiomeBand { upperBound01 = 0.7f, groundLayer = TerrainSplatLayer.Grass });
        stack.bands.Add(new TerrainBiomeBand { upperBound01 = 1f, groundLayer = TerrainSplatLayer.Forest });
        return stack;
    }
}

[CreateAssetMenu(menuName = "Stitch Punk/Terrain/Biome", fileName = "TerrainBiome")]
public class TerrainBiome : ScriptableObject
{
    public string displayName = "Biome";
    public TerrainPalette palette;
    [Tooltip("Swatch on the world canvas.")]
    public Color mapColour = new Color(0.36f, 0.5f, 0.3f);

    [ColorUsage(false, true), Tooltip("Multiplies the cliff rock's colour in this biome (white = the rock as drawn, up to 4 per channel). Blends softly into the next biome's over 24 m.")]
    public Color cliffTint = Color.white;

    public TerrainBiomeGroundMix groundMix = new TerrainBiomeGroundMix { grassShare01 = 0.7f, forestShare01 = 0.2f, patchSizeMetres = 45f };

    [Tooltip("Leave empty to use the ground mix. Filled, these rules place the ground instead (height and slope limits, exact noise).")]
    public List<TerrainBiomeRule> exactGroundRules = new List<TerrainBiomeRule>();

    [Tooltip("Empty = the ground mix / exact rules above decide. Filled, noise bands decide ground and raised ground instead.")]
    public List<TerrainBiomeNoiseStack> noiseStacks = new List<TerrainBiomeNoiseStack>();

    public TerrainBiomeLandformMix landformMix = new TerrainBiomeLandformMix
    {
        mesasPerSquareKilometre = 20f,
        tiersPerSquareKilometre = 10f,
        lowPlateausPerSquareKilometre = 25f,
        pondsPerSquareKilometre = 20f
    };

    [Tooltip("A ready-made set of trees, rocks and props scattered over this biome's ground. The spawnables below are added on top.")]
    public TerrainScatterSet scatterSet;
    [Min(0f), Tooltip("Multiplies every density in the scatter set. 0 = none of it.")]
    public float scatterSetDensityScale = 1f;

    public List<TerrainBiomeSpawnable> spawnables = new List<TerrainBiomeSpawnable>();
}
