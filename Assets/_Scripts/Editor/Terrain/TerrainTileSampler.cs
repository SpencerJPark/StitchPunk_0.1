#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEngine;

// Read-only scatter sampler over one tile: composite hard mask for biome, surface overlay for water, tile data for height.
// Area-owned texels are blocked unless includeAreaTexels (WF-D17): an area's own filler plants there, tile-wide scatter must not.
public class TerrainTileSampler : ITerrainScatterSampler
{
    private const byte ChannelThreshold = 127;
    private const float NormalProbeMetres = 0.5f;

    private readonly TerrainTileData tileData;
    private readonly Color32[] compositeMask;
    private readonly Color32[] surfaceOverlay;
    private readonly Color32[] areaMask;
    private readonly Color32[] roadMaskTexels;
    private readonly Color32[] paintOverlayTexels;
    private readonly int resolution;
    private readonly bool includeAreaTexels;

    public Rect WorldRect { get; }

    public TerrainTileSampler(TerrainTile tile) : this(tile, false)
    {
    }

    public TerrainTileSampler(TerrainTile tile, bool includeAreaTexels)
    {
        tileData = tile.tileData;
        this.includeAreaTexels = includeAreaTexels;
        Vector2Int coordinate = tile.tileCoordinate;
        WorldRect = new Rect(coordinate.x * TerrainTile.TileSizeMetres - 50f, coordinate.y * TerrainTile.TileSizeMetres - 50f, TerrainTile.TileSizeMetres, TerrainTile.TileSizeMetres);

        // Same base-mask choice as TerrainCompositor.Composite, so the resolution the overlays are matched against is the one the ground was drawn at.
        string maskPath = tileData != null && tileData.baseMask != null ? AssetDatabase.GetAssetPath(tileData.baseMask) : null;
        if (string.IsNullOrEmpty(maskPath)) maskPath = TerrainTileAssets.MaskPath(coordinate);
        if (!File.Exists(maskPath))
        {
            return;
        }

        Color32[] baseMask = TerrainSplatCodec.ReadPng(maskPath, out resolution);
        Color32[] paintOverlay = ReadSameResolution(TerrainTileAssets.PaintOverlayPath(coordinate));
        paintOverlayTexels = paintOverlay;
        Color32[] roadMask = ReadSameResolution(TerrainTileAssets.RoadMaskPath(coordinate));
        roadMaskTexels = roadMask;
        surfaceOverlay = ReadSameResolution(TerrainTileAssets.SurfaceOverlayPath(coordinate));
        areaMask = TerrainCompositor.ReadAreaMask(tileData, resolution);

        compositeMask = new Color32[baseMask.Length];
        TerrainCompositor.CompositeTexels(baseMask, areaMask, TerrainCompositor.AreaLayerColoursFor(tileData), paintOverlay, null, roadMask,
            resolution, new RectInt(0, 0, resolution, resolution), compositeMask);
    }

    // Masks already in memory; used by tests and by callers that composited themselves.
    public TerrainTileSampler(TerrainTileData tileData, Color32[] compositeMask, Color32[] surfaceOverlay, Color32[] areaMask, int resolution, bool includeAreaTexels)
    {
        this.tileData = tileData;
        this.compositeMask = compositeMask;
        this.surfaceOverlay = surfaceOverlay;
        this.areaMask = areaMask;
        this.resolution = resolution;
        this.includeAreaTexels = includeAreaTexels;
        Vector2 minCorner = tileData.WorldMinCorner();
        WorldRect = new Rect(minCorner.x, minCorner.y, TerrainTileData.TileSizeMetres, TerrainTileData.TileSizeMetres);
    }

    public float HeightAt(float worldX, float worldZ)
    {
        return tileData.SampleBilinear(worldX, worldZ);
    }

    public Vector3 NormalAt(float worldX, float worldZ)
    {
        float slopeAlongX = (HeightAt(worldX + NormalProbeMetres, worldZ) - HeightAt(worldX - NormalProbeMetres, worldZ)) / (2f * NormalProbeMetres);
        float slopeAlongZ = (HeightAt(worldX, worldZ + NormalProbeMetres) - HeightAt(worldX, worldZ - NormalProbeMetres)) / (2f * NormalProbeMetres);
        return new Vector3(-slopeAlongX, 1f, -slopeAlongZ).normalized;
    }

    public byte AreaIdAt(float worldX, float worldZ)
    {
        if (areaMask == null || !WorldRect.Contains(new Vector2(worldX, worldZ)))
        {
            return TerrainAreaRasterizer.NoArea;
        }

        int texelX = Mathf.Clamp((int)((worldX - WorldRect.xMin) / WorldRect.width * resolution), 0, resolution - 1);
        int texelY = Mathf.Clamp((int)((worldZ - WorldRect.yMin) / WorldRect.height * resolution), 0, resolution - 1);
        return areaMask[texelY * resolution + texelX].r;
    }

    public bool IsOnRoad(float worldX, float worldZ)
    {
        if (roadMaskTexels == null || !WorldRect.Contains(new Vector2(worldX, worldZ)))
        {
            return false;
        }

        int texelX = Mathf.Clamp((int)((worldX - WorldRect.xMin) / WorldRect.width * resolution), 0, resolution - 1);
        int texelY = Mathf.Clamp((int)((worldZ - WorldRect.yMin) / WorldRect.height * resolution), 0, resolution - 1);
        return roadMaskTexels[texelY * resolution + texelX].a > ChannelThreshold;
    }

    public bool IsOnWaterSurfaceOverlay(float worldX, float worldZ)
    {
        if (surfaceOverlay == null || !WorldRect.Contains(new Vector2(worldX, worldZ)))
        {
            return false;
        }

        int texelX = Mathf.Clamp((int)((worldX - WorldRect.xMin) / WorldRect.width * resolution), 0, resolution - 1);
        int texelY = Mathf.Clamp((int)((worldZ - WorldRect.yMin) / WorldRect.height * resolution), 0, resolution - 1);
        Color32 surface = surfaceOverlay[texelY * resolution + texelX];
        return surface.r > ChannelThreshold || surface.g > ChannelThreshold;
    }

    public bool TryGetBiome(float worldX, float worldZ, out float dirt, out float grass, out float forest, out float stone)
    {
        float special1;
        return TryGetBiome(worldX, worldZ, out dirt, out grass, out forest, out stone, out special1);
    }

    public bool TryGetBiome(float worldX, float worldZ, out float dirt, out float grass, out float forest, out float stone, out float special1)
    {
        return TryGetBiomeInternal(worldX, worldZ, false, out dirt, out grass, out forest, out stone, out special1);
    }

    // Same as TryGetBiome, but ramps are allowed and only a steep step in the surface offsets within GrassCliffClearanceMetres blocks.
    public bool TryGetGrassCoverBiome(float worldX, float worldZ, out float dirt, out float grass, out float forest, out float stone, out float special1)
    {
        return TryGetBiomeInternal(worldX, worldZ, true, out dirt, out grass, out forest, out stone, out special1);
    }

    private bool TryGetBiomeInternal(float worldX, float worldZ, bool grassCoverRules, out float dirt, out float grass, out float forest, out float stone, out float special1)
    {
        special1 = 0f;
        dirt = 0f;
        grass = 0f;
        forest = 0f;
        stone = 0f;
        if (compositeMask == null || !WorldRect.Contains(new Vector2(worldX, worldZ)))
        {
            return false;
        }

        int texelX = Mathf.Clamp((int)((worldX - WorldRect.xMin) / WorldRect.width * resolution), 0, resolution - 1);
        int texelY = Mathf.Clamp((int)((worldZ - WorldRect.yMin) / WorldRect.height * resolution), 0, resolution - 1);
        int texelIndex = texelY * resolution + texelX;

        if (surfaceOverlay != null)
        {
            Color32 surface = surfaceOverlay[texelIndex];
            if (surface.r > ChannelThreshold || surface.g > ChannelThreshold)
            {
                return false;
            }
        }

        if (grassCoverRules ? IsNextToAWallStep(worldX, worldZ) : IsOnARampOrBesideAWall(worldX, worldZ))
        {
            return false;
        }

        if (!includeAreaTexels && areaMask != null && areaMask[texelIndex].r != TerrainAreaRasterizer.NoArea)
        {
            return false;
        }

        Color32 composite = compositeMask[texelIndex];
        if (TerrainSplatCodec.IsSpecial1Texel(composite)) special1 = 1f;
        else if (composite.r > ChannelThreshold) grass = 1f;
        else if (composite.g > ChannelThreshold) forest = 1f;
        else if (composite.b > ChannelThreshold) stone = 1f;
        else dirt = 1f;
        return true;
    }

    private const float WallClearanceMetres = 1.5f;
    private const float WallOrRampOffsetSpreadMetres = 0.25f;
    public const float GrassCliffClearanceMetres = 0.5f;
    // Rise between two adjacent 0.5 m samples: a ramp climbs 1 m per 2.5 m (0.2 per step), a ramp's side or a cliff wall is about 1 m per metre or steeper (0.5+ per step).
    private const float WallStepRiseMetresPerSample = 0.35f;

    private bool IsNextToAWallStep(float worldX, float worldZ)
    {
        if (tileData == null || !tileData.HasSurfaceOffsets)
        {
            return false;
        }

        const float SampleSpacingMetres = 0.5f;
        int samplesPerSide = TerrainTileData.SurfaceSamplesPerSide;
        int reach = Mathf.CeilToInt(GrassCliffClearanceMetres / SampleSpacingMetres);
        int centreX = Mathf.RoundToInt((worldX - WorldRect.xMin) / SampleSpacingMetres);
        int centreZ = Mathf.RoundToInt((worldZ - WorldRect.yMin) / SampleSpacingMetres);
        int minSampleX = Mathf.Max(0, centreX - reach);
        int maxSampleX = Mathf.Min(samplesPerSide - 1, centreX + reach);
        int minSampleZ = Mathf.Max(0, centreZ - reach);
        int maxSampleZ = Mathf.Min(samplesPerSide - 1, centreZ + reach);
        for (int sampleZ = minSampleZ; sampleZ <= maxSampleZ; sampleZ++)
        {
            for (int sampleX = minSampleX; sampleX <= maxSampleX; sampleX++)
            {
                float offset = tileData.surfaceOffsetMetres[sampleZ * samplesPerSide + sampleX];
                if (sampleX < maxSampleX && Mathf.Abs(tileData.surfaceOffsetMetres[sampleZ * samplesPerSide + sampleX + 1] - offset) > WallStepRiseMetresPerSample) return true;
                if (sampleZ < maxSampleZ && Mathf.Abs(tileData.surfaceOffsetMetres[(sampleZ + 1) * samplesPerSide + sampleX] - offset) > WallStepRiseMetresPerSample) return true;
            }
        }
        return false;
    }

    // Nothing is scattered on a ramp (a way up must stay clear) or within reach of a cliff's rim or foot: the plateau offset changes there.
    private bool IsOnARampOrBesideAWall(float worldX, float worldZ)
    {
        if (tileData == null || !tileData.HasSurfaceOffsets)
        {
            return false;
        }

        const float SampleSpacingMetres = 0.5f;
        int samplesPerSide = TerrainTileData.SurfaceSamplesPerSide;
        int reach = Mathf.CeilToInt(WallClearanceMetres / SampleSpacingMetres);
        int centreX = Mathf.RoundToInt((worldX - WorldRect.xMin) / SampleSpacingMetres);
        int centreZ = Mathf.RoundToInt((worldZ - WorldRect.yMin) / SampleSpacingMetres);
        float lowestOffset = float.MaxValue;
        float highestOffset = float.MinValue;
        for (int sampleZ = Mathf.Max(0, centreZ - reach); sampleZ <= Mathf.Min(samplesPerSide - 1, centreZ + reach); sampleZ++)
        {
            for (int sampleX = Mathf.Max(0, centreX - reach); sampleX <= Mathf.Min(samplesPerSide - 1, centreX + reach); sampleX++)
            {
                float offset = tileData.surfaceOffsetMetres[sampleZ * samplesPerSide + sampleX];
                lowestOffset = Mathf.Min(lowestOffset, offset);
                highestOffset = Mathf.Max(highestOffset, offset);
            }
        }
        return highestOffset - lowestOffset > WallOrRampOffsetSpreadMetres;
    }

    private Color32[] ReadSameResolution(string assetPath)
    {
        if (!File.Exists(assetPath))
        {
            return null;
        }

        int sourceResolution;
        Color32[] pixels = TerrainSplatCodec.ReadPng(assetPath, out sourceResolution);
        if (sourceResolution == resolution) return pixels;

        // A silent drop here is how a painted layer vanished from the cover grid; nearest-neighbour keeps it.
        Debug.LogWarning("TerrainTileSampler resampled " + assetPath + " from " + sourceResolution + " to " + resolution);
        Color32[] resampled = new Color32[resolution * resolution];
        for (int texelY = 0; texelY < resolution; texelY++)
        {
            int sourceY = Mathf.Min(sourceResolution - 1, texelY * sourceResolution / resolution);
            for (int texelX = 0; texelX < resolution; texelX++)
            {
                int sourceX = Mathf.Min(sourceResolution - 1, texelX * sourceResolution / resolution);
                resampled[texelY * resolution + texelX] = pixels[sourceY * sourceResolution + sourceX];
            }
        }
        return resampled;
    }

    // True when the paint overlay covers this point; layer is matched against TerrainSplatCodec.ColourOfLayer, the compositor's own table.
    public bool TryGetPaintedLayer(float worldX, float worldZ, out TerrainSplatLayer paintedLayer)
    {
        paintedLayer = TerrainSplatLayer.Dirt;
        if (paintOverlayTexels == null || !WorldRect.Contains(new Vector2(worldX, worldZ)))
        {
            return false;
        }

        int texelX = Mathf.Clamp((int)((worldX - WorldRect.xMin) / WorldRect.width * resolution), 0, resolution - 1);
        int texelY = Mathf.Clamp((int)((worldZ - WorldRect.yMin) / WorldRect.height * resolution), 0, resolution - 1);
        Color32 painted = paintOverlayTexels[texelY * resolution + texelX];
        if (painted.a <= ChannelThreshold)
        {
            return false;
        }

        foreach (TerrainSplatLayer candidateLayer in System.Enum.GetValues(typeof(TerrainSplatLayer)))
        {
            Color32 layerColour = TerrainSplatCodec.ColourOfLayer(candidateLayer);
            if (Mathf.Abs(painted.r - layerColour.r) < 128 && Mathf.Abs(painted.g - layerColour.g) < 128 && Mathf.Abs(painted.b - layerColour.b) < 128)
            {
                paintedLayer = candidateLayer;
                return true;
            }
        }
        return true;
    }
}
#endif
