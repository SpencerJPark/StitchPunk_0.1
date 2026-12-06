#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEngine;

public static class TerrainEdgePairSetTemplateWriter
{
    const string TemplateSourcePath = "Docs/Terrain/EdgeTile_Template_16Case.png";
    const string PairSetRootFolder = "Assets/Textures/Terrain/EdgeTiles";

    [MenuItem("Stitch Punk/Terrain/Edge Tiles/New Pair Set/Grass over Stone")]
    static void WriteGrassOverStone()
    {
        WritePairSetTemplate("Grass", "Stone");
    }

    [MenuItem("Stitch Punk/Terrain/Edge Tiles/New Pair Set/Grass over Dirt")]
    static void WriteGrassOverDirt()
    {
        WritePairSetTemplate("Grass", "Dirt");
    }

    [MenuItem("Stitch Punk/Terrain/Edge Tiles/New Pair Set/Forest over Stone")]
    static void WriteForestOverStone()
    {
        WritePairSetTemplate("Forest", "Stone");
    }

    // Returns the asset path of the new template, or the existing file's path if one is already there (never overwritten).
    public static string WritePairSetTemplate(string upperName, string lowerName)
    {
        string pairName = upperName + "Over" + lowerName;
        string folderAssetPath = PairSetRootFolder + "/" + pairName;
        string assetPath = folderAssetPath + "/T_Edge_" + pairName + "_v1.png";
        string projectRoot = Directory.GetParent(Application.dataPath).FullName;
        string sourceFullPath = Path.Combine(projectRoot, TemplateSourcePath);
        string targetFullPath = Path.Combine(projectRoot, assetPath);

        if (!File.Exists(sourceFullPath))
        {
            Debug.LogError("Edge pair template source missing: " + TemplateSourcePath);
            return null;
        }

        if (File.Exists(targetFullPath))
        {
            Debug.Log("Edge pair template already exists, not overwritten: " + assetPath);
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
