using System.Collections.Generic;
using UnityEngine;

[System.Serializable]
public struct TerrainHeightLayer
{
    public float frequencyPerMetre;
    public float amplitudeMetres;
    public int octaves;
    public float lacunarity;
    public float gain;
}

// A rule passes when noise01 * weight >= noiseThreshold with height and slope inside their ranges; a passing later rule overrides an earlier one.
[System.Serializable]
public struct TerrainBiomeRule
{
    public TerrainSplatLayer layer;
    public Vector2 heightRange;
    public Vector2 slopeRangeDegrees;
    public float noiseFrequency;
    public float noiseThreshold;
    public float weight;
    [Tooltip("Above 0 the rule reads the farm patchwork (strips this wide) instead of noise.")]
    public float fieldWidthMetres;
    [Tooltip("True for a rule made from a biome's noise bands: it reads stackNoise (equalised 0..1, world coordinates, no warp) instead of noiseFrequency.")]
    public bool useStackNoise;
    public TerrainBiomeNoiseShape stackNoise;
}

[System.Serializable]
public struct TerrainMountainFeature
{
    [Tooltip("World X,Z. Same as the end point for a single peak; different for a ridge between the two.")]
    public Vector2 startWorld;
    public Vector2 endWorld;
    public float radiusMetres;
    public float heightMetres;
}

[System.Serializable]
public struct TerrainFlatArea
{
    [Tooltip("World X,Z.")]
    public Vector2 centreWorld;
    [Tooltip("Ground is exactly heightMetres inside this radius.")]
    public float flatRadiusMetres;
    [Tooltip("Generated terrain is untouched beyond this radius.")]
    public float blendEndRadiusMetres;
    public float heightMetres;
}

// A river's valley: the ground is lowered to the bed along the polyline, so the river runs downhill all the way and never has to climb a rise.
[System.Serializable]
public struct TerrainRiverValley
{
    [Tooltip("World X,Z with the bed height in Y; the bed never rises along the list.")]
    public List<Vector3> bedPointsWorld;
    [Tooltip("Ground is exactly at the bed inside this distance of the polyline.")]
    public float floorHalfWidthMetres;
    [Tooltip("Generated terrain is untouched beyond this distance.")]
    public float valleyHalfWidthMetres;
    public Vector2 boundsMinWorld;
    public Vector2 boundsMaxWorld;
}

public enum TerrainWorldEdgeSide { North, South, East, West }

[System.Serializable]
public struct TerrainCoastFalloff
{
    public bool enabled;
    public float seaLevelMetres;
    [Tooltip("Ground is pulled under the sea over this distance in from each sea edge.")]
    public float falloffWidthMetres;
    [Tooltip("Depth of the sea floor below sea level at the land's outer edge.")]
    public float seaFloorDepthMetres;
    [Tooltip("Height band either side of sea level that is flattened into a beach.")]
    public float beachHalfHeightMetres;
    public bool seaOnSouthEdge;
    public bool seaOnEastEdge;
    public bool seaOnWestEdge;
    public bool seaOnNorthEdge;
}

[System.Serializable]
public struct TerrainHorizonRidge
{
    public bool enabled;
    public TerrainWorldEdgeSide edge;
    [Tooltip("Added to the ground at the crest.")]
    public float heightMetres;
    public int depthTiles;
    [Tooltip("The inner face rises over this distance; keep it under heightMetres so the face is a nav wall (over 45 degrees).")]
    public float wallWidthMetres;
}

[CreateAssetMenu(menuName = "Stitch Punk/Terrain/Generation Profile", fileName = "TerrainGenerationProfile")]
public class TerrainGenerationProfile : ScriptableObject
{
    public int seed = 1;

    [Tooltip("Removes speckle and inserts buffer layers on the 2 m edge lattice in the generated ground mask. None = no cleanup.")]
    public TerrainEdgePairTable edgeCleanupTable;

    public List<TerrainHeightLayer> heightLayers = new List<TerrainHeightLayer>
    {
        new TerrainHeightLayer { frequencyPerMetre = 0.01f, amplitudeMetres = 3f, octaves = 4, lacunarity = 2f, gain = 0.5f }
    };

    [Tooltip("0..1 normalised noise in, 0..1 out.")]
    public AnimationCurve heightRemap = AnimationCurve.Linear(0f, 0f, 1f, 1f);

    public float baseHeightMetres = 0f;

    [Tooltip("Heights under this are raised to it, keeps river plains flat.")]
    public float flattenBelowMetres = -1000f;

    [Tooltip("World X,Z.")]
    public Vector2 mountainCentreWorld;

    [Tooltip("0 disables the mountain.")]
    public float mountainRadiusMetres = 0f;

    public float mountainHeightMetres = 0f;

    [Tooltip("x: 0 at the foot, 1 at the peak.")]
    public AnimationCurve mountainProfile = AnimationCurve.Linear(0f, 0f, 1f, 1f);

    [Tooltip("Extra peaks and ridges, shaped by mountainProfile. Overlapping features take the highest, they do not stack.")]
    public List<TerrainMountainFeature> mountains = new List<TerrainMountainFeature>();

    [Tooltip("Added to the noise before mountains, so signed noise does not read as sea everywhere.")]
    public float landLiftMetres = 0f;

    [Tooltip("Level ground for camps and towns, blended into the terrain around it.")]
    public List<TerrainFlatArea> flatAreas = new List<TerrainFlatArea>();

    [Tooltip("Valleys cut for rivers, applied last. Lowers the ground to the bed; only a dip under the bed, on the valley floor, is filled.")]
    public List<TerrainRiverValley> riverValleys = new List<TerrainRiverValley>();

    [Header("World edge (BigWorldTest; disabled = today's output)")]
    [Tooltip("World XZ of the land's outer corners, set by the world builder.")]
    public Vector2 landMinWorld;
    public Vector2 landMaxWorld;
    public TerrainCoastFalloff coastFalloff;
    public TerrainHorizonRidge horizonRidge;

    [Header("Biomes")]
    [Tooltip("Empty = one biome everywhere, placed by the biome rules below (the old behaviour). Filled, the seed picks one per 100 m cell and each biome places its own ground.")]
    public List<TerrainBiome> biomes = new List<TerrainBiome>();

    [Header("Biome noise shape")]
    [Tooltip("Metres the biome noise lookup is pushed around by a second noise. 0 = off (old behaviour). ~8-14 gives organic, non-grid borders.")]
    public float biomeNoiseWarpMetres = 0f;

    [Tooltip("Frequency of the warp noise, per metre.")]
    public float biomeNoiseWarpFrequency = 0.04f;

    [Tooltip("Each biome rule's noise is sampled in a grid rotated by this much more than the previous rule, so no rule lines up with the world axes.")]
    public float biomeNoiseRotationDegrees = 0f;

    public List<TerrainBiomeRule> biomeRules = new List<TerrainBiomeRule>
    {
        new TerrainBiomeRule
        {
            layer = TerrainSplatLayer.Grass,
            heightRange = new Vector2(-1000f, 1000f),
            slopeRangeDegrees = new Vector2(0f, 90f),
            noiseFrequency = 0.01f,
            noiseThreshold = 0f,
            weight = 1f
        },
        new TerrainBiomeRule
        {
            layer = TerrainSplatLayer.Forest,
            heightRange = new Vector2(-1000f, 1000f),
            slopeRangeDegrees = new Vector2(0f, 30f),
            noiseFrequency = 0.02f,
            noiseThreshold = 0.62f,
            weight = 1f
        },
        new TerrainBiomeRule
        {
            layer = TerrainSplatLayer.Stone,
            heightRange = new Vector2(-1000f, 1000f),
            slopeRangeDegrees = new Vector2(35f, 90f),
            noiseFrequency = 0.05f,
            noiseThreshold = 0f,
            weight = 1f
        }
    };
}
