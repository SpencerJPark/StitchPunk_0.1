// Copyright (c) 2026 Spencer Park. All rights reserved.

using System.Collections.Generic;
using System.IO;
using DotsAnimationToolkit.Authoring;
using UnityEditor;
using UnityEngine;

namespace DotsAnimationToolkit.Editor
{
    public struct TextureArrayImportPlan
    {
        public int columns;
        public int rows;
        public bool sRGBTexture;
        public TextureImporterCompression compression;
        public bool mipmapEnabled;
        public FilterMode filterMode;
        public TextureWrapMode wrapMode;
        public int maxTextureSize;
    }

    /// <summary>Composes each slice of an array recipe, stacks them into one grid PNG imported as a Texture2DArray, and refreshes the flipbook that names the slices.</summary>
    public sealed class TextureArrayRecipeBaker
    {
        public const string FlipbookAssetSuffix = "_Flipbook.asset";

        private const int MinimumMaxTextureSize = 32;
        private const int MaximumMaxTextureSize = 16384;

        private readonly TexturePackBaker sliceComposer = new TexturePackBaker();

        public void ClearSourceCache()
        {
            sliceComposer.ClearSourceCache();
        }

        public static PackRequest BuildSliceRequest(TextureArrayRecipeAsset recipe, TextureArraySliceRecipe slice)
        {
            PackRequest packRequest = new PackRequest
            {
                resolution = recipe.resolution,
                outputAssetPath = recipe.outputAssetPath,
                outputAsSignedDistanceField = recipe.BakesDistanceField,
                flipbookCellCount = Vector2Int.one,
                sourcePixelsPerOutputPixel = recipe.sourcePixelsPerOutputPixel,
                channels = new PackChannelBinding[PackChannelIndex.Count]
            };

            for (int channelIndex = 0; channelIndex < PackChannelIndex.Count; channelIndex++)
            {
                PackChannel channel = slice.channels[channelIndex];
                string sourceAssetPath = channel.IsWired
                    ? AssetDatabase.GUIDToAssetPath(channel.sourceTextureGuid)
                    : string.Empty;

                packRequest.channels[channelIndex] = new PackChannelBinding
                {
                    sourceAssetPath = sourceAssetPath,
                    sourceChannel = string.IsNullOrEmpty(sourceAssetPath) ? -1 : channel.sourceChannel,
                    invert = channel.invert,
                    defaultValue = channel.defaultValue
                };
            }

            return packRequest;
        }

        public static TextureArrayImportPlan BuildImportPlan(TextureArrayRecipeAsset recipe, int sliceCount)
        {
            Vector2Int columnsAndRows = FlipbookBaker.GridColumnsAndRows(sliceCount);
            // The importer downsizes the whole grid image, so the cap must cover the grid, not one slice.
            int gridLongestSide = Mathf.Max(columnsAndRows.x * recipe.resolution.x, columnsAndRows.y * recipe.resolution.y);
            int maxTextureSize = Mathf.Clamp(Mathf.NextPowerOfTwo(Mathf.Max(1, gridLongestSide)), MinimumMaxTextureSize, MaximumMaxTextureSize);

            return new TextureArrayImportPlan
            {
                columns = columnsAndRows.x,
                rows = columnsAndRows.y,
                sRGBTexture = !recipe.linear,
                compression = recipe.compression,
                mipmapEnabled = recipe.generateMips,
                filterMode = recipe.filterMode,
                wrapMode = recipe.wrapMode,
                maxTextureSize = maxTextureSize
            };
        }

        public static void ApplyImportPlan(TextureImporter importer, TextureArrayImportPlan plan)
        {
            TextureImporterSettings importSettings = new TextureImporterSettings();
            importer.ReadTextureSettings(importSettings);
            importSettings.textureType = TextureImporterType.Default;
            importSettings.textureShape = TextureImporterShape.Texture2DArray;
            importSettings.flipbookRows = plan.rows;
            importSettings.flipbookColumns = plan.columns;
            importSettings.filterMode = plan.filterMode;
            importSettings.wrapMode = plan.wrapMode;
            importSettings.mipmapEnabled = plan.mipmapEnabled;
            importSettings.sRGBTexture = plan.sRGBTexture;
            importSettings.aniso = 1;
            importSettings.alphaIsTransparency = false;
            importSettings.readable = false;
            importSettings.alphaSource = TextureImporterAlphaSource.FromInput;
            importer.SetTextureSettings(importSettings);

            importer.maxTextureSize = plan.maxTextureSize;
            importer.textureCompression = plan.compression;
            importer.crunchedCompression = false;
        }

        public static string FlipbookAssetPathFor(string arrayPngPath)
        {
            string directory = Path.GetDirectoryName(arrayPngPath);
            string folder = string.IsNullOrEmpty(directory) ? string.Empty : directory.Replace('\\', '/') + "/";
            return folder + Path.GetFileNameWithoutExtension(arrayPngPath) + FlipbookAssetSuffix;
        }

        public static void WriteFlipbookFrames(FlipbookAsset flipbook, TextureArrayRecipeAsset recipe, Texture2DArray bakedArray)
        {
            flipbook.frames = new List<FlipbookFrame>(recipe.slices.Count);
            for (int slicePosition = 0; slicePosition < recipe.slices.Count; slicePosition++)
            {
                // Source stays null: the importer owns the layers, which marks the flipbook as an imported array.
                flipbook.frames.Add(new FlipbookFrame
                {
                    name = recipe.slices[slicePosition].name.Trim(),
                    index = slicePosition,
                    source = null
                });
            }

            flipbook.readMode = recipe.profile;
            flipbook.linear = recipe.linear;
            flipbook.filterMode = recipe.filterMode;
            flipbook.wrapMode = recipe.wrapMode;
            flipbook.generateMips = recipe.generateMips;
            flipbook.texture = bakedArray;
            flipbook.layerSize = recipe.resolution;
            flipbook.outputPath = recipe.outputAssetPath;
            flipbook.importSettingsSource = null;
        }

        public Texture2D BakeSliceThumbnail(TextureArrayRecipeAsset recipe, TextureArraySliceRecipe slice, int maxDimension)
        {
            return sliceComposer.BakePreview(BuildSliceRequest(recipe, slice), maxDimension, PackPreviewChannel.RGB);
        }

        public bool Bake(TextureArrayRecipeAsset recipe, out FlipbookAsset writtenFlipbook, out string error)
        {
            writtenFlipbook = null;
            error = string.Empty;

            List<string> bakeErrors = TextureArrayRecipeValidation.CollectBakeErrors(recipe);
            if (bakeErrors.Count > 0)
            {
                error = string.Join(" ", bakeErrors);
                return false;
            }

            string outputPath = recipe.outputAssetPath;
            if (string.IsNullOrEmpty(outputPath) ||
                !outputPath.StartsWith("Assets/", System.StringComparison.Ordinal) ||
                !outputPath.EndsWith(".png", System.StringComparison.Ordinal))
            {
                error = "The output path must start with \"Assets/\" and end with \".png\".";
                return false;
            }

            string outputFolder = Path.GetDirectoryName(outputPath).Replace('\\', '/');
            if (!AssetDatabase.IsValidFolder(outputFolder))
            {
                error = "The output folder \"" + outputFolder + "\" does not exist.";
                return false;
            }

            Object existingMainAsset = AssetDatabase.LoadMainAssetAtPath(outputPath);
            if (existingMainAsset != null && !(AssetImporter.GetAtPath(outputPath) is TextureImporter))
            {
                error = "\"" + outputPath + "\" already holds a " + existingMainAsset.GetType().Name + ", not a texture.";
                return false;
            }

            List<Color32[]> sliceLayers = new List<Color32[]>(recipe.slices.Count);
            for (int slicePosition = 0; slicePosition < recipe.slices.Count; slicePosition++)
            {
                TextureArraySliceRecipe slice = recipe.slices[slicePosition];
                if (!sliceComposer.ComposeOutputPixels(BuildSliceRequest(recipe, slice), out Color32[] slicePixels))
                {
                    error = "Slice '" + slice.name.Trim() + "' could not be composed: one of its images could not be read.";
                    return false;
                }

                sliceLayers.Add(slicePixels);
            }

            byte[] pngBytes = FlipbookBaker.EncodeLayerGridPng(sliceLayers, recipe.resolution);

            // Re-bakes rewrite the same PNG, so the GUID never changes.
            File.WriteAllBytes(Path.GetFullPath(outputPath), pngBytes);
            AssetDatabase.ImportAsset(outputPath, ImportAssetOptions.ForceSynchronousImport);

            TextureImporter outputImporter = AssetImporter.GetAtPath(outputPath) as TextureImporter;
            if (outputImporter == null)
            {
                error = "\"" + outputPath + "\" did not import as a texture.";
                return false;
            }

            ApplyImportPlan(outputImporter, BuildImportPlan(recipe, recipe.slices.Count));
            outputImporter.SaveAndReimport();

            Texture2DArray importedArray = AssetDatabase.LoadAssetAtPath<Texture2DArray>(outputPath);
            if (importedArray == null)
            {
                error = "\"" + outputPath + "\" did not import as a Texture2DArray.";
                return false;
            }

            string flipbookPath = FlipbookAssetPathFor(outputPath);
            FlipbookAsset flipbook = AssetDatabase.LoadAssetAtPath<FlipbookAsset>(flipbookPath);
            if (flipbook == null)
            {
                flipbook = ScriptableObject.CreateInstance<FlipbookAsset>();
                AssetDatabase.CreateAsset(flipbook, flipbookPath);
            }

            WriteFlipbookFrames(flipbook, recipe, importedArray);
            EditorUtility.SetDirty(flipbook);
            AssetDatabase.SaveAssetIfDirty(flipbook);

            ClearSourceCache();
            Debug.Log("[DOTS Animation Toolkit] Texture Packer: baked array " + recipe.slices.Count + " slices " +
                      recipe.resolution.x + "x" + recipe.resolution.y + " -> " + outputPath);

            writtenFlipbook = flipbook;
            return true;
        }
    }
}
