// Copyright (c) 2026 Spencer Park. All rights reserved.
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace DotsAnimationToolkit.Editor
{
    public sealed partial class CutoutSliceCutsController
    {
        private void OnStripSliceSelected(int sliceIndex)
        {
            if (workingCopy == null)
            {
                return;
            }
            int clamped = ClampSliceIndex(sliceIndex);
            if (clamped != selectedSliceIndex)
            {
                selectedSliceIndex = clamped;
                SelectFirstCutOfSelectedSlice();
                PushSelectedCutIntoCanvas();
                RefreshViews();
            }
            RaiseSliceSelected(clamped);
        }

        private void OnModeSelected(CutoutArrayMode mode)
        {
            if (workingCopy == null || workingCopy.ResolveArray() == null || workingCopy.arrayMode == mode)
            {
                return;
            }

            RaiseEditStarting();
            RestoreShapeVisibility();
            workingCopy.arrayMode = mode;
            if (mode == CutoutArrayMode.Cuts)
            {
                CutoutSliceNameResolver.EnsureGeneratedSliceNames(workingCopy);
                RebuildSliceNames();
                selectedSliceIndex = ClampSliceIndex(selectedSliceIndex);
                PruneSelection();
                if (selectedCutStableIds.Count == 0)
                {
                    SelectFirstCutOfSelectedSlice();
                }
            }
            Overlay.Tool = CutoutCutsDrawTool.None;
            RaiseEdited();
            RaiseModeChanged();
            RefreshViews();
            if (mode == CutoutArrayMode.Cuts && CutsOfSelectedSlice().Count == 0)
            {
                RaiseStatus("Find islands, or draw a cut on the canvas.", ToolkitStatusTone.Neutral);
            }
        }

        private void OnToolSelected(CutoutCutsDrawTool tool)
        {
            if (!IsCutsModeActive)
            {
                return;
            }
            Overlay.Tool = tool;
            RefreshViews();
        }

        private void OnFindIslandsOnSelectedSlice()
        {
            if (!IsCutsModeActive || sliceNames.Count == 0)
            {
                return;
            }
            FindIslandsOnSlices(new List<int> { selectedSliceIndex });
        }

        private void OnFindIslandsOnAllSlices()
        {
            if (!IsCutsModeActive)
            {
                return;
            }
            List<int> sliceIndices = new List<int>();
            for (int sliceIndex = 0; sliceIndex < sliceNames.Count; sliceIndex++)
            {
                sliceIndices.Add(sliceIndex);
            }
            FindIslandsOnSlices(sliceIndices);
        }

        private void FindIslandsOnSlices(List<int> sliceIndices)
        {
            CutoutSliceIslandSettings settings = CutoutSliceIslandSettings.Default;
            Vector2Int frameSize = workingCopy.FrameSize;
            RaiseEditStarting();
            int foundCount = 0;
            List<CutoutCut> newCutsOfSelectedSlice = null;
            for (int listIndex = 0; listIndex < sliceIndices.Count; listIndex++)
            {
                int sliceIndex = sliceIndices[listIndex];
                bool[] mask = GetSliceMask(sliceIndex);
                if (mask == null)
                {
                    continue;
                }
                List<CutoutCut> newCuts = CutoutSliceIslandBuilder.BuildCutsForSlice(mask, frameSize, sliceNames[sliceIndex], settings);
                CutoutSliceIslandBuilder.ReplaceFoundCutsOfSlice(workingCopy.cuts, sliceNames[sliceIndex], newCuts);
                foundCount += newCuts.Count;
                if (sliceIndex == selectedSliceIndex)
                {
                    newCutsOfSelectedSlice = newCuts;
                }
            }

            PruneSelection();
            if (newCutsOfSelectedSlice != null && newCutsOfSelectedSlice.Count > 0)
            {
                selectedCutStableIds.Clear();
                selectedCutStableIds.Add(newCutsOfSelectedSlice[0].stableId);
            }
            PushSelectedCutIntoCanvas();
            RaiseEdited();

            string threshold = settings.alphaThreshold.ToString("0.0#", CultureInfo.InvariantCulture);
            string where = sliceIndices.Count == 1 ? sliceNames[sliceIndices[0]] : "any slice";
            if (foundCount == 0)
            {
                RaiseStatus("No art found on " + where + " at alpha " + threshold + ".", ToolkitStatusTone.Warning);
                return;
            }
            string target = sliceIndices.Count == 1 ? sliceNames[sliceIndices[0]] : sliceIndices.Count + " slices";
            RaiseStatus("Found " + foundCount + " cuts on " + target, ToolkitStatusTone.Ok);
        }

        private void OnCutRowClicked(int index, bool isAdditive)
        {
            SelectCutOfSlice(index, isAdditive);
        }

        private void OnOverlayCutClicked(int index)
        {
            SelectCutOfSlice(index, false);
        }

        private void SelectCutOfSlice(int index, bool isAdditive)
        {
            if (!IsCutsModeActive)
            {
                return;
            }
            List<CutoutCut> sliceCuts = CutsOfSelectedSlice();
            if (index < 0 || index >= sliceCuts.Count)
            {
                return;
            }

            string stableId = sliceCuts[index].stableId;
            if (!isAdditive)
            {
                selectedCutStableIds.Clear();
                selectedCutStableIds.Add(stableId);
            }
            else
            {
                RemoveMissingSliceCutsFromSelection();
                if (!selectedCutStableIds.Remove(stableId))
                {
                    selectedCutStableIds.Add(stableId);
                    while (selectedCutStableIds.Count > MaximumSelectedCuts)
                    {
                        selectedCutStableIds.RemoveAt(0);
                    }
                }
            }
            PushSelectedCutIntoCanvas();
            RefreshViews();
        }

        private List<CutoutCut> CutsWithMissingSlice()
        {
            return workingCopy == null
                ? new List<CutoutCut>()
                : CutoutCutEditing.CutsWithMissingSlice(workingCopy.cuts, sliceNames);
        }

        private void RemoveMissingSliceCutsFromSelection()
        {
            List<CutoutCut> missingSliceCuts = CutsWithMissingSlice();
            for (int cutIndex = 0; cutIndex < missingSliceCuts.Count; cutIndex++)
            {
                selectedCutStableIds.Remove(missingSliceCuts[cutIndex].stableId);
            }
        }

        private void OnMissingSliceCutClicked(int index, bool isAdditive)
        {
            if (!IsCutsModeActive)
            {
                return;
            }
            List<CutoutCut> missingSliceCuts = CutsWithMissingSlice();
            if (index < 0 || index >= missingSliceCuts.Count)
            {
                return;
            }

            string stableId = missingSliceCuts[index].stableId;
            if (!isAdditive)
            {
                selectedCutStableIds.Clear();
                selectedCutStableIds.Add(stableId);
            }
            else
            {
                // Orphans and slice cuts never mix in one selection.
                for (int selectedIndex = selectedCutStableIds.Count - 1; selectedIndex >= 0; selectedIndex--)
                {
                    bool isMissingSliceCut = false;
                    for (int cutIndex = 0; cutIndex < missingSliceCuts.Count; cutIndex++)
                    {
                        if (missingSliceCuts[cutIndex].stableId == selectedCutStableIds[selectedIndex])
                        {
                            isMissingSliceCut = true;
                            break;
                        }
                    }
                    if (!isMissingSliceCut)
                    {
                        selectedCutStableIds.RemoveAt(selectedIndex);
                    }
                }
                if (!selectedCutStableIds.Remove(stableId))
                {
                    selectedCutStableIds.Add(stableId);
                }
            }
            PushSelectedCutIntoCanvas();
            RefreshViews();
        }

        private void OnMoveToShownSliceRequested()
        {
            if (!IsCutsModeActive || string.IsNullOrEmpty(SelectedSliceName))
            {
                return;
            }
            List<CutoutCut> selectedMissingSliceCuts = new List<CutoutCut>();
            List<CutoutCut> missingSliceCuts = CutsWithMissingSlice();
            for (int cutIndex = 0; cutIndex < missingSliceCuts.Count; cutIndex++)
            {
                if (selectedCutStableIds.Contains(missingSliceCuts[cutIndex].stableId))
                {
                    selectedMissingSliceCuts.Add(missingSliceCuts[cutIndex]);
                }
            }
            if (selectedMissingSliceCuts.Count == 0)
            {
                return;
            }

            RaiseEditStarting();
            int movedCount = CutoutCutEditing.MoveCutsToSlice(workingCopy.cuts, selectedMissingSliceCuts, SelectedSliceName);
            PushSelectedCutIntoCanvas();
            RaiseEdited();
            RaiseStatus(
                "Moved " + movedCount + (movedCount == 1 ? " cut" : " cuts") + " to " + SelectedSliceName + ".",
                ToolkitStatusTone.Ok);
        }

        private void OnCutRenameRequested(int index, string text)
        {
            if (!IsCutsModeActive)
            {
                return;
            }
            List<CutoutCut> sliceCuts = CutsOfSelectedSlice();
            if (index < 0 || index >= sliceCuts.Count)
            {
                return;
            }

            RaiseEditStarting();
            if (!CutoutCutEditing.TryRename(workingCopy.cuts, sliceCuts[index], text, out string reason))
            {
                RaiseStatus(reason, ToolkitStatusTone.Error);
            }
            RaiseEdited();
        }

        private void OnVertexBudgetChanged(int vertexBudget)
        {
            EditSelectedCutAndRetrace(delegate(CutoutCut cut) { cut.vertexBudget = vertexBudget; });
        }

        private void OnKindChanged(CutoutCutKind kind)
        {
            EditSelectedCutAndRetrace(delegate(CutoutCut cut) { cut.kind = kind; });
        }

        private void EditSelectedCutAndRetrace(System.Action<CutoutCut> applyChange)
        {
            CutoutCut cut = IsCutsModeActive ? FindSelectedCut() : null;
            if (cut == null)
            {
                return;
            }

            RaiseEditStarting();
            applyChange(cut);
            bool[] mask = GetMaskForCut(cut);
            string reason = "Slice " + cut.sliceName + " was not found, so the cut was not retraced.";
            bool isRetraced = mask != null && CutoutSliceIslandBuilder.TryRetraceCut(
                cut, mask, workingCopy.FrameSize, CutoutSliceIslandSettings.Default.paddingPixels, out reason);
            if (!isRetraced)
            {
                RaiseStatus(reason, ToolkitStatusTone.Warning);
            }
            PushSelectedCutIntoCanvas();
            RaiseEdited();
        }

        private void OnPivotChanged(Vector2 pivot)
        {
            CutoutCut cut = IsCutsModeActive ? FindSelectedCut() : null;
            if (cut == null)
            {
                return;
            }

            Vector2Int frameSize = workingCopy.FrameSize;
            RaiseEditStarting();
            cut.pivotPixels = new Vector2(Mathf.Clamp(pivot.x, 0f, frameSize.x), Mathf.Clamp(pivot.y, 0f, frameSize.y));
            PushSelectedCutIntoCanvas();
            RaiseEdited();
        }

        private void OnPolygonDrawn(List<Vector2> points)
        {
            if (!IsCutsModeActive)
            {
                return;
            }
            CutoutCut cut = CutoutCutEditing.MakePolygonCut(workingCopy.cuts, SelectedSliceName, points, workingCopy.FrameSize);
            AddDrawnCut(cut);
        }

        private void OnRectangleDrawn(Rect rect)
        {
            if (!IsCutsModeActive)
            {
                return;
            }
            CutoutCut cut = CutoutCutEditing.MakeRectangleCut(workingCopy.cuts, SelectedSliceName, rect, workingCopy.FrameSize);
            AddDrawnCut(cut);
        }

        private void AddDrawnCut(CutoutCut cut)
        {
            if (cut == null)
            {
                RaiseStatus("That shape crosses itself or is too small.", ToolkitStatusTone.Warning);
                return;
            }

            RaiseEditStarting();
            workingCopy.cuts.Add(cut);
            selectedCutStableIds.Clear();
            selectedCutStableIds.Add(cut.stableId);
            Overlay.Tool = CutoutCutsDrawTool.None;
            PushSelectedCutIntoCanvas();
            RaiseEdited();
        }

        private void OnSplitLineDrawn(Vector2 lineStart, Vector2 lineEnd)
        {
            if (!IsCutsModeActive)
            {
                return;
            }
            CutoutCut cut = FindSelectedCut();
            if (cut == null)
            {
                RaiseStatus("Select a cut to split.", ToolkitStatusTone.Warning);
                return;
            }

            RaiseEditStarting();
            if (!CutoutCutEditing.TrySplitByLine(workingCopy.cuts, cut, lineStart, lineEnd, out CutoutCut secondPart, out string reason))
            {
                RaiseStatus(reason, ToolkitStatusTone.Warning);
                return;
            }
            workingCopy.cuts.Insert(workingCopy.cuts.IndexOf(cut) + 1, secondPart);
            Overlay.Tool = CutoutCutsDrawTool.None;
            PushSelectedCutIntoCanvas();
            RaiseEdited();
        }

        private void OnDrawCancelled()
        {
            if (!IsCutsModeActive)
            {
                return;
            }
            Overlay.Tool = CutoutCutsDrawTool.None;
            RefreshViews();
        }

        private void OnSplitByIslandsRequested()
        {
            CutoutCut cut = IsCutsModeActive ? FindSelectedCut() : null;
            if (cut == null)
            {
                return;
            }

            bool[] mask = GetMaskForCut(cut);
            if (mask == null)
            {
                RaiseStatus("Slice " + cut.sliceName + " was not found.", ToolkitStatusTone.Error);
                return;
            }

            CutoutSliceIslandSettings settings = CutoutSliceIslandSettings.Default;
            RaiseEditStarting();
            if (!CutoutCutEditing.TrySplitByIslands(workingCopy.cuts, cut, mask, workingCopy.FrameSize,
                settings.joinDistancePixels, settings.paddingPixels, out List<CutoutCut> extraParts, out string reason))
            {
                RaiseStatus(reason, ToolkitStatusTone.Warning);
                return;
            }
            workingCopy.cuts.InsertRange(workingCopy.cuts.IndexOf(cut) + 1, extraParts);
            PushSelectedCutIntoCanvas();
            RaiseEdited();
        }

        private void OnMergeRequested()
        {
            if (!IsCutsModeActive || selectedCutStableIds.Count != MaximumSelectedCuts)
            {
                return;
            }
            CutoutCut first = FindCutByStableId(selectedCutStableIds[0]);
            CutoutCut second = FindCutByStableId(selectedCutStableIds[1]);
            if (first == null || second == null)
            {
                return;
            }

            RaiseEditStarting();
            if (!CutoutCutEditing.TryMerge(first, second, workingCopy.FrameSize,
                CutoutSliceIslandSettings.Default.paddingPixels, out string reason))
            {
                RaiseStatus(reason, ToolkitStatusTone.Warning);
                return;
            }
            workingCopy.cuts.Remove(second);
            selectedCutStableIds.Clear();
            selectedCutStableIds.Add(first.stableId);
            PushSelectedCutIntoCanvas();
            RaiseEdited();
        }

        private void OnDeleteRequested()
        {
            if (!IsCutsModeActive || selectedCutStableIds.Count == 0)
            {
                return;
            }

            RaiseEditStarting();
            int deletedCount = 0;
            for (int selectedIndex = 0; selectedIndex < selectedCutStableIds.Count; selectedIndex++)
            {
                CutoutCut cut = FindCutByStableId(selectedCutStableIds[selectedIndex]);
                if (cut != null && workingCopy.cuts.Remove(cut))
                {
                    deletedCount++;
                }
            }
            selectedCutStableIds.Clear();
            PushSelectedCutIntoCanvas();
            RaiseEdited();
            RaiseStatus("Deleted " + deletedCount + (deletedCount == 1 ? " cut" : " cuts") + ". Saved mesh assets stay on disk.",
                ToolkitStatusTone.Neutral);
        }

        private void OnSaveMeshRequested()
        {
            CutoutCut cut = IsCutsModeActive ? FindSelectedCut() : null;
            if (cut == null)
            {
                return;
            }

            HashSet<string> problemIds = ProblemCutIds(CutoutCutValidation.FindProblems(workingCopy));
            if (problemIds.Contains(cut.stableId))
            {
                RaiseStatus("Fix the problem on " + cut.Address + " before saving its mesh.", ToolkitStatusTone.Error);
                return;
            }

            RaiseEditStarting();
            if (!CutoutMeshWriter.TrySaveCutMesh(workingCopy, cut, out string reason))
            {
                RaiseStatus(reason, ToolkitStatusTone.Error);
                return;
            }
            RaiseEdited();
            RaiseSaveCutoutRequested();
            RaiseStatus("Saved " + cut.outputPath, ToolkitStatusTone.Ok);
        }

        private void OnSaveAllMeshesRequested()
        {
            if (!IsCutsModeActive || workingCopy.cuts.Count == 0)
            {
                return;
            }

            HashSet<string> problemIds = ProblemCutIds(CutoutCutValidation.FindProblems(workingCopy));
            RaiseEditStarting();
            int savedCount = 0;
            int skippedCount = 0;
            string lastFailure = string.Empty;
            for (int cutIndex = 0; cutIndex < workingCopy.cuts.Count; cutIndex++)
            {
                CutoutCut cut = workingCopy.cuts[cutIndex];
                if (problemIds.Contains(cut.stableId))
                {
                    skippedCount++;
                }
                else if (CutoutMeshWriter.TrySaveCutMesh(workingCopy, cut, out string reason))
                {
                    savedCount++;
                }
                else
                {
                    skippedCount++;
                    lastFailure = reason;
                }
            }

            if (savedCount > 0)
            {
                RaiseEdited();
                RaiseSaveCutoutRequested();
            }
            string message = "Saved " + savedCount + " cut meshes";
            if (skippedCount > 0)
            {
                message += " (" + skippedCount + " skipped with problems)";
            }
            if (savedCount == 0 && !string.IsNullOrEmpty(lastFailure))
            {
                message += ": " + lastFailure;
            }
            RaiseStatus(message, savedCount > 0 && skippedCount == 0 ? ToolkitStatusTone.Ok : ToolkitStatusTone.Warning);
        }
    }
}
