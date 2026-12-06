#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

public static class TerrainEdgePairSetTemplateWriter
{
    const string TemplateSourcePath = "Docs/Terrain/EdgeTile_Template_16Case.png";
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
        File.Copy(sourceFullPath, targetFullPath);
        AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);
        Debug.Log("Wrote edge pair template: " + assetPath);
        PingAsset(assetPath);
        return assetPath;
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
