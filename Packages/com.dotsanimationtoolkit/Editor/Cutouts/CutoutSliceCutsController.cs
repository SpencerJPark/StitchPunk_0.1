// Copyright (c) 2026 Spencer Park. All rights reserved.
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace DotsAnimationToolkit.Editor
{
    public struct CutoutCountBadgeTexts
    {
        public string verticesText;
        public string trianglesText;
        public string areaText;
    }

    public sealed partial class CutoutSliceCutsController
    {
        private const int MaximumSelectedCuts = 2;

        private readonly CutoutCanvasElement canvas;
        private readonly FlipbookLayerThumbnailCache thumbnailCache;
        private readonly List<string> sliceNames = new List<string>();
        private readonly List<string> selectedCutStableIds = new List<string>();
        private readonly List<string> lastStripNames = new List<string>();
        private readonly List<int> lastStripCounts = new List<int>();
        private readonly List<bool> lastStripProblems = new List<bool>();
        private CutoutAsset workingCopy;
        private int selectedSliceIndex;
        private List<bool[]> islandMasks;
        private List<Vector2> scratchOutline = new List<Vector2>();
        // The rail's Shape toggle owns IsShapeVisible; hiding it for an empty selection must hand the user's value back.
        private bool isShapeHiddenForEmptySelection;
        private bool shapeVisibilityBeforeHiding;
        private List<Vector2Int> scratchInnerEdges = new List<Vector2Int>();
        private bool hasStripBeenBuilt;

        public CutoutSliceCutsController(CutoutCanvasElement canvas, FlipbookLayerThumbnailCache thumbnailCache)
        {
            this.canvas = canvas;
            this.thumbnailCache = thumbnailCache;
            SliceStrip = new CutoutSliceStripElement();
            Toolbar = new CutoutCutsToolbar();
            Card = new CutoutCutsCard();
            Overlay = new CutoutCutsOverlay();
            canvas.Add(Overlay);
            Overlay.PixelToElement = canvas.PixelToElement;
            Overlay.ElementToPixel = canvas.ElementToPixel;
            canvas.ViewChanged += Overlay.Refresh;
            Card.style.display = DisplayStyle.None;
            Overlay.style.display = DisplayStyle.None;

            SliceStrip.SliceSelected += OnStripSliceSelected;
            Toolbar.ModeSelected += OnModeSelected;
            Toolbar.ToolSelected += OnToolSelected;
            Toolbar.FindIslandsRequested += OnFindIslandsOnSelectedSlice;
            Card.FindIslandsOnSliceRequested += OnFindIslandsOnSelectedSlice;
            Card.FindIslandsOnAllSlicesRequested += OnFindIslandsOnAllSlices;
            Card.CutRowClicked += OnCutRowClicked;
            Card.CutRenameRequested += OnCutRenameRequested;
            Card.VertexBudgetChanged += OnVertexBudgetChanged;
            Card.KindChanged += OnKindChanged;
            Card.PivotChanged += OnPivotChanged;
            Card.SplitByIslandsRequested += OnSplitByIslandsRequested;
            Card.MergeRequested += OnMergeRequested;
            Card.MissingSliceCutClicked += OnMissingSliceCutClicked;
            Card.MoveToShownSliceRequested += OnMoveToShownSliceRequested;
            Card.DeleteRequested += OnDeleteRequested;
            Card.SaveMeshRequested += OnSaveMeshRequested;
            Card.AddToShapeSetRequested += OnAddToShapeSetRequested;
            Card.SaveAllMeshesRequested += OnSaveAllMeshesRequested;
            Overlay.CutClicked += OnOverlayCutClicked;
            Overlay.PolygonDrawn += OnPolygonDrawn;
            Overlay.RectangleDrawn += OnRectangleDrawn;
            Overlay.SplitLineDrawn += OnSplitLineDrawn;
            Overlay.DrawCancelled += OnDrawCancelled;
        }

        public CutoutSliceStripElement SliceStrip { get; }
        public CutoutCutsToolbar Toolbar { get; }
        public CutoutCutsCard Card { get; }
        public CutoutCutsOverlay Overlay { get; }

        public bool IsCutsModeActive => workingCopy != null && workingCopy.IsCutsMode;
        public int SelectedSliceIndex => selectedSliceIndex;

        public event Action CountsChanged;
        public event Action EditStarting;
        public event Action Edited;
        public event Action ModeChanged;
        public event Action<int> SliceSelected;
        public event Action<string, ToolkitStatusTone> StatusRequested;
        public event Action SaveCutoutRequested;

        public void Bind(CutoutAsset copy)
        {
            RestoreShapeVisibility();
            workingCopy = copy;
            selectedCutStableIds.Clear();
            islandMasks = null;
            hasStripBeenBuilt = false;
            if (copy != null && copy.ResolveArray() != null)
            {
                CutoutSliceNameResolver.EnsureGeneratedSliceNames(copy);
            }
            RebuildSliceNames();
            selectedSliceIndex = 0;
            SelectFirstCutOfSelectedSlice();
            PushSelectedCutIntoCanvas();
            RefreshViews();
        }

        public void SetSelectedSlice(int sliceIndex)
        {
            int clamped = ClampSliceIndex(sliceIndex);
            if (clamped == selectedSliceIndex)
            {
                return;
            }
            selectedSliceIndex = clamped;
            SelectFirstCutOfSelectedSlice();
            PushSelectedCutIntoCanvas();
            RefreshViews();
        }

        public void RestoreShapeVisibility()
        {
            if (!isShapeHiddenForEmptySelection)
            {
                return;
            }
            isShapeHiddenForEmptySelection = false;
            canvas.IsShapeVisible = shapeVisibilityBeforeHiding;
        }

        public void PushSelectedCutIntoCanvas()
        {
            RestoreShapeVisibility();
            if (!IsCutsModeActive)
            {
                return;
            }

            CutoutCut cut = FindSelectedCut();
            if (cut != null)
            {
                Vector2 artPosition = workingCopy.artPositionWorld
                    + (cut.pivotPixels - workingCopy.originPixels) / workingCopy.pixelsPerUnit;
                canvas.SetCutout(cut.outlinePixels, cut.innerEdges, cut.pivotPixels, artPosition,
                    workingCopy.pixelsPerUnit, workingCopy.FrameSize, 0f);
                canvas.IsOutlineInvalid = PolygonTriangulator.IsSelfIntersecting(cut.outlinePixels);
            }
            else
            {
                Vector2Int frameSize = workingCopy.FrameSize;
                scratchOutline = new List<Vector2>
                {
                    new Vector2(0f, 0f),
                    new Vector2(frameSize.x, 0f),
                    new Vector2(frameSize.x, frameSize.y),
                    new Vector2(0f, frameSize.y)
                };
                scratchInnerEdges = new List<Vector2Int>();
                canvas.SetCutout(scratchOutline, scratchInnerEdges, workingCopy.originPixels, workingCopy.artPositionWorld,
                    workingCopy.pixelsPerUnit, frameSize, 0f);
                shapeVisibilityBeforeHiding = canvas.IsShapeVisible;
                isShapeHiddenForEmptySelection = true;
                canvas.IsShapeVisible = false;
            }
            PushOverlayCuts();
        }

        public void OnCanvasShapeChanged()
        {
            if (!IsCutsModeActive)
            {
                CountsChanged?.Invoke();
                return;
            }

            CutoutCut cut = FindSelectedCut();
            workingCopy.pixelsPerUnit = canvas.PixelsPerUnit;
            if (cut == null)
            {
                workingCopy.artPositionWorld = canvas.ArtPositionWorld;
                CountsChanged?.Invoke();
                return;
            }

            cut.pivotPixels = canvas.OriginPixels;
            workingCopy.artPositionWorld = canvas.ArtPositionWorld
                - (cut.pivotPixels - workingCopy.originPixels) / canvas.PixelsPerUnit;
            canvas.IsOutlineInvalid = PolygonTriangulator.IsSelfIntersecting(cut.outlinePixels);
            Overlay.Refresh();
            RefreshCard();
            CountsChanged?.Invoke();
        }

        public void OnUndoRedo()
        {
            if (workingCopy == null)
            {
                return;
            }

            RebuildSliceNames();
            selectedSliceIndex = ClampSliceIndex(selectedSliceIndex);
            PruneSelection();
            PushSelectedCutIntoCanvas();
            RefreshViews();
        }

        public void RefreshViews()
        {
            bool isArraySource = workingCopy != null && workingCopy.ResolveArray() != null;
            if (!isArraySource)
            {
                SliceStrip.style.display = DisplayStyle.None;
                Toolbar.style.display = DisplayStyle.None;
                Card.style.display = DisplayStyle.None;
                Overlay.style.display = DisplayStyle.None;
                Overlay.Tool = CutoutCutsDrawTool.None;
                CountsChanged?.Invoke();
                return;
            }

            bool isCutsMode = IsCutsModeActive;
            if (!isCutsMode && Overlay.Tool != CutoutCutsDrawTool.None)
            {
                Overlay.Tool = CutoutCutsDrawTool.None;
            }
            Toolbar.style.display = DisplayStyle.Flex;
            Toolbar.SetState(true, workingCopy.arrayMode, Overlay.Tool);
            SliceStrip.style.display = DisplayStyle.Flex;
            RefreshStrip();
            Card.style.display = isCutsMode ? DisplayStyle.Flex : DisplayStyle.None;
            Overlay.style.display = isCutsMode ? DisplayStyle.Flex : DisplayStyle.None;
            if (isCutsMode)
            {
                RefreshCard();
                PushOverlayCuts();
            }
            CountsChanged?.Invoke();
        }

        public string ProblemSummary()
        {
            if (workingCopy == null)
            {
                return string.Empty;
            }

            List<CutoutCutProblem> problems = CutoutCutValidation.FindProblems(workingCopy);
            if (problems.Count == 0)
            {
                return string.Empty;
            }
            return problems.Count == 1
                ? problems[0].message
                : problems[0].message + " (and " + (problems.Count - 1) + " more)";
        }

        private string SelectedSliceName =>
            selectedSliceIndex >= 0 && selectedSliceIndex < sliceNames.Count ? sliceNames[selectedSliceIndex] : string.Empty;

        private void RebuildSliceNames()
        {
            sliceNames.Clear();
            if (workingCopy != null && workingCopy.ResolveArray() != null)
            {
                sliceNames.AddRange(CutoutSliceNameResolver.ResolveSliceNames(workingCopy));
            }
        }

        private int ClampSliceIndex(int sliceIndex)
        {
            return Mathf.Clamp(sliceIndex, 0, Mathf.Max(0, sliceNames.Count - 1));
        }

        private List<CutoutCut> CutsOfSelectedSlice()
        {
            return workingCopy == null
                ? new List<CutoutCut>()
                : CutoutCutEditing.CutsOfSlice(workingCopy.cuts, SelectedSliceName);
        }

        private void SelectFirstCutOfSelectedSlice()
        {
            if (workingCopy == null)
            {
                selectedCutStableIds.Clear();
                return;
            }
            List<CutoutCut> missingSliceCuts = CutsWithMissingSlice();
            List<string> keptMissingSliceIds = new List<string>();
            for (int cutIndex = 0; cutIndex < missingSliceCuts.Count; cutIndex++)
            {
                if (selectedCutStableIds.Contains(missingSliceCuts[cutIndex].stableId))
                {
                    keptMissingSliceIds.Add(missingSliceCuts[cutIndex].stableId);
                }
            }
            selectedCutStableIds.Clear();
            if (keptMissingSliceIds.Count > 0)
            {
                selectedCutStableIds.AddRange(keptMissingSliceIds);
                return;
            }
            List<CutoutCut> sliceCuts = CutsOfSelectedSlice();
            if (sliceCuts.Count > 0)
            {
                selectedCutStableIds.Add(sliceCuts[0].stableId);
            }
        }

        private CutoutCut FindCutByStableId(string stableId)
        {
            if (workingCopy == null)
            {
                return null;
            }
            for (int cutIndex = 0; cutIndex < workingCopy.cuts.Count; cutIndex++)
            {
                CutoutCut cut = workingCopy.cuts[cutIndex];
                if (cut != null && cut.stableId == stableId)
                {
                    return cut;
                }
            }
            return null;
        }

        private CutoutCut FindSelectedCut()
        {
            return selectedCutStableIds.Count == 1 ? FindCutByStableId(selectedCutStableIds[0]) : null;
        }

        private void PruneSelection()
        {
            for (int selectedIndex = selectedCutStableIds.Count - 1; selectedIndex >= 0; selectedIndex--)
            {
                if (FindCutByStableId(selectedCutStableIds[selectedIndex]) == null)
                {
                    selectedCutStableIds.RemoveAt(selectedIndex);
                }
            }
        }

        private bool[] GetSliceMask(int sliceIndex)
        {
            if (workingCopy == null || sliceIndex < 0)
            {
                return null;
            }
            if (islandMasks == null)
            {
                islandMasks = CutoutAlphaTracer.ReadLayerMasks(
                    workingCopy.ResolveArray(), CutoutSliceIslandSettings.Default.alphaThreshold);
            }
            return sliceIndex < islandMasks.Count ? islandMasks[sliceIndex] : null;
        }

        private bool[] GetMaskForCut(CutoutCut cut)
        {
            return GetSliceMask(CutoutSliceNameResolver.FindSliceIndex(sliceNames, cut.sliceName));
        }

        private HashSet<string> ProblemCutIds(List<CutoutCutProblem> problems)
        {
            HashSet<string> ids = new HashSet<string>();
            for (int problemIndex = 0; problemIndex < problems.Count; problemIndex++)
            {
                ids.Add(problems[problemIndex].cutStableId);
            }
            return ids;
        }

        private void PushOverlayCuts()
        {
            List<CutoutCut> sliceCuts = CutsOfSelectedSlice();
            HashSet<string> problemIds = ProblemCutIds(CutoutCutValidation.FindProblems(workingCopy));
            List<IReadOnlyList<IReadOnlyList<Vector2>>> outlines = new List<IReadOnlyList<IReadOnlyList<Vector2>>>();
            List<bool> problemFlags = new List<bool>();
            int selectedIndex = -1;
            CutoutCut selectedCut = FindSelectedCut();
            for (int cutIndex = 0; cutIndex < sliceCuts.Count; cutIndex++)
            {
                List<IReadOnlyList<Vector2>> shapes = new List<IReadOnlyList<Vector2>>();
                for (int shapeIndex = 0; shapeIndex < sliceCuts[cutIndex].ShapeCount; shapeIndex++)
                {
                    shapes.Add(sliceCuts[cutIndex].OutlineOfShape(shapeIndex));
                }
                outlines.Add(shapes);
                problemFlags.Add(problemIds.Contains(sliceCuts[cutIndex].stableId));
                if (selectedCut != null && sliceCuts[cutIndex] == selectedCut)
                {
                    selectedIndex = cutIndex;
                }
            }
            Overlay.SetCutShapes(outlines, selectedIndex, problemFlags);
        }

        public CutoutCountBadgeTexts DescribeCounts()
        {
            CutoutCountBadgeTexts texts = new CutoutCountBadgeTexts
            {
                verticesText = string.Empty,
                trianglesText = string.Empty,
                areaText = string.Empty,
            };
            if (workingCopy == null)
            {
                return texts;
            }

            Vector2Int frameSize = workingCopy.FrameSize;
            if (!IsCutsModeActive)
            {
                int pointCount = workingCopy.outlinePixels.Count;
                float unionArea = CutoutMeshBuilder.AreaFractionOfQuad(workingCopy.outlinePixels, frameSize);
                texts.verticesText = pointCount + " verts";
                texts.trianglesText = CutoutMeshBuilder.TriangleCountOfOutline(pointCount) + " tris";
                texts.areaText = Mathf.RoundToInt(unionArea * 100f) + "% of quad";
                return texts;
            }

            CutoutCut selectedCut = FindSelectedCut();
            List<CutoutCut> countedCuts = selectedCut != null
                ? new List<CutoutCut> { selectedCut }
                : CutsOfSelectedSlice();
            int vertexTotal = 0;
            int triangleTotal = 0;
            float areaTotal = 0f;
            for (int cutIndex = 0; cutIndex < countedCuts.Count; cutIndex++)
            {
                CutoutCut cut = countedCuts[cutIndex];
                vertexTotal += cut.TotalPointCount;
                triangleTotal += cut.TotalTriangleCount;
                for (int shapeIndex = 0; shapeIndex < cut.ShapeCount; shapeIndex++)
                {
                    areaTotal += CutoutMeshBuilder.AreaFractionOfQuad(cut.OutlineOfShape(shapeIndex), frameSize);
                }
            }
            texts.verticesText = selectedCut != null
                ? vertexTotal + " verts"
                : countedCuts.Count + (countedCuts.Count == 1 ? " cut" : " cuts") + " · " + vertexTotal + " verts";
            texts.trianglesText = triangleTotal + " tris";
            texts.areaText = Mathf.RoundToInt(areaTotal * 100f) + "% of quad";
            return texts;
        }

        private void RefreshCard()
        {
            List<CutoutCut> sliceCuts = CutsOfSelectedSlice();
            List<int> selectedIndices = new List<int>();
            for (int cutIndex = 0; cutIndex < sliceCuts.Count; cutIndex++)
            {
                if (selectedCutStableIds.Contains(sliceCuts[cutIndex].stableId))
                {
                    selectedIndices.Add(cutIndex);
                }
            }

            List<CutoutCutProblem> problems = CutoutCutValidation.FindProblems(workingCopy);
            List<string> messages = new List<string>();
            for (int problemIndex = 0; problemIndex < problems.Count; problemIndex++)
            {
                messages.Add(problems[problemIndex].message);
            }
            Card.ShowSlice(SelectedSliceName, sliceCuts, selectedIndices, messages);

            List<CutoutCut> missingSliceCuts = CutsWithMissingSlice();
            List<int> selectedMissingIndices = new List<int>();
            for (int cutIndex = 0; cutIndex < missingSliceCuts.Count; cutIndex++)
            {
                if (selectedCutStableIds.Contains(missingSliceCuts[cutIndex].stableId))
                {
                    selectedMissingIndices.Add(cutIndex);
                }
            }
            Card.ShowMissingSliceCuts(missingSliceCuts, selectedMissingIndices, SelectedSliceName);
        }

        private void RefreshStrip()
        {
            List<int> counts = new List<int>();
            List<bool> problemFlags = new List<bool>();
            List<CutoutCutProblem> problems = CutoutCutValidation.FindProblems(workingCopy);
            for (int sliceIndex = 0; sliceIndex < sliceNames.Count; sliceIndex++)
            {
                counts.Add(CutoutCutEditing.CutsOfSlice(workingCopy.cuts, sliceNames[sliceIndex]).Count);
                bool hasProblem = false;
                for (int problemIndex = 0; problemIndex < problems.Count; problemIndex++)
                {
                    hasProblem |= problems[problemIndex].sliceName == sliceNames[sliceIndex];
                }
                problemFlags.Add(hasProblem);
            }

            bool isUnchanged = hasStripBeenBuilt
                && SequenceEquals(lastStripNames, sliceNames)
                && SequenceEquals(lastStripCounts, counts)
                && SequenceEquals(lastStripProblems, problemFlags);
            if (!isUnchanged)
            {
                Texture2DArray array = workingCopy.ResolveArray();
                List<Texture> thumbnails = new List<Texture>();
                for (int sliceIndex = 0; sliceIndex < sliceNames.Count; sliceIndex++)
                {
                    thumbnails.Add(thumbnailCache.GetLayerThumbnail(array, sliceIndex));
                }
                SliceStrip.SetSlices(thumbnails, sliceNames, counts, problemFlags);
                lastStripNames.Clear();
                lastStripNames.AddRange(sliceNames);
                lastStripCounts.Clear();
                lastStripCounts.AddRange(counts);
                lastStripProblems.Clear();
                lastStripProblems.AddRange(problemFlags);
                hasStripBeenBuilt = true;
            }
            SliceStrip.SetSelectedSlice(selectedSliceIndex);
        }

        private static bool SequenceEquals<TItem>(List<TItem> first, List<TItem> second)
        {
            if (first.Count != second.Count)
            {
                return false;
            }
            for (int itemIndex = 0; itemIndex < first.Count; itemIndex++)
            {
                if (!EqualityComparer<TItem>.Default.Equals(first[itemIndex], second[itemIndex]))
                {
                    return false;
                }
            }
            return true;
        }

        private void RaiseStatus(string message, ToolkitStatusTone tone)
        {
            StatusRequested?.Invoke(message, tone);
        }

        private void RaiseEditStarting()
        {
            EditStarting?.Invoke();
        }

        private void RaiseEdited()
        {
            Edited?.Invoke();
        }

        private void RaiseModeChanged()
        {
            ModeChanged?.Invoke();
        }

        private void RaiseSliceSelected(int sliceIndex)
        {
            SliceSelected?.Invoke(sliceIndex);
        }

        private void RaiseSaveCutoutRequested()
        {
            SaveCutoutRequested?.Invoke();
        }

        private void OnAddToShapeSetRequested()
        {
            CutoutCut cut = IsCutsModeActive ? FindSelectedCut() : null;
            if (cut == null)
            {
                return;
            }

            HashSet<string> problemIds = ProblemCutIds(CutoutCutValidation.FindProblems(workingCopy));
            if (problemIds.Contains(cut.stableId))
            {
                RaiseStatus("Fix the problem on " + cut.Address + " before adding it to a shape set.", ToolkitStatusTone.Error);
                return;
            }

            string cutAddress = cut.Address;
            // A shape set references the saved asset, so it must hold the cut exactly as shown; saving also re-binds a fresh working copy.
            RaiseSaveCutoutRequested();
            CutoutAsset savedCutout = ShapeSetFusePopup.FindSavedCutoutFor(workingCopy);
            if (savedCutout == null)
            {
                RaiseStatus("Save the cutout with a mesh path first: a shape set references the saved cutout.", ToolkitStatusTone.Error);
                return;
            }

            ShapeSetFusePopup.ShowForCut(savedCutout, cutAddress);
        }
    }
}
