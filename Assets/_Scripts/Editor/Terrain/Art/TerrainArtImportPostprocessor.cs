#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

public sealed class TerrainArtImportPostprocessor : AssetPostprocessor
{
    const float PlantSpritePixelsPerUnit = 100f;

    void OnPreprocessTexture()
    {
        if (IsPlantSpritePath(assetPath))
        {
            TextureImporter plantImporter = assetImporter as TextureImporter;
            if (plantImporter != null)
            {
                ApplyPlantSpriteSettings(plantImporter);
            }
            return;
        }

        if (IsTemplateOrBakedPath(assetPath))
        {
            return;
        }

        TerrainArtSlotDefinition definition;
        if (!TerrainArtSlots.TryGetForAssetPath(assetPath, out definition))
        {
            return;
        }

        TextureImporter importer = assetImporter as TextureImporter;
        if (importer == null)
        {
            return;
        }

        ApplySlotSettings(importer, definition);
    }

    static bool IsPlantSpritePath(string path)
    {
        return path.StartsWith(GrassPlantSpriteGenerator.PlantCardsFolder + "/", System.StringComparison.OrdinalIgnoreCase)
            || path.StartsWith(GrassPlantSpriteGenerator.PlantAccentsFolder + "/", System.StringComparison.OrdinalIgnoreCase);
    }

    static void ApplyPlantSpriteSettings(TextureImporter importer)
    {
        importer.textureType = TextureImporterType.Sprite;
        importer.spriteImportMode = SpriteImportMode.Single;
        importer.spritePixelsPerUnit = PlantSpritePixelsPerUnit;
        importer.filterMode = FilterMode.Point;
        importer.mipmapEnabled = false;
        importer.textureCompression = TextureImporterCompression.Uncompressed;
        importer.alphaIsTransparency = true;
    }

    static bool IsTemplateOrBakedPath(string path)
    {
        return path.StartsWith(TerrainArtSlots.TemplateFolder, System.StringComparison.OrdinalIgnoreCase)
            || path.StartsWith(TerrainArtSlots.BakedFolder, System.StringComparison.OrdinalIgnoreCase);
    }

    public static void ApplySlotSettings(TextureImporter importer, TerrainArtSlotDefinition definition)
    {
        importer.textureType = TextureImporterType.Default;
        importer.sRGBTexture = definition.isColour;
        importer.textureCompression = definition.compressed
            ? TextureImporterCompression.CompressedHQ
            : TextureImporterCompression.Uncompressed;
        importer.mipmapEnabled = definition.hasMips;
        importer.filterMode = definition.pointFiltered
            ? FilterMode.Point
            : (definition.hasMips ? FilterMode.Trilinear : FilterMode.Bilinear);
        importer.wrapModeU = definition.tilesHorizontally ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;
        importer.wrapModeV = (definition.clampsVertically || !definition.tilesVertically)
            ? TextureWrapMode.Clamp
            : TextureWrapMode.Repeat;
        importer.alphaSource = definition.needsAlpha ? TextureImporterAlphaSource.FromInput : TextureImporterAlphaSource.None;
        importer.alphaIsTransparency = definition.needsAlpha && definition.isColour;
        importer.isReadable = false;
        importer.npotScale = TextureImporterNPOTScale.None;
        importer.maxTextureSize = 4096;
    }
}
#endif
