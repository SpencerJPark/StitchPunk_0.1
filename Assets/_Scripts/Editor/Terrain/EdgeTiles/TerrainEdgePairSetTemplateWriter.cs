#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

public static class TerrainEdgePairSetTemplateWriter
{
    const string TemplateSourcePath = "Vault/Reference/Terrain/EdgeTile_Template_16Case.png";
    const string GuideFileName = "T_EdgeGuide_16Case.png";
    const int TemplateSheetSize = 1024;
    const string PairSetRootFolder = "Assets/Textures/Terrain/EdgeTiles";
    const string MenuRoot = "Stitch Punk/Terrain/Dev/Edge Tiles/New Pair Set/";

    // Draw order: a layer is drawn over every layer listed before it.
    static readonly string[] LayerDrawOrder = { "Dirt", "Grass", "Forest", "Stone" };

    [MenuItem(MenuRoot + "Stone over Grass")]
    static void WriteStoneOverGrass()
    {
        WritePairSetTemplate("Stone", "Grass");
    }

    [MenuItem(MenuRoot + "Grass over Dirt")]
    static void WriteGrassOverDirt()
    {
        WritePairSetTemplate("Grass", "Dirt");
    }

    [MenuItem(MenuRoot + "Stone over Forest")]
    static void WriteStoneOverForest()
    {
        WritePairSetTemplate("Stone", "Forest");
    }

    // The written file is the DRAWN SHEET (alpha = upper ground, RGB = ink); the Edit tool bakes it into the shader atlas. Returns the asset path of the new sheet, or the existing file's path if one is already there (never overwritten).
    // Returns null (after logging why) when the pair is invalid or the template source is missing.
    public static string WritePairSetTemplate(string upperName, string lowerName)
    {
        int upperOrder = Array.IndexOf(LayerDrawOrder, upperName);
        int lowerOrder = Array.IndexOf(LayerDrawOrder, lowerName);
        if (upperOrder < 0 || lowerOrder < 0 || lowerOrder >= upperOrder)
        {
            Debug.LogError("\"" + upperName + " over " + lowerName + "\" can never appear: the lower ground must be drawn below the upper one (Dirt, Grass, Forest, Stone). Try \"" + lowerName + " over " + upperName + "\".");
            return null;
        }

        string pairName = upperName + "Over" + lowerName;
        string folderAssetPath = PairSetRootFolder + "/" + pairName;
        string assetPath = folderAssetPath + "/T_EdgeDrawn_" + pairName + ".png";
        string projectRoot = Directory.GetParent(Application.dataPath).FullName;
        string sourceFullPath = Path.Combine(projectRoot, TemplateSourcePath);
        string targetFullPath = Path.Combine(projectRoot, assetPath);

        if (!File.Exists(sourceFullPath))
        {
            Debug.LogError("Edge pair drawn sheet source missing: " + TemplateSourcePath);
            return null;
        }

        if (File.Exists(targetFullPath))
        {
            Debug.Log("Edge pair drawn sheet already exists, not overwritten: " + assetPath);
            PingAsset(assetPath);
            return assetPath;
        }

        Directory.CreateDirectory(Path.Combine(projectRoot, folderAssetPath));
        Color32[] templatePixelsFromTop = BuildValidTemplatePixelsFromTop(TemplateSheetSize);
        Texture2D templateTexture = new Texture2D(TemplateSheetSize, TemplateSheetSize, TextureFormat.RGBA32, false);
        templateTexture.SetPixels32(FlipRows(templatePixelsFromTop, TemplateSheetSize));
        File.WriteAllBytes(targetFullPath, templateTexture.EncodeToPNG());
        Object.DestroyImmediate(templateTexture);

        string guideFullPath = Path.Combine(projectRoot, folderAssetPath + "/" + GuideFileName);
        if (!File.Exists(guideFullPath))
        {
            File.Copy(sourceFullPath, guideFullPath);
        }
        AssetDatabase.ImportAsset(folderAssetPath + "/" + GuideFileName, ImportAssetOptions.ForceUpdate);
        AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);
        Debug.Log("Wrote edge pair template: " + assetPath + " (labelled case layout beside it: " + GuideFileName + ", never baked)");
        PingAsset(assetPath);
        return assetPath;
    }

    // Row 0 = top of the image. Alpha is 1 exactly where the upper ground covers; a flat fill plus a darker line inside the silhouette, so it bakes as-is with ink > 0.
    public static Color32[] BuildValidTemplatePixelsFromTop(int sheetSize)
    {
        int cellSize = sheetSize / 4;
        float inkLineWidthPixels = Mathf.Max(1f, 3f * cellSize / 256f);
        Color32 groundFill = new Color32(128, 128, 128, 255);
        Color32 inkLine = new Color32(64, 64, 64, 255);
        Color32[] pixels = new Color32[sheetSize * sheetSize];
        for (int caseIndex = 0; caseIndex < 16; caseIndex++)
        {
            for (int cellY = 0; cellY < cellSize; cellY++)
            {
                for (int cellX = 0; cellX < cellSize; cellX++)
                {
                    float marginInCellFractions = SilhouetteMargin(caseIndex, (cellX + 0.5f) / cellSize, (cellY + 0.5f) / cellSize);
                    Color32 pixel = new Color32(0, 0, 0, 0);
                    if (marginInCellFractions > 0f)
                    {
                        pixel = marginInCellFractions * cellSize < inkLineWidthPixels ? inkLine : groundFill;
                    }
                    pixels[((caseIndex / 4) * cellSize + cellY) * sheetSize + (caseIndex % 4) * cellSize + cellX] = pixel;
                }
            }
        }
        return pixels;
    }

    // Positive inside the upper ground, negative outside; distance to the silhouette edge in cell fractions (fractionAcross, fractionDown from the cell's top-left). Bits: 1 TL, 2 TR, 4 BR, 8 BL.
    static float SilhouetteMargin(int caseIndex, float fractionAcross, float fractionDown)
    {
        const float RootTwo = 1.41421356f;
        switch (caseIndex)
        {
            case 0: return -1f;
            case 15: return 1f;
            case 3: return 0.5f - fractionDown;
            case 6: return fractionAcross - 0.5f;
            case 12: return fractionDown - 0.5f;
            case 9: return 0.5f - fractionAcross;
        }
        float[] cornerU = { 0f, 1f, 1f, 0f };
        float[] cornerV = { 0f, 0f, 1f, 1f };
        int missingCornerCount = 0;
        float margin = -1f;
        for (int corner = 0; corner < 4; corner++)
        {
            float taxicabDistance = Mathf.Abs(fractionAcross - cornerU[corner]) + Mathf.Abs(fractionDown - cornerV[corner]);
            if ((caseIndex & (1 << corner)) != 0)
            {
                margin = Mathf.Max(margin, (0.5f - taxicabDistance) / RootTwo);
            }
            else
            {
                missingCornerCount++;
                if (missingCornerCount == 1 && (caseIndex == 7 || caseIndex == 11 || caseIndex == 13 || caseIndex == 14))
                {
                    return (taxicabDistance - 0.5f) / RootTwo;
                }
            }
        }
        return margin;
    }

    static Color32[] FlipRows(Color32[] pixelsFromTop, int size)
    {
        Color32[] flipped = new Color32[pixelsFromTop.Length];
        for (int row = 0; row < size; row++)
        {
            Array.Copy(pixelsFromTop, row * size, flipped, (size - 1 - row) * size, size);
        }
        return flipped;
    }

    static void PingAsset(string assetPath)
    {
        Object asset = AssetDatabase.LoadAssetAtPath<Object>(assetPath);
        if (asset != null)
        {
            EditorGUIUtility.PingObject(asset);
        }
    }
}
#endif
