// Copyright (c) 2026 Spencer Park. All rights reserved.

using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace DotsAnimationToolkit.Editor
{
    /// <summary>The Arrays mode's slice list: layer order, thumbnails, rename, duplicate, delete, and a drop target that makes one slice per image.</summary>
    public sealed class TextureArraySliceListColumn : VisualElement
    {
        // List position of the newly selected slice.
        public event Action<int> SliceSelected;

        // List position and the name exactly as typed; the host validates.
        public event Action<int, string> SliceRenameRequested;

        public event Action<int> SliceDeleteRequested;
        public event Action<int> SliceDuplicateRequested;

        // Raised after the list view already moved the slice inside the working list.
        public event Action<string, int> SliceMoved;

        public event Action<IReadOnlyList<Texture2D>> ImagesDropped;
        public event Action AddEmptySliceRequested;

        public Func<TextureArraySliceRecipe, Texture> ThumbnailProvider { get; set; }

        private const string InvalidNameTooltip = "Every slice needs a unique name without '/'";
        private const string RowElementName = "texture-array-slice-row";
        private const string NameElementName = "texture-array-slice-name";

        private readonly Label titleLabel;
        private readonly ListView sliceListView;
        private readonly ToolkitEmptyListSurface emptyListSurface;
        private readonly Button duplicateButton;
        private readonly Button deleteButton;
        private readonly Label footerLabel;
        private readonly List<TextureArraySliceRecipe> emptySlices = new List<TextureArraySliceRecipe>();
        private readonly HashSet<string> invalidStableIds = new HashSet<string>();

        private List<TextureArraySliceRecipe> slices;
        private IReadOnlyList<string> validationMessages = Array.Empty<string>();

        public TextureArraySliceListColumn()
        {
            name = "texture-array-slice-column";
            AddToClassList("toolkit-column");
            AddToClassList("toolkit-column--raised");
            style.width = 220f;
            style.flexShrink = 0f;

            VisualElement paneHeader = ToolkitChrome.MakePaneHeader("Slices (0)", out titleLabel, out VisualElement actionsRow);
            titleLabel.name = "texture-array-slice-title";
            paneHeader.style.flexShrink = 0f;
            Add(paneHeader);

            Button addButton = ToolkitChrome.MakeIconSquare(
                () => AddEmptySliceRequested?.Invoke(), "d_Toolbar Plus", "Add an empty slice");
            addButton.name = "texture-array-slice-add-button";
            duplicateButton = ToolkitChrome.MakeIconSquare(
                RequestDuplicateSelected, "d_TreeEditor.Duplicate", "Duplicate the selected slice");
            duplicateButton.name = "texture-array-slice-duplicate-button";
            deleteButton = ToolkitChrome.MakeDestructiveIconSquare(
                RequestDeleteSelected, ToolkitIcons.Trash, "Delete the selected slice");
            deleteButton.name = "texture-array-slice-delete-button";
            VisualElement actionsRun = ToolkitChrome.MakeIconSquareRun("texture-array-slice-actions-run");
            actionsRun.Add(addButton);
            actionsRun.Add(duplicateButton);
            actionsRun.Add(deleteButton);
            actionsRow.Add(actionsRun);

            sliceListView = new ListView();
            sliceListView.name = "texture-array-slice-list";
            sliceListView.fixedItemHeight = 32f;
            sliceListView.selectionType = SelectionType.Single;
            sliceListView.reorderable = true;
            sliceListView.reorderMode = ListViewReorderMode.Simple;
            sliceListView.style.flexGrow = 1f;
            sliceListView.style.marginTop = 4f;
            sliceListView.makeItem = MakeSliceRow;
            sliceListView.bindItem = BindSliceRow;
            sliceListView.itemsSource = emptySlices;
            sliceListView.itemIndexChanged += OnSliceIndexChanged;
            sliceListView.selectionChanged += OnSliceSelectionChanged;
            sliceListView.RegisterCallback<KeyDownEvent>(OnSliceListKeyDown);
            sliceListView.AddToClassList("toolkit-list-surface");
            Add(sliceListView);

            emptyListSurface = new ToolkitEmptyListSurface("texture-array-slice-empty", sliceListView);
            emptyListSurface.style.marginTop = 4f;
            Add(emptyListSurface);

            VisualElement footerRow = ToolkitChrome.MakeStatusRow(out footerLabel, out VisualElement footerActions, true);
            footerRow.name = "texture-array-slice-footer";
            footerRow.style.flexShrink = 0f;
            Add(footerRow);

            RegisterCallback<DragUpdatedEvent>(OnDragUpdated);
            RegisterCallback<DragPerformEvent>(OnDragPerformed);

            RefreshRows();
        }

        // The working recipe's own list: a reorder mutates it in place. Null means no array is open.
        public void SetSlices(List<TextureArraySliceRecipe> workingSlices)
        {
            slices = workingSlices;
            sliceListView.SetSelectionWithoutNotify(Array.Empty<int>());
            RefreshRows();
        }

        public void SelectSliceWithoutNotify(int listPosition)
        {
            if (slices == null || listPosition < 0 || listPosition >= slices.Count)
            {
                sliceListView.SetSelectionWithoutNotify(Array.Empty<int>());
            }
            else
            {
                sliceListView.SetSelectionWithoutNotify(new int[] { listPosition });
                sliceListView.ScrollToItem(listPosition);
            }

            UpdateSelectionButtons();
        }

        public void RefreshRows()
        {
            int sliceCount = slices != null ? slices.Count : 0;
            titleLabel.text = "Slices (" + sliceCount.ToString() + ")";
            sliceListView.itemsSource = slices != null ? slices : emptySlices;
            sliceListView.RefreshItems();
            UpdateSelectionButtons();
            UpdateFooter();

            if (sliceCount > 0)
            {
                emptyListSurface.Hide();
            }
            else if (slices == null)
            {
                emptyListSurface.Show("No array open", "Select or create an array recipe on the left.", null, null);
            }
            else
            {
                emptyListSurface.Show(
                    "No slices yet", "Drop images here: each becomes a slice with R, G, B and A wired straight through.",
                    "Add Slice", () => AddEmptySliceRequested?.Invoke());
            }
        }

        public void SetInvalidSliceIds(ICollection<string> invalidStableIdsToShow)
        {
            invalidStableIds.Clear();
            if (invalidStableIdsToShow != null)
            {
                foreach (string stableId in invalidStableIdsToShow)
                {
                    invalidStableIds.Add(stableId);
                }
            }

            sliceListView.RefreshItems();
        }

        public void SetValidationMessages(IReadOnlyList<string> messages)
        {
            validationMessages = messages ?? Array.Empty<string>();
            UpdateFooter();
        }

        private void UpdateFooter()
        {
            if (slices == null)
            {
                ToolkitChrome.SetStatus(footerLabel, string.Empty, ToolkitStatusTone.Neutral);
                footerLabel.tooltip = string.Empty;
                return;
            }

            if (validationMessages.Count == 0)
            {
                ToolkitChrome.SetStatus(footerLabel, slices.Count.ToString() + " slices, ready to bake", ToolkitStatusTone.Ok);
                footerLabel.tooltip = string.Empty;
                return;
            }

            string joinedMessages = string.Join(" ", validationMessages);
            ToolkitChrome.SetStatus(footerLabel, joinedMessages, ToolkitStatusTone.Error);
            footerLabel.tooltip = joinedMessages;
        }

        private void UpdateSelectionButtons()
        {
            bool hasSelection = slices != null && sliceListView.selectedIndex >= 0 && sliceListView.selectedIndex < slices.Count;
            duplicateButton.SetEnabled(hasSelection);
            deleteButton.SetEnabled(hasSelection);
        }

        private void RequestDuplicateSelected()
        {
            if (sliceListView.selectedIndex >= 0)
            {
                SliceDuplicateRequested?.Invoke(sliceListView.selectedIndex);
            }
        }

        private void RequestDeleteSelected()
        {
            if (sliceListView.selectedIndex >= 0)
            {
                SliceDeleteRequested?.Invoke(sliceListView.selectedIndex);
            }
        }

        private VisualElement MakeSliceRow()
        {
            VisualElement itemSlot = ToolkitChrome.MakeListRowSlot(RowElementName, out VisualElement row);
            row.style.flexDirection = FlexDirection.Row;
            row.style.alignItems = Align.Center;
            row.AddToClassList("toolkit-list-row--media");
            row.userData = -1;

            Image thumbnailImage = new Image();
            thumbnailImage.name = "texture-array-slice-thumbnail";
            thumbnailImage.scaleMode = ScaleMode.ScaleToFit;
            thumbnailImage.style.width = 24f;
            thumbnailImage.style.height = 24f;
            thumbnailImage.style.flexShrink = 0f;
            row.Add(thumbnailImage);

            Label nameLabel = new Label();
            nameLabel.name = NameElementName;
            nameLabel.AddToClassList("toolkit-list-row__title");
            nameLabel.style.flexGrow = 1f;
            nameLabel.style.flexShrink = 1f;
            nameLabel.style.minWidth = 0f;
            nameLabel.RegisterCallback<MouseDownEvent>(mouseDownEvent =>
            {
                if (mouseDownEvent.clickCount != 2)
                {
                    return;
                }

                mouseDownEvent.StopPropagation();
                BeginRename(row);
            });
            row.Add(nameLabel);

            Label invalidBadge = ToolkitChrome.MakeBadge("name", ToolkitStatusTone.Error);
            invalidBadge.name = "texture-array-slice-invalid-badge";
            invalidBadge.tooltip = InvalidNameTooltip;
            invalidBadge.style.flexShrink = 0f;
            invalidBadge.style.display = DisplayStyle.None;
            row.Add(invalidBadge);

            Label indexLabel = new Label();
            indexLabel.name = "texture-array-slice-index";
            indexLabel.AddToClassList("toolkit-list-row__meta");
            indexLabel.style.flexShrink = 0f;
            row.Add(indexLabel);

            row.AddManipulator(new ContextualMenuManipulator(contextEvent =>
            {
                int rowPosition = (int)row.userData;
                if (rowPosition < 0)
                {
                    return;
                }

                contextEvent.menu.AppendAction("Rename", action => BeginRename(row));
                contextEvent.menu.AppendAction("Duplicate", action => SliceDuplicateRequested?.Invoke(rowPosition));
                contextEvent.menu.AppendAction("Delete", action => SliceDeleteRequested?.Invoke(rowPosition));
            }));

            return itemSlot;
        }

        private void BindSliceRow(VisualElement element, int listPosition)
        {
            VisualElement row = element.Q<VisualElement>(RowElementName);
            if (slices == null || listPosition < 0 || listPosition >= slices.Count)
            {
                row.userData = -1;
                return;
            }

            TextureArraySliceRecipe slice = slices[listPosition];
            row.userData = listPosition;

            Image thumbnailImage = row.Q<Image>("texture-array-slice-thumbnail");
            thumbnailImage.image = ThumbnailProvider != null ? ThumbnailProvider(slice) : null;

            Label nameLabel = row.Q<Label>(NameElementName);
            string displayName = string.IsNullOrEmpty(slice.name) ? "(unnamed)" : slice.name;
            nameLabel.text = displayName;
            nameLabel.tooltip = displayName;

            Label invalidBadge = row.Q<Label>("texture-array-slice-invalid-badge");
            invalidBadge.style.display = invalidStableIds.Contains(slice.stableId) ? DisplayStyle.Flex : DisplayStyle.None;

            row.Q<Label>("texture-array-slice-index").text = "#" + listPosition.ToString();
        }

        private void BeginRename(VisualElement row)
        {
            int rowPosition = (int)row.userData;
            if (slices == null || rowPosition < 0 || rowPosition >= slices.Count)
            {
                return;
            }

            Label nameLabel = row.Q<Label>(NameElementName);
            InlineRenameEditing.Begin(
                nameLabel, slices[rowPosition].name, newName => SliceRenameRequested?.Invoke(rowPosition, newName));
        }

        private void OnSliceIndexChanged(int oldListPosition, int newListPosition)
        {
            if (slices == null || newListPosition < 0 || newListPosition >= slices.Count)
            {
                return;
            }

            SliceMoved?.Invoke(slices[newListPosition].stableId, newListPosition);
        }

        private void OnSliceSelectionChanged(IEnumerable<object> selectedItems)
        {
            UpdateSelectionButtons();
            if (sliceListView.selectedIndex >= 0)
            {
                SliceSelected?.Invoke(sliceListView.selectedIndex);
            }
        }

        private void OnSliceListKeyDown(KeyDownEvent keyDownEvent)
        {
            if (keyDownEvent.keyCode == KeyCode.Delete || keyDownEvent.keyCode == KeyCode.Backspace)
            {
                RequestDeleteSelected();
                keyDownEvent.StopPropagation();
                return;
            }

            if (keyDownEvent.keyCode == KeyCode.F2)
            {
                int selectedPosition = sliceListView.selectedIndex;
                List<VisualElement> rows = sliceListView.Query<VisualElement>(RowElementName).ToList();
                for (int rowIndex = 0; rowIndex < rows.Count; rowIndex++)
                {
                    if ((int)rows[rowIndex].userData == selectedPosition)
                    {
                        BeginRename(rows[rowIndex]);
                        break;
                    }
                }

                keyDownEvent.StopPropagation();
            }
        }

        private void OnDragUpdated(DragUpdatedEvent dragUpdatedEvent)
        {
            if (ContainsDraggedTexture())
            {
                DragAndDrop.visualMode = DragAndDropVisualMode.Copy;
                dragUpdatedEvent.StopPropagation();
            }
        }

        private void OnDragPerformed(DragPerformEvent dragPerformEvent)
        {
            if (!ContainsDraggedTexture())
            {
                return;
            }

            DragAndDrop.AcceptDrag();

            List<Texture2D> draggedTextures = new List<Texture2D>();
            UnityEngine.Object[] draggedObjects = DragAndDrop.objectReferences;
            for (int objectIndex = 0; objectIndex < draggedObjects.Length; objectIndex++)
            {
                Texture2D draggedTexture = draggedObjects[objectIndex] as Texture2D;
                if (draggedTexture != null)
                {
                    draggedTextures.Add(draggedTexture);
                }
            }

            ImagesDropped?.Invoke(draggedTextures);
            dragPerformEvent.StopPropagation();
        }

        private static bool ContainsDraggedTexture()
        {
            UnityEngine.Object[] draggedObjects = DragAndDrop.objectReferences;
            for (int objectIndex = 0; objectIndex < draggedObjects.Length; objectIndex++)
            {
                if (draggedObjects[objectIndex] is Texture2D)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
