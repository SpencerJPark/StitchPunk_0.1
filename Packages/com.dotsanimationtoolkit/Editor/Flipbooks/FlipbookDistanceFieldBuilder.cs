// Copyright (c) 2026 Spencer Park. All rights reserved.

using System;
using System.IO;
using DotsAnimationToolkit.Authoring;
using UnityEditor;
using UnityEngine;

namespace DotsAnimationToolkit.Editor
{
    // Bakes an image or a grid atlas into a distance-field copy beside it, one field a channel, one cell at a time.
    public static class FlipbookDistanceFieldBuilder
    {
        public const string OutputNameMarker = "Sdf";

        // Written to the output's importer so a later bake may overwrite it and nothing else.
        private const string BakedByMarkerPrefix = "DotsAnimationToolkit.DistanceFieldOf:";
        private const string ArrayNameSuffix = "Array";
        private const int ChannelCount = 4;
        private const int AlphaChannelIndex = 3;

        public static string OutputPathFor(string sourceAssetPath)
        {
            string folder = Path.GetDirectoryName(sourceAssetPath).Replace('\\', '/');
            string sourceName = Path.GetFileNameWithoutExtension(sourceAssetPath);
            string outputName = sourceName.EndsWith(ArrayNameSuffix, StringComparison.Ordinal)
                ? sourceName.Substring(0, sourceName.Length - ArrayNameSuffix.Length) + OutputNameMarker + ArrayNameSuffix
                : sourceName + OutputNameMarker;
            return folder + "/" + outputName + ".png";
        }

        // Returns the baked asset's path, or null with the reason in error.
        // Plain art (sourceIsPackedMasks false) becomes a fill in red and its outline shape in alpha, with green and blue
        // left empty so a second colour layer does not flood the part. Packed masks keep one shape a channel.
        public static string Bake(string sourceAssetPath, int sourcePixelsPerOutputPixel, bool sourceIsPackedMasks, out string error)
        {
            string extension = Path.GetExtension(sourceAssetPath).ToLowerInvariant();
            if (extension != ".png" && extension != ".jpg" && extension != ".jpeg")
            {
                error = "Only a PNG or JPG image can be baked to a distance field.";
                return null;
            }

            TextureImporter sourceImporter = AssetImporter.GetAtPath(sourceAssetPath) as TextureImporter;
            if (sourceImporter == null || !File.Exists(sourceAssetPath))
            {
                error = "No image at " + sourceAssetPath + ".";
                return null;
            }

            string sourceGuid = AssetDatabase.AssetPathToGUID(sourceAssetPath);
            string outputPath = OutputPathFor(sourceAssetPath);
            TextureImporter existingOutputImporter = AssetImporter.GetAtPath(outputPath) as TextureImporter;
            if (File.Exists(outputPath) && (existingOutputImporter == null || existingOutputImporter.userData != BakedByMarkerPrefix + sourceGuid))
            {
                error = Path.GetFileName(outputPath) + " already exists and was not baked from this image. Rename or remove it first.";
                return null;
            }

            TextureImporterSettings sourceSettings = new TextureImporterSettings();
            sourceImporter.ReadTextureSettings(sourceSettings);
            bool isGrid = sourceImporter.textureShape == TextureImporterShape.Texture2DArray;
            Vector2Int cellCount = isGrid
                ? new Vector2Int(Mathf.Max(1, sourceSettings.flipbookColumns), Mathf.Max(1, sourceSettings.flipbookRows))
                : Vector2Int.one;

            Texture2D decodedSource = new Texture2D(2, 2, TextureFormat.RGBA32, false, true);
            Color32[] sourcePixels;
            int sourceWidth;
            int sourceHeight;
            try
            {
                if (!decodedSource.LoadImage(File.ReadAllBytes(sourceAssetPath)))
                {
                    error = "Could not read " + sourceAssetPath + ".";
                    return null;
                }

                sourcePixels = decodedSource.GetPixels32();
                sourceWidth = decodedSource.width;
                sourceHeight = decodedSource.height;
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(decodedSource);
            }

            if (sourceWidth % (cellCount.x * sourcePixelsPerOutputPixel) != 0 || sourceHeight % (cellCount.y * sourcePixelsPerOutputPixel) != 0)
            {
                error = sourceWidth + " x " + sourceHeight + " does not divide into " + cellCount.x + " x " + cellCount.y
                    + " cells at 1/" + sourcePixelsPerOutputPixel + " size.";
                return null;
            }

            int outputWidth = sourceWidth / sourcePixelsPerOutputPixel;
            int outputHeight = sourceHeight / sourcePixelsPerOutputPixel;
            Color32[] outputPixels = new Color32[outputWidth * outputHeight];
            byte[] channelMask = new byte[sourcePixels.Length];
            for (int channelIndex = 0; channelIndex < ChannelCount; channelIndex++)
            {
                bool channelIsFlat = FillChannelMask(sourcePixels, channelIndex, sourceIsPackedMasks, channelMask);
                if (channelIsFlat)
                {
                    for (int pixelIndex = 0; pixelIndex < outputPixels.Length; pixelIndex++)
                    {
                        TexturePackMath.WriteChannel(ref outputPixels[pixelIndex], channelIndex, channelMask[0]);
                    }

                    continue;
                }

                byte[] distanceField = SignedDistanceFieldMath.BuildDistanceFieldChannel(
                    channelMask, sourceWidth, sourceHeight, cellCount, sourcePixelsPerOutputPixel);
                for (int pixelIndex = 0; pixelIndex < outputPixels.Length; pixelIndex++)
                {
                    TexturePackMath.WriteChannel(ref outputPixels[pixelIndex], channelIndex, distanceField[pixelIndex]);
                }
            }

            Texture2D outputTexture = new Texture2D(outputWidth, outputHeight, TextureFormat.RGBA32, false, true);
            try
            {
                outputTexture.SetPixels32(outputPixels);
                File.WriteAllBytes(outputPath, outputTexture.EncodeToPNG());
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(outputTexture);
            }

            AssetDatabase.ImportAsset(outputPath, ImportAssetOptions.ForceSynchronousImport);
            TextureImporter outputImporter = (TextureImporter)AssetImporter.GetAtPath(outputPath);
            TextureImporterSettings outputSettings = new TextureImporterSettings();
            outputImporter.ReadTextureSettings(outputSettings);
            outputSettings.textureShape = isGrid ? TextureImporterShape.Texture2DArray : TextureImporterShape.Texture2D;
            outputSettings.flipbookColumns = cellCount.x;
            outputSettings.flipbookRows = cellCount.y;
            outputSettings.sRGBTexture = false;
            outputSettings.alphaIsTransparency = false;
            outputSettings.mipmapEnabled = sourceSettings.mipmapEnabled;
            outputSettings.filterMode = FilterMode.Bilinear;
            outputSettings.wrapMode = TextureWrapMode.Clamp;
            outputSettings.npotScale = TextureImporterNPOTScale.None;
            outputImporter.SetTextureSettings(outputSettings);
            // A packed distance field breaks under block compression: the channels stop agreeing at the edge.
            outputImporter.textureCompression = TextureImporterCompression.Uncompressed;
            outputImporter.maxTextureSize = Mathf.Max(sourceImporter.maxTextureSize, Mathf.NextPowerOfTwo(Mathf.Max(outputWidth, outputHeight)));
            outputImporter.userData = BakedByMarkerPrefix + sourceGuid;
            outputImporter.SaveAndReimport();
            ToolkitTextureLabelUtility.SetMarkedAsTexture(AssetDatabase.LoadMainAssetAtPath(outputPath), true);

            error = null;
            return outputPath;
        }

        // One cell of the source as it is, and as it would draw after a bake at these settings, both previewSize square.
        // Nothing is written. The distance field is read back the way a shader reads it: smoothly, then cut at the edge.
        public static bool BuildComparePreview(
            string sourceAssetPath, int cellIndex, int sourcePixelsPerOutputPixel, bool sourceIsPackedMasks, int previewSize,
            out Texture2D originalCell, out Texture2D bakedCell, out Vector2Int bakedCellSize, out string error)
        {
            originalCell = null;
            bakedCell = null;
            bakedCellSize = Vector2Int.zero;
            TextureImporter sourceImporter = AssetImporter.GetAtPath(sourceAssetPath) as TextureImporter;
            if (sourceImporter == null || !File.Exists(sourceAssetPath))
            {
                error = "No image at " + sourceAssetPath + ".";
                return false;
            }

            TextureImporterSettings sourceSettings = new TextureImporterSettings();
            sourceImporter.ReadTextureSettings(sourceSettings);
            Vector2Int cellCount = sourceImporter.textureShape == TextureImporterShape.Texture2DArray
                ? new Vector2Int(Mathf.Max(1, sourceSettings.flipbookColumns), Mathf.Max(1, sourceSettings.flipbookRows))
                : Vector2Int.one;

            Texture2D decodedSource = new Texture2D(2, 2, TextureFormat.RGBA32, false, true);
            Color32[] sourcePixels;
            int sourceWidth;
            int sourceHeight;
            try
            {
                if (!decodedSource.LoadImage(File.ReadAllBytes(sourceAssetPath)))
                {
                    error = "Could not read " + sourceAssetPath + ".";
                    return false;
                }

                sourcePixels = decodedSource.GetPixels32();
                sourceWidth = decodedSource.width;
                sourceHeight = decodedSource.height;
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(decodedSource);
            }

            int cellWidth = sourceWidth / cellCount.x;
            int cellHeight = sourceHeight / cellCount.y;
            if (cellWidth % sourcePixelsPerOutputPixel != 0 || cellHeight % sourcePixelsPerOutputPixel != 0)
            {
                error = "A " + cellWidth + " x " + cellHeight + " cell does not divide by " + sourcePixelsPerOutputPixel + ".";
                return false;
            }

            // Cells count from the top row; pixels count from the bottom.
            int clampedCellIndex = Mathf.Clamp(cellIndex, 0, cellCount.x * cellCount.y - 1);
            int cellColumn = clampedCellIndex % cellCount.x;
            int cellRowFromBottom = cellCount.y - 1 - clampedCellIndex / cellCount.x;
            Color32[] cellPixels = new Color32[cellWidth * cellHeight];
            for (int rowIndex = 0; rowIndex < cellHeight; rowIndex++)
            {
                Array.Copy(
                    sourcePixels, (cellRowFromBottom * cellHeight + rowIndex) * sourceWidth + cellColumn * cellWidth,
                    cellPixels, rowIndex * cellWidth, cellWidth);
            }

            originalCell = new Texture2D(cellWidth, cellHeight, TextureFormat.RGBA32, false);
            originalCell.hideFlags = HideFlags.HideAndDontSave;
            originalCell.filterMode = FilterMode.Point;
            originalCell.SetPixels32(cellPixels);
            originalCell.Apply(false, false);

            int fieldWidth = cellWidth / sourcePixelsPerOutputPixel;
            int fieldHeight = cellHeight / sourcePixelsPerOutputPixel;
            bakedCellSize = new Vector2Int(fieldWidth, fieldHeight);
            byte[][] fieldByChannel = new byte[ChannelCount][];
            byte[] channelMask = new byte[cellPixels.Length];
            for (int channelIndex = 0; channelIndex < ChannelCount; channelIndex++)
            {
                bool channelIsFlat = FillChannelMask(cellPixels, channelIndex, sourceIsPackedMasks, channelMask);
                if (channelIsFlat)
                {
                    fieldByChannel[channelIndex] = new byte[fieldWidth * fieldHeight];
                    for (int fieldIndex = 0; fieldIndex < fieldByChannel[channelIndex].Length; fieldIndex++)
                    {
                        fieldByChannel[channelIndex][fieldIndex] = channelMask[0];
                    }

                    continue;
                }

                fieldByChannel[channelIndex] = SignedDistanceFieldMath.BuildDistanceFieldChannel(
                    channelMask, cellWidth, cellHeight, Vector2Int.one, sourcePixelsPerOutputPixel);
            }

            // One stored distance step spans SpreadInOutputTexels texels each side of the edge.
            float edgeSlope = 2f * SignedDistanceFieldMath.SpreadInOutputTexels * previewSize / fieldWidth;
            Color32[] previewPixels = new Color32[previewSize * previewSize];
            float[] coverageByChannel = new float[ChannelCount];
            for (int previewRow = 0; previewRow < previewSize; previewRow++)
            {
                float fieldRow = (previewRow + 0.5f) * fieldHeight / previewSize - 0.5f;
                for (int previewColumn = 0; previewColumn < previewSize; previewColumn++)
                {
                    float fieldColumn = (previewColumn + 0.5f) * fieldWidth / previewSize - 0.5f;
                    for (int channelIndex = 0; channelIndex < ChannelCount; channelIndex++)
                    {
                        float distance = SampleFieldSmoothly(fieldByChannel[channelIndex], fieldWidth, fieldHeight, fieldColumn, fieldRow);
                        coverageByChannel[channelIndex] = Mathf.Clamp01((distance - 0.5f) * edgeSlope + 0.5f);
                    }

                    previewPixels[previewRow * previewSize + previewColumn] = FlipbookLayerThumbnailCache.ColourFromCoverage(
                        coverageByChannel[0], coverageByChannel[1], coverageByChannel[2], coverageByChannel[AlphaChannelIndex],
                        FlipbookReadMode.DistanceFieldLayers);
                }
            }

            bakedCell = new Texture2D(previewSize, previewSize, TextureFormat.RGBA32, false);
            bakedCell.hideFlags = HideFlags.HideAndDontSave;
            bakedCell.filterMode = FilterMode.Bilinear;
            bakedCell.SetPixels32(previewPixels);
            bakedCell.Apply(false, false);
            error = null;
            return true;
        }

        private static float SampleFieldSmoothly(byte[] field, int fieldWidth, int fieldHeight, float column, float row)
        {
            int leftColumn = Mathf.Clamp(Mathf.FloorToInt(column), 0, fieldWidth - 1);
            int lowerRow = Mathf.Clamp(Mathf.FloorToInt(row), 0, fieldHeight - 1);
            int rightColumn = Mathf.Min(leftColumn + 1, fieldWidth - 1);
            int upperRow = Mathf.Min(lowerRow + 1, fieldHeight - 1);
            float columnBlend = Mathf.Clamp01(column - leftColumn);
            float rowBlend = Mathf.Clamp01(row - lowerRow);
            float lower = Mathf.Lerp(field[lowerRow * fieldWidth + leftColumn], field[lowerRow * fieldWidth + rightColumn], columnBlend);
            float upper = Mathf.Lerp(field[upperRow * fieldWidth + leftColumn], field[upperRow * fieldWidth + rightColumn], columnBlend);
            return Mathf.Lerp(lower, upper, rowBlend) / 255f;
        }

        // Gives a baked grid a flipbook that reads as a distance field, with the source flipbook's layout.
        public static FlipbookAsset ConfigureFlipbookForBakedGrid(string outputPath, FlipbookAsset sourceFlipbook)
        {
            Texture2DArray bakedArray = AssetDatabase.LoadAssetAtPath<Texture2DArray>(outputPath);
            FlipbookAsset bakedFlipbook = FlipbookAssetUtility.GetOrCreateFlipbookForArray(bakedArray);
            if (bakedFlipbook == null)
            {
                return null;
            }

            FlipbookAssetUtility.ReconcileFramesWithArrayDepth(bakedFlipbook);
            bakedFlipbook.layerSize = new Vector2Int(bakedArray.width, bakedArray.height);
            bakedFlipbook.readMode = FlipbookReadMode.DistanceFieldLayers;
            if (sourceFlipbook != null)
            {
                bakedFlipbook.drawingsPerLook = sourceFlipbook.drawingsPerLook;
                bakedFlipbook.statesPerLook = sourceFlipbook.statesPerLook;
                bakedFlipbook.drawingNames = new System.Collections.Generic.List<string>(sourceFlipbook.drawingNames);
            }

            EditorUtility.SetDirty(bakedFlipbook);
            AssetDatabase.SaveAssetIfDirty(bakedFlipbook);
            return bakedFlipbook;
        }

        // Colour counts only where the art is opaque, so stray colour under transparent pixels makes no shape.
        // Returns true when every pixel holds the same value; channelMask[0] is then that value.
        private static bool FillChannelMask(Color32[] sourcePixels, int channelIndex, bool sourceIsPackedMasks, byte[] channelMask)
        {
            bool isFlat = true;
            for (int pixelIndex = 0; pixelIndex < sourcePixels.Length; pixelIndex++)
            {
                Color32 sourcePixel = sourcePixels[pixelIndex];
                byte channelValue = TexturePackMath.ReadChannel(sourcePixel, channelIndex);
                if (channelIndex != AlphaChannelIndex)
                {
                    if (!sourceIsPackedMasks)
                    {
                        byte brightest = (byte)Mathf.Max(sourcePixel.r, Mathf.Max(sourcePixel.g, sourcePixel.b));
                        channelValue = channelIndex == 0 ? brightest : (byte)0;
                    }

                    channelValue = (byte)(channelValue * sourcePixel.a / 255);
                }

                channelMask[pixelIndex] = channelValue;
                isFlat &= channelValue == channelMask[0];
            }

            return isFlat;
        }
    }
}
