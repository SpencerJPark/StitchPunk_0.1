#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

// Where biome assets live, and the first three (Forest, Grassland, Farmland). Creating never overwrites: an asset the owner has edited stays as it is.
public static class TerrainBiomeAssets
{
    public const string BiomeFolder = "Assets/Terrain/Biomes";
    public const string PaletteFolder = "Assets/Terrain/Palettes";
    const string SourcePalettePath = "Assets/Terrain/Palettes/TP_EdgeMock.asset";
    const string ForestScatterSetPath = "Assets/ScriptableObjects/Terrain/Features/ForestScatterSet.asset";
    const string MeadowFillPath = "Assets/Textures/Terrain/Biomes/Fill_Meadow.png";
    const string WheatFillPath = "Assets/Textures/Terrain/Biomes/Fill_Wheat.png";
    public const string CropRowsFillPath = "Assets/Textures/Terrain/Biomes/Fill_CropRows.png";
    public const string PloughedFillPath = "Assets/Textures/Terrain/Biomes/Fill_Ploughed.png";

    // Sorted by path, so a seed picks the same biome for a cell on every machine.
    public static List<TerrainBiome> LoadAllBiomes()
    {
        List<string> biomePaths = new List<string>();
        if (AssetDatabase.IsValidFolder(BiomeFolder))
        {
            foreach (string guid in AssetDatabase.FindAssets("t:TerrainBiome", new[] { BiomeFolder }))
                biomePaths.Add(AssetDatabase.GUIDToAssetPath(guid));
        }
        biomePaths.Sort(System.StringComparer.Ordinal);

        List<TerrainBiome> biomes = new List<TerrainBiome>();
        foreach (string biomePath in biomePaths)
        {
            TerrainBiome biome = AssetDatabase.LoadAssetAtPath<TerrainBiome>(biomePath);
            if (biome != null) biomes.Add(biome);
        }
        return biomes;
    }

    public static string BiomePath(string biomeName)
    {
        return BiomeFolder + "/Biome_" + biomeName + ".asset";
    }

    public static string PalettePath(string biomeName)
    {
        return PaletteFolder + "/Palette_" + biomeName + ".asset";
    }

    [MenuItem("Stitch Punk/Terrain/Create First Biomes")]
    public static void CreateFirstBiomes()
    {
        EnsureFolder(BiomeFolder);
        EnsureFolder(PaletteFolder);
        TerrainScatterSet forestScatterSet = AssetDatabase.LoadAssetAtPath<TerrainScatterSet>(ForestScatterSetPath);
        Texture2D meadowFill = AssetDatabase.LoadAssetAtPath<Texture2D>(MeadowFillPath);
        Texture2D wheatFill = AssetDatabase.LoadAssetAtPath<Texture2D>(WheatFillPath);

        TerrainPalette forestPalette = FindOrCreatePaletteCopy("Forest", null, null);
        TerrainPalette grasslandPalette = FindOrCreatePaletteCopy("Grassland", meadowFill, null);
        Texture2D cropRowsFill = AssetDatabase.LoadAssetAtPath<Texture2D>(CropRowsFillPath);
        bool farmlandPaletteIsNew = AssetDatabase.LoadAssetAtPath<TerrainPalette>(PalettePath("Farmland")) == null;
        TerrainPalette farmlandPalette = FindOrCreatePaletteCopy("Farmland", cropRowsFill != null ? cropRowsFill : meadowFill, wheatFill);
        if (farmlandPaletteIsNew) ApplyFarmlandFieldTextures(farmlandPalette);

        if (AssetDatabase.LoadAssetAtPath<TerrainBiome>(BiomePath("Forest")) == null)
        {
            TerrainBiome forest = ScriptableObject.CreateInstance<TerrainBiome>();
            forest.displayName = "Forest";
            forest.palette = forestPalette;
            forest.mapColour = new Color(0.2f, 0.36f, 0.22f);
            // Exactly the rules every world was generated with before biomes existed.
            TerrainGenerationProfile defaultsSource = ScriptableObject.CreateInstance<TerrainGenerationProfile>();
            forest.exactGroundRules = new List<TerrainBiomeRule>(defaultsSource.biomeRules);
            Object.DestroyImmediate(defaultsSource);
            forest.scatterSet = forestScatterSet;
            forest.scatterSetDensityScale = 1f;
            AssetDatabase.CreateAsset(forest, BiomePath("Forest"));
        }

        if (AssetDatabase.LoadAssetAtPath<TerrainBiome>(BiomePath("Grassland")) == null)
        {
            TerrainBiome grassland = ScriptableObject.CreateInstance<TerrainBiome>();
            grassland.displayName = "Grassland";
            grassland.palette = grasslandPalette;
            grassland.mapColour = new Color(0.5f, 0.66f, 0.32f);
            // Placeholder cliff tints until the owner picks each biome's rock colour.
            grassland.cliffTint = new Color(1.5f, 1.75f, 1.9f);
            grassland.groundMix = new TerrainBiomeGroundMix { grassShare01 = 0.88f, forestShare01 = 0.04f, patchSizeMetres = 35f };
            grassland.landformMix = new TerrainBiomeLandformMix
            {
                mesasPerSquareKilometre = 3f,
                tiersPerSquareKilometre = 0f,
                lowPlateausPerSquareKilometre = 10f,
                pondsPerSquareKilometre = 45f
            };
            // An occasional single tree: the forest's own set, thinned right out.
            grassland.scatterSet = forestScatterSet;
            grassland.scatterSetDensityScale = 0.06f;
            AssetDatabase.CreateAsset(grassland, BiomePath("Grassland"));
        }

        if (AssetDatabase.LoadAssetAtPath<TerrainBiome>(BiomePath("Farmland")) == null)
        {
            TerrainBiome farmland = ScriptableObject.CreateInstance<TerrainBiome>();
            farmland.displayName = "Farmland";
            farmland.palette = farmlandPalette;
            farmland.mapColour = new Color(0.85f, 0.72f, 0.35f);
            farmland.cliffTint = new Color(3.0f, 2.5f, 1.6f);
            farmland.groundMix = new TerrainBiomeGroundMix { grassShare01 = 0.42f, forestShare01 = 0.08f, special1Share01 = 0.4f, patchSizeMetres = 30f, special1FieldWidthMetres = 14f };
            farmland.landformMix = new TerrainBiomeLandformMix
            {
                mesasPerSquareKilometre = 2f,
                tiersPerSquareKilometre = 0f,
                lowPlateausPerSquareKilometre = 6f,
                pondsPerSquareKilometre = 12f
            };
            // Forest trees at low density until the owner supplies a farmland tree set.
            farmland.scatterSet = forestScatterSet;
            farmland.scatterSetDensityScale = 0.15f;
            AssetDatabase.CreateAsset(farmland, BiomePath("Farmland"));
        }

        AssetDatabase.SaveAssets();
    }

    // Farmland's dirt is ploughed earth and its grass a row crop (Tasks/References/Farm.png). Overwrites those two slots, so it runs on a new palette only (or by hand).
    public static void ApplyFarmlandFieldTextures(TerrainPalette farmlandPalette)
    {
        if (farmlandPalette == null) return;
        Texture2D cropRowsFill = AssetDatabase.LoadAssetAtPath<Texture2D>(CropRowsFillPath);
        Texture2D ploughedFill = AssetDatabase.LoadAssetAtPath<Texture2D>(PloughedFillPath);
        if (cropRowsFill != null) farmlandPalette.grass.layerTexture = cropRowsFill;
        if (ploughedFill != null) farmlandPalette.dirt.layerTexture = ploughedFill;
        EditorUtility.SetDirty(farmlandPalette);
    }

    // A null texture keeps the source palette's own; the wheat goes in the spare slot, which also switches that slot on in the ground shader.
    static TerrainPalette FindOrCreatePaletteCopy(string biomeName, Texture2D grassTexture, Texture2D special1Texture)
    {
        string palettePath = PalettePath(biomeName);
        TerrainPalette existing = AssetDatabase.LoadAssetAtPath<TerrainPalette>(palettePath);
        if (existing != null) return existing;

        TerrainPalette source = AssetDatabase.LoadAssetAtPath<TerrainPalette>(SourcePalettePath);
        TerrainPalette palette = source != null ? Object.Instantiate(source) : ScriptableObject.CreateInstance<TerrainPalette>();
        if (grassTexture != null) palette.grass.layerTexture = grassTexture;
        if (special1Texture != null)
        {
            palette.special1.displayName = "Wheat";
            palette.special1.layerTexture = special1Texture;
            palette.special1.tileSizeMetres = palette.grass.tileSizeMetres;
            palette.special1.tint = new Color(0.86f, 0.74f, 0.34f);
        }
        AssetDatabase.CreateAsset(palette, palettePath);
        return palette;
    }

    static void EnsureFolder(string folderPath)
    {
        string[] segments = folderPath.Split('/');
        string builtPath = segments[0];
        for (int segmentIndex = 1; segmentIndex < segments.Length; segmentIndex++)
        {
            string nextPath = builtPath + "/" + segments[segmentIndex];
            if (!AssetDatabase.IsValidFolder(nextPath)) AssetDatabase.CreateFolder(builtPath, segments[segmentIndex]);
            builtPath = nextPath;
        }
    }
}
#endif
