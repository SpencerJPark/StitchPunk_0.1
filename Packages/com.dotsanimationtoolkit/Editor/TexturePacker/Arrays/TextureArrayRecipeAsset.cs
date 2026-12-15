// Copyright (c) 2026 Spencer Park. All rights reserved.

using System;
using System.Collections.Generic;
using DotsAnimationToolkit.Authoring;
using UnityEditor;
using UnityEngine;

namespace DotsAnimationToolkit.Editor
{
    /// <summary>One layer of an array recipe: its own four packed channels and the canvas layout that edits them.</summary>
    [Serializable]
    public sealed class TextureArraySliceRecipe
    {
        // Never changes once made, so a rename or reorder can still find the slice's cached thumbnail and selection.
        public string stableId = string.Empty;

        public string name = string.Empty;

        [Tooltip("R, G, B, A for this slice. Always length 4.")]
        public PackChannel[] channels = TexturePackRecipeAsset.CreateDefaultChannels();

        public List<SourceNodeLayout> sourceLayouts = new List<SourceNodeLayout>();

        public Vector2 outputNodePosition = new Vector2(600f, 200f);

        public static TextureArraySliceRecipe Create(string sliceName)
        {
            return new TextureArraySliceRecipe
            {
                stableId = Guid.NewGuid().ToString("N"),
                name = sliceName ?? string.Empty,
            };
        }

        // Straight RGBA: each output channel reads the same channel of one image.
        public static TextureArraySliceRecipe CreateWiredStraightThrough(string sliceName, string sourceTextureGuid)
        {
            TextureArraySliceRecipe slice = Create(sliceName);
            for (int channelIndex = 0; channelIndex < PackChannelIndex.Count; channelIndex++)
            {
                slice.channels[channelIndex] = new PackChannel
                {
                    sourceTextureGuid = sourceTextureGuid,
                    sourceChannel = channelIndex,
                    invert = false,
                    defaultValue = channelIndex == PackChannelIndex.Alpha ? 1f : 0f
                };
            }

            slice.sourceLayouts.Add(new SourceNodeLayout { sourceTextureGuid = sourceTextureGuid, position = new Vector2(120f, 120f) });
            return slice;
        }

        // A copy with a fresh stableId; the caller gives it a unique name.
        public TextureArraySliceRecipe Duplicate(string duplicateName)
        {
            TextureArraySliceRecipe duplicate = Create(duplicateName);
            duplicate.channels = (PackChannel[])channels.Clone();
            duplicate.sourceLayouts = new List<SourceNodeLayout>(sourceLayouts);
            duplicate.outputNodePosition = outputNodePosition;
            return duplicate;
        }

        public bool HasAnySource
        {
            get
            {
                if (sourceLayouts != null && sourceLayouts.Count > 0)
                {
                    return true;
                }

                for (int channelIndex = 0; channelIndex < channels.Length; channelIndex++)
                {
                    if (channels[channelIndex].IsWired)
                    {
                        return true;
                    }
                }

                return false;
            }
        }
    }

    /// <summary>A saved texture array: array-wide settings plus an ordered list of channel-packed slices, baked into one Texture2DArray and its flipbook.</summary>
    [CreateAssetMenu(fileName = "NewTextureArrayRecipe", menuName = "DOTS Animation Toolkit/Texture Array Recipe", order = 43)]
    public sealed class TextureArrayRecipeAsset : ScriptableObject
    {
        [Tooltip("Pixel size of every slice. Sources of other sizes are bilinearly resampled to it.")]
        public Vector2Int resolution = new Vector2Int(512, 512);

        [Tooltip("What the channels mean. Written to the flipbook's read mode; also picks the colour space and compression defaults.")]
        // Arrays are distance fields by default (owner 2026-12-15); the field defaults below match this profile.
        public FlipbookReadMode profile = FlipbookReadMode.DistanceFieldLayers;

        [Tooltip("Off = sRGB colour art. On = linear data, which distance fields and packed data need.")]
        public bool linear = true;

        public TextureImporterCompression compression = TextureImporterCompression.Uncompressed;

        public bool generateMips = true;

        public FilterMode filterMode = FilterMode.Bilinear;

        public TextureWrapMode wrapMode = TextureWrapMode.Clamp;

        [Tooltip("1, 2 or 4: how much larger the composed masks are than the baked distance field. Distance-field profiles only.")]
        public int sourcePixelsPerOutputPixel = 2;

        [Tooltip("Project-relative path of the grid PNG. Re-baking overwrites it in place, preserving the GUID.")]
        public string outputAssetPath = string.Empty;

        public List<TextureArraySliceRecipe> slices = new List<TextureArraySliceRecipe>();

        public static bool ProfileBakesDistanceField(FlipbookReadMode readMode)
        {
            return readMode == FlipbookReadMode.DistanceFieldLayers || readMode == FlipbookReadMode.DistanceFieldTwoShapes;
        }

        public static bool ProfileDefaultsToLinear(FlipbookReadMode readMode)
        {
            return readMode != FlipbookReadMode.Colour;
        }

        // Block compression breaks packed channels, so only colour art is compressed by default.
        public static TextureImporterCompression ProfileDefaultCompression(FlipbookReadMode readMode)
        {
            return readMode == FlipbookReadMode.Colour
                ? TextureImporterCompression.Compressed
                : TextureImporterCompression.Uncompressed;
        }

        public bool BakesDistanceField => ProfileBakesDistanceField(profile);

        // Called when the owner picks a profile; the fields stay editable afterwards.
        public void ApplyProfileDefaults()
        {
            linear = ProfileDefaultsToLinear(profile);
            compression = ProfileDefaultCompression(profile);
        }

        public int IndexOfSlice(string stableId)
        {
            for (int slicePosition = 0; slicePosition < slices.Count; slicePosition++)
            {
                if (slices[slicePosition] != null && slices[slicePosition].stableId == stableId)
                {
                    return slicePosition;
                }
            }

            return -1;
        }

        public bool HasAnySource
        {
            get
            {
                for (int slicePosition = 0; slicePosition < slices.Count; slicePosition++)
                {
                    if (slices[slicePosition] != null && slices[slicePosition].HasAnySource)
                    {
                        return true;
                    }
                }

                return false;
            }
        }

        private void OnValidate()
        {
            resolution.x = Mathf.Max(1, resolution.x);
            resolution.y = Mathf.Max(1, resolution.y);
            sourcePixelsPerOutputPixel = sourcePixelsPerOutputPixel >= 4 ? 4 : sourcePixelsPerOutputPixel >= 2 ? 2 : 1;

            if (slices == null)
            {
                slices = new List<TextureArraySliceRecipe>();
            }

            for (int slicePosition = 0; slicePosition < slices.Count; slicePosition++)
            {
                TextureArraySliceRecipe slice = slices[slicePosition];
                if (slice == null)
                {
                    continue;
                }

                if (slice.channels == null || slice.channels.Length != PackChannelIndex.Count)
                {
                    slice.channels = TexturePackRecipeAsset.CreateDefaultChannels();
                }

                if (string.IsNullOrEmpty(slice.stableId))
                {
                    slice.stableId = Guid.NewGuid().ToString("N");
                }
            }
        }
    }
}
