using System;
using UnityEditor;
using UnityEngine;

public static class TerrainRailProfileAssets
{
    private const string ProfileFolder = "Assets/ScriptableObjects/Terrain/Roads";
    private const string DefaultProfilePath = ProfileFolder + "/RailProfile_Standard.asset";
    private const string MaterialFolder = "Assets/Materials/Terrain";
    private const string SteelMaterialPath = MaterialFolder + "/M_RailSteel.mat";
    private const string TimberMaterialPath = MaterialFolder + "/M_RailTimber.mat";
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
                FillMissingRailMaterials(existing);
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
        FillMissingRailMaterials(created);
        EditorUtility.SetDirty(created);
        AssetDatabase.SaveAssets();
        return created;
    }

    private static void FillMissingRailMaterials(TerrainRailProfile profile)
    {
        bool changed = false;
        if (profile.railStripMaterial == null)
        {
            profile.railStripMaterial = LoadOrCreateFlatMaterial(SteelMaterialPath, new Color(0.45f, 0.47f, 0.5f, 1f));
            changed = profile.railStripMaterial != null;
        }

        if (profile.sleeperMaterial == null)
        {
            profile.sleeperMaterial = LoadOrCreateFlatMaterial(TimberMaterialPath, new Color(0.36f, 0.25f, 0.16f, 1f));
            changed = changed || profile.sleeperMaterial != null;
        }

        if (changed)
        {
            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();
        }
    }

    private static Material LoadOrCreateFlatMaterial(string path, Color tint)
    {
        Material existing = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (existing != null)
        {
            return existing;
        }

        Shader ribbonShader = Shader.Find("Painted/Ribbon");
        if (ribbonShader == null || !AssetDatabase.IsValidFolder(MaterialFolder))
        {
            return null;
        }

        Material material = new Material(ribbonShader);
        material.SetColor("_SurfaceTint", tint);
        material.SetFloat("_EdgeWearAmount", 0f);
        material.SetFloat("_RutDarkness", 0f);
        material.SetFloat("_RidgeLighten", 0f);
        AssetDatabase.CreateAsset(material, path);
        return material;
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
