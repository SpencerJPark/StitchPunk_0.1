#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEngine;

// Layers a tile's source masks into the one signed-distance field the ground material samples.
// Order (TT-D21): base, then paint overlay, then road wins. The river/shallow layer comes in a later phase.
public static class TerrainCompositor
{
    private const byte PaintedAlphaThreshold = 127;

    private const byte WaterChannelThreshold = 127;
    private static readonly Color32 RiverBedDirtColour = new Color32(0, 0, 0, 255);

    public static void CompositeTexels(
        Color32[] baseMask,
        Color32[] paintOverlay,
        Color32[] roadMask,
        int resolution,
        RectInt texelRect,
        Color32[] compositeInOut)
    {
        CompositeTexels(baseMask, paintOverlay, null, roadMask, resolution, texelRect, compositeInOut);
    }

    // Surface overlay: R = shallow water, G = deep water. Water-covered ground paints as the Dirt river bed.
    public static void CompositeTexels(
        Color32[] baseMask,
        Color32[] paintOverlay,
        Color32[] surfaceOverlay,
        Color32[] roadMask,
        int resolution,
        RectInt texelRect,
        Color32[] compositeInOut)
    {
        CompositeTexels(baseMask, null, null, paintOverlay, surfaceOverlay, roadMask, resolution, texelRect, compositeInOut);
    }

    // Area mask: R = areaIndex (0 = none), G = edge distance byte, A = 255 where the area paints ground.
    // areaLayerColourByIndex: 256 entries, the mask colour of the owning area's ground layer (built with TerrainSplatCodec.ColourOfLayer).
    public static void CompositeTexels(
        Color32[] baseMask,
        Color32[] areaMask,
        Color32[] areaLayerColourByIndex,
        Color32[] paintOverlay,
        Color32[] surfaceOverlay,
        Color32[] roadMask,
        int resolution,
        RectInt texelRect,
        Color32[] compositeInOut)
    {
        int minimumX = Mathf.Max(texelRect.xMin, 0);
        int minimumY = Mathf.Max(texelRect.yMin, 0);
        int maximumXExclusive = Mathf.Min(texelRect.xMax, resolution);
        int maximumYExclusive = Mathf.Min(texelRect.yMax, resolution);

        for (int texelY = minimumY; texelY < maximumYExclusive; texelY++)
        {
            for (int texelX = minimumX; texelX < maximumXExclusive; texelX++)
            {
                int texelIndex = texelY * resolution + texelX;
                Color32 chosen = baseMask[texelIndex];
                if (areaMask != null && areaLayerColourByIndex != null
                    && areaMask[texelIndex].r != 0 && areaMask[texelIndex].a > PaintedAlphaThreshold)
                    chosen = areaLayerColourByIndex[areaMask[texelIndex].r];
                if (paintOverlay != null && paintOverlay[texelIndex].a > PaintedAlphaThreshold)
                    chosen = paintOverlay[texelIndex];
                if (surfaceOverlay != null
                    && (surfaceOverlay[texelIndex].r > WaterChannelThreshold || surfaceOverlay[texelIndex].g > WaterChannelThreshold))
                    chosen = RiverBedDirtColour;
                if (roadMask != null && roadMask[texelIndex].a > PaintedAlphaThreshold)
                    chosen = roadMask[texelIndex];
                compositeInOut[texelIndex] = new Color32(chosen.r, chosen.g, chosen.b, 255);
            }
        }
    }

    // Returns true when the heights changed since the last composite, so the caller must rebuild the mesh
    public static bool Composite(TerrainTile tile)
    {
        if (tile.tileData == null) TerrainTileAssets.EnsureTileData(tile);
        TerrainTileData tileData = tile.tileData;
        Vector2Int coordinate = tile.tileCoordinate;

        string baseMaskPath = tileData.baseMask != null ? AssetDatabase.GetAssetPath(tileData.baseMask) : null;
        if (string.IsNullOrEmpty(baseMaskPath)) baseMaskPath = TerrainTileAssets.MaskPath(coordinate);

        int resolution;
        Color32[] baseMask = TerrainSplatCodec.ReadPng(baseMaskPath, out resolution);
        // Painted into the in-memory base only: areas, hand paint, water and roads still win over a plateau's top layer.
        tileData.compositeHasPlateauTopPaint = TerrainPlateauTopPaint.PaintLoadedPlateauTopsInto(tile, resolution, baseMask);
        Color32[] paintOverlay = ReadOptionalSource(TerrainTileAssets.PaintOverlayPath(coordinate), resolution);
        Color32[] surfaceOverlay = ReadOptionalSource(TerrainTileAssets.SurfaceOverlayPath(coordinate), resolution);
        Color32[] roadMask = ReadOptionalSource(TerrainTileAssets.RoadMaskPath(coordinate), resolution);
        Color32[] areaMask = ReadAreaMask(tileData, resolution);
        Color32[] areaLayerColourByIndex = AreaLayerColoursFor(tileData);

        Color32[] composite = new Color32[resolution * resolution];
        CompositeTexels(baseMask, areaMask, areaLayerColourByIndex, paintOverlay, surfaceOverlay, null, resolution, new RectInt(0, 0, resolution, resolution), composite);

        WriteRoadSignedDistanceField(coordinate, roadMask, resolution);

        Color32[] signedDistanceField = TerrainSplatCodec.EncodeSignedDistanceField(composite, resolution, TerrainTile.TileSizeMetres);
        string signedDistanceFieldPath = TerrainTileAssets.SignedDistanceFieldPath(coordinate);
        TerrainSplatCodec.WritePng(signedDistanceFieldPath, signedDistanceField, resolution, true);
        Texture2D signedDistanceFieldTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(signedDistanceFieldPath);
        tile.splatSignedDistanceField = signedDistanceFieldTexture;
        tileData.compositeSdf = signedDistanceFieldTexture;

        TerrainTileAssets.ApplyToMaterial(tile);

        bool heightsNeedMeshRebuild = tileData.revision != tileData.compositedRevision;
        tileData.compositedRevision = tileData.revision;
        EditorUtility.SetDirty(tile);
        EditorUtility.SetDirty(tileData);
        return heightsNeedMeshRebuild;
    }

    // Roads get their own distance field so the ground shader draws them smoothly instead of through the 2 m dual-grid edge tiles.
    static void WriteRoadSignedDistanceField(Vector2Int coordinate, Color32[] roadMask, int resolution)
    {
        string roadSignedDistanceFieldPath = TerrainTileAssets.RoadSignedDistanceFieldPath(coordinate);
        Color32[] roadOnly = null;
        if (roadMask != null)
        {
            for (int texelIndex = 0; texelIndex < roadMask.Length; texelIndex++)
            {
                if (roadMask[texelIndex].a <= PaintedAlphaThreshold) continue;
                if (roadOnly == null)
                {
                    roadOnly = new Color32[resolution * resolution];
                    for (int fillIndex = 0; fillIndex < roadOnly.Length; fillIndex++) roadOnly[fillIndex] = new Color32(0, 0, 0, 255);
                }
                roadOnly[texelIndex] = new Color32(255, 0, 0, 255);
            }
        }

        if (roadOnly == null)
        {
            if (File.Exists(roadSignedDistanceFieldPath)) AssetDatabase.DeleteAsset(roadSignedDistanceFieldPath);
            return;
        }

        Color32[] roadField = TerrainSplatCodec.EncodeSignedDistanceField(roadOnly, resolution, TerrainTile.TileSizeMetres);
        TerrainSplatCodec.WritePng(roadSignedDistanceFieldPath, roadField, resolution, true);
        TerrainSplatCodec.StampSignedDistanceFieldImportSettings(roadSignedDistanceFieldPath, resolution);
    }

    // Null when the tile has no area mask; the path comes from the asset because the baker owns the file name.
    public static Color32[] ReadAreaMask(TerrainTileData tileData, int expectedResolution)
    {
        if (tileData == null || tileData.areaMask == null) return null;
        string areaMaskPath = AssetDatabase.GetAssetPath(tileData.areaMask);
        if (string.IsNullOrEmpty(areaMaskPath)) return null;
        return ReadOptionalSource(areaMaskPath, expectedResolution);
    }

    // Index 0 is "no area"; entry n of areaEntries is areaIndex n + 1.
    public static Color32[] AreaLayerColoursFor(TerrainTileData tileData)
    {
        if (tileData == null || tileData.areaEntries == null || tileData.areaEntries.Count == 0) return null;
        Color32[] colourByAreaIndex = new Color32[256];
        int entryCount = Mathf.Min(tileData.areaEntries.Count, 255);
        for (int entryIndex = 0; entryIndex < entryCount; entryIndex++)
        {
            TerrainAreaRecipe recipe = tileData.areaEntries[entryIndex].recipe;
            if (recipe != null)
                colourByAreaIndex[entryIndex + 1] = TerrainSplatCodec.ColourOfLayer(recipe.groundLayer);
        }
        return colourByAreaIndex;
    }

    private static Color32[] ReadOptionalSource(string assetPath, int expectedResolution)
    {
        if (!File.Exists(assetPath)) return null;
        int sourceResolution;
        Color32[] pixels = TerrainSplatCodec.ReadPng(assetPath, out sourceResolution);
        if (sourceResolution == expectedResolution) return pixels;
        Debug.LogWarning("TerrainCompositor ignored " + assetPath + ": resolution " + sourceResolution + " differs from the base mask's " + expectedResolution);
        return null;
    }
}
#endif
