#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEngine;

// Bakes the drawn 16-case sheet (4 x 4 cells) into the 8 x 4 data atlas the ground shader samples.
// Atlas channels (same as export_transition_atlas.py): R = coverage (sheet alpha), G = rim (always 0),
// B = ink (sheet alpha * how much darker a pixel is than the full cell's fill colour, 0..1).
public static class TerrainEdgePairAtlasBaker
{
    public const int AtlasWidthPixels = TerrainEdgeTileCases.AtlasColumns * TerrainEdgeTileCases.CellPixels;
    public const int AtlasHeightPixels = TerrainEdgeTileCases.AtlasRows * TerrainEdgeTileCases.CellPixels;
    const int SheetCellsPerSide = 4;
    const string ReferenceImporterAssetPath = "Assets/Textures/Terrain/EdgeTiles/T_EdgeAtlas_GrassOverDirt.png";

    public static bool IsAtlasSized(Texture2D texture)
    {
        return texture != null && texture.width == AtlasWidthPixels && texture.height == AtlasHeightPixels;
    }

    // Returns the baked atlas asset path, or null with the reason in plain words.
    public static string BakeDrawnSheetIntoAtlas(string drawnSheetAssetPath, out string problemInPlainWords)
    {
        problemInPlainWords = null;
        string projectRoot = Directory.GetParent(Application.dataPath).FullName;
        string sheetFullPath = Path.Combine(projectRoot, drawnSheetAssetPath);
        if (!File.Exists(sheetFullPath))
        {
            problemInPlainWords = "The drawn sheet file could not be found: " + drawnSheetAssetPath;
            return null;
        }

        Texture2D sheetTexture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        try
        {
            if (!sheetTexture.LoadImage(File.ReadAllBytes(sheetFullPath), false))
            {
                problemInPlainWords = "The drawn sheet is not a readable PNG.";
                return null;
            }
            if (sheetTexture.format == TextureFormat.RGB24)
            {
                problemInPlainWords = "The drawn sheet has no transparency. Draw the upper ground opaque and leave the lower ground transparent.";
                return null;
            }

            Color32[] bottomUpPixels = sheetTexture.GetPixels32();
            Color32[] sheetPixelsFromTop = FlipRows(bottomUpPixels, sheetTexture.width, sheetTexture.height);
            Color32[] atlasPixelsFromTop = BuildAtlasPixels(sheetPixelsFromTop, sheetTexture.width, sheetTexture.height, out problemInPlainWords);
            if (atlasPixelsFromTop == null) return null;

            Texture2D atlasTexture = new Texture2D(AtlasWidthPixels, AtlasHeightPixels, TextureFormat.RGBA32, false);
            atlasTexture.SetPixels32(FlipRows(atlasPixelsFromTop, AtlasWidthPixels, AtlasHeightPixels));
            byte[] atlasPngBytes = atlasTexture.EncodeToPNG();
            UnityEngine.Object.DestroyImmediate(atlasTexture);

            string atlasAssetPath = Path.GetDirectoryName(drawnSheetAssetPath).Replace('\\', '/') + "/" + Path.GetFileNameWithoutExtension(drawnSheetAssetPath) + "_Atlas.png";
            bool atlasAlreadyExists = File.Exists(Path.Combine(projectRoot, atlasAssetPath));
            File.WriteAllBytes(Path.Combine(projectRoot, atlasAssetPath), atlasPngBytes);
            AssetDatabase.ImportAsset(atlasAssetPath, ImportAssetOptions.ForceUpdate);
            if (!atlasAlreadyExists) CopyImportSettingsFromShippedAtlas(atlasAssetPath);
            return atlasAssetPath;
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(sheetTexture);
        }
    }

    // Pixel arrays are row 0 = top of the image. Variant 1 of case c is variant 0 of the mirrored case flipped left-right,
    // which keeps every corner bit valid (a flip swaps top-left with top-right and bottom-left with bottom-right).
    public static Color32[] BuildAtlasPixels(Color32[] sheetPixelsFromTop, int sheetWidth, int sheetHeight, out string problemInPlainWords)
    {
        problemInPlainWords = null;
        if (sheetWidth != sheetHeight)
        {
            problemInPlainWords = "The drawn sheet must be square (" + sheetWidth + " x " + sheetHeight + " given).";
            return null;
        }
        if (sheetWidth % SheetCellsPerSide != 0 || sheetWidth < SheetCellsPerSide)
        {
            problemInPlainWords = "The drawn sheet size must divide by 4 so it splits into 4 x 4 cells (" + sheetWidth + " given).";
            return null;
        }

        int sourceCellSize = sheetWidth / SheetCellsPerSide;
        float emptyCaseCoverage = MeanAlpha(sheetPixelsFromTop, sheetWidth, 0, sourceCellSize);
        if (emptyCaseCoverage > 0.02f)
        {
            problemInPlainWords = "Case 0 (top-left cell of the sheet) must be empty: no upper ground at all.";
            return null;
        }
        float fullCaseCoverage = MeanAlpha(sheetPixelsFromTop, sheetWidth, 15, sourceCellSize);
        if (fullCaseCoverage < 0.98f)
        {
            problemInPlainWords = "Case 15 (bottom-right cell of the sheet) must be completely filled with the upper ground.";
            return null;
        }

        float fillLuminance = FillLuminanceOfFullCase(sheetPixelsFromTop, sheetWidth, sourceCellSize);
        int cellPixels = TerrainEdgeTileCases.CellPixels;
        Color32[] atlasPixels = new Color32[AtlasWidthPixels * AtlasHeightPixels];
        for (int caseIndex = 0; caseIndex < 16; caseIndex++)
        {
            for (int variant = 0; variant < 2; variant++)
            {
                int sourceCase = variant == 0 ? caseIndex : MirroredCase(caseIndex);
                bool flipLeftRight = variant == 1;
                int sourceOriginX = (sourceCase % SheetCellsPerSide) * sourceCellSize;
                int sourceOriginY = (sourceCase / SheetCellsPerSide) * sourceCellSize;
                int atlasOriginX = (caseIndex % TerrainEdgeTileCases.AtlasColumns) * cellPixels;
                int atlasOriginY = (caseIndex / TerrainEdgeTileCases.AtlasColumns + 2 * variant) * cellPixels;
                for (int cellY = 0; cellY < cellPixels; cellY++)
                {
                    for (int cellX = 0; cellX < cellPixels; cellX++)
                    {
                        int boxX = flipLeftRight ? cellPixels - 1 - cellX : cellX;
                        BoxFilterCoverageAndInk(sheetPixelsFromTop, sheetWidth, sourceOriginX, sourceOriginY, sourceCellSize, boxX, cellY, cellPixels,
                            fillLuminance, out float coverage, out float ink);
                        if (sourceCase == 15) { coverage = 1f; ink = 0f; }
                        if (sourceCase == 0) { coverage = 0f; ink = 0f; }
                        atlasPixels[(atlasOriginY + cellY) * AtlasWidthPixels + atlasOriginX + cellX] =
                            new Color32(ToByte(coverage), 0, ToByte(ink), 255);
                    }
                }
            }
        }
        return atlasPixels;
    }

    // Swaps top-left with top-right (bits 1 and 2) and bottom-right with bottom-left (bits 4 and 8).
    static int MirroredCase(int caseIndex)
    {
        int topLeft = caseIndex & 1;
        int topRight = (caseIndex >> 1) & 1;
        int bottomRight = (caseIndex >> 2) & 1;
        int bottomLeft = (caseIndex >> 3) & 1;
        return topRight | (topLeft << 1) | (bottomLeft << 2) | (bottomRight << 3);
    }

    static byte ToByte(float value01)
    {
        return (byte)Mathf.Clamp(Mathf.RoundToInt(value01 * 255f), 0, 255);
    }

    static float Luminance(Color32 pixel)
    {
        return (0.299f * pixel.r + 0.587f * pixel.g + 0.114f * pixel.b) / 255f;
    }

    static float MeanAlpha(Color32[] pixelsFromTop, int sheetWidth, int caseIndex, int cellSize)
    {
        int originX = (caseIndex % SheetCellsPerSide) * cellSize;
        int originY = (caseIndex / SheetCellsPerSide) * cellSize;
        float alphaSum = 0f;
        for (int cellY = 0; cellY < cellSize; cellY++)
            for (int cellX = 0; cellX < cellSize; cellX++)
                alphaSum += pixelsFromTop[(originY + cellY) * sheetWidth + originX + cellX].a / 255f;
        return alphaSum / (cellSize * cellSize);
    }

    // Median luminance of the full case is the flat fill colour; ink is whatever is darker than it.
    static float FillLuminanceOfFullCase(Color32[] pixelsFromTop, int sheetWidth, int cellSize)
    {
        int originX = (15 % SheetCellsPerSide) * cellSize;
        int originY = (15 / SheetCellsPerSide) * cellSize;
        float[] luminances = new float[cellSize * cellSize];
        for (int cellY = 0; cellY < cellSize; cellY++)
            for (int cellX = 0; cellX < cellSize; cellX++)
                luminances[cellY * cellSize + cellX] = Luminance(pixelsFromTop[(originY + cellY) * sheetWidth + originX + cellX]);
        Array.Sort(luminances);
        return Mathf.Max(luminances[luminances.Length / 2], 0.001f);
    }

    static void BoxFilterCoverageAndInk(Color32[] pixelsFromTop, int sheetWidth, int sourceOriginX, int sourceOriginY, int sourceCellSize,
        int destinationX, int destinationY, int destinationCellSize, float fillLuminance, out float coverage, out float ink)
    {
        int startX = destinationX * sourceCellSize / destinationCellSize;
        int endX = Mathf.Max(startX + 1, (destinationX + 1) * sourceCellSize / destinationCellSize);
        int startY = destinationY * sourceCellSize / destinationCellSize;
        int endY = Mathf.Max(startY + 1, (destinationY + 1) * sourceCellSize / destinationCellSize);
        float coverageSum = 0f;
        float inkSum = 0f;
        int sampleCount = 0;
        for (int sourceY = startY; sourceY < endY; sourceY++)
        {
            for (int sourceX = startX; sourceX < endX; sourceX++)
            {
                Color32 pixel = pixelsFromTop[(sourceOriginY + sourceY) * sheetWidth + sourceOriginX + sourceX];
                float alpha = pixel.a / 255f;
                coverageSum += alpha;
                inkSum += alpha * Mathf.Clamp01(1f - Luminance(pixel) / fillLuminance);
                sampleCount++;
            }
        }
        coverage = coverageSum / sampleCount;
        ink = inkSum / sampleCount;
    }

    static Color32[] FlipRows(Color32[] pixels, int width, int height)
    {
        Color32[] flipped = new Color32[pixels.Length];
        for (int row = 0; row < height; row++)
            Array.Copy(pixels, row * width, flipped, (height - 1 - row) * width, width);
        return flipped;
    }

    static void CopyImportSettingsFromShippedAtlas(string atlasAssetPath)
    {
        TextureImporter reference = AssetImporter.GetAtPath(ReferenceImporterAssetPath) as TextureImporter;
        TextureImporter target = AssetImporter.GetAtPath(atlasAssetPath) as TextureImporter;
        if (reference == null || target == null) return;
        target.sRGBTexture = reference.sRGBTexture;
        target.mipmapEnabled = reference.mipmapEnabled;
        target.wrapMode = reference.wrapMode;
        target.filterMode = reference.filterMode;
        target.textureCompression = reference.textureCompression;
        target.maxTextureSize = reference.maxTextureSize;
        target.alphaSource = reference.alphaSource;
        target.alphaIsTransparency = reference.alphaIsTransparency;
        target.isReadable = reference.isReadable;
        target.SaveAndReimport();
    }
}
#endif
