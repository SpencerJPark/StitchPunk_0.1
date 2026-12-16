using DotsAnimationToolkit.Authoring;
using DotsAnimationToolkit.Editor;
using UnityEditor;
using UnityEngine;

// What the shape set art builders share: a packed sheet (R/G/B = the three colours, A = shape, black = ink) to a distance field array.
public static class PackedArtSheetBaker
{
    private const int SourcePixelsPerOutputPixel = 2;
    private const string LitShaderPath = "Packages/com.dotsanimationtoolkit/Shaders/ToolkitShapeSetLit.shadergraph";

    // The flipbook's slices get the names in order, left to right and top to bottom. Null when it fails, with the reason logged.
    // Compressed takes a quarter of the memory and suits a sheet with many slices.
    public static FlipbookAsset BakeDistanceFieldSheet(string sourceSheetPath, int sheetColumns, int sheetRows, string[] sliceNames, bool compressed = false)
    {
        TextureImporter importer = AssetImporter.GetAtPath(sourceSheetPath) as TextureImporter;
        if (importer == null)
        {
            Debug.LogError("[PackedArtSheet] No sheet at " + sourceSheetPath + ".");
            return null;
        }

        TextureImporterSettings settings = new TextureImporterSettings();
        importer.ReadTextureSettings(settings);
        if (settings.textureShape != TextureImporterShape.Texture2DArray || settings.flipbookColumns != sheetColumns
            || settings.flipbookRows != sheetRows || settings.sRGBTexture || settings.npotScale != TextureImporterNPOTScale.None)
        {
            settings.textureShape = TextureImporterShape.Texture2DArray;
            settings.flipbookColumns = sheetColumns;
            settings.flipbookRows = sheetRows;
            settings.sRGBTexture = false;
            settings.mipmapEnabled = true;
            settings.npotScale = TextureImporterNPOTScale.None;
            importer.SetTextureSettings(settings);
            importer.maxTextureSize = 8192;
            importer.SaveAndReimport();
        }

        string bakedPath = FlipbookDistanceFieldBuilder.Bake(sourceSheetPath, SourcePixelsPerOutputPixel, true, out string bakeError);
        if (bakedPath == null)
        {
            Debug.LogError("[PackedArtSheet] " + bakeError);
            return null;
        }

        // The bake always writes an uncompressed texture, so this comes after it.
        TextureImporter bakedImporter = AssetImporter.GetAtPath(bakedPath) as TextureImporter;
        if (compressed && bakedImporter != null)
        {
            bakedImporter.textureCompression = TextureImporterCompression.CompressedHQ;
            bakedImporter.SaveAndReimport();
        }

        FlipbookAsset flipbook = FlipbookDistanceFieldBuilder.ConfigureFlipbookForBakedGrid(bakedPath, null);
        for (int sliceIndex = 0; sliceIndex < sliceNames.Length; sliceIndex++)
        {
            flipbook.frames[sliceIndex].name = sliceNames[sliceIndex];
        }

        EditorUtility.SetDirty(flipbook);
        AssetDatabase.SaveAssetIfDirty(flipbook);
        return flipbook;
    }

    // Bakes the set's shared mesh and material, lit like the rest of the world.
    public static bool BakeLitShapeSet(ShapeSetAsset shapeSet)
    {
        if (!ShapeSetBakeBuilder.TryBake(shapeSet, out string bakeProblem))
        {
            Debug.LogError("[PackedArtSheet] " + shapeSet.name + ": " + bakeProblem);
            return false;
        }

        Shader litShader = AssetDatabase.LoadAssetAtPath<Shader>(LitShaderPath);
        if (shapeSet.material.shader != litShader)
        {
            shapeSet.material.shader = litShader;
            ShapeSetMaterialBuilder.WriteBakedProperties(shapeSet);
            AssetDatabase.SaveAssetIfDirty(shapeSet.material);
        }

        return true;
    }
}
