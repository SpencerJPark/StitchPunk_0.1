// Copyright (c) 2026 Spencer Park. All rights reserved.

using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Experimental.GraphView;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace DotsAnimationToolkit.Editor
{
    /// <summary>
    /// Exactly one of these lives in the graph. Each of its four input ports is a channel of the
    /// texture that will be written to disk: wire a source channel into it, or give it a flat value.
    /// </summary>
    public sealed class PackOutputNodeView : Node
    {
        private const float PreviewSize = 256f;

        private readonly Port[] channelPorts = new Port[PackChannelIndex.Count];
        private readonly Toggle[] invertToggles = new Toggle[PackChannelIndex.Count];
        private readonly Slider[] defaultSliders = new Slider[PackChannelIndex.Count];

        private readonly Vector2IntField resolutionField;
        private readonly EnumField previewChannelField;
        private readonly Image previewImage;
        private readonly Label outputPathLabel;

        private readonly ToolbarToggle distanceFieldToggle;
        private readonly Vector2IntField cellsField;
        private readonly DropdownField sourceScaleField;
        private readonly VisualElement cellsRow;
        private readonly VisualElement sourceScaleRow;
        private readonly VisualElement distanceFieldFooter;
        private readonly Label distanceFieldStatusLabel;

        private Texture2D previewTexture;

        public event Action SettingsChanged;
        public event Action MatchLargestSourceRequested;

        /// A texture drop landed on one channel row.
        public event Action<int, IReadOnlyList<Texture2D>> SourceDroppedOnChannel;

        public PackOutputNodeView()
        {
            title = "Pack Output";
            titleContainer.AddToClassList("toolkit-card__header");

            Label outputBadge = ToolkitChrome.MakeBadge("PNG", ToolkitStatusTone.Neutral);
            outputBadge.AddToClassList("texture-packer-output-badge");
            outputBadge.tooltip = "The packed texture this node writes to disk.";
            titleContainer.Add(outputBadge);

            // The graph has no meaning without this node, so take deletion off the table.
            capabilities &= ~(Capabilities.Deletable | Capabilities.Copiable);

            for (int channelIndex = 0; channelIndex < PackChannelIndex.Count; channelIndex++)
            {
                inputContainer.Add(BuildChannelRow(channelIndex));
            }

            resolutionField = new Vector2IntField();
            resolutionField.value = new Vector2Int(1024, 1024);
            resolutionField.AddToClassList("texture-packer-output-value");
            resolutionField.RegisterValueChangedCallback(changeEvent =>
            {
                Vector2Int clamped = new Vector2Int(Mathf.Max(1, changeEvent.newValue.x), Mathf.Max(1, changeEvent.newValue.y));
                if (clamped != changeEvent.newValue)
                {
                    resolutionField.SetValueWithoutNotify(clamped);
                }
                RefreshDistanceFieldControls();
                SettingsChanged?.Invoke();
            });

            Button presetsButton = new Button();
            presetsButton.name = "output-presets-button";
            presetsButton.text = "Presets ▾";
            presetsButton.AddToClassList("texture-packer-output-presets");
            presetsButton.clicked += () => OpenPresetsMenu(presetsButton);

            VisualElement sizeRow = MakeBodyRow("Size");
            sizeRow.AddToClassList("texture-packer-output-row--first");
            sizeRow.Add(resolutionField);
            sizeRow.Add(presetsButton);
            extensionContainer.Add(sizeRow);

            extensionContainer.Add(MakeDivider());

            distanceFieldToggle = new ToolbarToggle();
            distanceFieldToggle.name = "output-distance-field-toggle";
            distanceFieldToggle.AddToClassList("toolkit-toggle-button");
            distanceFieldToggle.AddToClassList("texture-packer-output-toggle");
            distanceFieldToggle.RegisterValueChangedCallback(changeEvent =>
            {
                RefreshDistanceFieldControls();
                SettingsChanged?.Invoke();
            });
            VisualElement distanceFieldRow = MakeBodyRow("Distance field");
            distanceFieldRow.Q<Label>().tooltip = "Bake each wired channel as a signed distance field: sharp at any zoom from a smaller texture.";
            distanceFieldRow.Add(distanceFieldToggle);
            extensionContainer.Add(distanceFieldRow);

            cellsField = new Vector2IntField();
            cellsField.name = "output-cells-field";
            cellsField.value = new Vector2Int(1, 1);
            cellsField.AddToClassList("texture-packer-output-value");
            cellsField.RegisterValueChangedCallback(changeEvent =>
            {
                Vector2Int clamped = new Vector2Int(Mathf.Max(1, changeEvent.newValue.x), Mathf.Max(1, changeEvent.newValue.y));
                if (clamped != changeEvent.newValue)
                {
                    cellsField.SetValueWithoutNotify(clamped);
                }
                RefreshDistanceFieldControls();
                SettingsChanged?.Invoke();
            });
            cellsRow = MakeBodyRow("Cells");
            cellsRow.Q<Label>().tooltip = "Flipbook columns and rows. The field is computed per cell so it never bleeds across a cell border.";
            cellsRow.Add(cellsField);
            extensionContainer.Add(cellsRow);

            sourceScaleField = new DropdownField(new List<string> { "1x", "2x", "4x" }, 1);
            sourceScaleField.name = "output-source-scale-field";
            sourceScaleField.AddToClassList("texture-packer-output-value");
            sourceScaleField.RegisterValueChangedCallback(changeEvent =>
            {
                RefreshDistanceFieldControls();
                SettingsChanged?.Invoke();
            });
            sourceScaleRow = MakeBodyRow("Source scale");
            sourceScaleRow.Q<Label>().tooltip = "How much larger the source art is than the baked field. 2x is the safe default.";
            sourceScaleRow.Add(sourceScaleField);
            extensionContainer.Add(sourceScaleRow);

            extensionContainer.Add(MakeDivider());

            previewChannelField = new EnumField(PackPreviewChannel.RGB);
            previewChannelField.AddToClassList("texture-packer-output-value");
            previewChannelField.RegisterValueChangedCallback(changeEvent => SettingsChanged?.Invoke());
            VisualElement viewRow = MakeBodyRow("View");
            viewRow.Add(previewChannelField);
            extensionContainer.Add(viewRow);

            outputPathLabel = new Label();
            outputPathLabel.AddToClassList("texture-packer-output-value");
            outputPathLabel.AddToClassList("texture-packer-output-path");
            VisualElement outputRow = MakeBodyRow("Output");
            outputRow.Add(outputPathLabel);
            extensionContainer.Add(outputRow);
            SetOutputPathLabel(null);

            previewImage = new Image();
            previewImage.scaleMode = ScaleMode.ScaleToFit;
            previewImage.style.width = PreviewSize;
            previewImage.style.height = PreviewSize;
            previewImage.AddToClassList("texture-packer-output-preview");
            SetDisplayed(previewImage, false);
            extensionContainer.Add(previewImage);

            distanceFieldFooter = ToolkitChrome.MakeStatusRow(out distanceFieldStatusLabel, out VisualElement footerActions, true);
            distanceFieldFooter.AddToClassList("texture-packer-output-footer");
            extensionContainer.Add(distanceFieldFooter);

            RefreshDistanceFieldControls();
            RefreshExpandedState();
            RefreshPorts();
        }

        // One row: [port] [invert toggle] [flat-value slider]. Toggle and slider swap by wired state.
        private VisualElement BuildChannelRow(int channelIndex)
        {
            VisualElement row = new VisualElement();
            row.AddToClassList("texture-packer-output-row");

            VisualElement labelColumn = new VisualElement();
            labelColumn.AddToClassList("texture-packer-output-label");
            labelColumn.AddToClassList("texture-packer-output-channel-label");
            row.Add(labelColumn);

            Port channelPort = TexturePackPortBuilder.MakePort(
                this,
                UnityEditor.Experimental.GraphView.Direction.Input,
                Port.Capacity.Single,
                PackChannelIndex.Names[channelIndex],
                PackChannelIndex.PortColors[channelIndex]);
            channelPorts[channelIndex] = channelPort;
            labelColumn.Add(channelPort);

            Toggle invertToggle = new Toggle("inv");
            invertToggle.tooltip = "Invert channel (255 - value).";
            invertToggle.AddToClassList("texture-packer-output-invert");
            invertToggle.RegisterValueChangedCallback(changeEvent => SettingsChanged?.Invoke());
            invertToggles[channelIndex] = invertToggle;
            row.Add(invertToggle);

            Slider defaultSlider = new Slider(0f, 1f);
            defaultSlider.showInputField = true;
            defaultSlider.value = channelIndex == PackChannelIndex.Alpha ? 1f : 0f;
            defaultSlider.tooltip = "Flat value written to this channel while nothing is wired in.";
            defaultSlider.AddToClassList("texture-packer-output-value");
            defaultSlider.RegisterValueChangedCallback(changeEvent => SettingsChanged?.Invoke());
            defaultSliders[channelIndex] = defaultSlider;
            row.Add(defaultSlider);

            row.RegisterCallback<DragUpdatedEvent>(dragEvent => OnChannelRowDragUpdated());
            row.RegisterCallback<DragPerformEvent>(dragEvent => OnChannelRowDragPerform(channelIndex, dragEvent));

            return row;
        }

        private static VisualElement MakeBodyRow(string labelText)
        {
            VisualElement row = new VisualElement();
            row.AddToClassList("texture-packer-output-row");
            Label label = new Label(labelText);
            label.AddToClassList("texture-packer-output-label");
            row.Add(label);
            return row;
        }

        private static void OnChannelRowDragUpdated()
        {
            if (DragAndDrop.objectReferences != null && DragAndDrop.objectReferences.OfType<Texture2D>().Any())
            {
                DragAndDrop.visualMode = DragAndDropVisualMode.Copy;
            }
        }

        private void OnChannelRowDragPerform(int channelIndex, DragPerformEvent dragEvent)
        {
            List<Texture2D> droppedTextures = DragAndDrop.objectReferences == null
                ? new List<Texture2D>()
                : DragAndDrop.objectReferences.OfType<Texture2D>().ToList();
            if (droppedTextures.Count == 0)
            {
                return;
            }

            DragAndDrop.AcceptDrag();
            SourceDroppedOnChannel?.Invoke(channelIndex, droppedTextures);
            // Otherwise the GraphView's own handler also adds the node at the drop point.
            dragEvent.StopPropagation();
        }

        private void OpenPresetsMenu(Button anchor)
        {
            GenericDropdownMenu menu = new GenericDropdownMenu();
            menu.AddItem("Match Largest Source", false, () => MatchLargestSourceRequested?.Invoke());
            menu.AddItem("256", false, () => ApplyResolutionPreset(256));
            menu.AddItem("512", false, () => ApplyResolutionPreset(512));
            menu.AddItem("1024", false, () => ApplyResolutionPreset(1024));
            menu.AddItem("2048", false, () => ApplyResolutionPreset(2048));
            menu.AddItem("4096", false, () => ApplyResolutionPreset(4096));
            menu.DropDown(anchor.worldBound, anchor, DropdownMenuSizeMode.Auto);
        }

        private void ApplyResolutionPreset(int size)
        {
            Resolution = new Vector2Int(size, size);
            RefreshDistanceFieldControls();
            SettingsChanged?.Invoke();
        }

        // Row state — a wired channel shows its invert toggle; an unwired one shows its slider
        public void RefreshChannelRows()
        {
            for (int channelIndex = 0; channelIndex < PackChannelIndex.Count; channelIndex++)
            {
                bool isWired = channelPorts[channelIndex].connected;
                SetDisplayed(invertToggles[channelIndex], isWired);
                SetDisplayed(defaultSliders[channelIndex], !isWired);
            }
        }

        private static void SetDisplayed(VisualElement element, bool displayed)
        {
            element.style.display = displayed ? DisplayStyle.Flex : DisplayStyle.None;
        }

        // Accessors used by the window when it builds a job description or a recipe
        public Port GetChannelPort(int channelIndex) => channelPorts[channelIndex];

        public bool GetInvert(int channelIndex) => invertToggles[channelIndex].value;

        public void SetInvert(int channelIndex, bool invert) => invertToggles[channelIndex].SetValueWithoutNotify(invert);

        public float GetDefaultValue(int channelIndex) => defaultSliders[channelIndex].value;

        public void SetDefaultValue(int channelIndex, float defaultValue) => defaultSliders[channelIndex].SetValueWithoutNotify(defaultValue);

        public Vector2Int Resolution
        {
            get => resolutionField.value;
            set
            {
                resolutionField.SetValueWithoutNotify(value);
                RefreshDistanceFieldControls();
            }
        }

        public bool OutputAsSignedDistanceField
        {
            get => distanceFieldToggle.value;
            set
            {
                distanceFieldToggle.SetValueWithoutNotify(value);
                RefreshDistanceFieldControls();
            }
        }

        public Vector2Int FlipbookCellCount
        {
            get => cellsField.value;
            set
            {
                cellsField.SetValueWithoutNotify(new Vector2Int(Mathf.Max(1, value.x), Mathf.Max(1, value.y)));
                RefreshDistanceFieldControls();
            }
        }

        public int SourcePixelsPerOutputPixel
        {
            get => ParseSourceScale(sourceScaleField.value);
            set
            {
                int snappedScale = value >= 4 ? 4 : value >= 2 ? 2 : 1;
                sourceScaleField.SetValueWithoutNotify(snappedScale + "x");
                RefreshDistanceFieldControls();
            }
        }

        private static int ParseSourceScale(string choiceText)
        {
            return choiceText == "4x" ? 4 : choiceText == "2x" ? 2 : 1;
        }

        private void RefreshDistanceFieldControls()
        {
            bool isOn = distanceFieldToggle.value;
            distanceFieldToggle.text = isOn ? "On" : "Off";
            SetDisplayed(cellsRow, isOn);
            SetDisplayed(sourceScaleRow, isOn);
            SetDisplayed(distanceFieldFooter, isOn);

            Vector2Int size = resolutionField.value;
            Vector2Int cells = cellsField.value;
            int cellWidth = size.x / cells.x;
            int cellHeight = size.y / cells.y;
            string cellText = "Cell " + cellWidth + " x " + cellHeight + " px";
            if (size.x % cells.x != 0 || size.y % cells.y != 0)
            {
                ToolkitChrome.SetStatus(distanceFieldStatusLabel, "Size does not divide evenly by the cells", ToolkitStatusTone.Warning);
            }
            else if (cellWidth < 32 || cellHeight < 32)
            {
                ToolkitChrome.SetStatus(distanceFieldStatusLabel, cellText + " is under 32 px", ToolkitStatusTone.Warning);
            }
            else
            {
                ToolkitChrome.SetStatus(distanceFieldStatusLabel, cellText, ToolkitStatusTone.Neutral);
            }
        }

        private static VisualElement MakeDivider()
        {
            VisualElement divider = new VisualElement();
            divider.AddToClassList("texture-packer-output-divider");
            return divider;
        }

        public PackPreviewChannel PreviewChannel => (PackPreviewChannel)previewChannelField.value;

        public void SetOutputPathLabel(string outputAssetPath)
        {
            bool hasPath = !string.IsNullOrEmpty(outputAssetPath);
            outputPathLabel.text = hasPath ? outputAssetPath : "Not chosen";
            outputPathLabel.tooltip = hasPath ? outputAssetPath : string.Empty;
            outputPathLabel.EnableInClassList("texture-packer-output-path--empty", !hasPath);
        }

        // Takes ownership of the preview texture and destroys the one it replaces.
        public void SetPreviewTexture(Texture2D newPreviewTexture)
        {
            if (previewTexture != null)
            {
                UnityEngine.Object.DestroyImmediate(previewTexture);
            }
            previewTexture = newPreviewTexture;
            previewImage.image = previewTexture;
            SetDisplayed(previewImage, previewTexture != null);
        }

        public void DisposePreviewTexture()
        {
            SetPreviewTexture(null);
        }
    }
}
