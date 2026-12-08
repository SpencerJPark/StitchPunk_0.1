// Copyright (c) 2026 Spencer Park. All rights reserved.

using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace DotsAnimationToolkit.Editor
{
    // Shows one cell of a sheet beside the same cell as a distance field at the chosen settings, before anything is baked.
    public sealed class FlipbookDistanceFieldCompareWindow : EditorWindow
    {
        private const string StyleSheetPath = "Packages/com.dotsanimationtoolkit/Editor/ClipEditor/ClipEditorWindow.uss";
        private const int PreviewSize = 320;
        private static readonly string[] SourceKindLabels = { "Plain art", "Packed masks" };
        private static readonly string[] SizeLabels = { "Same size", "Half", "Quarter" };
        private static readonly int[] SourcePixelsPerOutputPixelBySize = { 1, 2, 4 };

        private string sourceAssetPath;
        private int cellCount = 1;
        private int cellIndex;
        private int sizeIndex;
        private bool sourceIsPackedMasks;
        private Action<int, bool> onBakeConfirmed;

        private Image originalImage;
        private Image bakedImage;
        private Label originalCaption;
        private Label bakedCaption;
        private Label cellLabel;
        private Label statusLabel;
        private Button bakeButton;
        private Texture2D originalTexture;
        private Texture2D bakedTexture;

        // onBakeConfirmed gets source pixels per output pixel, and whether the source is packed masks.
        public static void Open(string sourceAssetPath, int cellCount, int startCellIndex, Action<int, bool> onBakeConfirmed)
        {
            FlipbookDistanceFieldCompareWindow window = GetWindow<FlipbookDistanceFieldCompareWindow>(true, "Bake distance field", true);
            window.minSize = new Vector2(2f * PreviewSize + 60f, PreviewSize + 170f);
            window.sourceAssetPath = sourceAssetPath;
            window.cellCount = Mathf.Max(1, cellCount);
            window.cellIndex = Mathf.Clamp(startCellIndex, 0, window.cellCount - 1);
            window.onBakeConfirmed = onBakeConfirmed;
            window.RefreshPreview();
        }

        private void CreateGUI()
        {
            StyleSheet styleSheet = AssetDatabase.LoadAssetAtPath<StyleSheet>(StyleSheetPath);
            if (styleSheet != null)
            {
                rootVisualElement.styleSheets.Add(styleSheet);
            }

            ToolkitChrome.AddToolkitStyleSheets(rootVisualElement);
            rootVisualElement.AddToClassList("flipbooks-distance-field-compare");

            VisualElement optionsRow = new VisualElement();
            optionsRow.AddToClassList("flipbooks-distance-field-compare-row");
            optionsRow.Add(new Label("Source") { tooltip = "Plain art: a normal drawing, its fill and its outline. Packed masks: each colour channel is already its own shape." });
            optionsRow.Add(ToolkitChrome.MakeSegmentedControl("flipbooks-compare-source-kind", SourceKindLabels, 0, OnSourceKindChosen));
            optionsRow.Add(new Label("Size") { tooltip = "How big the baked sheet is next to the art. Smaller is cheaper; watch thin lines and small gaps." });
            optionsRow.Add(ToolkitChrome.MakeSegmentedControl("flipbooks-compare-size", SizeLabels, 0, OnSizeChosen));
            rootVisualElement.Add(optionsRow);

            VisualElement previewRow = new VisualElement();
            previewRow.AddToClassList("flipbooks-distance-field-compare-row");
            previewRow.Add(MakePreviewColumn(out originalImage, out originalCaption));
            previewRow.Add(MakePreviewColumn(out bakedImage, out bakedCaption));
            rootVisualElement.Add(previewRow);

            VisualElement cellRow = new VisualElement();
            cellRow.AddToClassList("flipbooks-distance-field-compare-row");
            cellRow.Add(ToolkitChrome.MakeIconSquare(() => StepCell(-1), ToolkitIcons.StepBack, "Previous frame"));
            cellLabel = new Label();
            cellLabel.AddToClassList("sheet-assembly-look-label");
            cellRow.Add(cellLabel);
            cellRow.Add(ToolkitChrome.MakeIconSquare(() => StepCell(1), ToolkitIcons.StepForward, "Next frame"));
            VisualElement spacer = new VisualElement();
            spacer.style.flexGrow = 1f;
            cellRow.Add(spacer);
            bakeButton = ToolkitChrome.MakePrimaryAction(ConfirmBake, "d_PreTextureAlpha", "Bake the whole sheet at these settings", "Bake");
            cellRow.Add(bakeButton);
            rootVisualElement.Add(cellRow);

            statusLabel = ToolkitChrome.MakeHint(string.Empty);
            rootVisualElement.Add(statusLabel);
            RefreshPreview();
        }

        private static VisualElement MakePreviewColumn(out Image image, out Label caption)
        {
            VisualElement column = new VisualElement();
            column.AddToClassList("flipbooks-distance-field-compare-column");
            image = new Image { scaleMode = ScaleMode.ScaleToFit };
            image.AddToClassList("flipbooks-distance-field-compare-image");
            image.style.width = PreviewSize;
            image.style.height = PreviewSize;
            column.Add(image);
            caption = new Label();
            caption.AddToClassList("flipbooks-distance-field-compare-caption");
            column.Add(caption);
            return column;
        }

        private void OnSourceKindChosen(int kindIndex)
        {
            sourceIsPackedMasks = kindIndex == 1;
            RefreshPreview();
        }

        private void OnSizeChosen(int chosenSizeIndex)
        {
            sizeIndex = chosenSizeIndex;
            RefreshPreview();
        }

        private void StepCell(int direction)
        {
            cellIndex = ((cellIndex + direction) % cellCount + cellCount) % cellCount;
            RefreshPreview();
        }

        private void RefreshPreview()
        {
            if (originalImage == null || string.IsNullOrEmpty(sourceAssetPath))
            {
                return;
            }

            ReleaseTextures();
            bool built = FlipbookDistanceFieldBuilder.BuildComparePreview(
                sourceAssetPath, cellIndex, SourcePixelsPerOutputPixelBySize[sizeIndex], sourceIsPackedMasks, PreviewSize,
                out originalTexture, out bakedTexture, out Vector2Int bakedCellSize, out string error);
            originalImage.image = originalTexture;
            bakedImage.image = bakedTexture;
            cellLabel.text = (cellIndex + 1) + " of " + cellCount;
            bakeButton.SetEnabled(built);
            if (!built)
            {
                originalCaption.text = "Original";
                bakedCaption.text = "Distance field";
                statusLabel.text = error;
                return;
            }

            originalCaption.text = "Original, " + originalTexture.width + " x " + originalTexture.height;
            bakedCaption.text = "Distance field, " + bakedCellSize.x + " x " + bakedCellSize.y + ", drawn large";
            statusLabel.text = "Will save " + Path.GetFileName(FlipbookDistanceFieldBuilder.OutputPathFor(sourceAssetPath))
                + " beside the original. Colours here are stand-ins; the game tints the fill.";
        }

        private void ConfirmBake()
        {
            Action<int, bool> confirmed = onBakeConfirmed;
            int sourcePixelsPerOutputPixel = SourcePixelsPerOutputPixelBySize[sizeIndex];
            bool packed = sourceIsPackedMasks;
            Close();
            if (confirmed != null)
            {
                confirmed(sourcePixelsPerOutputPixel, packed);
            }
        }

        private void ReleaseTextures()
        {
            if (originalTexture != null)
            {
                DestroyImmediate(originalTexture);
            }

            if (bakedTexture != null)
            {
                DestroyImmediate(bakedTexture);
            }

            originalTexture = null;
            bakedTexture = null;
        }

        private void OnDisable()
        {
            ReleaseTextures();
        }
    }
}
