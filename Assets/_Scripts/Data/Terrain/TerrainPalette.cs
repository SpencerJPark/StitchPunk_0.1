using UnityEngine;

[System.Serializable]
public struct TerrainPaletteLayer
{
    public string displayName;
    public Texture2D layerTexture;
    public float tileSizeMetres;
    [Tooltip("Authoring colour; also the strategic-view colour later.")]
    public Color tint;
    public byte navCostByte;
    public float footstepSoundId;
    [Tooltip("Tuft cards hanging over cliff rims and rising at cliff feet; null = no tufts on this layer.")]
    public Texture2D edgeTuftAtlas;
    [Min(0f), Tooltip("Multiplies tuft rim hang, foot rise and card width; 0 = 1.")]
    public float edgeTuftSizeScale;
    [Range(0f, 1f), Tooltip("Lower bound of the per-edge clump coverage; 0 = the default 0.3.")]
    public float edgeTuftCoverageMin;
    [Range(0f, 1f), Tooltip("Dark wet band on this ground along a cliff rim.")]
    public float rimDarken;
    [Range(0f, 1f), Tooltip("Ink hatching and a darker dirt strip on this ground beside a wall foot (low side).")]
    public float footHatch;
    [Tooltip("Grass carpet grown on this ground; null = nothing grows. Farmland's special1 slot points at the wheat settings.")]
    public GrassCoverSettings grassCover;
}

[CreateAssetMenu(menuName = "Stitch Punk/Terrain/Palette", fileName = "TerrainPalette")]
public class TerrainPalette : ScriptableObject
{
    public TerrainPaletteLayer dirt = CreateDefaultLayer("Dirt", 12f);
    public TerrainPaletteLayer grass = CreateDefaultLayer("Grass", 10f);
    public TerrainPaletteLayer forest = CreateDefaultLayer("Forest", 14f);
    public TerrainPaletteLayer stone = CreateDefaultLayer("Stone", 12f);
    [Tooltip("Spare slot a biome fills with its own ground (wheat, sand). Costs nothing in the shader until it has a texture.")]
    public TerrainPaletteLayer special1 = CreateDefaultLayer("Special 1", 10f);

    public const int LayerCount = 5;
    private const string Special1ShaderKeyword = "_GROUND_SPECIAL1";
    public static readonly string[] RetiredLayerTextureProperties = { "_BaseTex", "_LayerRTex", "_LayerGTex", "_LayerBTex", "_LayerATex" };

    [Header("Baked ground")]
    [Tooltip("Slices: dirt, grass, forest, stone, special 1. Written by the ground array bake, not by hand.")]
    public Texture2DArray groundLayerArray;

#if UNITY_EDITOR
    public static System.Func<TerrainPalette, bool> EnsureGroundArrayBakedInEditor;
#endif

    [Header("Edge fringe")]
    public Texture2D edgeFringeStrip;
    public float fringeSizeMetres = 3f;
    public float fringeStretch = 1f;
    [Tooltip("Per-pair edge atlas overrides and adjacency buffer rules for the edge tiles; null = defaults.")]
    public TerrainEdgePairTable edgePairTable;

    [Header("Cliffs")]
    public Texture2D cliffTexture;
    public float cliffTileSizeMetres = 6f;

    static TerrainPaletteLayer CreateDefaultLayer(string layerDisplayName, float defaultTileSizeMetres)
    {
        TerrainPaletteLayer layer = new TerrainPaletteLayer();
        layer.displayName = layerDisplayName;
        layer.tileSizeMetres = defaultTileSizeMetres;
        layer.tint = Color.white;
        layer.navCostByte = 1;
        return layer;
    }

    // Index order matches the editor's TerrainSplatLayer enum.
    public TerrainPaletteLayer GetLayer(int layerIndex)
    {
        switch (layerIndex)
        {
            case 1: return grass;
            case 2: return forest;
            case 3: return stone;
            case 4: return special1;
            default: return dirt;
        }
    }

    public const int NoPlantId = -1;

    // Plant id of the layer's cover in the set (the cover's own plantSet when none is given); -1 = no cover, cannot grow when required, or not in the set.
    public int ResolveLayerPlantId(int layerIndex, GroundPlantSet plantSet, bool requireCanGrow)
    {
        GrassCoverSettings cover = GetLayer(layerIndex).grassCover;
        if (cover == null || (requireCanGrow && !cover.CanGrow)) return NoPlantId;
        GroundPlantSet resolvingSet = plantSet != null ? plantSet : cover.plantSet;
        if (resolvingSet == null) return NoPlantId;
        return resolvingSet.TryGetPlantId(cover, out int plantId) ? plantId : NoPlantId;
    }

    // xyzw = plant id of dirt, grass, forest, stone; what the ground shader tints each layer with.
    public Vector4 ResolveGroundPlantIdsDirtToStone(GroundPlantSet plantSet)
    {
        return new Vector4(
            ResolveLayerPlantId(0, plantSet, false),
            ResolveLayerPlantId(1, plantSet, false),
            ResolveLayerPlantId(2, plantSet, false),
            ResolveLayerPlantId(3, plantSet, false));
    }

    public void ApplyToMaterial(Material groundMaterial, GroundPlantSet plantSet = null)
    {
        if (groundMaterial == null)
            return;

        if (groundLayerArray == null)
        {
#if UNITY_EDITOR
            if (!Application.isPlaying && EnsureGroundArrayBakedInEditor != null)
            {
                EnsureGroundArrayBakedInEditor(this);
            }
#endif
            if (groundLayerArray == null)
            {
                LogMissingGroundArrayOnce();
            }
        }
        if (groundMaterial.HasProperty("_GroundLayers"))
        {
            groundMaterial.SetTexture("_GroundLayers", groundLayerArray);
        }
        for (int layerIndex = 0; layerIndex < LayerCount; layerIndex++)
        {
            string tintProperty = "_LayerTint" + layerIndex;
            if (groundMaterial.HasProperty(tintProperty))
            {
                groundMaterial.SetVector(tintProperty, (Vector4)GetLayer(layerIndex).tint.linear);
            }
        }

        // Retired per-layer textures: the shader samples only _GroundLayers, and nulling them stops the material keeping the five old textures alive.
        foreach (string retiredLayerTextureProperty in RetiredLayerTextureProperties)
        {
            if (groundMaterial.HasProperty(retiredLayerTextureProperty))
                groundMaterial.SetTexture(retiredLayerTextureProperty, null);
        }
        if (groundMaterial.HasProperty("_LayerATileMetres"))
            groundMaterial.SetFloat("_LayerATileMetres", Mathf.Max(special1.tileSizeMetres, 0.1f));
        // The fifth layer is compiled out of the ground shader for every palette that has no art in the slot.
        bool usesSpecial1 = special1.layerTexture != null;
        if (usesSpecial1) groundMaterial.EnableKeyword(Special1ShaderKeyword);
        else groundMaterial.DisableKeyword(Special1ShaderKeyword);
        // The toggle float must agree, or the material inspector switches the keyword back off the next time it validates the material.
        if (groundMaterial.HasProperty("_GroundSpecial1")) groundMaterial.SetFloat("_GroundSpecial1", usesSpecial1 ? 1f : 0f);
        SetTextureIfAssigned(groundMaterial, "_FringeTex", edgeFringeStrip);
        SetTextureIfAssigned(groundMaterial, "_CliffTex", cliffTexture);

        if (groundMaterial.HasProperty("_TileSizes"))
        {
            groundMaterial.SetVector("_TileSizes", new Vector4(
                dirt.tileSizeMetres, grass.tileSizeMetres, forest.tileSizeMetres, stone.tileSizeMetres));
        }
        if (groundMaterial.HasProperty("_RimDarken"))
        {
            groundMaterial.SetVector("_RimDarken", new Vector4(
                dirt.rimDarken, grass.rimDarken, forest.rimDarken, stone.rimDarken));
        }
        if (groundMaterial.HasProperty("_FootHatch"))
        {
            groundMaterial.SetVector("_FootHatch", new Vector4(
                dirt.footHatch, grass.footHatch, forest.footHatch, stone.footHatch));
        }
        if (groundMaterial.HasProperty("_GroundLayerPlantIds"))
            groundMaterial.SetVector("_GroundLayerPlantIds", ResolveGroundPlantIdsDirtToStone(plantSet));
        if (groundMaterial.HasProperty("_GroundLayerPlantIdSpecial"))
            groundMaterial.SetVector("_GroundLayerPlantIdSpecial", new Vector4(ResolveLayerPlantId(4, plantSet, false), 0f, 0f, 0f));
        if (groundMaterial.HasProperty("_FringeSize"))
            groundMaterial.SetFloat("_FringeSize", fringeSizeMetres);
        if (groundMaterial.HasProperty("_FringeStretch"))
            groundMaterial.SetFloat("_FringeStretch", fringeStretch);
        if (groundMaterial.HasProperty("_CliffTileSize"))
            groundMaterial.SetFloat("_CliffTileSize", cliffTileSizeMetres);
    }

    private static readonly System.Collections.Generic.HashSet<string> paletteNamesAlreadyLoggedWithoutArray = new System.Collections.Generic.HashSet<string>();

    private void LogMissingGroundArrayOnce()
    {
        if (paletteNamesAlreadyLoggedWithoutArray.Add(name))
        {
            Debug.LogWarning("TerrainPalette '" + name + "' has no baked ground layer array, so its ground renders black. Run Stitch Punk > Terrain > Dev > Bake Ground Arrays For Every Palette.", this);
        }
    }

    static void SetTextureIfAssigned(Material groundMaterial, string propertyName, Texture2D texture)
    {
        if (texture != null && groundMaterial.HasProperty(propertyName))
            groundMaterial.SetTexture(propertyName, texture);
    }
}
