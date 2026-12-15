// Copyright (c) 2026 Spencer Park. All rights reserved.

using System.Collections.Generic;
using UnityEngine;

namespace DotsAnimationToolkit.Editor
{
    public struct CutoutCutProblem
    {
        public string cutStableId;
        public string sliceName;
        public string message;
    }

    public static class CutoutCutValidation
    {
        private const int MinimumOutlinePointCount = 3;

        public static bool IsValidCutName(string candidateName, out string reason)
        {
            if (string.IsNullOrWhiteSpace(candidateName))
            {
                reason = "A cut needs a name.";
                return false;
            }

            if (candidateName.IndexOf(CutoutCut.AddressSeparator) >= 0)
            {
                reason = "A cut name cannot contain '/', which separates slice and cut.";
                return false;
            }

            reason = string.Empty;
            return true;
        }

        public static List<CutoutCutProblem> FindProblems(CutoutAsset cutout)
        {
            List<CutoutCutProblem> problems = new List<CutoutCutProblem>();
            if (cutout == null || cutout.cuts == null || cutout.cuts.Count == 0)
            {
                return problems;
            }

            List<string> sliceNames = CutoutSliceNameResolver.ResolveSliceNames(cutout);
            string sourceName = cutout.flipbook != null ? cutout.flipbook.name : "the source";
            HashSet<string> alreadyReportedDuplicates = new HashSet<string>();
            Dictionary<string, int> cutCountByAddress = new Dictionary<string, int>();

            for (int cutIndex = 0; cutIndex < cutout.cuts.Count; cutIndex++)
            {
                CutoutCut cut = cutout.cuts[cutIndex];
                if (cut == null)
                {
                    continue;
                }

                int slicesNamedLikeCut = CutoutSliceNameResolver.CountSlicesNamed(sliceNames, cut.sliceName);
                if (slicesNamedLikeCut == 0)
                {
                    AddProblem(problems, cut, "Cut '" + cut.name + "' points at slice '" + cut.sliceName
                        + "', which is not in " + sourceName + " any more.");
                }
                else if (slicesNamedLikeCut > 1)
                {
                    AddProblem(problems, cut, "Slice '" + cut.sliceName + "' is on more than one layer, so cut '"
                        + cut.name + "' cannot tell which.");
                }

                if (!IsValidCutName(cut.name, out string invalidNameReason))
                {
                    AddProblem(problems, cut, "A cut on slice '" + cut.sliceName + "': " + invalidNameReason);
                }
                else
                {
                    cutCountByAddress.TryGetValue(cut.Address, out int cutsWithThisAddressSoFar);
                    cutCountByAddress[cut.Address] = cutsWithThisAddressSoFar + 1;
                    if (cutsWithThisAddressSoFar >= 1 && alreadyReportedDuplicates.Add(cut.Address))
                    {
                        AddProblem(problems, cut, "Two cuts on slice '" + cut.sliceName + "' are named '" + cut.name + "'.");
                    }
                }

                int shapeCount = cut.ShapeCount;
                for (int shapeIndex = 0; shapeIndex < shapeCount; shapeIndex++)
                {
                    List<Vector2> shapeOutline = cut.OutlineOfShape(shapeIndex);
                    string shapeSubject = shapeIndex == 0
                        ? "Cut '" + cut.Address + "'"
                        : "Cut '" + cut.Address + "' shape " + (shapeIndex + 1);
                    if (shapeOutline == null || shapeOutline.Count < MinimumOutlinePointCount)
                    {
                        AddProblem(problems, cut, shapeSubject + " has fewer than 3 points.");
                    }
                    else if (PolygonTriangulator.IsSelfIntersecting(shapeOutline))
                    {
                        AddProblem(problems, cut, shapeSubject + " crosses itself.");
                    }
                }
            }

            return problems;
        }

        private static void AddProblem(List<CutoutCutProblem> problems, CutoutCut cut, string message)
        {
            problems.Add(new CutoutCutProblem
            {
                cutStableId = cut.stableId,
                sliceName = cut.sliceName,
                message = message
            });
        }
    }
}
