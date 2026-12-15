// Copyright (c) 2026 Spencer Park. All rights reserved.
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace DotsAnimationToolkit.Editor
{
    public sealed class CutoutCutsCard : VisualElement
    {
        private const int MinimumVertexBudget = 3;
        private const int MaximumVertexBudget = 64;
        private const string RowSelectedClassName = "toolkit-list-row--selected";

        private readonly VisualElement problemContainer;
        private readonly VisualElement listContainer;
        private readonly VisualElement propertiesContainer;
        private readonly IntegerField vertexBudgetField;
        private readonly VisualElement kindSegmented;
        private readonly Vector2Field pivotField;
        private readonly Button splitByIslandsButton;
        private readonly Button mergeButton;
        private readonly Button saveMeshButton;
        private readonly Button deleteButton;
        private readonly Button saveAllMeshesButton;

        private string shownSliceName = string.Empty;
        private IReadOnlyList<CutoutCut> shownCuts = new List<CutoutCut>();
        private IReadOnlyList<int> shownSelection = new List<int>();
        private bool isRenameActive;
        private bool areRowsStale;

        public event Action FindIslandsOnSliceRequested;
        public event Action FindIslandsOnAllSlicesRequested;
        public event Action<int, bool> CutRowClicked;
        public event Action<int, string> CutRenameRequested;
        public event Action<int> VertexBudgetChanged;
        public event Action<CutoutCutKind> KindChanged;
        public event Action<Vector2> PivotChanged;
        public event Action SplitByIslandsRequested;
        public event Action MergeRequested;
        public event Action DeleteRequested;
        public event Action SaveMeshRequested;
        public event Action SaveAllMeshesRequested;

        public CutoutCutsCard()
        {
            name = "cutouts-card-cuts";
            VisualElement card = ToolkitChrome.MakeCard("cutouts-card-cuts", "Cuts", out VisualElement body, out _);
            card.name = "cutouts-card-cuts-inner";
            Add(card);

            problemContainer = new VisualElement { name = "cutouts-cuts-problems" };
            problemContainer.style.flexDirection = FlexDirection.Column;
            problemContainer.style.flexShrink = 0f;
            body.Add(problemContainer);

            VisualElement findActionsRow = new VisualElement { name = "cutouts-cuts-find-actions" };
            findActionsRow.AddToClassList("toolkit-action-run");
            findActionsRow.style.flexShrink = 0f;
            findActionsRow.Add(ToolkitChrome.MakeSecondaryAction(() => FindIslandsOnSliceRequested?.Invoke(), "d_Search Icon",
                "Find islands: one cut per island of art on this slice. Cuts you drew stay.", "Find islands"));
            findActionsRow.Add(ToolkitChrome.MakeGhostAction(() => FindIslandsOnAllSlicesRequested?.Invoke(), "d_Search Icon",
                "Find islands on every slice of the array.", "All slices"));
            body.Add(findActionsRow);

            listContainer = new VisualElement { name = "cutouts-cuts-list" };
            listContainer.style.flexDirection = FlexDirection.Column;
            listContainer.style.flexShrink = 0f;
            body.Add(listContainer);

            propertiesContainer = new VisualElement { name = "cutouts-cuts-properties" };
            propertiesContainer.style.flexDirection = FlexDirection.Column;
            propertiesContainer.style.flexShrink = 0f;
            body.Add(propertiesContainer);

            // Delayed: commits on Enter/blur so typing "12" is not clamped to 3 after the "1".
            vertexBudgetField = new IntegerField { name = "cutouts-cut-vertex-budget", isDelayed = true };
            vertexBudgetField.RegisterValueChangedCallback((ChangeEvent<int> changeEvent) =>
            {
                int clampedBudget = Mathf.Clamp(changeEvent.newValue, MinimumVertexBudget, MaximumVertexBudget);
                vertexBudgetField.SetValueWithoutNotify(clampedBudget);
                VertexBudgetChanged?.Invoke(clampedBudget);
            });
            propertiesContainer.Add(ToolkitChrome.MakePropertyRow("Vertices", vertexBudgetField,
                "The most corners this cut's outline may use (3 to 64)."));

            kindSegmented = ToolkitChrome.MakeSegmentedControl("cutouts-cut-kind", new string[] { "Outline", "Hull" }, 0,
                (int selectedIndex) => KindChanged?.Invoke((CutoutCutKind)selectedIndex));
            propertiesContainer.Add(ToolkitChrome.MakePropertyRow("Kind", kindSegmented,
                "Outline follows the art's edge, dents included. Hull wraps it in a convex shape."));

            pivotField = new Vector2Field { name = "cutouts-cut-pivot", isDelayed = true };
            pivotField.RegisterValueChangedCallback((ChangeEvent<Vector2> changeEvent) => PivotChanged?.Invoke(changeEvent.newValue));
            propertiesContainer.Add(ToolkitChrome.MakePropertyRow("Pivot (px)", pivotField,
                "This cut's mesh (0,0,0), in the slice's pixels: the part rotates about it."));

            VisualElement selectionActionsRow = new VisualElement { name = "cutouts-cuts-selection-actions" };
            selectionActionsRow.AddToClassList("toolkit-action-run");
            selectionActionsRow.style.flexShrink = 0f;
            splitByIslandsButton = ToolkitChrome.MakeSecondaryAction(() => SplitByIslandsRequested?.Invoke(), "d_Grid.FillTool",
                "Split the selected cut into one cut per island of art inside it.", "Split by islands");
            mergeButton = ToolkitChrome.MakeSecondaryAction(() => MergeRequested?.Invoke(), "d_Linked",
                "Merge the two selected cuts into one.", "Merge");
            saveMeshButton = ToolkitChrome.MakeSecondaryAction(() => SaveMeshRequested?.Invoke(), "d_SaveAs",
                "Write this cut's mesh asset.", "Save mesh");
            deleteButton = ToolkitChrome.MakeDestructiveIconSquare(() => DeleteRequested?.Invoke(), "d_TreeEditor.Trash",
                "Delete the selected cuts");
            selectionActionsRow.Add(splitByIslandsButton);
            selectionActionsRow.Add(mergeButton);
            selectionActionsRow.Add(saveMeshButton);
            selectionActionsRow.Add(deleteButton);
            body.Add(selectionActionsRow);

            saveAllMeshesButton = ToolkitChrome.MakeGhostAction(() => SaveAllMeshesRequested?.Invoke(), "d_SaveAs",
                "Write a mesh asset for every cut on this slice.", "Save all meshes");
            saveAllMeshesButton.style.flexShrink = 0f;
            body.Add(saveAllMeshesButton);
        }

        public void ShowSlice(string sliceName, IReadOnlyList<CutoutCut> cutsOfSlice, IReadOnlyList<int> selectedIndices, IReadOnlyList<string> problemMessages)
        {
            shownSliceName = sliceName ?? string.Empty;
            shownCuts = cutsOfSlice ?? new List<CutoutCut>();
            shownSelection = selectedIndices ?? new List<int>();

            RebuildProblemLines(problemMessages);

            if (isRenameActive)
            {
                areRowsStale = true;
            }
            else
            {
                RebuildRows();
            }

            UpdatePropertyFields();
            UpdateActionStates();
        }

        private void RebuildProblemLines(IReadOnlyList<string> problemMessages)
        {
            problemContainer.Clear();
            int problemCount = problemMessages == null ? 0 : problemMessages.Count;
            problemContainer.style.display = problemCount > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            for (int problemIndex = 0; problemIndex < problemCount; problemIndex++)
            {
                Label badge = ToolkitChrome.MakeBadge(problemMessages[problemIndex], ToolkitStatusTone.Error);
                badge.style.whiteSpace = WhiteSpace.Normal;
                badge.style.flexShrink = 0f;
                problemContainer.Add(badge);
            }
        }

        private void RebuildRows()
        {
            areRowsStale = false;
            listContainer.Clear();

            if (shownCuts.Count == 0)
            {
                listContainer.Add(ToolkitChrome.MakeHint("No cuts on " + shownSliceName + " yet. Find islands, or draw one on the canvas."));
                return;
            }

            for (int cutIndex = 0; cutIndex < shownCuts.Count; cutIndex++)
            {
                listContainer.Add(MakeCutRow(cutIndex, shownCuts[cutIndex], IsSelectedIndex(cutIndex)));
            }
        }

        private bool IsSelectedIndex(int cutIndex)
        {
            for (int selectionPosition = 0; selectionPosition < shownSelection.Count; selectionPosition++)
            {
                if (shownSelection[selectionPosition] == cutIndex)
                {
                    return true;
                }
            }

            return false;
        }

        private VisualElement MakeCutRow(int cutIndex, CutoutCut cut, bool isSelected)
        {
            VisualElement slot = ToolkitChrome.MakeListRowSlot("cutouts-cut-row-" + cutIndex.ToString(), out VisualElement row);
            slot.style.flexShrink = 0f;
            row.style.flexShrink = 0f;
            row.EnableInClassList(RowSelectedClassName, isSelected);

            Label titleLabel = new Label(cut.name) { name = "cutouts-cut-row-title" };
            titleLabel.AddToClassList("toolkit-list-row__title");
            titleLabel.tooltip = cut.name + " (double-click to rename)";
            row.Add(titleLabel);

            int vertexCount = cut.outlinePixels == null ? 0 : cut.outlinePixels.Count;
            Label metaLabel = new Label(vertexCount.ToString() + " verts · " + cut.kind.ToString() + " · " + (cut.isFoundByIslandFinder ? "found" : "drawn"));
            metaLabel.AddToClassList("toolkit-list-row__meta");
            row.Add(metaLabel);

            string currentName = cut.name;
            row.RegisterCallback<ClickEvent>((ClickEvent clickEvent) =>
            {
                if (clickEvent.clickCount >= 2)
                {
                    BeginRename(cutIndex, row, titleLabel, currentName);
                    return;
                }

                bool isAdditive = clickEvent.ctrlKey || clickEvent.commandKey || clickEvent.shiftKey;
                CutRowClicked?.Invoke(cutIndex, isAdditive);
            });
            return slot;
        }

        private void BeginRename(int cutIndex, VisualElement row, Label titleLabel, string currentName)
        {
            if (isRenameActive)
            {
                return;
            }

            isRenameActive = true;
            bool isFinished = false;

            TextField renameField = new TextField { name = "cutouts-cut-rename" };
            renameField.SetValueWithoutNotify(currentName);
            renameField.style.flexGrow = 1f;
            renameField.style.flexShrink = 1f;
            titleLabel.style.display = DisplayStyle.None;
            row.Insert(row.IndexOf(titleLabel), renameField);

            Action<bool> finishRename = (bool isCommitted) =>
            {
                if (isFinished)
                {
                    return;
                }

                isFinished = true;
                isRenameActive = false;
                string typedName = renameField.value;
                renameField.RemoveFromHierarchy();
                titleLabel.style.display = DisplayStyle.Flex;

                if (isCommitted && typedName != currentName)
                {
                    CutRenameRequested?.Invoke(cutIndex, typedName);
                }

                if (areRowsStale)
                {
                    RebuildRows();
                }
            };

            // Trickle: the inner text input would otherwise swallow Enter/Escape before this field sees them.
            renameField.RegisterCallback<KeyDownEvent>((KeyDownEvent keyEvent) =>
            {
                if (keyEvent.keyCode == KeyCode.Return || keyEvent.keyCode == KeyCode.KeypadEnter)
                {
                    keyEvent.StopPropagation();
                    finishRename(true);
                }
                else if (keyEvent.keyCode == KeyCode.Escape)
                {
                    keyEvent.StopPropagation();
                    finishRename(false);
                }
            }, TrickleDown.TrickleDown);
            renameField.RegisterCallback<FocusOutEvent>((FocusOutEvent focusOutEvent) => finishRename(true));

            renameField.schedule.Execute(() =>
            {
                renameField.Focus();
                renameField.SelectAll();
            });
        }

        private void UpdatePropertyFields()
        {
            bool isSingleSelection = shownSelection.Count == 1 && shownSelection[0] >= 0 && shownSelection[0] < shownCuts.Count;
            propertiesContainer.style.display = isSingleSelection ? DisplayStyle.Flex : DisplayStyle.None;
            if (!isSingleSelection)
            {
                return;
            }

            CutoutCut selectedCut = shownCuts[shownSelection[0]];
            if (!IsInteracting(vertexBudgetField))
            {
                vertexBudgetField.SetValueWithoutNotify(selectedCut.vertexBudget);
            }

            if (!IsInteracting(kindSegmented))
            {
                ToolkitChrome.SetSegmentedSelection(kindSegmented, (int)selectedCut.kind);
            }

            if (!IsInteracting(pivotField))
            {
                pivotField.SetValueWithoutNotify(selectedCut.pivotPixels);
            }
        }

        private void UpdateActionStates()
        {
            int selectedCount = shownSelection.Count;
            splitByIslandsButton.SetEnabled(selectedCount == 1);
            mergeButton.SetEnabled(selectedCount == 2);
            saveMeshButton.SetEnabled(selectedCount == 1);
            deleteButton.SetEnabled(selectedCount >= 1);
            saveAllMeshesButton.style.display = shownCuts.Count > 0 ? DisplayStyle.Flex : DisplayStyle.None;
        }

        // Never rewrite a field the user is typing in or dragging (AnimationToolkit.md: never rebuild a pane from a value-changed callback).
        private static bool IsInteracting(VisualElement element)
        {
            if (element.panel == null)
            {
                return false;
            }

            VisualElement focused = element.panel.focusController?.focusedElement as VisualElement;
            if (focused != null && (focused == element || element.Contains(focused)))
            {
                return true;
            }

            VisualElement capturing = element.panel.GetCapturingElement(PointerId.mousePointerId) as VisualElement;
            return capturing != null && (capturing == element || element.Contains(capturing));
        }
    }
}
