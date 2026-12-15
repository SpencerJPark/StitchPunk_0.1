// Copyright (c) 2026 Spencer Park. All rights reserved.

using System;
using System.Collections.Generic;
using UnityEngine;

namespace DotsAnimationToolkit.Editor
{
    public struct CutoutCutResolution
    {
        public CutoutCut cut;
        public int sliceIndex;
        public IReadOnlyList<Vector2> outlinePixels;
        // Every shape, shape 0 first; the part picker needs all of them, outlinePixels stays shape 0 for older callers.
        public IReadOnlyList<IReadOnlyList<Vector2>> shapeOutlinesPixels;
        public Vector2 pivotPixels;
        public Vector2Int frameSize;
    }

    public static class CutoutCutLookupApi
    {
        public static bool TrySplitAddress(string address, out string sliceName, out string cutName)
        {
            sliceName = string.Empty;
            cutName = string.Empty;
            if (string.IsNullOrEmpty(address))
            {
                return false;
            }
            int separatorPosition = address.IndexOf(CutoutCut.AddressSeparator);
            if (separatorPosition <= 0 || separatorPosition >= address.Length - 1)
            {
                return false;
            }
            sliceName = address.Substring(0, separatorPosition);
            cutName = address.Substring(separatorPosition + 1);
            return true;
        }

        public static bool TryResolve(CutoutAsset cutout, string address, out CutoutCutResolution resolution, out string failureReason)
        {
            if (cutout == null)
            {
                return Fail("No cutout.", out resolution, out failureReason);
            }
            string sliceName;
            string cutName;
            if (!TrySplitAddress(address, out sliceName, out cutName))
            {
                return Fail("'" + address + "' is not a slice/cut address.", out resolution, out failureReason);
            }
            return TryResolve(cutout, sliceName, cutName, out resolution, out failureReason);
        }

        public static bool TryResolve(CutoutAsset cutout, string sliceName, string cutName, out CutoutCutResolution resolution, out string failureReason)
        {
            if (cutout == null)
            {
                return Fail("No cutout.", out resolution, out failureReason);
            }
            string sourceName = cutout.flipbook == null ? cutout.name : cutout.flipbook.name;
            List<string> sliceNames = CutoutSliceNameResolver.ResolveSliceNames(cutout);
            int slicesWithName = CutoutSliceNameResolver.CountSlicesNamed(sliceNames, sliceName);
            if (slicesWithName == 0)
            {
                return Fail("Slice '" + sliceName + "' is not in " + sourceName + " any more.", out resolution, out failureReason);
            }
            if (slicesWithName > 1)
            {
                return Fail("Slice '" + sliceName + "' is on more than one layer of " + sourceName + ".", out resolution, out failureReason);
            }

            CutoutCut foundCut = null;
            int cutsWithName = 0;
            if (cutout.cuts != null)
            {
                foreach (CutoutCut candidateCut in cutout.cuts)
                {
                    if (candidateCut != null
                        && string.Equals(candidateCut.sliceName, sliceName, StringComparison.Ordinal)
                        && string.Equals(candidateCut.name, cutName, StringComparison.Ordinal))
                    {
                        foundCut = candidateCut;
                        cutsWithName++;
                    }
                }
            }
            if (cutsWithName == 0)
            {
                return Fail("Slice '" + sliceName + "' has no cut named '" + cutName + "'.", out resolution, out failureReason);
            }
            if (cutsWithName > 1)
            {
                return Fail("Slice '" + sliceName + "' has two cuts named '" + cutName + "'.", out resolution, out failureReason);
            }

            List<IReadOnlyList<Vector2>> shapeOutlines = new List<IReadOnlyList<Vector2>>();
            for (int shapeIndex = 0; shapeIndex < foundCut.ShapeCount; shapeIndex++)
            {
                shapeOutlines.Add(foundCut.OutlineOfShape(shapeIndex));
            }

            resolution = new CutoutCutResolution
            {
                cut = foundCut,
                sliceIndex = CutoutSliceNameResolver.FindSliceIndex(sliceNames, sliceName),
                outlinePixels = foundCut.outlinePixels,
                shapeOutlinesPixels = shapeOutlines,
                pivotPixels = foundCut.pivotPixels,
                frameSize = cutout.FrameSize
            };
            failureReason = string.Empty;
            return true;
        }

        public static List<string> ListAddresses(CutoutAsset cutout)
        {
            List<string> addresses = new List<string>();
            if (cutout == null || cutout.cuts == null)
            {
                return addresses;
            }
            List<string> sliceNames = CutoutSliceNameResolver.ResolveSliceNames(cutout);
            for (int layerIndex = 0; layerIndex < sliceNames.Count; layerIndex++)
            {
                if (CutoutSliceNameResolver.FindSliceIndex(sliceNames, sliceNames[layerIndex]) != layerIndex)
                {
                    continue;
                }
                foreach (CutoutCut cut in cutout.cuts)
                {
                    if (cut != null && string.Equals(cut.sliceName, sliceNames[layerIndex], StringComparison.Ordinal))
                    {
                        addresses.Add(cut.Address);
                    }
                }
            }
            return addresses;
        }

        private static bool Fail(string reason, out CutoutCutResolution resolution, out string failureReason)
        {
            resolution = default;
            resolution.sliceIndex = -1;
            failureReason = reason;
            return false;
        }
    }
}
