// Copyright (c) 2026 Spencer Park. All rights reserved.

using System.Collections.Generic;
using UnityEngine;

namespace DotsAnimationToolkit.Editor
{
    public struct CutoutSliceIslandSettings
    {
        public int joinDistancePixels;
        public float alphaThreshold;
        public int minimumOpaquePixels;
        public int vertexBudget;
        public float paddingPixels;
        public CutoutCutKind kind;

        // Same join distance and alpha threshold as the sheet batch, so a slice cuts like a sheet does.
        public static CutoutSliceIslandSettings Default => new CutoutSliceIslandSettings
        {
            joinDistancePixels = CutoutSheetBatchSettings.Default.joinDistancePixels,
            alphaThreshold = CutoutSheetBatchSettings.Default.alphaThreshold,
            minimumOpaquePixels = 16,
            vertexBudget = CutoutSheetBatchSettings.Default.fitVertexBudget,
            paddingPixels = CutoutSheetBatchSettings.Default.fitPaddingPixels,
            kind = CutoutCutKind.Outline
        };
    }

    public static class CutoutSliceIslandBuilder
    {
        public static List<CutoutCut> BuildCutsForSlice(bool[] sliceMask, Vector2Int frameSize, string sliceName, CutoutSliceIslandSettings settings)
        {
            List<CutoutCut> cuts = new List<CutoutCut>();
            List<CutoutIsland> islands = CutoutIslandFinder.FindIslands(
                sliceMask, frameSize, settings.joinDistancePixels, settings.minimumOpaquePixels);
            for (int islandIndex = 0; islandIndex < islands.Count; islandIndex++)
            {
                RectInt bounds = islands[islandIndex].boundsPixels;
                bool[] isolatedMask = IsolateLargestIslandInBounds(sliceMask, frameSize, bounds, settings.joinDistancePixels);
                List<Vector2> outline = TraceOutline(isolatedMask, frameSize, bounds, settings.kind, settings.vertexBudget, settings.paddingPixels);
                if (!CutoutCutEditing.HasValidPointOrder(outline))
                {
                    continue;
                }
                cuts.Add(new CutoutCut
                {
                    stableId = CutoutCut.NewStableId(),
                    name = sliceName + "_" + (islandIndex + 1),
                    sliceName = sliceName,
                    kind = settings.kind,
                    outlinePixels = outline,
                    pivotPixels = new Vector2(bounds.center.x, bounds.yMin),
                    vertexBudget = settings.vertexBudget,
                    isFoundByIslandFinder = true
                });
            }
            return cuts;
        }

        public static int ReplaceFoundCutsOfSlice(List<CutoutCut> allCuts, string sliceName, IReadOnlyList<CutoutCut> newCuts)
        {
            int removedCount = allCuts.RemoveAll(cut => cut.isFoundByIslandFinder && string.Equals(cut.sliceName, sliceName, System.StringComparison.Ordinal));
            for (int newIndex = 0; newIndex < newCuts.Count; newIndex++)
            {
                CutoutCut newCut = newCuts[newIndex];
                newCut.name = CutoutCutEditing.MakeUniqueCutName(allCuts, sliceName, newCut.name, null);
                allCuts.Add(newCut);
            }
            return removedCount;
        }

        public static bool TryRetraceCut(CutoutCut cut, bool[] sliceMask, Vector2Int frameSize, float paddingPixels, out string failureReason)
        {
            int shapeCount = cut.ShapeCount;
            List<List<Vector2>> retracedOutlines = new List<List<Vector2>>();
            for (int shapeIndex = 0; shapeIndex < shapeCount; shapeIndex++)
            {
                string shapeLabel = shapeCount == 1 ? "this cut" : "Shape " + (shapeIndex + 1);
                bool[] restrictedMask = RestrictMaskToPolygon(sliceMask, frameSize, cut.OutlineOfShape(shapeIndex), out RectInt artBounds);
                if (artBounds.width <= 0)
                {
                    failureReason = shapeCount == 1 ? "There is no art inside this cut." : shapeLabel + " has no art inside it.";
                    return false;
                }
                List<Vector2> outline = TraceOutline(restrictedMask, frameSize, artBounds, cut.kind, Mathf.Max(3, cut.vertexBudget), paddingPixels);
                if (!CutoutCutEditing.HasValidPointOrder(outline))
                {
                    failureReason = shapeCount == 1
                        ? "The art inside this cut did not trace to a valid outline."
                        : "The art inside " + shapeLabel + " did not trace to a valid outline.";
                    return false;
                }
                retracedOutlines.Add(outline);
            }
            for (int shapeIndex = 0; shapeIndex < shapeCount; shapeIndex++)
            {
                if (shapeIndex == 0)
                {
                    cut.outlinePixels = retracedOutlines[0];
                }
                else
                {
                    cut.extraShapes[shapeIndex - 1].outlinePixels = retracedOutlines[shapeIndex];
                }
                cut.InnerEdgesOfShape(shapeIndex).Clear();
            }
            failureReason = string.Empty;
            return true;
        }

        public static List<Vector2> TraceOutline(bool[] mask, Vector2Int frameSize, RectInt artBounds, CutoutCutKind kind, int vertexBudget, float paddingPixels)
        {
            int grow = Mathf.CeilToInt(paddingPixels) + 1;
            int minX = Mathf.Max(0, artBounds.xMin - grow);
            int minY = Mathf.Max(0, artBounds.yMin - grow);
            int maxX = Mathf.Min(frameSize.x, artBounds.xMax + grow);
            int maxY = Mathf.Min(frameSize.y, artBounds.yMax + grow);
            RectInt crop = new RectInt(minX, minY, Mathf.Max(0, maxX - minX), Mathf.Max(0, maxY - minY));
            bool[] croppedMask = CutoutIslandFinder.CropMask(mask, frameSize, crop);
            bool hasArt = false;
            for (int pixelIndex = 0; pixelIndex < croppedMask.Length && !hasArt; pixelIndex++)
            {
                hasArt = croppedMask[pixelIndex];
            }
            if (!hasArt)
            {
                return new List<Vector2>();
            }

            List<Vector2> outline = kind == CutoutCutKind.Hull
                ? CutoutAlphaTracer.FitOutline(croppedMask, crop.size, vertexBudget, paddingPixels)
                : CutoutAlphaTracer.FitTracedOutline(croppedMask, crop.size, vertexBudget, paddingPixels);
            Vector2 offset = new Vector2(crop.x, crop.y);
            for (int pointIndex = 0; pointIndex < outline.Count; pointIndex++)
            {
                outline[pointIndex] += offset;
            }
            if (outline.Count >= 3 && PolygonTriangulator.SignedArea(outline) < 0f)
            {
                outline.Reverse();
            }
            return outline;
        }

        // A neighbour's pixels inside the bounds are dropped, as the sheet batch does.
        internal static bool[] IsolateLargestIslandInBounds(bool[] mask, Vector2Int frameSize, RectInt bounds, int joinDistancePixels)
        {
            bool[] isolatedCrop = CutoutIslandFinder.KeepLargestIsland(
                CutoutIslandFinder.CropMask(mask, frameSize, bounds), bounds.size, joinDistancePixels);
            bool[] isolatedFrameMask = new bool[frameSize.x * frameSize.y];
            for (int rowIndex = 0; rowIndex < bounds.height; rowIndex++)
            {
                for (int columnIndex = 0; columnIndex < bounds.width; columnIndex++)
                {
                    if (isolatedCrop[rowIndex * bounds.width + columnIndex])
                    {
                        isolatedFrameMask[(bounds.y + rowIndex) * frameSize.x + bounds.x + columnIndex] = true;
                    }
                }
            }
            return isolatedFrameMask;
        }

        // artBounds.width is 0 when no set pixel lies inside the polygon.
        internal static bool[] RestrictMaskToPolygon(bool[] sliceMask, Vector2Int frameSize, IReadOnlyList<Vector2> polygon, out RectInt artBounds)
        {
            bool[] restrictedMask = new bool[frameSize.x * frameSize.y];
            artBounds = new RectInt(0, 0, 0, 0);
            if (polygon.Count < 3 || sliceMask == null || sliceMask.Length < restrictedMask.Length)
            {
                return restrictedMask;
            }
            Rect polygonRect = CutoutCutEditing.BoundsOfPoints(polygon);
            int startX = Mathf.Max(0, Mathf.FloorToInt(polygonRect.xMin));
            int startY = Mathf.Max(0, Mathf.FloorToInt(polygonRect.yMin));
            int endX = Mathf.Min(frameSize.x - 1, Mathf.CeilToInt(polygonRect.xMax));
            int endY = Mathf.Min(frameSize.y - 1, Mathf.CeilToInt(polygonRect.yMax));
            int minX = int.MaxValue;
            int minY = int.MaxValue;
            int maxX = int.MinValue;
            int maxY = int.MinValue;
            for (int pixelY = startY; pixelY <= endY; pixelY++)
            {
                for (int pixelX = startX; pixelX <= endX; pixelX++)
                {
                    int pixelIndex = pixelY * frameSize.x + pixelX;
                    if (!sliceMask[pixelIndex] || !CutoutAlphaTracer.ContainsPoint(polygon, new Vector2(pixelX + 0.5f, pixelY + 0.5f)))
                    {
                        continue;
                    }
                    restrictedMask[pixelIndex] = true;
                    minX = Mathf.Min(minX, pixelX);
                    minY = Mathf.Min(minY, pixelY);
                    maxX = Mathf.Max(maxX, pixelX);
                    maxY = Mathf.Max(maxY, pixelY);
                }
            }
            if (minX != int.MaxValue)
            {
                artBounds = new RectInt(minX, minY, maxX - minX + 1, maxY - minY + 1);
            }
            return restrictedMask;
        }
    }
}
