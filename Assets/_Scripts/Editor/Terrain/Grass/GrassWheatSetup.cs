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
    const string GrassLeafPath = "Assets/Textures/Terrain/PlantCards/grassleaf.png";
    const string AccentLeafPath = "Assets/Textures/Terrain/PlantAccents/accentleaf.png";

    [MenuItem("Stitch Punk/Terrain/Dev/Grass/Apply Wheat To Farmland Palettes")]
    static void ApplyFromMenu()
    {
        Debug.Log("[GrassWheat] " + ApplyToFarmlandPalettesAndReport());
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
            wheatShapeSet.shapeSprites = GrassSandboxSceneBuilder.GenerateAndLoadWheatSprites(CoverFolder);
            wheatShapeSet.accentSprites = new Sprite[0];
            EditorUtility.SetDirty(wheatShapeSet);
        }
        if (wheatShapeSet.FarViewSliceCount == 0)
        {
            wheatShapeSet.farViewSprites = GrassSandboxSceneBuilder.GenerateAndLoadWheatFarViewSprites(CoverFolder);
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
