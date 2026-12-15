// Copyright (c) 2026 Spencer Park. All rights reserved.

using System;
using System.Collections.Generic;
using DotsAnimationToolkit.Authoring;

namespace DotsAnimationToolkit.Editor
{
    public static class CutoutSliceNameResolver
    {
        public const string GeneratedSliceNamePrefix = "Layer_";

        public static string GeneratedSliceName(int layerIndex)
        {
            return GeneratedSliceNamePrefix + layerIndex.ToString("00");
        }

        // A FlipbookAsset with no baked texture still has named frames, which EditMode tests rely on.
        public static int ResolveSliceCount(CutoutAsset cutout)
        {
            if (cutout == null)
            {
                return 0;
            }
            UnityEngine.Texture2DArray array = cutout.ResolveArray();
            if (array != null)
            {
                return array.depth;
            }
            FlipbookAsset flipbookAsset = cutout.flipbook as FlipbookAsset;
            if (flipbookAsset == null || flipbookAsset.frames == null)
            {
                return 0;
            }
            int highestLayerIndex = -1;
            foreach (FlipbookFrame frame in flipbookAsset.frames)
            {
                if (frame != null && frame.index > highestLayerIndex)
                {
                    highestLayerIndex = frame.index;
                }
            }
            return highestLayerIndex + 1;
        }

        public static List<string> ResolveSliceNames(CutoutAsset cutout)
        {
            int sliceCount = ResolveSliceCount(cutout);
            List<string> sliceNames = new List<string>(sliceCount);
            if (cutout == null)
            {
                return sliceNames;
            }
            FlipbookAsset flipbookAsset = cutout.flipbook as FlipbookAsset;
            for (int layerIndex = 0; layerIndex < sliceCount; layerIndex++)
            {
                string sliceName = null;
                if (flipbookAsset != null)
                {
                    FlipbookFrame frame = flipbookAsset.FindFrameByLayerIndex(layerIndex);
                    sliceName = frame == null ? null : frame.name;
                }
                else if (cutout.generatedSliceNames != null && layerIndex < cutout.generatedSliceNames.Count)
                {
                    sliceName = cutout.generatedSliceNames[layerIndex];
                }
                sliceNames.Add(string.IsNullOrWhiteSpace(sliceName) ? GeneratedSliceName(layerIndex) : sliceName);
            }
            return sliceNames;
        }

        // Append-only so a name once handed out never changes under existing cut addresses.
        public static bool EnsureGeneratedSliceNames(CutoutAsset cutout)
        {
            if (cutout == null || !(cutout.flipbook is UnityEngine.Texture2DArray))
            {
                return false;
            }
            int depth = cutout.ResolveArray().depth;
            if (cutout.generatedSliceNames == null)
            {
                cutout.generatedSliceNames = new List<string>();
            }
            bool addedAny = false;
            for (int layerIndex = cutout.generatedSliceNames.Count; layerIndex < depth; layerIndex++)
            {
                cutout.generatedSliceNames.Add(GeneratedSliceName(layerIndex));
                addedAny = true;
            }
            return addedAny;
        }

        public static int FindSliceIndex(IReadOnlyList<string> sliceNames, string sliceName)
        {
            if (sliceNames == null || CountSlicesNamed(sliceNames, sliceName) != 1)
            {
                return -1;
            }
            for (int layerIndex = 0; layerIndex < sliceNames.Count; layerIndex++)
            {
                if (string.Equals(sliceNames[layerIndex], sliceName, StringComparison.Ordinal))
                {
                    return layerIndex;
                }
            }
            return -1;
        }

        public static int CountSlicesNamed(IReadOnlyList<string> sliceNames, string sliceName)
        {
            if (sliceNames == null || sliceName == null)
            {
                return 0;
            }
            int matchCount = 0;
            foreach (string candidateName in sliceNames)
            {
                if (string.Equals(candidateName, sliceName, StringComparison.Ordinal))
                {
                    matchCount++;
                }
            }
            return matchCount;
        }
    }
}
