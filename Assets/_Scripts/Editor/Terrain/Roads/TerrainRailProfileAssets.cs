using System;
using UnityEditor;
using UnityEngine;

public static class TerrainRailProfileAssets
{
    private const string ProfileFolder = "Assets/ScriptableObjects/Terrain/Roads";
    private const string DefaultProfilePath = ProfileFolder + "/RailProfile_Standard.asset";
    private const string DefaultRibbonStyleName = "DirtTrack_RibbonStyle";

    // The rail mesh renders sleepers and strips with the ribbon style's single material, so the road style is reused.
    public static TerrainRailProfile LoadOrCreateDefault()
    {
        string[] guids = AssetDatabase.FindAssets("t:TerrainRailProfile");
        if (guids.Length > 0)
        {
            string[] paths = new string[guids.Length];
            for (int index = 0; index < guids.Length; index++)
            {
                paths[index] = AssetDatabase.GUIDToAssetPath(guids[index]);
            }

            Array.Sort(paths, StringComparer.Ordinal);
            TerrainRailProfile existing = AssetDatabase.LoadAssetAtPath<TerrainRailProfile>(paths[0]);
            if (existing != null)
            {
                return existing;
            }
        }

        if (!AssetDatabase.IsValidFolder(ProfileFolder))
        {
            return null;
        }

        TerrainRailProfile created = ScriptableObject.CreateInstance<TerrainRailProfile>();
        created.ribbonStyle = FindDefaultRibbonStyle();
        AssetDatabase.CreateAsset(created, DefaultProfilePath);
        EditorUtility.SetDirty(created);
        AssetDatabase.SaveAssets();
        return created;
    }

    private static TerrainRoadRibbonStyle FindDefaultRibbonStyle()
    {
        string[] guids = AssetDatabase.FindAssets("t:TerrainRoadRibbonStyle");
        TerrainRoadRibbonStyle firstFound = null;
        foreach (string guid in guids)
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            TerrainRoadRibbonStyle style = AssetDatabase.LoadAssetAtPath<TerrainRoadRibbonStyle>(path);
            if (style == null)
            {
                continue;
            }

            if (style.name == DefaultRibbonStyleName)
            {
                return style;
            }

            if (firstFound == null)
            {
                firstFound = style;
            }
        }

        return firstFound;
    }
}
