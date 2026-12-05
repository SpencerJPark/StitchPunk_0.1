#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

public static class TerrainPaletteGroundArray
{
    public const string BakeSetFolder = "Assets/Textures/Terrain/_BakeSets";
    private const int GroundSliceSize = 1024;
    private static readonly string[] SliceLabels = { "Dirt", "Grass", "Forest", "Stone", "Special 1" };

    [InitializeOnLoadMethod]
    private static void RegisterEditorBakeHook()
    {
        TerrainPalette.EnsureGroundArrayBakedInEditor = palette => EnsureBaked(palette, out string problem);
    }

    [MenuItem("Stitch Punk/Terrain/Dev/Bake Ground Arrays For Every Palette")]
    public static int EnsureAllPalettesBaked()
    {
        int bakedCount = 0;
        foreach (string guid in AssetDatabase.FindAssets("t:TerrainPalette"))
        {
            TerrainPalette palette = AssetDatabase.LoadAssetAtPath<TerrainPalette>(AssetDatabase.GUIDToAssetPath(guid));
            if (palette == null)
            {
                continue;
            }
            if (EnsureBaked(palette, out string problem))
            {
                bakedCount++;
            }
            else
            {
                Debug.LogWarning("Ground array for palette '" + palette.name + "' was not baked: " + problem);
            }
        }
        AssetDatabase.SaveAssets();
        return bakedCount;
    }

    [MenuItem("Stitch Punk/Terrain/Dev/Clear Old Ground Layer Textures")]
    public static int ClearOldLayerTexturesOnEveryGroundMaterial()
    {
        int changedCount = 0;
        foreach (string guid in AssetDatabase.FindAssets("t:Material"))
        {
            string materialPath = AssetDatabase.GUIDToAssetPath(guid);
            foreach (Object asset in AssetDatabase.LoadAllAssetsAtPath(materialPath))
            {
                Material material = asset as Material;
                if (material == null || material.shader == null || material.shader.name != "Painted/Ground")
                {
                    continue;
                }
                bool materialChanged = false;
                foreach (string retiredProperty in TerrainPalette.RetiredLayerTextureProperties)
                {
                    if (material.HasProperty(retiredProperty) && material.GetTexture(retiredProperty) != null)
                    {
                        material.SetTexture(retiredProperty, null);
                        materialChanged = true;
                    }
                }
                if (materialChanged)
                {
                    EditorUtility.SetDirty(material);
                    changedCount++;
                }
            }
        }
        AssetDatabase.SaveAssets();
        Debug.Log("Cleared the old ground layer textures on " + changedCount + " Painted/Ground material(s).");
        return changedCount;
    }

    [MenuItem("Stitch Punk/Terrain/Dev/Write Plant Ids On Every Ground Material")]
    public static void WritePlantIdsOnEveryGroundMaterial()
    {
        Dictionary<Texture, TerrainPalette> paletteByGroundArray = new Dictionary<Texture, TerrainPalette>();
        foreach (string paletteGuid in AssetDatabase.FindAssets("t:TerrainPalette"))
        {
            TerrainPalette palette = AssetDatabase.LoadAssetAtPath<TerrainPalette>(AssetDatabase.GUIDToAssetPath(paletteGuid));
            if (palette != null && palette.groundLayerArray != null && !paletteByGroundArray.ContainsKey(palette.groundLayerArray))
            {
                paletteByGroundArray.Add(palette.groundLayerArray, palette);
            }
        }

        int matchedCount = 0;
        int unmatchedCount = 0;
        foreach (string materialGuid in AssetDatabase.FindAssets("t:Material"))
        {
            string materialPath = AssetDatabase.GUIDToAssetPath(materialGuid);
            foreach (Object asset in AssetDatabase.LoadAllAssetsAtPath(materialPath))
            {
                Material material = asset as Material;
                if (material == null || material.shader == null || material.shader.name != "Painted/Ground")
                {
                    continue;
                }
                TerrainPalette owningPalette = null;
                if (material.HasProperty("_GroundLayers"))
                {
                    Texture groundArray = material.GetTexture("_GroundLayers");
                    if (groundArray != null)
                    {
                        paletteByGroundArray.TryGetValue(groundArray, out owningPalette);
                    }
                }
                if (WritePlantIdsOnMaterial(material, owningPalette))
                {
                    matchedCount++;
                }
                else
                {
                    unmatchedCount++;
                }
            }
        }
        AssetDatabase.SaveAssets();
        Debug.Log("Plant ids: wrote " + matchedCount + " materials by palette match, " + unmatchedCount + " set to -1 (no palette owns their array).");
    }

    // Returns true when a palette supplied the ids; false when the material was set to -1 so nothing tints.
    public static bool WritePlantIdsOnMaterial(Material material, TerrainPalette paletteOrNull)
    {
        if (material == null)
        {
            return false;
        }
        Vector4 plantIds = new Vector4(-1f, -1f, -1f, -1f);
        Vector4 specialPlantId = new Vector4(-1f, 0f, 0f, 0f);
        if (paletteOrNull != null)
        {
            plantIds = paletteOrNull.ResolveGroundPlantIdsDirtToStone(null);
            specialPlantId = new Vector4(paletteOrNull.ResolveLayerPlantId(4, null, false), 0f, 0f, 0f);
        }
        if (material.HasProperty("_GroundLayerPlantIds"))
        {
            material.SetVector("_GroundLayerPlantIds", plantIds);
        }
        if (material.HasProperty("_GroundLayerPlantIdSpecial"))
        {
            material.SetVector("_GroundLayerPlantIdSpecial", specialPlantId);
        }
        EditorUtility.SetDirty(material);
        return paletteOrNull != null;
    }

    public static bool EnsureBaked(TerrainPalette palette, out string problem)
    {
        problem = null;
        if (palette == null)
        {
            problem = "No palette.";
            return false;
        }
        Texture2DArray baked;
        if (!EnsureBakedFromTextures(
                "BakeSet_Ground_" + palette.name,
                new Texture2D[]
                {
                    palette.dirt.layerTexture, palette.grass.layerTexture, palette.forest.layerTexture,
                    palette.stone.layerTexture, palette.special1.layerTexture
                },
                out baked, out problem))
        {
            return false;
        }
        if (palette.groundLayerArray != baked)
        {
            palette.groundLayerArray = baked;
            EditorUtility.SetDirty(palette);
        }
        return true;
    }

    // A tile on a biome border keeps its own four grounds but shows the other biome's special 1 in slice 4.
    public static bool EnsureBakedWithBorrowedSpecial1(TerrainPalette ownPalette, TerrainPalette otherPalette, out Texture2DArray array, out string problem)
    {
        array = null;
        problem = null;
        if (ownPalette == null || otherPalette == null)
        {
            problem = "Both palettes are needed.";
            return false;
        }
        return EnsureBakedFromTextures(
            "BakeSet_Ground_" + ownPalette.name + "_With" + otherPalette.name + "Special1",
            new Texture2D[]
            {
                ownPalette.dirt.layerTexture, ownPalette.grass.layerTexture, ownPalette.forest.layerTexture,
                ownPalette.stone.layerTexture, otherPalette.special1.layerTexture
            },
            out array, out problem);
    }

    // Palette tints used to be swatch colours that never reached the ground; with the tint live they must start neutral.
    public static int SetEveryPaletteTintToWhite()
    {
        int changedCount = 0;
        foreach (string guid in AssetDatabase.FindAssets("t:TerrainPalette"))
        {
            TerrainPalette palette = AssetDatabase.LoadAssetAtPath<TerrainPalette>(AssetDatabase.GUIDToAssetPath(guid));
            if (palette == null)
            {
                continue;
            }
            palette.dirt.tint = Color.white;
            palette.grass.tint = Color.white;
            palette.forest.tint = Color.white;
            palette.stone.tint = Color.white;
            palette.special1.tint = Color.white;
            EditorUtility.SetDirty(palette);
            changedCount++;
        }
        AssetDatabase.SaveAssets();
        return changedCount;
    }

    private static bool EnsureBakedFromTextures(string bakeSetName, Texture2D[] sliceTextures, out Texture2DArray array, out string problem)
    {
        array = null;
        problem = null;
        EnsureBakeSetFolderExists();
        string setPath = BakeSetFolder + "/" + bakeSetName + ".asset";
        TerrainBakeSet set = AssetDatabase.LoadAssetAtPath<TerrainBakeSet>(setPath);
        if (set == null)
        {
            set = ScriptableObject.CreateInstance<TerrainBakeSet>();
            set.name = bakeSetName;
            AssetDatabase.CreateAsset(set, setPath);
        }

        set.kind = TerrainBakeSetKind.TextureArray;
        set.sourceSlot = TerrainArtSlotId.GroundLayerFill;
        set.sliceWidth = GroundSliceSize;
        set.sliceHeight = GroundSliceSize;
        set.outputIsColour = true;
        set.pointFiltered = false;
        set.bakedIsCompressed = true;
        List<TerrainBakeSource> sources = new List<TerrainBakeSource>();
        for (int sliceIndex = 0; sliceIndex < sliceTextures.Length; sliceIndex++)
        {
            TerrainBakeSource source = new TerrainBakeSource();
            source.label = SliceLabels[sliceIndex];
            source.image = sliceTextures[sliceIndex];
            sources.Add(source);
        }
        set.sources = sources;
        EditorUtility.SetDirty(set);

        if (TerrainBakeSetBaker.IsStale(set) && !TerrainBakeSetBaker.Bake(set, out problem))
        {
            return false;
        }
        array = set.bakedTexture as Texture2DArray;
        if (array == null)
        {
            problem = "The bake set has no baked array.";
            return false;
        }
        return true;
    }

    private static void EnsureBakeSetFolderExists()
    {
        if (!AssetDatabase.IsValidFolder(BakeSetFolder))
        {
            AssetDatabase.CreateFolder("Assets/Textures/Terrain", "_BakeSets");
        }
    }
}
#endif
