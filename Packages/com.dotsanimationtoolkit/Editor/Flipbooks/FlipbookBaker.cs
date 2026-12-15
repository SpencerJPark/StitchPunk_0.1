// Copyright (c) 2026 Spencer Park. All rights reserved.

using System.Collections.Generic;
using System.IO;
using DotsAnimationToolkit.Authoring;
using UnityEditor;
using UnityEngine;

namespace DotsAnimationToolkit.Editor
{
    /// <summary>Bakes a FlipbookAsset's frames, in list order, into one grid PNG imported as a Texture2DArray at its outputPath.</summary>
    public sealed class FlipbookBaker
    {
        public const string OutputFilePrefix = "T_";
        public const string OutputFileSuffix = "_Array.png";

        private static readonly string[] OverridablePlatformNames =
        {
            "Standalone", "iPhone", "Android", "WebGL", "Windows Store Apps", "PS4", "PS5",
            "XboxOne", "GameCoreXboxOne", "GameCoreScarlett", "Nintendo Switch", "tvOS", "VisionOS", "Server"
        };

        private sealed class DecodedSourcePixels
        {
            public Color32[] pixels;
            public long fileWriteTicks;
        }

        private readonly Dictionary<string, DecodedSourcePixels> sourceCache = new Dictionary<string, DecodedSourcePixels>();

        // "<folder>/CitizenHead.asset" -> "<folder>/T_CitizenHead_Array.png", the existing array naming convention.
        public static string DefaultOutputPathFor(string flipbookAssetPath)
        {
            string directory = Path.GetDirectoryName(flipbookAssetPath);
            string folder = string.IsNullOrEmpty(directory) ? "Assets" : directory.Replace('\\', '/');
            return folder + "/" + OutputFilePrefix + Path.GetFileNameWithoutExtension(flipbookAssetPath) + OutputFileSuffix;
        }

        // x = columns, y = rows: the squarest grid that holds every layer, filled row by row from the top.
        public static Vector2Int GridColumnsAndRows(int layerCount)
        {
            int safeLayerCount = Mathf.Max(1, layerCount);
            int columns = Mathf.CeilToInt(Mathf.Sqrt(safeLayerCount));
            int rows = Mathf.CeilToInt(safeLayerCount / (float)columns);
            return new Vector2Int(columns, rows);
        }

        // Bottom-up grid pixels (Texture2D order) with layer i in cell i, counted left to right from the top row.
        public static Color32[] PlaceLayersInGrid(IReadOnlyList<Color32[]> layerPixels, Vector2Int layerSize)
        {
            Vector2Int columnsAndRows = GridColumnsAndRows(layerPixels.Count);
            int columns = columnsAndRows.x;
            int rows = columnsAndRows.y;
            int gridWidth = columns * layerSize.x;
            Color32[] gridPixels = new Color32[gridWidth * rows * layerSize.y];

            for (int layerIndex = 0; layerIndex < layerPixels.Count; layerIndex++)
            {
                int column = layerIndex % columns;
                int row = layerIndex / columns;
                // Texture2D rows count from the bottom, so row r sits at y = (rows - 1 - r) * height.
                int cellOriginX = column * layerSize.x;
                int cellOriginY = (rows - 1 - row) * layerSize.y;
                Color32[] singleLayerPixels = layerPixels[layerIndex];
                for (int layerY = 0; layerY < layerSize.y; layerY++)
                {
                    System.Array.Copy(
                        singleLayerPixels, layerY * layerSize.x,
                        gridPixels, (cellOriginY + layerY) * gridWidth + cellOriginX,
                        layerSize.x);
                }
            }

            return gridPixels;
        }

        public static byte[] EncodeLayerGridPng(IReadOnlyList<Color32[]> layerPixels, Vector2Int layerSize)
        {
            Vector2Int columnsAndRows = GridColumnsAndRows(layerPixels.Count);
            Texture2D gridTexture = new Texture2D(
                columnsAndRows.x * layerSize.x, columnsAndRows.y * layerSize.y, TextureFormat.RGBA32, false, true);
            gridTexture.SetPixels32(PlaceLayersInGrid(layerPixels, layerSize));
            byte[] pngBytes = gridTexture.EncodeToPNG();
            Object.DestroyImmediate(gridTexture);
            return pngBytes;
        }

        public void ClearSourceCache()
        {
            sourceCache.Clear();
        }

        public bool Bake(FlipbookAsset flipbook, out string error)
        {
            error = string.Empty;

            if (flipbook == null || flipbook.frames == null || flipbook.frames.Count == 0)
            {
                error = "The flipbook has no frames.";
                return false;
            }

            List<string> incompleteFrameNames = new List<string>();
            for (int frameIndex = 0; frameIndex < flipbook.frames.Count; frameIndex++)
            {
                FlipbookFrame frame = flipbook.frames[frameIndex];
                if (frame == null)
                {
                    incompleteFrameNames.Add("(null frame at index " + frameIndex + ")");
                }
                else if (frame.source == null)
                {
                    incompleteFrameNames.Add(frame.name);
                }
            }
            if (incompleteFrameNames.Count > 0)
            {
                error = "These frames have no source texture: " + string.Join(", ", incompleteFrameNames);
                return false;
            }

            Vector2Int expectedSize = new Vector2Int(flipbook.frames[0].source.width, flipbook.frames[0].source.height);

            List<(string name, Vector2Int size)> frameSizes = new List<(string name, Vector2Int size)>(flipbook.frames.Count);
            for (int frameIndex = 0; frameIndex < flipbook.frames.Count; frameIndex++)
            {
                FlipbookFrame frame = flipbook.frames[frameIndex];
                frameSizes.Add((frame.name, new Vector2Int(frame.source.width, frame.source.height)));
            }

            List<string> mismatchedFrameNames = FlipbookValidation.FindSizeMismatches(frameSizes, expectedSize);
            if (mismatchedFrameNames.Count > 0)
            {
                error = "These frames are not " + expectedSize.x + "x" + expectedSize.y + ": " +
                        string.Join(", ", mismatchedFrameNames);
                return false;
            }

            string outputPath = flipbook.outputPath;
            if (string.IsNullOrEmpty(outputPath) || !outputPath.StartsWith("Assets/") || !outputPath.EndsWith(".png"))
            {
                error = "The output path must be under Assets/ and end with .png.";
                return false;
            }

            string outputFolder = Path.GetDirectoryName(outputPath)?.Replace('\\', '/');
            if (string.IsNullOrEmpty(outputFolder) || !AssetDatabase.IsValidFolder(outputFolder))
            {
                error = "The output folder \"" + outputFolder + "\" does not exist.";
                return false;
            }

            Color32[][] frameLayerPixels = new Color32[flipbook.frames.Count][];
            for (int frameIndex = 0; frameIndex < flipbook.frames.Count; frameIndex++)
            {
                Color32[] framePixels = GetFramePixels(flipbook.frames[frameIndex].source, expectedSize, out string pixelError);
                if (framePixels == null)
                {
                    error = pixelError;
                    return false;
                }
                frameLayerPixels[frameIndex] = framePixels;
            }

            Vector2Int columnsAndRows = GridColumnsAndRows(flipbook.frames.Count);
            int columns = columnsAndRows.x;
            int rows = columnsAndRows.y;
            byte[] pngBytes = EncodeLayerGridPng(frameLayerPixels, expectedSize);

            Object existingMainAsset = AssetDatabase.LoadMainAssetAtPath(outputPath);
            if (existingMainAsset != null && !(AssetImporter.GetAtPath(outputPath) is TextureImporter))
            {
                error = "\"" + outputPath + "\" already holds a " + existingMainAsset.GetType().Name + ", not a texture.";
                return false;
            }

            // Re-bakes rewrite the same PNG, so the GUID never changes.
            File.WriteAllBytes(Path.GetFullPath(outputPath), pngBytes);
            AssetDatabase.ImportAsset(outputPath, ImportAssetOptions.ForceSynchronousImport);

            TextureImporter outputImporter = AssetImporter.GetAtPath(outputPath) as TextureImporter;
            if (outputImporter == null)
            {
                error = "\"" + outputPath + "\" did not import as a texture.";
                return false;
            }

            if (!ApplyImportSettings(outputImporter, flipbook, rows, columns, out string importSettingsError))
            {
                error = importSettingsError;
                return false;
            }

            outputImporter.SaveAndReimport();

            Texture2DArray importedArray = AssetDatabase.LoadAssetAtPath<Texture2DArray>(outputPath);
            if (importedArray == null)
            {
                error = "\"" + outputPath + "\" did not import as a Texture2DArray.";
                return false;
            }

            flipbook.texture = importedArray;
            flipbook.layerSize = expectedSize;
            for (int frameIndex = 0; frameIndex < flipbook.frames.Count; frameIndex++)
            {
                flipbook.frames[frameIndex].index = frameIndex;
            }

            return true;
        }

        private static bool ApplyImportSettings(
            TextureImporter outputImporter, FlipbookAsset flipbook, int rows, int columns, out string error)
        {
            error = string.Empty;

            if (flipbook.importSettingsSource != null)
            {
                string referencePath = AssetDatabase.GetAssetPath(flipbook.importSettingsSource);
                TextureImporter referenceImporter = AssetImporter.GetAtPath(referencePath) as TextureImporter;
                if (referenceImporter == null)
                {
                    error = "\"" + flipbook.importSettingsSource.name +
                            "\" is not an imported texture; pick an array made from a PNG or clear Match import settings of.";
                    return false;
                }

                TextureImporterSettings importSettings = new TextureImporterSettings();
                referenceImporter.ReadTextureSettings(importSettings);
                importSettings.textureShape = TextureImporterShape.Texture2DArray;
                importSettings.flipbookRows = rows;
                importSettings.flipbookColumns = columns;
                outputImporter.SetTextureSettings(importSettings);

                outputImporter.maxTextureSize = referenceImporter.maxTextureSize;
                outputImporter.textureCompression = referenceImporter.textureCompression;
                outputImporter.crunchedCompression = referenceImporter.crunchedCompression;
                outputImporter.compressionQuality = referenceImporter.compressionQuality;

                for (int platformIndex = 0; platformIndex < OverridablePlatformNames.Length; platformIndex++)
                {
                    string platformName = OverridablePlatformNames[platformIndex];
                    TextureImporterPlatformSettings referencePlatform = referenceImporter.GetPlatformTextureSettings(platformName);
                    if (referencePlatform.overridden)
                    {
                        outputImporter.SetPlatformTextureSettings(referencePlatform);
                    }
                    else
                    {
                        outputImporter.ClearPlatformTextureSettings(platformName);
                    }
                }

                return true;
            }

            TextureImporterSettings defaultSettings = new TextureImporterSettings();
            outputImporter.ReadTextureSettings(defaultSettings);
            defaultSettings.textureType = TextureImporterType.Default;
            defaultSettings.textureShape = TextureImporterShape.Texture2DArray;
            defaultSettings.flipbookRows = rows;
            defaultSettings.flipbookColumns = columns;
            defaultSettings.filterMode = flipbook.filterMode;
            defaultSettings.wrapMode = flipbook.wrapMode;
            defaultSettings.mipmapEnabled = flipbook.generateMips;
            defaultSettings.sRGBTexture = !flipbook.linear;
            defaultSettings.aniso = 1;
            defaultSettings.alphaIsTransparency = false;
            defaultSettings.readable = false;
            outputImporter.SetTextureSettings(defaultSettings);

            outputImporter.maxTextureSize = 2048;
            outputImporter.textureCompression = TextureImporterCompression.Compressed;
            outputImporter.crunchedCompression = false;
            outputImporter.compressionQuality = 50;

            return true;
        }

        private Color32[] GetFramePixels(Texture2D source, Vector2Int expectedSize, out string error)
        {
            error = string.Empty;

            if (source.isReadable)
            {
                return source.GetPixels32();
            }

            string assetPath = AssetDatabase.GetAssetPath(source);
            DecodedSourcePixels decodedSource = DecodeSource(assetPath, expectedSize);
            if (decodedSource == null)
            {
                error = "Could not read pixels from \"" + assetPath + "\" for frame source \"" + source.name + "\".";
                return null;
            }

            return decodedSource.pixels;
        }

        private DecodedSourcePixels DecodeSource(string assetPath, Vector2Int expectedSize)
        {
            string absolutePath = Path.GetFullPath(assetPath);
            long fileWriteTicks = File.Exists(absolutePath) ? File.GetLastWriteTimeUtc(absolutePath).Ticks : 0L;

            if (sourceCache.TryGetValue(assetPath, out DecodedSourcePixels cachedSource) && cachedSource.fileWriteTicks == fileWriteTicks)
            {
                return cachedSource;
            }

            DecodedSourcePixels decodedSource = DecodeByteExact(absolutePath, expectedSize) ?? DecodeViaBlit(assetPath, expectedSize);
            if (decodedSource == null)
            {
                return null;
            }

            decodedSource.fileWriteTicks = fileWriteTicks;
            sourceCache[assetPath] = decodedSource;
            return decodedSource;
        }

        // Reads the file straight off disk. Byte-exact and immune to import settings, but only
        // trusted when the decode lands on the expected size — otherwise the blit fallback takes over.
        private DecodedSourcePixels DecodeByteExact(string absolutePath, Vector2Int expectedSize)
        {
            if (!File.Exists(absolutePath))
            {
                return null;
            }

            string extension = Path.GetExtension(absolutePath).ToLowerInvariant();
            if (extension != ".png" && extension != ".jpg" && extension != ".jpeg")
            {
                return null;
            }

            byte[] fileBytes = File.ReadAllBytes(absolutePath);
            Texture2D decodeTarget = new Texture2D(2, 2, TextureFormat.RGBA32, false, true);
            if (!decodeTarget.LoadImage(fileBytes))
            {
                Object.DestroyImmediate(decodeTarget);
                return null;
            }

            if (decodeTarget.width != expectedSize.x || decodeTarget.height != expectedSize.y)
            {
                Object.DestroyImmediate(decodeTarget);
                return null;
            }

            DecodedSourcePixels decodedSource = new DecodedSourcePixels { pixels = decodeTarget.GetPixels32() };
            Object.DestroyImmediate(decodeTarget);
            return decodedSource;
        }

        // Fallback for formats LoadImage cannot decode. Blits the imported texture through a linear
        // RenderTexture sized to the expected frame size, resolving any decode-size mismatch.
        private DecodedSourcePixels DecodeViaBlit(string assetPath, Vector2Int expectedSize)
        {
            Texture2D importedTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
            if (importedTexture == null)
            {
                return null;
            }

            RenderTexture blitTarget = RenderTexture.GetTemporary(
                expectedSize.x, expectedSize.y, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);

            RenderTexture previousActive = RenderTexture.active;
            Graphics.Blit(importedTexture, blitTarget);
            RenderTexture.active = blitTarget;

            Texture2D readbackTexture = new Texture2D(expectedSize.x, expectedSize.y, TextureFormat.RGBA32, false, true);
            readbackTexture.ReadPixels(new Rect(0f, 0f, expectedSize.x, expectedSize.y), 0, 0);
            readbackTexture.Apply();

            RenderTexture.active = previousActive;
            RenderTexture.ReleaseTemporary(blitTarget);

            DecodedSourcePixels decodedSource = new DecodedSourcePixels { pixels = readbackTexture.GetPixels32() };
            Object.DestroyImmediate(readbackTexture);
            return decodedSource;
        }
    }
}
