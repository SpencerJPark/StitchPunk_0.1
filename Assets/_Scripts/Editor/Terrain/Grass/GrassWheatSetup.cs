#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

// Gives the farmland palettes real meadow and wheat grass covers (own shape sets), idempotently.
public static class GrassWheatSetup
{
    const string CoverFolder = "Assets/Terrain/GrassCover";
    const string PalettesFolder = "Assets/Terrain/Palettes";
    const string GrassLeafPath = "Assets/Textures/Terrain/Grass/Placeholder/grassleaf.png";
    const string AccentLeafPath = "Assets/Textures/Terrain/Grass/Placeholder/accentleaf.png";
    const string WheatStalkFileName = "Placeholder_WheatStalk.png";
    const int StalkTextureWidth = 24;
    const int StalkTextureHeight = 48;

    [MenuItem("Tools/Terrain/Grass/Apply Wheat To Farmland Palettes")]
    static void ApplyFromMenu()
    {
        Debug.Log("[GrassWheat] " + ApplyToFarmlandPalettesAndReport());
    }

    public static Sprite EnsurePlaceholderWheatStalkSprite(string folderPath)
    {
        GrassSandboxSceneBuilder.EnsureFolder(folderPath);
        string assetPath = folderPath + "/" + WheatStalkFileName;
        if (!File.Exists(Path.GetFullPath(assetPath)))
        {
            Texture2D stalkTexture = BuildWheatStalkTexture();
            File.WriteAllBytes(Path.GetFullPath(assetPath), stalkTexture.EncodeToPNG());
            Object.DestroyImmediate(stalkTexture);
            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceSynchronousImport);
        }
        return GrassSandboxSceneBuilder.ImportAsSpriteAndLoad(assetPath);
    }

    static Texture2D BuildWheatStalkTexture()
    {
        Color32[] pixels = new Color32[StalkTextureWidth * StalkTextureHeight];
        Color32 transparent = new Color32(255, 255, 255, 0);
        for (int pixelIndex = 0; pixelIndex < pixels.Length; pixelIndex++) pixels[pixelIndex] = transparent;
        Color32 bodyColour = new Color32(236, 236, 226, 255);
        Color32 headColour = new Color32(206, 206, 192, 255);

        int[] baseColumns = { 3, 9, 15, 20 };
        int[] bladeHeights = { 46, 38, 42, 30 };
        float[] leanColumns = { 2f, -3f, 3f, -2f };
        for (int bladeIndex = 0; bladeIndex < baseColumns.Length; bladeIndex++)
        {
            int height = bladeHeights[bladeIndex];
            int tipColumn = baseColumns[bladeIndex];
            for (int row = 0; row < height; row++)
            {
                float progress = row / (float)height;
                int centreColumn = baseColumns[bladeIndex] + Mathf.RoundToInt(leanColumns[bladeIndex] * progress * progress);
                tipColumn = centreColumn;
                SetStalkPixel(pixels, centreColumn, row, bodyColour);
                SetStalkPixel(pixels, centreColumn + 1, row, bodyColour);
            }
            for (int headRow = 0; headRow < 6; headRow++)
            {
                bool isEndRow = headRow == 0 || headRow == 5;
                for (int offset = -1; offset <= 1; offset++)
                {
                    if (isEndRow && offset != 0) continue;
                    SetStalkPixel(pixels, tipColumn + offset, height - 6 + headRow, headColour);
                }
            }
        }

        Texture2D texture = new Texture2D(StalkTextureWidth, StalkTextureHeight, TextureFormat.RGBA32, false, false);
        texture.SetPixels32(pixels);
        texture.Apply(false, false);
        return texture;
    }

    static void SetStalkPixel(Color32[] pixels, int column, int row, Color32 colour)
    {
        if (column < 0 || column >= StalkTextureWidth || row < 0 || row >= StalkTextureHeight) return;
        pixels[row * StalkTextureWidth + column] = colour;
    }

    public static string ApplyToFarmlandPalettesAndReport()
    {
        List<TerrainPalette> farmlandPalettes = new List<TerrainPalette>();
        string[] guids = AssetDatabase.FindAssets("t:TerrainPalette", new[] { PalettesFolder });
        for (int guidIndex = 0; guidIndex < guids.Length; guidIndex++)
        {
            string palettePath = AssetDatabase.GUIDToAssetPath(guids[guidIndex]);
            if (!Path.GetFileNameWithoutExtension(palettePath).Contains("Farmland")) continue;
            TerrainPalette palette = AssetDatabase.LoadAssetAtPath<TerrainPalette>(palettePath);
            if (palette != null) farmlandPalettes.Add(palette);
        }
        return ApplyToPalettesAndReport(farmlandPalettes);
    }

    public static string ApplyToPalettesAndReport(IEnumerable<TerrainPalette> palettes)
    {
        StringBuilder report = new StringBuilder();
        GrassSandboxSceneBuilder.EnsureFolder(CoverFolder);

        GrassCardShapeSet meadowShapeSet = LoadOrCreate<GrassCardShapeSet>(CoverFolder + "/GrassCardShapeSet_Meadow.asset", report);
        if (meadowShapeSet.shapeSprites == null || meadowShapeSet.shapeSprites.Length == 0)
        {
            Sprite grassLeaf = GrassSandboxSceneBuilder.ImportAsSpriteAndLoad(GrassLeafPath);
            Sprite accentLeaf = GrassSandboxSceneBuilder.ImportAsSpriteAndLoad(AccentLeafPath);
            meadowShapeSet.shapeSprites = grassLeaf != null ? new Sprite[] { grassLeaf } : new Sprite[0];
            meadowShapeSet.accentSprites = accentLeaf != null ? new Sprite[] { accentLeaf } : new Sprite[0];
            EditorUtility.SetDirty(meadowShapeSet);
        }
        GrassCardShapeSet wheatShapeSet = LoadOrCreate<GrassCardShapeSet>(CoverFolder + "/GrassCardShapeSet_Wheat.asset", report);
        if (wheatShapeSet.shapeSprites == null || wheatShapeSet.shapeSprites.Length == 0)
        {
            Sprite wheatStalk = GrassWheatSetup.EnsurePlaceholderWheatStalkSprite(CoverFolder);
            wheatShapeSet.shapeSprites = wheatStalk != null ? new Sprite[] { wheatStalk } : new Sprite[0];
            wheatShapeSet.accentSprites = new Sprite[0];
            EditorUtility.SetDirty(wheatShapeSet);
        }
        RebuildIfArrayMissing(meadowShapeSet, report);
        RebuildIfArrayMissing(wheatShapeSet, report);

        GrassCoverSettings meadowCover = LoadOrCreateCover(CoverFolder + "/GrassCover_Meadow.asset", meadowShapeSet, false, report);
        GrassCoverSettings wheatCover = LoadOrCreateCover(CoverFolder + "/GrassCover_Wheat.asset", wheatShapeSet, true, report);

        foreach (TerrainPalette palette in palettes)
        {
            string palettePath = AssetDatabase.GetAssetPath(palette);
            List<string> changedLayers = new List<string>();
            if (palette.grass.grassCover != meadowCover)
            {
                palette.grass.grassCover = meadowCover;
                changedLayers.Add("grass");
            }
            if (palette.special1.grassCover != wheatCover)
            {
                palette.special1.grassCover = wheatCover;
                changedLayers.Add("special1");
            }
            if (changedLayers.Count > 0)
            {
                EditorUtility.SetDirty(palette);
                AssetDatabase.SaveAssetIfDirty(palette);
                report.AppendLine(palettePath + ": CHANGED (" + string.Join(", ", changedLayers) + ")");
            }
            else
            {
                report.AppendLine(palettePath + ": UNCHANGED");
            }
        }
        return report.ToString();
    }

    static T LoadOrCreate<T>(string assetPath, StringBuilder report) where T : ScriptableObject
    {
        T existing = AssetDatabase.LoadAssetAtPath<T>(assetPath);
        if (existing != null) return existing;
        T created = ScriptableObject.CreateInstance<T>();
        AssetDatabase.CreateAsset(created, assetPath);
        AssetDatabase.SaveAssetIfDirty(created);
        report.AppendLine("created " + assetPath);
        return created;
    }

    static GrassCoverSettings LoadOrCreateCover(string assetPath, GrassCardShapeSet shapeSet, bool wheat, StringBuilder report)
    {
        GrassCoverSettings existing = AssetDatabase.LoadAssetAtPath<GrassCoverSettings>(assetPath);
        if (existing != null) return existing;
        GrassCoverSettings created = ScriptableObject.CreateInstance<GrassCoverSettings>();
        created.shapeSet = shapeSet;
        GrassSandboxSceneBuilder.ApplyCoverDials(created, wheat);
        AssetDatabase.CreateAsset(created, assetPath);
        AssetDatabase.SaveAssetIfDirty(created);
        report.AppendLine("created " + assetPath);
        return created;
    }

    static void RebuildIfArrayMissing(GrassCardShapeSet shapeSet, StringBuilder report)
    {
        if (shapeSet.builtArray != null)
        {
            AssetDatabase.SaveAssetIfDirty(shapeSet);
            return;
        }
        bool built = GrassCardShapeSetBuilder.Rebuild(shapeSet);
        report.AppendLine("rebuilt " + shapeSet.name + " array, built=" + built);
    }
}
#endif
