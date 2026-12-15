// Copyright (c) 2026 Spencer Park. All rights reserved.

using System;
using System.Collections.Generic;
using UnityEngine;

namespace DotsAnimationToolkit.Editor
{
    public static class CutoutCutEditing
    {
        const float SameSideEpsilon = 1e-4f;
        const float DuplicatePointEpsilon = 1e-4f;

        public static List<CutoutCut> CutsOfSlice(IReadOnlyList<CutoutCut> allCuts, string sliceName)
        {
            List<CutoutCut> cuts = new List<CutoutCut>();
            for (int cutIndex = 0; cutIndex < allCuts.Count; cutIndex++)
            {
                if (string.Equals(allCuts[cutIndex].sliceName, sliceName, StringComparison.Ordinal))
                {
                    cuts.Add(allCuts[cutIndex]);
                }
            }
            return cuts;
        }

        public static string MakeUniqueCutName(IReadOnlyList<CutoutCut> allCuts, string sliceName, string desiredName, CutoutCut ignoredCut)
        {
            string candidate = desiredName;
            int suffix = 2;
            while (IsNameTakenInSlice(allCuts, sliceName, candidate, ignoredCut))
            {
                candidate = desiredName + "_" + suffix;
                suffix++;
            }
            return candidate;
        }

        // Cuts whose sliceName matches no slice of the source (renamed or removed slice). Null cuts skipped, list order kept.
        public static List<CutoutCut> CutsWithMissingSlice(IReadOnlyList<CutoutCut> allCuts, IReadOnlyList<string> sliceNames)
        {
            List<CutoutCut> orphanedCuts = new List<CutoutCut>();
            for (int cutIndex = 0; cutIndex < allCuts.Count; cutIndex++)
            {
                CutoutCut cut = allCuts[cutIndex];
                if (cut != null && CutoutSliceNameResolver.CountSlicesNamed(sliceNames, cut.sliceName) == 0)
                {
                    orphanedCuts.Add(cut);
                }
            }
            return orphanedCuts;
        }

        public static int MoveCutsToSlice(IReadOnlyList<CutoutCut> allCuts, IReadOnlyList<CutoutCut> cutsToMove, string targetSliceName)
        {
            if (string.IsNullOrEmpty(targetSliceName))
            {
                return 0;
            }
            int movedCount = 0;
            for (int cutIndex = 0; cutIndex < cutsToMove.Count; cutIndex++)
            {
                CutoutCut cut = cutsToMove[cutIndex];
                if (cut == null || string.Equals(cut.sliceName, targetSliceName, StringComparison.Ordinal))
                {
                    continue;
                }
                cut.name = MakeUniqueCutName(allCuts, targetSliceName, cut.name, cut);
                cut.sliceName = targetSliceName;
                // So Find islands on the new slice does not replace a cut the user placed by hand.
                cut.isFoundByIslandFinder = false;
                movedCount++;
            }
            return movedCount;
        }

        public static bool TryRename(IReadOnlyList<CutoutCut> allCuts, CutoutCut cut, string newName, out string failureReason)
        {
            string trimmedName = (newName ?? string.Empty).Trim();
            if (trimmedName.Length == 0)
            {
                failureReason = "A cut name cannot be empty.";
                return false;
            }
            if (trimmedName.IndexOf(CutoutCut.AddressSeparator) >= 0)
            {
                failureReason = "A cut name cannot contain '" + CutoutCut.AddressSeparator + "'.";
                return false;
            }
            if (IsNameTakenInSlice(allCuts, cut.sliceName, trimmedName, cut))
            {
                failureReason = "Another cut on this slice is already named " + trimmedName + ".";
                return false;
            }
            cut.name = trimmedName;
            failureReason = string.Empty;
            return true;
        }

        public static CutoutCut MakePolygonCut(IReadOnlyList<CutoutCut> allCuts, string sliceName, IReadOnlyList<Vector2> pointsPixels, Vector2Int frameSize)
        {
            if (pointsPixels == null || pointsPixels.Count < 3)
            {
                return null;
            }
            List<Vector2> outline = new List<Vector2>(pointsPixels.Count);
            for (int pointIndex = 0; pointIndex < pointsPixels.Count; pointIndex++)
            {
                outline.Add(new Vector2(
                    Mathf.Clamp(pointsPixels[pointIndex].x, 0f, frameSize.x),
                    Mathf.Clamp(pointsPixels[pointIndex].y, 0f, frameSize.y)));
            }
            if (PolygonTriangulator.IsSelfIntersecting(outline))
            {
                return null;
            }
            if (PolygonTriangulator.SignedArea(outline) < 0f)
            {
                outline.Reverse();
            }
            if (!HasValidPointOrder(outline))
            {
                return null;
            }
            return new CutoutCut
            {
                stableId = CutoutCut.NewStableId(),
                name = MakeUniqueCutName(allCuts, sliceName, sliceName + "_cut", null),
                sliceName = sliceName,
                kind = CutoutCutKind.Outline,
                outlinePixels = outline,
                pivotPixels = BottomCentreOf(outline),
                vertexBudget = Mathf.Max(4, outline.Count),
                isFoundByIslandFinder = false
            };
        }

        public static CutoutCut MakeRectangleCut(IReadOnlyList<CutoutCut> allCuts, string sliceName, Rect rectPixels, Vector2Int frameSize)
        {
            float minX = Mathf.Clamp(rectPixels.xMin, 0f, frameSize.x);
            float maxX = Mathf.Clamp(rectPixels.xMax, 0f, frameSize.x);
            float minY = Mathf.Clamp(rectPixels.yMin, 0f, frameSize.y);
            float maxY = Mathf.Clamp(rectPixels.yMax, 0f, frameSize.y);
            if (maxX - minX < 1f || maxY - minY < 1f)
            {
                return null;
            }
            List<Vector2> corners = new List<Vector2>
            {
                new Vector2(minX, minY),
                new Vector2(maxX, minY),
                new Vector2(maxX, maxY),
                new Vector2(minX, maxY)
            };
            return MakePolygonCut(allCuts, sliceName, corners, frameSize);
        }

        public static bool TrySplitByLine(IReadOnlyList<CutoutCut> allCuts, CutoutCut cut, Vector2 lineStartPixels, Vector2 lineEndPixels,
            out CutoutCut secondPart, out string failureReason)
        {
            secondPart = null;
            if (cut.ShapeCount > 1)
            {
                failureReason = "This cut has several shapes. Split by islands first to separate them.";
                return false;
            }
            Vector2 direction = lineEndPixels - lineStartPixels;
            if (direction.magnitude < 1f)
            {
                failureReason = "Draw a longer line to split the cut.";
                return false;
            }

            int crossingCount = CountLineCrossings(cut.outlinePixels, lineStartPixels, direction);
            if (crossingCount < 2)
            {
                failureReason = "That line does not cut the shape in two.";
                return false;
            }
            if (crossingCount > 2)
            {
                failureReason = "That line crosses the shape more than twice; draw it where it crosses once on each side.";
                return false;
            }

            List<Vector2> firstHalf = RemoveConsecutiveDuplicates(ClipAgainstSide(cut.outlinePixels, lineStartPixels, direction, 1f));
            List<Vector2> secondHalf = RemoveConsecutiveDuplicates(ClipAgainstSide(cut.outlinePixels, lineStartPixels, direction, -1f));
            if (!HasValidPointOrder(firstHalf) || !HasValidPointOrder(secondHalf))
            {
                failureReason = "That line does not cut the shape in two.";
                return false;
            }

            secondPart = new CutoutCut
            {
                stableId = CutoutCut.NewStableId(),
                name = MakeUniqueCutName(allCuts, cut.sliceName, cut.name + "_b", null),
                sliceName = cut.sliceName,
                kind = cut.kind,
                outlinePixels = secondHalf,
                pivotPixels = BottomCentreOf(secondHalf),
                vertexBudget = cut.vertexBudget,
                isFoundByIslandFinder = false
            };
            cut.outlinePixels = firstHalf;
            cut.innerEdges.Clear();
            failureReason = string.Empty;
            return true;
        }

        public static bool TrySplitByIslands(IReadOnlyList<CutoutCut> allCuts, CutoutCut cut, bool[] sliceMask, Vector2Int frameSize,
            int joinDistancePixels, float paddingPixels, out List<CutoutCut> extraParts, out string failureReason)
        {
            extraParts = new List<CutoutCut>();
            if (cut.ShapeCount > 1)
            {
                List<CutoutCut> shapeNamesSoFar = new List<CutoutCut>(allCuts);
                for (int shapeIndex = 1; shapeIndex < cut.ShapeCount; shapeIndex++)
                {
                    List<Vector2> shapeOutline = cut.OutlineOfShape(shapeIndex);
                    CutoutCut shapePart = new CutoutCut
                    {
                        stableId = CutoutCut.NewStableId(),
                        name = MakeUniqueCutName(shapeNamesSoFar, cut.sliceName, cut.name + "_" + (shapeIndex + 1), null),
                        sliceName = cut.sliceName,
                        kind = cut.kind,
                        outlinePixels = new List<Vector2>(shapeOutline),
                        innerEdges = new List<Vector2Int>(cut.InnerEdgesOfShape(shapeIndex)),
                        pivotPixels = BottomCentreOf(shapeOutline),
                        vertexBudget = cut.vertexBudget,
                        isFoundByIslandFinder = false
                    };
                    shapeNamesSoFar.Add(shapePart);
                    extraParts.Add(shapePart);
                }
                cut.extraShapes.Clear();
                failureReason = string.Empty;
                return true;
            }

            bool[] restrictedMask = CutoutSliceIslandBuilder.RestrictMaskToPolygon(sliceMask, frameSize, cut.outlinePixels, out RectInt artBounds);
            List<CutoutIsland> islands = artBounds.width <= 0
                ? new List<CutoutIsland>()
                : CutoutIslandFinder.FindIslands(restrictedMask, frameSize, joinDistancePixels, 1);
            if (islands.Count < 2)
            {
                failureReason = "The art inside this cut is one piece.";
                return false;
            }

            int budget = Mathf.Max(3, cut.vertexBudget);
            List<List<Vector2>> outlines = new List<List<Vector2>>(islands.Count);
            for (int islandIndex = 0; islandIndex < islands.Count; islandIndex++)
            {
                RectInt bounds = islands[islandIndex].boundsPixels;
                bool[] isolatedMask = CutoutSliceIslandBuilder.IsolateLargestIslandInBounds(restrictedMask, frameSize, bounds, joinDistancePixels);
                List<Vector2> outline = CutoutSliceIslandBuilder.TraceOutline(isolatedMask, frameSize, bounds, cut.kind, budget, paddingPixels);
                if (!HasValidPointOrder(outline))
                {
                    failureReason = "One of the pieces did not trace to a valid outline.";
                    return false;
                }
                outlines.Add(outline);
            }

            List<CutoutCut> namesSoFar = new List<CutoutCut>(allCuts);
            for (int partIndex = 1; partIndex < outlines.Count; partIndex++)
            {
                CutoutCut part = new CutoutCut
                {
                    stableId = CutoutCut.NewStableId(),
                    name = MakeUniqueCutName(namesSoFar, cut.sliceName, cut.name + "_" + (partIndex + 1), null),
                    sliceName = cut.sliceName,
                    kind = cut.kind,
                    outlinePixels = outlines[partIndex],
                    pivotPixels = BottomCentreOf(outlines[partIndex]),
                    vertexBudget = cut.vertexBudget,
                    isFoundByIslandFinder = false
                };
                namesSoFar.Add(part);
                extraParts.Add(part);
            }
            cut.outlinePixels = outlines[0];
            cut.innerEdges.Clear();
            failureReason = string.Empty;
            return true;
        }

        public static bool TryMerge(CutoutCut first, CutoutCut second, Vector2Int frameSize, float paddingPixels, out string failureReason)
        {
            if (ReferenceEquals(first, second))
            {
                failureReason = "Pick two different cuts to merge.";
                return false;
            }
            if (!string.Equals(first.sliceName, second.sliceName, StringComparison.Ordinal))
            {
                failureReason = "Only cuts on the same slice can merge.";
                return false;
            }

            bool[] unionMask = new bool[frameSize.x * frameSize.y];
            Rect jointRect = BoundsOfPoints(first.outlinePixels);
            for (int shapeIndex = 0; shapeIndex < first.ShapeCount; shapeIndex++)
            {
                jointRect = UnionOfRects(jointRect, BoundsOfPoints(first.OutlineOfShape(shapeIndex)));
            }
            for (int shapeIndex = 0; shapeIndex < second.ShapeCount; shapeIndex++)
            {
                jointRect = UnionOfRects(jointRect, BoundsOfPoints(second.OutlineOfShape(shapeIndex)));
            }
            int startX = Mathf.Max(0, Mathf.FloorToInt(jointRect.xMin));
            int startY = Mathf.Max(0, Mathf.FloorToInt(jointRect.yMin));
            int endX = Mathf.Min(frameSize.x - 1, Mathf.CeilToInt(jointRect.xMax));
            int endY = Mathf.Min(frameSize.y - 1, Mathf.CeilToInt(jointRect.yMax));
            int minX = int.MaxValue;
            int minY = int.MaxValue;
            int maxX = int.MinValue;
            int maxY = int.MinValue;
            for (int pixelY = startY; pixelY <= endY; pixelY++)
            {
                for (int pixelX = startX; pixelX <= endX; pixelX++)
                {
                    Vector2 pixelCentre = new Vector2(pixelX + 0.5f, pixelY + 0.5f);
                    if (!AnyShapeContainsPoint(first, pixelCentre) && !AnyShapeContainsPoint(second, pixelCentre))
                    {
                        continue;
                    }
                    unionMask[pixelY * frameSize.x + pixelX] = true;
                    minX = Mathf.Min(minX, pixelX);
                    minY = Mathf.Min(minY, pixelY);
                    maxX = Mathf.Max(maxX, pixelX);
                    maxY = Mathf.Max(maxY, pixelY);
                }
            }
            if (minX == int.MaxValue)
            {
                failureReason = "The two cuts cover no pixels.";
                return false;
            }

            int mergedBudget = Mathf.Max(first.vertexBudget, second.vertexBudget);
            // Join distance 0: tracing or hulling over a gap would mesh empty alpha, which cuts exist to trim,
            // so cuts that do not touch stay separate shapes of one cut.
            bool isOnePiece = CutoutIslandFinder.FindIslands(unionMask, frameSize, 0, 1).Count <= 1;
            if (!isOnePiece)
            {
                first.extraShapes.Add(new CutoutCutShape
                {
                    outlinePixels = new List<Vector2>(second.outlinePixels),
                    innerEdges = new List<Vector2Int>(second.innerEdges)
                });
                for (int shapeIndex = 0; shapeIndex < second.extraShapes.Count; shapeIndex++)
                {
                    first.extraShapes.Add(second.extraShapes[shapeIndex].Clone());
                }
                first.vertexBudget = mergedBudget;
                failureReason = string.Empty;
                return true;
            }

            RectInt unionBounds = new RectInt(minX, minY, maxX - minX + 1, maxY - minY + 1);
            CutoutCutKind mergedKind = first.kind;
            List<Vector2> outline = CutoutSliceIslandBuilder.TraceOutline(unionMask, frameSize, unionBounds, mergedKind, mergedBudget, paddingPixels);
            if (!HasValidPointOrder(outline))
            {
                failureReason = "The merged shape did not trace to a valid outline.";
                return false;
            }
            first.outlinePixels = outline;
            first.kind = mergedKind;
            first.vertexBudget = mergedBudget;
            first.innerEdges.Clear();
            first.extraShapes.Clear();
            failureReason = string.Empty;
            return true;
        }

        static bool AnyShapeContainsPoint(CutoutCut cut, Vector2 point)
        {
            for (int shapeIndex = 0; shapeIndex < cut.ShapeCount; shapeIndex++)
            {
                if (CutoutAlphaTracer.ContainsPoint(cut.OutlineOfShape(shapeIndex), point))
                {
                    return true;
                }
            }
            return false;
        }

        static Rect UnionOfRects(Rect firstRect, Rect secondRect)
        {
            return Rect.MinMaxRect(
                Mathf.Min(firstRect.xMin, secondRect.xMin),
                Mathf.Min(firstRect.yMin, secondRect.yMin),
                Mathf.Max(firstRect.xMax, secondRect.xMax),
                Mathf.Max(firstRect.yMax, secondRect.yMax));
        }

        public static bool HasValidPointOrder(IReadOnlyList<Vector2> outlinePixels)
        {
            return outlinePixels != null
                && outlinePixels.Count >= 3
                && !PolygonTriangulator.IsSelfIntersecting(outlinePixels)
                && PolygonTriangulator.SignedArea(outlinePixels) > 0f;
        }

        internal static Rect BoundsOfPoints(IReadOnlyList<Vector2> points)
        {
            Vector2 minimum = points[0];
            Vector2 maximum = points[0];
            for (int pointIndex = 1; pointIndex < points.Count; pointIndex++)
            {
                minimum = Vector2.Min(minimum, points[pointIndex]);
                maximum = Vector2.Max(maximum, points[pointIndex]);
            }
            return Rect.MinMaxRect(minimum.x, minimum.y, maximum.x, maximum.y);
        }

        static Vector2 BottomCentreOf(IReadOnlyList<Vector2> points)
        {
            Rect bounds = BoundsOfPoints(points);
            return new Vector2(bounds.center.x, bounds.yMin);
        }

        static bool IsNameTakenInSlice(IReadOnlyList<CutoutCut> allCuts, string sliceName, string name, CutoutCut ignoredCut)
        {
            for (int cutIndex = 0; cutIndex < allCuts.Count; cutIndex++)
            {
                CutoutCut other = allCuts[cutIndex];
                if (!ReferenceEquals(other, ignoredCut)
                    && string.Equals(other.sliceName, sliceName, StringComparison.Ordinal)
                    && string.Equals(other.name, name, StringComparison.Ordinal))
                {
                    return true;
                }
            }
            return false;
        }

        static float SignedSideOfLine(Vector2 point, Vector2 lineStart, Vector2 direction)
        {
            return direction.x * (point.y - lineStart.y) - direction.y * (point.x - lineStart.x);
        }

        static int CountLineCrossings(IReadOnlyList<Vector2> polygon, Vector2 lineStart, Vector2 direction)
        {
            List<int> sides = new List<int>(polygon.Count);
            for (int pointIndex = 0; pointIndex < polygon.Count; pointIndex++)
            {
                float side = SignedSideOfLine(polygon[pointIndex], lineStart, direction);
                if (side > SameSideEpsilon)
                {
                    sides.Add(1);
                }
                else if (side < -SameSideEpsilon)
                {
                    sides.Add(-1);
                }
            }
            int crossingCount = 0;
            for (int sideIndex = 0; sideIndex < sides.Count; sideIndex++)
            {
                if (sides[sideIndex] != sides[(sideIndex + 1) % sides.Count])
                {
                    crossingCount++;
                }
            }
            return crossingCount;
        }

        // Keeps the points whose side of the line, times sideSign, is >= 0 (Sutherland-Hodgman against one half-plane).
        static List<Vector2> ClipAgainstSide(IReadOnlyList<Vector2> polygon, Vector2 lineStart, Vector2 direction, float sideSign)
        {
            List<Vector2> clipped = new List<Vector2>();
            for (int pointIndex = 0; pointIndex < polygon.Count; pointIndex++)
            {
                Vector2 current = polygon[pointIndex];
                Vector2 previous = polygon[(pointIndex + polygon.Count - 1) % polygon.Count];
                float currentSide = SignedSideOfLine(current, lineStart, direction) * sideSign;
                float previousSide = SignedSideOfLine(previous, lineStart, direction) * sideSign;
                bool isCurrentInside = currentSide >= 0f;
                bool isPreviousInside = previousSide >= 0f;
                if (isCurrentInside != isPreviousInside)
                {
                    float along = previousSide / (previousSide - currentSide);
                    clipped.Add(Vector2.Lerp(previous, current, along));
                }
                if (isCurrentInside)
                {
                    clipped.Add(current);
                }
            }
            return clipped;
        }

        static List<Vector2> RemoveConsecutiveDuplicates(List<Vector2> points)
        {
            List<Vector2> cleaned = new List<Vector2>(points.Count);
            for (int pointIndex = 0; pointIndex < points.Count; pointIndex++)
            {
                if (cleaned.Count == 0 || (points[pointIndex] - cleaned[cleaned.Count - 1]).sqrMagnitude > DuplicatePointEpsilon * DuplicatePointEpsilon)
                {
                    cleaned.Add(points[pointIndex]);
                }
            }
            while (cleaned.Count > 1 && (cleaned[0] - cleaned[cleaned.Count - 1]).sqrMagnitude <= DuplicatePointEpsilon * DuplicatePointEpsilon)
            {
                cleaned.RemoveAt(cleaned.Count - 1);
            }
            return cleaned;
        }
    }
}
