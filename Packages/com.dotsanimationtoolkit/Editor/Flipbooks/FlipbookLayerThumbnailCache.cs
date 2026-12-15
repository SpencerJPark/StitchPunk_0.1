// Copyright (c) 2026 Spencer Park. All rights reserved.

using System;
using System.Collections.Generic;
using DotsAnimationToolkit.Authoring;
using UnityEngine;
using UnityEngine.Experimental.Rendering;

namespace DotsAnimationToolkit.Editor
{
    /// <summary>Per-layer Texture2D thumbnails of Texture2DArrays, copied on the GPU so unreadable compressed arrays still preview.</summary>
    public sealed class FlipbookLayerThumbnailCache : IDisposable
    {
        private const float DistanceFieldEdgeSlope = 8f;
        private const float ExtraLayerStrength = 0.6f;
        private static readonly Color BaseFillColour = new Color(0.86f, 0.84f, 0.8f, 1f);
        private static readonly Color SecondLayerColour = new Color(0.75f, 0.2f, 0.2f, 1f);
        private static readonly Color ThirdLayerColour = new Color(0.2f, 0.4f, 0.8f, 1f);

        private readonly Dictionary<Texture2DArray, Texture2D[]> layerThumbnailsByArray = new Dictionary<Texture2DArray, Texture2D[]>();
        private readonly Dictionary<Texture2DArray, Texture2D[]> resolvedThumbnailsByArray = new Dictionary<Texture2DArray, Texture2D[]>();
        private readonly Dictionary<Texture2DArray, FlipbookReadMode> resolvedModeByArray = new Dictionary<Texture2DArray, FlipbookReadMode>();

        // A distance-field layer drawn as the shape it holds, in stand-in colours; a colour layer as it is.
        public Texture2D GetLayerThumbnail(Texture2DArray array, int layerIndex, FlipbookReadMode readMode)
        {
            Texture2D rawThumbnail = GetLayerThumbnail(array, layerIndex);
            if (rawThumbnail == null || readMode == FlipbookReadMode.Colour || readMode == FlipbookReadMode.Data)
            {
                return rawThumbnail;
            }

            bool hasSlots = resolvedThumbnailsByArray.TryGetValue(array, out Texture2D[] resolvedThumbnails);
            if (!hasSlots || resolvedThumbnails.Length != array.depth || resolvedModeByArray[array] != readMode)
            {
                if (resolvedThumbnails != null)
                {
                    DestroyThumbnails(resolvedThumbnails);
                }

                resolvedThumbnails = new Texture2D[array.depth];
                resolvedThumbnailsByArray[array] = resolvedThumbnails;
                resolvedModeByArray[array] = readMode;
            }

            if (resolvedThumbnails[layerIndex] == null)
            {
                resolvedThumbnails[layerIndex] = ResolveDistanceField(rawThumbnail, readMode);
            }

            return resolvedThumbnails[layerIndex];
        }

        private static Texture2D ResolveDistanceField(Texture2D rawLayer, FlipbookReadMode readMode)
        {
            // The render texture matches the layer's colour space so the stored distances come back unchanged.
            RenderTextureReadWrite readWrite = GraphicsFormatUtility.IsSRGBFormat(rawLayer.graphicsFormat)
                ? RenderTextureReadWrite.sRGB
                : RenderTextureReadWrite.Linear;
            RenderTexture readBack = RenderTexture.GetTemporary(rawLayer.width, rawLayer.height, 0, RenderTextureFormat.ARGB32, readWrite);
            RenderTexture previousActive = RenderTexture.active;
            Graphics.Blit(rawLayer, readBack);
            RenderTexture.active = readBack;
            Texture2D resolved = new Texture2D(rawLayer.width, rawLayer.height, TextureFormat.RGBA32, false);
            resolved.hideFlags = HideFlags.HideAndDontSave;
            resolved.filterMode = FilterMode.Bilinear;
            resolved.ReadPixels(new Rect(0f, 0f, rawLayer.width, rawLayer.height), 0, 0);
            RenderTexture.active = previousActive;
            RenderTexture.ReleaseTemporary(readBack);

            Color32[] pixels = resolved.GetPixels32();
            for (int pixelIndex = 0; pixelIndex < pixels.Length; pixelIndex++)
            {
                Color32 distances = pixels[pixelIndex];
                pixels[pixelIndex] = ColourFromCoverage(
                    SharpenDistance(distances.r), SharpenDistance(distances.g), SharpenDistance(distances.b), SharpenDistance(distances.a), readMode);
            }

            resolved.SetPixels32(pixels);
            resolved.Apply(false, false);
            return resolved;
        }

        // The stand-in colours every distance-field preview uses. Each input is how much of the pixel a channel's shape covers.
        public static Color ColourFromCoverage(float baseFill, float secondLayer, float thirdLayer, float outlineShape, FlipbookReadMode readMode)
        {
            Color colour = BaseFillColour * baseFill;
            if (readMode == FlipbookReadMode.DistanceFieldLayers)
            {
                colour = Color.Lerp(colour, SecondLayerColour, secondLayer * ExtraLayerStrength);
                colour = Color.Lerp(colour, ThirdLayerColour, thirdLayer * ExtraLayerStrength);
            }

            colour.a = outlineShape;
            return colour;
        }

        private static float SharpenDistance(byte storedDistance)
        {
            return Mathf.Clamp01((storedDistance / 255f - 0.5f) * DistanceFieldEdgeSlope + 0.5f);
        }

        // Null for a null array or an out-of-range layer. The texture is owned by the cache: never destroy it yourself.
        public Texture2D GetLayerThumbnail(Texture2DArray array, int layerIndex)
        {
            if (array == null || layerIndex < 0 || layerIndex >= array.depth)
            {
                return null;
            }

            if (!layerThumbnailsByArray.TryGetValue(array, out Texture2D[] layerThumbnails) || layerThumbnails.Length != array.depth)
            {
                // A reimport can change the depth of the same array object; rebuild its slots from scratch.
                if (layerThumbnails != null)
                {
                    DestroyThumbnails(layerThumbnails);
                }

                layerThumbnails = new Texture2D[array.depth];
                layerThumbnailsByArray[array] = layerThumbnails;
            }

            Texture2D layerThumbnail = layerThumbnails[layerIndex];
            if (layerThumbnail == null)
            {
                layerThumbnail = new Texture2D(array.width, array.height, array.graphicsFormat, TextureCreationFlags.None);
                layerThumbnail.hideFlags = HideFlags.HideAndDontSave;
                layerThumbnail.filterMode = array.filterMode;
                Graphics.CopyTexture(array, layerIndex, 0, layerThumbnail, 0, 0);
                layerThumbnails[layerIndex] = layerThumbnail;
            }

            return layerThumbnail;
        }

        public void Clear()
        {
            foreach (Texture2D[] layerThumbnails in layerThumbnailsByArray.Values)
            {
                DestroyThumbnails(layerThumbnails);
            }

            layerThumbnailsByArray.Clear();
            foreach (Texture2D[] resolvedThumbnails in resolvedThumbnailsByArray.Values)
            {
                DestroyThumbnails(resolvedThumbnails);
            }

            resolvedThumbnailsByArray.Clear();
            resolvedModeByArray.Clear();
        }

        public void Dispose()
        {
            Clear();
        }

        private static void DestroyThumbnails(Texture2D[] layerThumbnails)
        {
            for (int layerIndex = 0; layerIndex < layerThumbnails.Length; layerIndex++)
            {
                if (layerThumbnails[layerIndex] != null)
                {
                    UnityEngine.Object.DestroyImmediate(layerThumbnails[layerIndex]);
                }
            }
        }
    }
}
