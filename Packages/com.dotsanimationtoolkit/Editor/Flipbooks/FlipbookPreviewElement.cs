// Copyright (c) 2026 Spencer Park. All rights reserved.

using System;
using System.Collections.Generic;
using DotsAnimationToolkit.Authoring;
using UnityEngine;
using UnityEngine.UIElements;

namespace DotsAnimationToolkit.Editor
{
    /// <summary>The contact sheet: every frame of a flipbook as a thumbnail in layer order, the only way to see a Texture2DArray's layers.</summary>
    public sealed class FlipbookPreviewElement : VisualElement, IDisposable
    {
        public const float DefaultThumbnailSize = 64f;
        public const float MinimumThumbnailSize = 24f;
        public const float MaximumThumbnailSize = 256f;

        private const string HoverDefaultText = "Hover a frame to name it.";
        private const string SelectedCellClassName = "flipbook-preview-cell--selected";

        public static string DefaultHoverText { get { return HoverDefaultText; } }

        private static readonly Color SelectedBorderColor = new Color(0.24f, 0.70f, 0.68f);
        private static readonly Color CellBorderColor = new Color(0.35f, 0.35f, 0.35f);
        private static readonly Color CellBackgroundColor = new Color(0.15f, 0.15f, 0.15f);

        // The list position of the clicked thumbnail.
        public event Action<int> FrameClicked;

        // Fires whenever the hover hint text changes, so a host column can show it in its own footer.
        public event Action<string> HoverTextChanged;

        private readonly Label hoverLabel;
        private readonly ScrollView scrollView;
        private readonly VisualElement frameContainer;
        private readonly List<VisualElement> cellElements = new List<VisualElement>();
        private readonly List<VisualElement> slotElements = new List<VisualElement>();

        private readonly FlipbookLayerThumbnailCache layerThumbnailCache = new FlipbookLayerThumbnailCache();

        private FlipbookAsset flipbookAsset;
        private float thumbnailSize = DefaultThumbnailSize;
        private int highlightedListPosition = -1;

        public FlipbookPreviewElement()
        {
            this.name = "flipbook-preview";
            this.style.flexGrow = 1f;

            this.hoverLabel = new Label(HoverDefaultText)
            {
                name = "flipbook-preview-hover",
            };

            this.frameContainer = new VisualElement();
            this.frameContainer.style.flexDirection = FlexDirection.Row;
            this.frameContainer.style.flexWrap = Wrap.Wrap;

            this.scrollView = new ScrollView(ScrollViewMode.Vertical);
            this.scrollView.style.flexGrow = 1f;
            this.scrollView.Add(this.frameContainer);
            this.Add(this.scrollView);
        }

        private void SetHoverText(string hoverText)
        {
            this.hoverLabel.text = hoverText;
            this.HoverTextChanged?.Invoke(hoverText);
        }

        public void SetFlipbook(FlipbookAsset flipbook)
        {
            this.layerThumbnailCache.Clear();
            this.flipbookAsset = flipbook;
            this.Refresh();
        }

        public void Dispose()
        {
            this.layerThumbnailCache.Dispose();
        }

        public void SetThumbnailSize(float thumbnailPixels)
        {
            this.thumbnailSize = Mathf.Clamp(thumbnailPixels, MinimumThumbnailSize, MaximumThumbnailSize);

            foreach (VisualElement cellElement in this.cellElements)
            {
                cellElement.style.width = this.thumbnailSize;
                cellElement.style.height = this.thumbnailSize;
            }

            foreach (VisualElement slotElement in this.slotElements)
            {
                slotElement.style.width = this.thumbnailSize;
            }
        }

        public void Refresh()
        {
            this.frameContainer.Clear();
            this.cellElements.Clear();
            this.slotElements.Clear();
            this.SetHoverText(HoverDefaultText);

            if (this.flipbookAsset == null)
            {
                this.frameContainer.Add(new Label("No flipbook selected."));
                return;
            }

            if (this.flipbookAsset.frames == null || this.flipbookAsset.frames.Count == 0)
            {
                this.frameContainer.Add(new Label("No frames yet."));
                return;
            }

            int layersPerLook = this.flipbookAsset.LayersPerLook;
            bool groupByLook = layersPerLook > 1;
            Dictionary<int, int> framesPerLook = new Dictionary<int, int>();
            if (groupByLook)
            {
                foreach (FlipbookFrame countedFrame in this.flipbookAsset.frames)
                {
                    this.flipbookAsset.DescribeLayer(countedFrame.index, out int countedLook, out int countedState, out int countedDrawing);
                    framesPerLook.TryGetValue(countedLook, out int countedSoFar);
                    framesPerLook[countedLook] = countedSoFar + 1;
                }
            }

            VisualElement lookGroup = null;
            VisualElement stateGroup = null;
            int currentLookIndex = -1;
            int previousStateIndex = -1;

            for (int listPosition = 0; listPosition < this.flipbookAsset.frames.Count; listPosition++)
            {
                FlipbookFrame frame = this.flipbookAsset.frames[listPosition];
                VisualElement parentElement = this.frameContainer;

                if (groupByLook)
                {
                    this.flipbookAsset.DescribeLayer(frame.index, out int lookIndex, out int stateIndex, out int drawingIndex);
                    if (lookGroup == null || lookIndex != currentLookIndex)
                    {
                        currentLookIndex = lookIndex;
                        previousStateIndex = -1;
                        stateGroup = null;
                        lookGroup = new VisualElement();
                        lookGroup.AddToClassList("flipbook-preview-look");
                        lookGroup.AddToClassList(lookIndex % 2 == 0 ? "flipbook-preview-look--even" : "flipbook-preview-look--odd");
                        if (framesPerLook[lookIndex] < layersPerLook)
                        {
                            lookGroup.AddToClassList("flipbook-preview-look--short");
                        }

                        this.frameContainer.Add(lookGroup);
                    }

                    // A state's drawings stay on one line, so a look wraps state by state and never mid-state.
                    if (this.flipbookAsset.statesPerLook > 1 && (stateGroup == null || stateIndex != previousStateIndex))
                    {
                        stateGroup = new VisualElement();
                        stateGroup.AddToClassList("flipbook-preview-state");
                        lookGroup.Add(stateGroup);
                    }

                    previousStateIndex = stateIndex;
                    parentElement = this.flipbookAsset.statesPerLook > 1 ? stateGroup : lookGroup;
                }

                VisualElement cellElement = this.BuildCellElement(frame, listPosition, out VisualElement placedElement);
                this.cellElements.Add(cellElement);
                parentElement.Add(placedElement);
            }

            if (this.highlightedListPosition >= 0 && this.highlightedListPosition < this.cellElements.Count)
            {
                this.ApplyHighlightBorder(this.cellElements[this.highlightedListPosition]);
            }
            else
            {
                this.highlightedListPosition = -1;
            }
        }

        public void HighlightFrame(int listPosition)
        {
            if (this.highlightedListPosition >= 0 && this.highlightedListPosition < this.cellElements.Count)
            {
                this.ClearHighlightBorder(this.cellElements[this.highlightedListPosition]);
            }

            if (listPosition < 0 || listPosition >= this.cellElements.Count)
            {
                this.highlightedListPosition = -1;
                return;
            }

            this.highlightedListPosition = listPosition;
            this.ApplyHighlightBorder(this.cellElements[listPosition]);
        }

        private string DescribeFrame(FlipbookFrame frame)
        {
            if (this.flipbookAsset == null)
            {
                return frame.name + "  #" + frame.index;
            }

            this.flipbookAsset.DescribeLayer(frame.index, out int lookIndex, out int stateIndex, out int drawingIndex);
            string drawingName = this.flipbookAsset.DrawingNameAt(drawingIndex);
            if (this.flipbookAsset.LayersPerLook <= 1 && string.IsNullOrEmpty(drawingName))
            {
                return frame.name + "  #" + frame.index;
            }

            string description = "Look " + (lookIndex + 1);
            if (this.flipbookAsset.statesPerLook > 1)
            {
                description += " · State " + (stateIndex + 1);
            }

            description += " · " + (string.IsNullOrEmpty(drawingName) ? "Drawing " + (drawingIndex + 1) : drawingName);
            description += "  #" + frame.index;

            if (frame.name != frame.index.ToString())
            {
                description = frame.name + "  ·  " + description;
            }

            return description;
        }

        private VisualElement BuildCellElement(FlipbookFrame frame, int listPosition, out VisualElement placedElement)
        {
            string frameDescription = this.DescribeFrame(frame);
            VisualElement cellElement = new VisualElement
            {
                tooltip = frameDescription,
            };
            cellElement.style.width = this.thumbnailSize;
            cellElement.style.height = this.thumbnailSize;
            cellElement.style.marginTop = 2f;
            cellElement.style.marginBottom = 2f;
            cellElement.style.marginLeft = 2f;
            cellElement.style.marginRight = 2f;
            cellElement.style.borderTopWidth = 1f;
            cellElement.style.borderBottomWidth = 1f;
            cellElement.style.borderLeftWidth = 1f;
            cellElement.style.borderRightWidth = 1f;
            this.SetCellBorderColor(cellElement, CellBorderColor);
            cellElement.style.backgroundColor = CellBackgroundColor;

            Texture2D cellTexture = frame.source;
            if (cellTexture == null && this.flipbookAsset != null && this.flipbookAsset.texture != null)
            {
                cellTexture = this.layerThumbnailCache.GetLayerThumbnail(this.flipbookAsset.texture, frame.index, this.flipbookAsset.readMode);
            }

            if (cellTexture != null)
            {
                Image thumbnailImage = new Image
                {
                    image = cellTexture,
                    scaleMode = ScaleMode.ScaleToFit,
                };
                thumbnailImage.style.width = new Length(100f, LengthUnit.Percent);
                thumbnailImage.style.height = new Length(100f, LengthUnit.Percent);
                cellElement.Add(thumbnailImage);
            }
            else
            {
                Label missingLabel = new Label("missing");
                cellElement.Add(missingLabel);
            }

            cellElement.RegisterCallback<PointerEnterEvent>(pointerEnterEvent =>
            {
                this.SetHoverText(frameDescription);
            });
            cellElement.RegisterCallback<PointerLeaveEvent>(pointerLeaveEvent =>
            {
                this.SetHoverText(HoverDefaultText);
            });
            cellElement.RegisterCallback<ClickEvent>(clickEvent =>
            {
                this.HighlightFrame(listPosition);
                this.FrameClicked?.Invoke(listPosition);
            });

            placedElement = cellElement;
            if (this.flipbookAsset != null)
            {
                this.flipbookAsset.DescribeLayer(frame.index, out int lookIndex, out int stateIndex, out int drawingIndex);
                string drawingName = this.flipbookAsset.DrawingNameAt(drawingIndex);
                if (!string.IsNullOrEmpty(drawingName))
                {
                    VisualElement slotElement = new VisualElement();
                    slotElement.AddToClassList("flipbook-preview-cell-slot");
                    slotElement.style.width = this.thumbnailSize;
                    Label captionLabel = new Label(drawingName)
                    {
                        tooltip = drawingName,
                    };
                    captionLabel.AddToClassList("flipbook-preview-cell-caption");
                    slotElement.Add(cellElement);
                    slotElement.Add(captionLabel);
                    this.slotElements.Add(slotElement);
                    placedElement = slotElement;
                }
            }

            return cellElement;
        }

        private void ApplyHighlightBorder(VisualElement cellElement)
        {
            cellElement.style.borderTopWidth = 2f;
            cellElement.style.borderBottomWidth = 2f;
            cellElement.style.borderLeftWidth = 2f;
            cellElement.style.borderRightWidth = 2f;
            this.SetCellBorderColor(cellElement, SelectedBorderColor);
            cellElement.AddToClassList(SelectedCellClassName);
        }

        private void ClearHighlightBorder(VisualElement cellElement)
        {
            cellElement.style.borderTopWidth = 1f;
            cellElement.style.borderBottomWidth = 1f;
            cellElement.style.borderLeftWidth = 1f;
            cellElement.style.borderRightWidth = 1f;
            this.SetCellBorderColor(cellElement, CellBorderColor);
            cellElement.RemoveFromClassList(SelectedCellClassName);
        }

        private void SetCellBorderColor(VisualElement cellElement, Color borderColor)
        {
            cellElement.style.borderTopColor = borderColor;
            cellElement.style.borderBottomColor = borderColor;
            cellElement.style.borderLeftColor = borderColor;
            cellElement.style.borderRightColor = borderColor;
        }
    }
}
