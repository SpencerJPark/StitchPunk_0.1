using System;
using System.Collections.Generic;
using UnityEngine;

[Serializable]
public struct TerrainTileAreaEntry
{
    public string featureId;
    public TerrainAreaRecipe recipe;
    public int seed;
    public int cropIndex;
    public float rowDirectionDegrees;
    public float densityMultiplier;
}

[CreateAssetMenu(menuName = "Stitch Punk/Terrain/Tile Data", fileName = "TerrainTileData")]
public class TerrainTileData : ScriptableObject
{
    public const float TileSizeMetres = 100f;
    public const int HeightSamplesPerSide = 101;
    public const int HeightSampleCount = 101 * 101;
    // The ground's top face sits this far under the height data, so decals and feet do not z-fight a floor at zero.
    public const float GroundTopHeightMetres = -0.03f;

    public const int SurfaceSamplesPerSide = 201;          // 0.5 m spacing over the 100 m tile, sample (0,0) = min corner
    public const float SurfaceSampleSpacingMetres = 0.5f;
    [HideInInspector] public float[] surfaceOffsetMetres;  // [z * 201 + x], metres above the summed base layers; null = no plateaus
    public bool HasSurfaceOffsets => surfaceOffsetMetres != null && surfaceOffsetMetres.Length == SurfaceSamplesPerSide * SurfaceSamplesPerSide;

    public const int GrassCoverCellsPerSide = 200;            // 0.5 m cells over the 100 m tile, cell (0,0) = min corner
    public const float GrassCoverCellSizeMetres = 0.5f;
    public const int GrassCoverBytesPerCell = 2;              // byte 0 = dominant palette layer index (0 dirt,1 grass,2 forest,3 stone,4 special1), byte 1 = area id (0 = none)
    public const byte GrassCoverNoLayer = 255;                // water, ramp, wall clearance: nothing grows
    // Layer byte: bits 0-5 = layer index, bits 6-7 = which biome's plants grow (0 own, 1 first other, 2 second other; same order as the ground's _BiomeMask R/G). 255 stays "no layer".
    public const byte GrassCoverLayerMask = 0x3F;
    public const int GrassCoverBiomeShift = 6;
    public const int GrassCoverBiomeSlotCount = 3;
    public const int GrassCoverByteCount = GrassCoverCellsPerSide * GrassCoverCellsPerSide * GrassCoverBytesPerCell;
    [HideInInspector] public byte[] grassCoverCells;          // [(z * 200 + x) * 2 + channel]; null = not baked, so no grass grows on this tile
    public bool HasGrassCoverGrid => grassCoverCells != null && grassCoverCells.Length == GrassCoverByteCount;

    [Tooltip("The tile's palette, copied here by the editor so the grass carpet can read it for tiles whose scene is not loaded; null = the carpet's own palette.")]
    public TerrainPalette palette;
    [Tooltip("Palettes of the biomes a border inside this tile hands to its cover cells (biome field 1 and 2); null = that slot grows the tile's own palette.")]
    public TerrainPalette paletteFirstOtherBiome;
    public TerrainPalette paletteSecondOtherBiome;
    public Vector2Int coordinate;
    public int maskResolution = 256;

    [Tooltip("Generator-owned base terrain. Never hand-edited.")]
    public float[] baseHeights;
    [Tooltip("Hand sculpt delta. The generator never writes this.")]
    public float[] handHeightDelta;
    public float[] riverHeightDelta;
    public float[] roadHeightDelta;
    [Tooltip("Building pads; part of the HeightAt sum.")]
    public float[] areaHeightDelta;

    public Texture2D baseMask;
    [Tooltip("RGBA paint overlay, A = painted.")]
    public Texture2D paintOverlay;
    public Texture2D roadMask;
    [Tooltip("R shallow water, G deep water, B mud.")]
    public Texture2D surfaceOverlay;
    public Texture2D compositeSdf;

    [Tooltip("areaIndex - 1 indexes this list")]
    public List<TerrainTileAreaEntry> areaEntries;
    [Tooltip("R = areaIndex, G = edge distance byte, A = 255 where the area paints ground")]
    public Texture2D areaMask;

    public bool handAuthored;
    public int revision;

    [Tooltip("revision the compositor last built compositeSdf from; differs from revision when the tile needs a re-composite")]
    public int compositedRevision = -1;

    [Tooltip("The last composite painted a plateau top into this tile, so the next plateau change must re-composite it even if no plateau paints any more.")]
    public bool compositeHasPlateauTopPaint;

    public void EnsureHeightArrays()
    {
        if (baseHeights == null || baseHeights.Length != HeightSampleCount)
        {
            baseHeights = new float[HeightSampleCount];
        }
        if (handHeightDelta == null || handHeightDelta.Length != HeightSampleCount)
        {
            handHeightDelta = new float[HeightSampleCount];
        }
        if (riverHeightDelta == null || riverHeightDelta.Length != HeightSampleCount)
        {
            riverHeightDelta = new float[HeightSampleCount];
        }
        if (roadHeightDelta == null || roadHeightDelta.Length != HeightSampleCount)
        {
            roadHeightDelta = new float[HeightSampleCount];
        }
        if (areaHeightDelta == null || areaHeightDelta.Length != HeightSampleCount)
        {
            areaHeightDelta = new float[HeightSampleCount];
        }
    }

    public float HeightAt(int sampleX, int sampleZ)
    {
        int clampedX = Mathf.Clamp(sampleX, 0, HeightSamplesPerSide - 1);
        int clampedZ = Mathf.Clamp(sampleZ, 0, HeightSamplesPerSide - 1);
        int index = clampedZ * HeightSamplesPerSide + clampedX;
        return ValueOrZero(baseHeights, index)
            + ValueOrZero(handHeightDelta, index)
            + ValueOrZero(riverHeightDelta, index)
            + ValueOrZero(roadHeightDelta, index)
            + ValueOrZero(areaHeightDelta, index);
    }

    public float SampleBilinear(float worldX, float worldZ)
    {
        Vector2 minCorner = WorldMinCorner();
        float maxLocal = HeightSamplesPerSide - 1;
        float localX = Mathf.Clamp(worldX - minCorner.x, 0f, maxLocal);
        float localZ = Mathf.Clamp(worldZ - minCorner.y, 0f, maxLocal);
        int lowX = Mathf.Min((int)localX, HeightSamplesPerSide - 2);
        int lowZ = Mathf.Min((int)localZ, HeightSamplesPerSide - 2);
        float fractionX = localX - lowX;
        float fractionZ = localZ - lowZ;
        float lowRow = Mathf.Lerp(HeightAt(lowX, lowZ), HeightAt(lowX + 1, lowZ), fractionX);
        float highRow = Mathf.Lerp(HeightAt(lowX, lowZ + 1), HeightAt(lowX + 1, lowZ + 1), fractionX);
        return Mathf.Lerp(lowRow, highRow, fractionZ);
    }

    // Terrain as the road baker needs it: roads carve a delta on top of this, so it must not read that delta back
    public float HeightExcludingRoadAt(int sampleX, int sampleZ)
    {
        int clampedX = Mathf.Clamp(sampleX, 0, HeightSamplesPerSide - 1);
        int clampedZ = Mathf.Clamp(sampleZ, 0, HeightSamplesPerSide - 1);
        int index = clampedZ * HeightSamplesPerSide + clampedX;
        return ValueOrZero(baseHeights, index) + ValueOrZero(handHeightDelta, index) + ValueOrZero(riverHeightDelta, index) + ValueOrZero(areaHeightDelta, index);
    }

    public float SampleBilinearExcludingRoad(float worldX, float worldZ)
    {
        Vector2 minCorner = WorldMinCorner();
        float maxLocal = HeightSamplesPerSide - 1;
        float localX = Mathf.Clamp(worldX - minCorner.x, 0f, maxLocal);
        float localZ = Mathf.Clamp(worldZ - minCorner.y, 0f, maxLocal);
        int lowX = Mathf.Min((int)localX, HeightSamplesPerSide - 2);
        int lowZ = Mathf.Min((int)localZ, HeightSamplesPerSide - 2);
        float fractionX = localX - lowX;
        float fractionZ = localZ - lowZ;
        float lowRow = Mathf.Lerp(HeightExcludingRoadAt(lowX, lowZ), HeightExcludingRoadAt(lowX + 1, lowZ), fractionX);
        float highRow = Mathf.Lerp(HeightExcludingRoadAt(lowX, lowZ + 1), HeightExcludingRoadAt(lowX + 1, lowZ + 1), fractionX);
        return Mathf.Lerp(lowRow, highRow, fractionZ);
    }

    // Terrain as the river baker needs it: the river carves a delta on top, so it must not read its own delta back
    public float HeightExcludingRiverAt(int sampleX, int sampleZ)
    {
        int clampedX = Mathf.Clamp(sampleX, 0, HeightSamplesPerSide - 1);
        int clampedZ = Mathf.Clamp(sampleZ, 0, HeightSamplesPerSide - 1);
        int index = clampedZ * HeightSamplesPerSide + clampedX;
        return ValueOrZero(baseHeights, index) + ValueOrZero(handHeightDelta, index) + ValueOrZero(roadHeightDelta, index) + ValueOrZero(areaHeightDelta, index);
    }

    public float SampleBilinearExcludingRiver(float worldX, float worldZ)
    {
        Vector2 minCorner = WorldMinCorner();
        float maxLocal = HeightSamplesPerSide - 1;
        float localX = Mathf.Clamp(worldX - minCorner.x, 0f, maxLocal);
        float localZ = Mathf.Clamp(worldZ - minCorner.y, 0f, maxLocal);
        int lowX = Mathf.Min((int)localX, HeightSamplesPerSide - 2);
        int lowZ = Mathf.Min((int)localZ, HeightSamplesPerSide - 2);
        float fractionX = localX - lowX;
        float fractionZ = localZ - lowZ;
        float lowRow = Mathf.Lerp(HeightExcludingRiverAt(lowX, lowZ), HeightExcludingRiverAt(lowX + 1, lowZ), fractionX);
        float highRow = Mathf.Lerp(HeightExcludingRiverAt(lowX, lowZ + 1), HeightExcludingRiverAt(lowX + 1, lowZ + 1), fractionX);
        return Mathf.Lerp(lowRow, highRow, fractionZ);
    }

    public Vector2 WorldMinCorner()
    {
        return new Vector2(coordinate.x * TileSizeMetres - 50f, coordinate.y * TileSizeMetres - 50f);
    }

    public void SetHandHeightDelta(int sampleX, int sampleZ, float value)
    {
        if (sampleX < 0 || sampleX >= HeightSamplesPerSide || sampleZ < 0 || sampleZ >= HeightSamplesPerSide)
        {
            return;
        }
        EnsureHeightArrays();
        handHeightDelta[sampleZ * HeightSamplesPerSide + sampleX] = value;
    }

    public void BumpRevision()
    {
        revision++;
    }

    private static float ValueOrZero(float[] array, int index)
    {
        if (array == null || index >= array.Length)
        {
            return 0f;
        }
        return array[index];
    }
}
