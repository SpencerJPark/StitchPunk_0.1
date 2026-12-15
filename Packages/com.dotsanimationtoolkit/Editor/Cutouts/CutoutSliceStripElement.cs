// Copyright (c) 2026 Spencer Park. All rights reserved.
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace DotsAnimationToolkit.Editor
{
    /// <summary>Horizontal row of slice tiles (thumbnail, name, cut count) used to pick which Texture2DArray slice the canvas shows.</summary>
    public sealed class CutoutSliceStripElement : VisualElement
    {
        private const string TileClassName = "toolkit-list-row";
        private const string TileSelectedClassName = "toolkit-list-row--selected";
        private const float ThumbnailSizePoints = 40f;
        private const float CaptionHeightPoints = 12f;
        private const float TileWidthPoints = 52f;
        private const float StripHeightPoints = 68f;
        private const float TileGapPoints = 4f;

        private readonly ScrollView scrollView;
        private readonly List<VisualElement> tiles = new List<VisualElement>();
        private int selectedSliceIndex = -1;

        public event Action<int> SliceSelected;

        public int SelectedSliceIndex => selectedSliceIndex;

        public CutoutSliceStripElement()
        {
            name = "cutouts-slice-strip";
            style.flexShrink = 0f; // A104: fixed strip beside a growing viewport must not shrink
            style.flexGrow = 0f;
            style.height = StripHeightPoints;

            scrollView = new ScrollView(ScrollViewMode.Horizontal);
            scrollView.style.flexGrow = 1f;
            scrollView.contentContainer.style.flexDirection = FlexDirection.Row;
            scrollView.contentContainer.style.paddingLeft = 4f;
            scrollView.contentContainer.style.paddingTop = 2f;
            Add(scrollView);
        }

        public void SetSlices(IReadOnlyList<Texture> thumbnails, IReadOnlyList<string> sliceNames, IReadOnlyList<int> cutCountPerSlice, IReadOnlyList<bool> sliceHasProblem)
        {
            scrollView.contentContainer.Clear();
            tiles.Clear();

            int sliceCount = sliceNames != null ? sliceNames.Count : 0;
            for (int sliceIndex = 0; sliceIndex < sliceCount; sliceIndex++)
            {
                Texture thumbnail = thumbnails != null && sliceIndex < thumbnails.Count ? thumbnails[sliceIndex] : null;
                int cutCount = cutCountPerSlice != null && sliceIndex < cutCountPerSlice.Count ? cutCountPerSlice[sliceIndex] : 0;
                bool hasProblem = sliceHasProblem != null && sliceIndex < sliceHasProblem.Count && sliceHasProblem[sliceIndex];
                VisualElement tile = BuildTile(sliceIndex, thumbnail, sliceNames[sliceIndex], cutCount, hasProblem);
                tiles.Add(tile);
                scrollView.contentContainer.Add(tile);
            }

            ApplySelectionClasses();
        }

        public void SetSelectedSlice(int sliceIndex)
        {
            selectedSliceIndex = sliceIndex;
            ApplySelectionClasses();
        }

        private VisualElement BuildTile(int sliceIndex, Texture thumbnail, string sliceName, int cutCount, bool hasProblem)
        {
            VisualElement tile = new VisualElement { name = "cutouts-slice-tile-" + sliceIndex };
            tile.AddToClassList(TileClassName);
            tile.style.flexDirection = FlexDirection.Column;
            tile.style.flexShrink = 0f;
            tile.style.width = TileWidthPoints;
            tile.style.paddingLeft = 2f;
            tile.style.paddingRight = 2f;
            tile.style.paddingTop = 2f;
            tile.style.paddingBottom = 0f;
            tile.style.marginRight = TileGapPoints;
            tile.tooltip = sliceName;

            VisualElement thumbnailHolder = new VisualElement();
            thumbnailHolder.style.width = ThumbnailSizePoints;
            thumbnailHolder.style.height = ThumbnailSizePoints;
            thumbnailHolder.style.alignSelf = Align.Center;
            thumbnailHolder.style.flexShrink = 0f;

            Image image = new Image { image = thumbnail, scaleMode = ScaleMode.ScaleToFit };
            image.style.flexGrow = 1f;
            image.pickingMode = PickingMode.Ignore;
            thumbnailHolder.Add(image);

            if (hasProblem || cutCount > 0)
            {
                Label badge = hasProblem
                    ? ToolkitChrome.MakeBadge("!", ToolkitStatusTone.Error)
                    : ToolkitChrome.MakeBadge(cutCount.ToString(), ToolkitStatusTone.Neutral);
                badge.style.position = Position.Absolute;
                badge.style.top = 0f;
                badge.style.right = 0f;
                badge.pickingMode = PickingMode.Ignore;
                thumbnailHolder.Add(badge);
            }

            Label caption = new Label(sliceName);
            caption.tooltip = sliceName;
            caption.style.height = CaptionHeightPoints;
            caption.style.marginLeft = 0f;
            caption.style.unityTextAlign = TextAnchor.MiddleCenter;
            caption.AddToClassList("toolkit-list-row__meta"); // meta text size from the shared layer
            caption.style.whiteSpace = WhiteSpace.NoWrap;
            caption.style.overflow = Overflow.Hidden;
            caption.style.textOverflow = TextOverflow.Ellipsis;
            caption.pickingMode = PickingMode.Ignore;

            tile.Add(thumbnailHolder);
            tile.Add(caption);

            int capturedIndex = sliceIndex;
            tile.RegisterCallback<PointerDownEvent>(pointerEvent =>
            {
                if (pointerEvent.button != 0)
                {
                    return;
                }

                SetSelectedSlice(capturedIndex);
                SliceSelected?.Invoke(capturedIndex);
                pointerEvent.StopPropagation();
            });
            return tile;
        }

        private void ApplySelectionClasses()
        {
            for (int tileIndex = 0; tileIndex < tiles.Count; tileIndex++)
            {
                tiles[tileIndex].EnableInClassList(TileSelectedClassName, tileIndex == selectedSliceIndex);
            }
        }
    }
}
