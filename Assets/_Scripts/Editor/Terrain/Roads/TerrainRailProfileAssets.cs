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
    private static readonly Color SteelTint = new Color(0.72f, 0.75f, 0.8f, 1f);
    private static readonly Color TimberTint = new Color(0.2f, 0.13f, 0.08f, 1f);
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
        // Already-assigned materials still go through the loader so old Ribbon-shader assets get corrected to Unlit.
        LoadOrCreateFlatMaterial(SteelMaterialPath, SteelTint);
        LoadOrCreateFlatMaterial(TimberMaterialPath, TimberTint);
        if (profile.railStripMaterial == null)
        {
            profile.railStripMaterial = LoadOrCreateFlatMaterial(SteelMaterialPath, SteelTint);
            changed = profile.railStripMaterial != null;
        }

        if (profile.sleeperMaterial == null)
        {
            profile.sleeperMaterial = LoadOrCreateFlatMaterial(TimberMaterialPath, TimberTint);
            changed = changed || profile.sleeperMaterial != null;
        }

        if (changed)
        {
            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();
        }
    }

    // Painted/Ribbon fades thin strips out through its across-uv edge dither, so rail parts use URP Unlit: opaque, flat, hard-edged.
    private static Material LoadOrCreateFlatMaterial(string path, Color tint)
    {
        Shader unlitShader = Shader.Find("Universal Render Pipeline/Unlit");
        Material existing = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (existing != null)
        {
            if (unlitShader != null && existing.shader != unlitShader)
            {
                existing.shader = unlitShader;
                ApplyFlatUnlitSettings(existing, tint);
                EditorUtility.SetDirty(existing);
                AssetDatabase.SaveAssets();
            }
            return existing;
        }

        if (unlitShader == null || !AssetDatabase.IsValidFolder(MaterialFolder))
        {
            return null;
        }

        Material material = new Material(unlitShader);
        ApplyFlatUnlitSettings(material, tint);
        AssetDatabase.CreateAsset(material, path);
        return material;
    }

    private static void ApplyFlatUnlitSettings(Material material, Color tint)
    {
        material.SetColor("_BaseColor", tint);
        material.SetTexture("_BaseMap", null);
        material.SetFloat("_Surface", 0f);
        material.SetFloat("_Cull", 0f);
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
