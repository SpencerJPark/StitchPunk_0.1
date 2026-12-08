// Copyright (c) 2026 Spencer Park. All rights reserved.

using System;
using System.Collections.Generic;
using DotsAnimationToolkit.Authoring;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace DotsAnimationToolkit.Editor
{
    /// <summary>The Flipbooks tab: catalogs, frame list and contact sheet around one flipbook's working copy, with Bake, Save and discard.</summary>
    public sealed class FlipbooksPanel : VisualElement, IDisposable
    {
        public FlipbookAsset LoadedFlipbook { get; private set; }
        public Texture2DArray LoadedArray { get; private set; }
        public bool HasUnsavedChanges { get; private set; }

        private readonly FlipbookCatalogColumn catalog;
        private readonly ImageCatalogColumn images;
        private readonly FlipbookCatalogColumn textureCatalog;
        private readonly CatalogSidebarElement sidebar;
        private readonly TextureViewerElement textureViewer;
        private readonly Button useAsTextureButton;
        private Texture2D viewedImage;

        private const string ImagesModeName = "images";
        private const string TexturesModeName = "textures";
        private const string FlipbooksModeName = "flipbooks";
        private const string ImportedFlipbookHint =
            "Imported array: Unity's importer owns the layers. Set the sheet layout and names here and Save keeps them, or press Make editable to reorder, remove and bake.";
        private const string BareTextureHint =
            "A texture cut into layers. Press Make flipbook to give it looks, states and frame names.";
        private readonly FlipbookFramesColumn frames;
        private readonly FlipbookPreviewElement preview;
        private readonly FlipbookBaker baker = new FlipbookBaker();

        private readonly Label flipbookLabel;
        private readonly Label infoLabel;
        private readonly PathPickerRowElement outputPathRow;
        private readonly Label importedHintLabel;
        private readonly Label depthWarningLabel;
        private readonly EnumField filterModeField;
        private readonly EnumField wrapModeField;
        private readonly Toggle generateMipsToggle;
        private readonly Toggle linearToggle;
        private readonly ObjectField importSettingsSourceField;
        private readonly Button bakeButton;
        private readonly Button saveButton;
        private readonly Button makeEditableButton;
        private readonly Button bakeDistanceFieldButton;
        private readonly Label statusLabel;
        private int selectedFrameListPosition = -1;

        private const string MakeEditableTooltip =
            "Copy every layer out as a PNG frame and make a flipbook you can reorder, rename and bake. The imported array is left untouched.";
        private const string BakeButtonNormalTooltip =
            "Compose the frames into a grid PNG at the output path and import it as a Texture2DArray.";
        private const string BakeButtonImportedTooltip =
            "Unity's importer builds this array. Press Make editable to bake your own copy.";
        private const string SaveButtonNormalTooltip = "Write this flipbook to its asset.";
        private const string SaveButtonImportedDisabledTooltip =
            "Rename a frame or set the sheet layout to enable Save.";
        private const int MaximumDrawingNameFields = 8;
        private readonly VisualElement sheetLayoutRow;
        private readonly IntegerField sheetLayoutDrawingsField;
        private readonly IntegerField sheetLayoutStatesField;
        private readonly VisualElement readModeControl;
        private readonly VisualElement sheetLayoutNamesHost;
        private Label sheetLayoutBadge;
        private readonly VisualElement headerActions;
        private readonly VisualElement bodyHost;
        private readonly VisualElement flipbookContent;
        private readonly VisualElement noFlipbookEmptyState;
        private readonly VisualElement outputCard;
        private const string NothingSelectedTooltip = "Select a flipbook on the left first.";

        // A new key: the contact sheet now needs the width the frame list used to take by default.
        private const string FrameListSplitPrefsKeySuffix = "Flipbooks.FrameList";
        private const string ImportSettingsFoldedPrefsKey = "DotsAnimationToolkit.Flipbooks.ImportSettingsFolded";
        private const string FoldedGlyph = "▸  ";
        private const string UnfoldedGlyph = "▾  ";

        private FlipbookAsset workingCopy;

        public FlipbooksPanel()
        {
            style.flexGrow = 1f;

            catalog = new FlipbookCatalogColumn(FlipbookCatalogRows.FlipbooksOnly);
            catalog.FlipbookSelected += OnFlipbookSelected;

            textureCatalog = new FlipbookCatalogColumn(FlipbookCatalogRows.TexturesOnly);
            textureCatalog.ArraySelected += OnArraySelected;
            textureCatalog.TextureSelected += ShowImage;
            catalog.NewRequested += OnNewRequested;
            catalog.FlipbookRenameRequested += OnFlipbookRenameRequested;
            catalog.FlipbookDeleteRequested += OnFlipbookDeleteRequested;

            images = new ImageCatalogColumn();
            images.ImagesActivated += OnImagesActivated;
            images.SelectionChanged += OnImageSelectionChanged;
            Button bakeImagesDistanceFieldButton = ToolkitChrome.MakeIconSquare(
                OpenBakeDistanceFieldMenuForSelectedImages, "d_PreTextureAlpha",
                "Bake the selected images to distance fields. Each is saved beside its image with Sdf in the name.");
            bakeImagesDistanceFieldButton.name = "flipbooks-images-bake-distance-field";
            images.HeaderActions.Add(bakeImagesDistanceFieldButton);

            // FlipbookCatalogColumn's own options.title is non-empty ("Flipbooks"), so its
            // internal header already carries HeaderActions once; the sidebar mode header renders
            // the same HeaderActions a second time above it.
            // Left to right is the order of work: a raw image, a texture made from it, a flipbook made from that.
            sidebar = new CatalogSidebarElement { name = "flipbooks-sidebar" };
            sidebar.AddMode(ImagesModeName, "Images", images, images.HeaderActions);
            sidebar.AddMode(TexturesModeName, "Textures", textureCatalog, textureCatalog.HeaderActions);
            sidebar.AddMode(FlipbooksModeName, "Flipbooks", catalog, catalog.HeaderActions);
            sidebar.SetMode(FlipbooksModeName);

            frames = new FlipbookFramesColumn();
            frames.FramesChanged += OnFramesChanged;
            frames.FrameSelected += OnFrameSelected;

            preview = new FlipbookPreviewElement();
            preview.FrameClicked += OnFrameClicked;

            Slider zoomSlider = new Slider(
                "Zoom", FlipbookPreviewElement.MinimumThumbnailSize, FlipbookPreviewElement.MaximumThumbnailSize);
            zoomSlider.value = FlipbookPreviewElement.DefaultThumbnailSize;
            zoomSlider.RegisterValueChangedCallback(
                zoomChangeEvent => preview.SetThumbnailSize(zoomChangeEvent.newValue));
            zoomSlider.style.flexGrow = 1f;

            VisualElement zoomToolbar = new VisualElement();
            zoomToolbar.AddToClassList("toolkit-pane-actions");
            zoomToolbar.AddToClassList("flipbooks-zoom-toolbar");
            zoomToolbar.style.height = 24f;
            zoomToolbar.style.flexShrink = 0f;
            zoomToolbar.Add(zoomSlider);

            VisualElement previewColumn = new VisualElement();
            previewColumn.style.flexGrow = 1f;
            previewColumn.Add(zoomToolbar);
            previewColumn.Add(preview);

            VisualElement previewStatusRow = ToolkitChrome.MakeStatusRow(out Label previewStatusLabel, out _, true);
            statusLabel = previewStatusLabel;
            previewStatusRow.AddToClassList("flipbooks-status-row");
            ToolkitChrome.SetStatus(previewStatusLabel, FlipbookPreviewElement.DefaultHoverText, ToolkitStatusTone.Neutral);
            preview.HoverTextChanged += hoverText => ToolkitChrome.SetStatus(previewStatusLabel, hoverText, ToolkitStatusTone.Neutral);
            previewColumn.Add(previewStatusRow);

            CoverPaneSplitView framesSplit = new CoverPaneSplitView(FrameListSplitPrefsKeySuffix, 0, 180f, TwoPaneSplitViewOrientation.Horizontal);
            framesSplit.style.flexGrow = 1f;
            // Shrinks below its content so the Output row under it stays on screen.
            framesSplit.style.flexShrink = 1f;
            framesSplit.style.minHeight = 0f;
            framesSplit.Add(frames);
            framesSplit.Add(previewColumn);

            framesSplit.AddToClassList("flipbooks-section-gap");
            bodyHost = framesSplit;

            filterModeField = new EnumField(FilterMode.Bilinear);
            filterModeField.RegisterValueChangedCallback(OnFilterModeChanged);

            wrapModeField = new EnumField(TextureWrapMode.Clamp);
            wrapModeField.RegisterValueChangedCallback(OnWrapModeChanged);

            generateMipsToggle = new Toggle();
            generateMipsToggle.RegisterValueChangedCallback(OnGenerateMipsChanged);

            linearToggle = new Toggle();
            linearToggle.RegisterValueChangedCallback(OnLinearChanged);

            const string importSettingsSourceTooltip =
                "Bake copies this array's import settings (compression, filter, mips, sRGB). Empty uses the project defaults.";
            importSettingsSourceField = new ObjectField
            {
                objectType = typeof(Texture2DArray),
                allowSceneObjects = false,
                tooltip = importSettingsSourceTooltip
            };
            importSettingsSourceField.name = "flipbook-import-settings-source";
            importSettingsSourceField.RegisterValueChangedCallback(OnImportSettingsSourceChanged);

            bakeButton = ToolkitChrome.MakePrimaryAction(
                Bake, "d_PreTextureRGB",
                "Compose the frames into a grid PNG at the output path and import it as a Texture2DArray.", "Bake");
            ToolkitIcons.SetButtonGlyph(bakeButton, ToolkitGlyphId.VatBake);

            saveButton = ToolkitIcons.MakeIconTextButton(Save, "d_SaveAs", "Write this flipbook to its asset.", "Save");

            VisualElement header = ToolkitChrome.MakePaneHeader(string.Empty, out flipbookLabel, out headerActions);
            infoLabel = ToolkitChrome.MakeBadge(string.Empty, ToolkitStatusTone.Neutral);
            makeEditableButton = ToolkitChrome.MakeSecondaryAction(
                OnMakeEditableClicked, "d_Toolbar Plus", MakeEditableTooltip, "Make editable");
            makeEditableButton.name = "flipbooks-make-editable-button";
            makeEditableButton.style.display = DisplayStyle.None;

            // In the actions run, not between title and actions: the header spreads its children apart,
            // which left the badge floating mid-header.
            headerActions.Add(infoLabel);
            headerActions.Add(makeEditableButton);
            bakeDistanceFieldButton = ToolkitChrome.MakeSecondaryAction(
                OpenBakeDistanceFieldMenuForLoadedFlipbook, "d_PreTextureAlpha",
                "Compare this sheet with a distance-field copy at a size you pick, then bake the copy beside it with the same layout.", "Bake SDF");
            bakeDistanceFieldButton.name = "flipbooks-bake-distance-field-button";
            useAsTextureButton = ToolkitChrome.MakeSecondaryAction(
                ToggleViewedImageIsTexture, "d_Toolbar Plus",
                "List this image under Textures. It stays the same file; nothing is copied.", "Use as texture");
            useAsTextureButton.name = "flipbooks-use-as-texture-button";
            headerActions.Add(useAsTextureButton);
            headerActions.Add(bakeDistanceFieldButton);
            headerActions.Add(bakeButton);
            headerActions.Add(saveButton);

            importedHintLabel = ToolkitChrome.MakeHint(ImportedFlipbookHint);
            importedHintLabel.name = "flipbook-imported-hint";
            importedHintLabel.style.display = DisplayStyle.None;
            importedHintLabel.style.flexShrink = 0f;

            depthWarningLabel = new Label();
            depthWarningLabel.name = "flipbook-depth-warning";
            depthWarningLabel.AddToClassList("toolkit-hint");
            depthWarningLabel.AddToClassList("toolkit-text--warning");
            depthWarningLabel.style.display = DisplayStyle.None;
            depthWarningLabel.style.flexShrink = 0f;

            VisualElement importSettingsCard = ToolkitChrome.MakeCard(
                "flipbook-import-settings-card", "Import settings",
                out VisualElement importSettingsCardBody, out VisualElement importSettingsCardHeaderActions);
            importSettingsCard.style.flexShrink = 0f;
            MakeImportSettingsCardFoldable(importSettingsCard, importSettingsCardBody);

            importSettingsCardBody.Add(ToolkitChrome.MakePropertyRow("Filter", filterModeField, null));
            importSettingsCardBody.Add(ToolkitChrome.MakePropertyRow("Wrap", wrapModeField, null));
            importSettingsCardBody.Add(ToolkitChrome.MakePropertyRow("Mips", generateMipsToggle, null));
            importSettingsCardBody.Add(ToolkitChrome.MakePropertyRow("Linear", linearToggle, null));
            importSettingsCardBody.Add(ToolkitChrome.MakePropertyRow(
                "Match import settings of", importSettingsSourceField, importSettingsSourceTooltip));

            outputPathRow = new PathPickerRowElement(null, "Choose where the baked flipbook is written.");
            outputPathRow.BrowseRequested += OnChooseOutputPathClicked;
            outputPathRow.style.flexShrink = 0f;

            outputCard = ToolkitChrome.MakeCard("flipbook-output-card", "Output", out VisualElement outputCardBody, out _);
            outputCard.style.flexShrink = 0f;
            outputCardBody.Add(ToolkitChrome.MakePropertyRow("Folder", outputPathRow, null));

            flipbookContent = new VisualElement { name = "flipbook-content" };
            flipbookContent.style.flexGrow = 1f;
            flipbookContent.style.minHeight = 0f;
            sheetLayoutRow = new VisualElement { name = "flipbooks-sheet-layout-row" };
            sheetLayoutRow.AddToClassList("flipbooks-sheet-layout-row");
            sheetLayoutRow.style.flexShrink = 0f;

            const string drawingsTooltip = "How many drawings one look has (front, side, back). A view of the character picks one. A look is one design: one hair style, one eye colour.";
            const string statesTooltip =
                "How many states one look has (eye open, squint, shut; mouth shapes). A clip picks one. 1 for a still part.";
            sheetLayoutDrawingsField = new IntegerField
            {
                name = "flipbooks-sheet-layout-drawings",
                isDelayed = true,
                tooltip = drawingsTooltip
            };
            sheetLayoutDrawingsField.AddToClassList("flipbooks-sheet-layout-count");
            sheetLayoutDrawingsField.RegisterValueChangedCallback(
                countChangeEvent => OnSheetLayoutCountChanged(true, countChangeEvent.newValue));
            sheetLayoutStatesField = new IntegerField
            {
                name = "flipbooks-sheet-layout-states",
                isDelayed = true,
                tooltip = statesTooltip
            };
            sheetLayoutStatesField.AddToClassList("flipbooks-sheet-layout-count");
            sheetLayoutStatesField.RegisterValueChangedCallback(
                countChangeEvent => OnSheetLayoutCountChanged(false, countChangeEvent.newValue));

            // Names get their own line: four of them beside the counts clipped at the docked width.
            sheetLayoutNamesHost = new VisualElement { name = "flipbooks-sheet-layout-names" };
            sheetLayoutNamesHost.AddToClassList("flipbooks-sheet-layout-names-row");

            VisualElement sheetLayoutSpacer = new VisualElement();
            sheetLayoutSpacer.AddToClassList("flipbooks-sheet-layout-spacer");

            sheetLayoutBadge = ToolkitChrome.MakeBadge(string.Empty, ToolkitStatusTone.Neutral);
            sheetLayoutBadge.name = "flipbooks-sheet-layout-badge";

            sheetLayoutRow.Add(new Label("Drawings per look") { tooltip = drawingsTooltip });
            sheetLayoutRow.Add(sheetLayoutDrawingsField);
            sheetLayoutRow.Add(new Label("States per look") { tooltip = statesTooltip });
            sheetLayoutRow.Add(sheetLayoutStatesField);
            const string readModeTooltip =
                "What a layer's pixels mean. Colour: plain art. Distance field: red is the fill, green and blue are extra colour layers, "
                + "alpha is the outline shape. Two shapes: a distance field holding two shapes to switch between. "
                + "A distance field is drawn here as the shape it holds, in stand-in colours.";
            sheetLayoutRow.Add(new Label("Read as") { tooltip = readModeTooltip });
            readModeControl = ToolkitChrome.MakeSegmentedControl("flipbooks-read-mode", ReadModeLabels, 0, OnReadModeChanged);
            readModeControl.tooltip = readModeTooltip;
            sheetLayoutRow.Add(readModeControl);
            sheetLayoutRow.Add(sheetLayoutSpacer);
            sheetLayoutRow.Add(sheetLayoutBadge);

            flipbookContent.Add(importSettingsCard);
            flipbookContent.Add(sheetLayoutRow);
            flipbookContent.Add(sheetLayoutNamesHost);
            flipbookContent.Add(bodyHost);
            flipbookContent.Add(outputCard);

            noFlipbookEmptyState = ToolkitChrome.MakeEmptyState(
                "flipbooks-empty-state", "Nothing selected",
                "Pick an image, a texture or a flipbook on the left, or create a flipbook from images.", "New flipbook", OnNewRequested);

            textureViewer = new TextureViewerElement();
            textureViewer.style.display = DisplayStyle.None;

            VisualElement flipbookColumn = new VisualElement();
            flipbookColumn.AddToClassList("toolkit-column");
            flipbookColumn.Add(header);
            flipbookColumn.Add(importedHintLabel);
            flipbookColumn.Add(depthWarningLabel);
            flipbookColumn.Add(noFlipbookEmptyState);
            flipbookColumn.Add(textureViewer);
            flipbookColumn.Add(flipbookContent);

            CoverPaneSplitView sidebarSplit = new CoverPaneSplitView("Flipbooks.Sidebar", 0, 280f, TwoPaneSplitViewOrientation.Horizontal);
            sidebarSplit.style.flexGrow = 1f;
            sidebarSplit.Add(sidebar);
            sidebarSplit.Add(flipbookColumn);
            Add(sidebarSplit);

            RefreshFlipbookLabel();
            RefreshInfoLabel();
            SetControlsEnabled(false);
            RefreshModeControls();
        }

        public void RescanProject()
        {
            catalog.RescanProject();
            textureCatalog.RescanProject();
            images.RescanProject();
        }

        // Shows one image in the big view. The image is only looked at: nothing about it is loaded for editing.
        public void ShowImage(Texture2D image)
        {
            if (image == null || ReferenceEquals(image, viewedImage))
            {
                return;
            }

            if (!ConfirmDiscardIfUnsaved())
            {
                RestoreCatalogSelection();
                return;
            }

            if (workingCopy != null)
            {
                UnityEngine.Object.DestroyImmediate(workingCopy);
                workingCopy = null;
            }

            LoadedFlipbook = null;
            LoadedArray = null;
            HasUnsavedChanges = false;
            frames.SetFlipbook(null);
            preview.SetFlipbook(null);
            viewedImage = image;
            textureViewer.SetTexture(image);
            depthWarningLabel.style.display = DisplayStyle.None;
            SetControlsEnabled(false);
            RefreshFlipbookLabel();
            RefreshInfoLabel();
            RefreshModeControls();
        }

        private void OnImageSelectionChanged(ImageCatalogEntry selectedEntry)
        {
            if (selectedEntry != null)
            {
                ShowImage(selectedEntry.Load());
            }
        }

        private void ToggleViewedImageIsTexture()
        {
            if (viewedImage == null)
            {
                return;
            }

            bool nowTexture = !ToolkitTextureLabelUtility.IsMarkedAsTexture(viewedImage);
            ToolkitTextureLabelUtility.SetMarkedAsTexture(viewedImage, nowTexture);
            textureCatalog.RescanProject();
            if (nowTexture)
            {
                sidebar.SetMode(TexturesModeName);
                textureCatalog.SetSelectedTexture(viewedImage);
            }

            RefreshModeControls();
        }

        public void LoadFlipbook(FlipbookAsset flipbook)
        {
            viewedImage = null;
            if (workingCopy != null)
            {
                UnityEngine.Object.DestroyImmediate(workingCopy);
            }

            LoadedFlipbook = flipbook;
            LoadedArray = null;
            workingCopy = FlipbookAssetUtility.CreateWorkingCopy(flipbook);

            if (!workingCopy.IsImportedArray && string.IsNullOrEmpty(workingCopy.outputPath))
            {
                // A default, not an edit: does not mark the flipbook unsaved.
                workingCopy.outputPath = FlipbookBaker.DefaultOutputPathFor(AssetDatabase.GetAssetPath(flipbook));
            }

            frames.SetFlipbook(workingCopy);
            preview.SetFlipbook(workingCopy);

            filterModeField.SetValueWithoutNotify(workingCopy.filterMode);
            wrapModeField.SetValueWithoutNotify(workingCopy.wrapMode);
            generateMipsToggle.SetValueWithoutNotify(workingCopy.generateMips);
            linearToggle.SetValueWithoutNotify(workingCopy.linear);
            importSettingsSourceField.SetValueWithoutNotify(workingCopy.importSettingsSource);
            outputPathRow.Path = workingCopy.outputPath;

            HasUnsavedChanges = false;

            int droppedFrameCount = 0;
            if (workingCopy.IsImportedArray)
            {
                int frameCountBefore = workingCopy.frames.Count;
                droppedFrameCount = FlipbookAssetUtility.ReconcileFramesWithArrayDepth(workingCopy);
                if (workingCopy.frames.Count != frameCountBefore)
                {
                    HasUnsavedChanges = true;
                }
            }

            RefreshSheetLayoutControls();

            SetControlsEnabled(true);
            RefreshFlipbookLabel();
            RefreshInfoLabel();
            RefreshModeControls();

            depthWarningLabel.text = droppedFrameCount + " frame names dropped: the array has fewer layers now.";
            depthWarningLabel.style.display = droppedFrameCount > 0 ? DisplayStyle.Flex : DisplayStyle.None;

            catalog.SetSelectedFlipbook(flipbook);

            string flipbookAssetPath = AssetDatabase.GetAssetPath(flipbook);
            string flipbookFolder = System.IO.Path.GetDirectoryName(flipbookAssetPath);
            if (!string.IsNullOrEmpty(flipbookFolder))
            {
                FlipbookAssetUtility.RememberFlipbookFolder(flipbookFolder.Replace('\\', '/'));
            }
        }

        public void LoadArray(Texture2DArray array)
        {
            viewedImage = null;
            if (workingCopy != null)
            {
                UnityEngine.Object.DestroyImmediate(workingCopy);
                workingCopy = null;
            }

            LoadedFlipbook = null;
            LoadedArray = array;
            workingCopy = FlipbookAssetUtility.CreateWorkingCopyForArray(array);

            if (workingCopy == null)
            {
                LoadedArray = null;
                frames.SetFlipbook(null);
                preview.SetFlipbook(null);
                SetControlsEnabled(false);
                RefreshFlipbookLabel();
                RefreshInfoLabel();
                RefreshModeControls();
                depthWarningLabel.style.display = DisplayStyle.None;
                return;
            }

            frames.SetFlipbook(workingCopy);
            preview.SetFlipbook(workingCopy);

            filterModeField.SetValueWithoutNotify(workingCopy.filterMode);
            wrapModeField.SetValueWithoutNotify(workingCopy.wrapMode);
            generateMipsToggle.SetValueWithoutNotify(workingCopy.generateMips);
            linearToggle.SetValueWithoutNotify(workingCopy.linear);
            importSettingsSourceField.SetValueWithoutNotify(workingCopy.importSettingsSource);
            outputPathRow.Path = workingCopy.outputPath;
            RefreshSheetLayoutControls();

            HasUnsavedChanges = false;
            SetControlsEnabled(true);
            RefreshFlipbookLabel();
            RefreshInfoLabel();
            RefreshModeControls();
            depthWarningLabel.style.display = DisplayStyle.None;

            textureCatalog.SetSelectedArray(array);
        }

        public void Dispose()
        {
            baker.ClearSourceCache();
            if (workingCopy != null)
            {
                UnityEngine.Object.DestroyImmediate(workingCopy);
                workingCopy = null;
            }

            preview.Dispose();
            frames.Dispose();
        }

        private void OnFlipbookSelected(FlipbookAsset flipbook)
        {
            if (ReferenceEquals(flipbook, LoadedFlipbook))
            {
                return;
            }

            if (!ConfirmDiscardIfUnsaved())
            {
                RestoreCatalogSelection();
                return;
            }

            LoadFlipbook(flipbook);
        }

        private void OnArraySelected(Texture2DArray array)
        {
            if (ReferenceEquals(array, LoadedArray))
            {
                return;
            }

            if (!ConfirmDiscardIfUnsaved())
            {
                RestoreCatalogSelection();
                return;
            }

            LoadArray(array);
        }

        private void RestoreCatalogSelection()
        {
            if (LoadedFlipbook != null)
            {
                catalog.SetSelectedFlipbook(LoadedFlipbook);
            }
            else if (LoadedArray != null)
            {
                textureCatalog.SetSelectedArray(LoadedArray);
            }
            else if (viewedImage != null)
            {
                textureCatalog.SetSelectedTexture(viewedImage);
            }
        }

        private void OnNewRequested()
        {
            if (!ConfirmDiscardIfUnsaved())
            {
                return;
            }

            FlipbookAsset createdFlipbook = FlipbookAssetUtility.CreateFlipbookWithPrompt();
            if (createdFlipbook == null)
            {
                return;
            }

            catalog.RescanProject();
            LoadFlipbook(createdFlipbook);
        }

        private void OnFlipbookRenameRequested(FlipbookAsset flipbook, string newName)
        {
            bool renamed = FlipbookAssetUtility.RenameFlipbook(flipbook, newName);
            if (!renamed)
            {
                return;
            }

            catalog.RescanProject();

            if (ReferenceEquals(flipbook, LoadedFlipbook))
            {
                workingCopy.name = LoadedFlipbook.name;
                RefreshFlipbookLabel();
            }
        }

        private void OnFlipbookDeleteRequested(FlipbookAsset flipbook)
        {
            bool confirmedDelete = EditorUtility.DisplayDialog(
                "Delete Flipbook",
                "Delete '" + flipbook.name + "'? This cannot be undone.",
                "Delete", "Cancel");

            if (!confirmedDelete)
            {
                return;
            }

            if (ReferenceEquals(flipbook, LoadedFlipbook))
            {
                if (workingCopy != null)
                {
                    UnityEngine.Object.DestroyImmediate(workingCopy);
                    workingCopy = null;
                }

                LoadedFlipbook = null;
                LoadedArray = null;
                frames.SetFlipbook(null);
                preview.SetFlipbook(null);
                SetControlsEnabled(false);
                RefreshFlipbookLabel();
                RefreshInfoLabel();
                RefreshModeControls();
                depthWarningLabel.style.display = DisplayStyle.None;
            }

            FlipbookAssetUtility.TrashFlipbook(flipbook);
            catalog.RescanProject();
        }

        private void OnImagesActivated(IReadOnlyList<Texture2D> activatedTextures)
        {
            if (workingCopy == null || workingCopy.IsImportedArray)
            {
                return;
            }

            frames.AddSources(activatedTextures);
        }

        private void OnFramesChanged()
        {
            MarkUnsaved();
            preview.Refresh();
            RefreshInfoLabel();
            RefreshSheetLayoutControls();
        }

        private void RefreshSheetLayoutControls()
        {
            if (workingCopy == null)
            {
                return;
            }

            sheetLayoutDrawingsField.SetValueWithoutNotify(workingCopy.drawingsPerLook);
            sheetLayoutStatesField.SetValueWithoutNotify(workingCopy.statesPerLook);
            ToolkitChrome.SetSegmentedSelection(readModeControl, (int)workingCopy.readMode);

            sheetLayoutNamesHost.Clear();
            sheetLayoutNamesHost.Add(new Label("Names") { tooltip = "One name a drawing, in sheet order. Shown under the thumbnails and wherever a drawing is picked." });
            int visibleNameCount = Mathf.Min(workingCopy.drawingsPerLook, MaximumDrawingNameFields);
            for (int drawingIndex = 0; drawingIndex < visibleNameCount; drawingIndex++)
            {
                string drawingName = drawingIndex < workingCopy.drawingNames.Count
                    ? workingCopy.drawingNames[drawingIndex]
                    : string.Empty;
                TextField nameField = new TextField
                {
                    value = drawingName,
                    isDelayed = true,
                    tooltip = "Name of drawing " + (drawingIndex + 1) + ", shown under its thumbnails."
                };
                nameField.AddToClassList("flipbooks-sheet-layout-name");
                nameField.textEdition.placeholder = "Drawing " + (drawingIndex + 1);
                int capturedDrawingIndex = drawingIndex;
                nameField.RegisterValueChangedCallback(
                    nameChangeEvent => OnDrawingNameChanged(capturedDrawingIndex, nameChangeEvent.newValue));
                sheetLayoutNamesHost.Add(nameField);
            }

            int layerCount = workingCopy.frames.Count;
            bool layerCountDivides = workingCopy.SheetLayoutFitsLayerCount(layerCount);
            Label freshBadge = layerCountDivides
                ? ToolkitChrome.MakeBadge(
                    (layerCount / workingCopy.LayersPerLook) + (layerCount == workingCopy.LayersPerLook ? " look" : " looks"), ToolkitStatusTone.Neutral)
                : ToolkitChrome.MakeBadge(
                    layerCount + " layers do not divide by " + workingCopy.LayersPerLook, ToolkitStatusTone.Warning);
            freshBadge.name = "flipbooks-sheet-layout-badge";
            freshBadge.tooltip = layerCountDivides
                ? "How many looks this sheet holds: its layers divided by drawings times states. A look is one design; the Assemblies tab steps through them."
                : "Change Drawings per look or States per look until the bands in the contact sheet line up with the art.";

            int badgePosition = sheetLayoutRow.IndexOf(sheetLayoutBadge);
            sheetLayoutRow.Remove(sheetLayoutBadge);
            sheetLayoutRow.Insert(badgePosition, freshBadge);
            sheetLayoutBadge = freshBadge;
        }

        private static readonly string[] DistanceFieldSizeLabels =
        {
            "Same size", "Half size (cleaner edges from big art)", "Quarter size",
        };

        private static readonly int[] DistanceFieldSourcePixelsPerOutputPixel = { 1, 2, 4 };

        private void OpenBakeDistanceFieldMenuForLoadedFlipbook()
        {
            if (viewedImage != null)
            {
                string imagePath = AssetDatabase.GetAssetPath(viewedImage);
                FlipbookDistanceFieldCompareWindow.Open(imagePath, 1, 0, (int sourcePixelsPerOutputPixel, bool sourceIsPackedMasks) =>
                {
                    string bakedImagePath = BakeDistanceFieldAndReport(imagePath, sourcePixelsPerOutputPixel, sourceIsPackedMasks);
                    if (bakedImagePath == null)
                    {
                        return;
                    }

                    RescanProject();
                    Texture2D bakedImage = AssetDatabase.LoadAssetAtPath<Texture2D>(bakedImagePath);
                    sidebar.SetMode(TexturesModeName);
                    ShowImage(bakedImage);
                    textureCatalog.SetSelectedTexture(bakedImage);
                });
                return;
            }

            if (workingCopy == null || workingCopy.texture == null || !ConfirmDiscardIfUnsaved())
            {
                return;
            }

            FlipbookAsset sourceFlipbook = LoadedFlipbook;
            string sourcePath = AssetDatabase.GetAssetPath(workingCopy.texture);
            int startLayerIndex = selectedFrameListPosition >= 0 && selectedFrameListPosition < workingCopy.frames.Count
                ? workingCopy.frames[selectedFrameListPosition].index
                : 0;
            FlipbookDistanceFieldCompareWindow.Open(sourcePath, workingCopy.texture.depth, startLayerIndex, (int sourcePixelsPerOutputPixel, bool sourceIsPackedMasks) =>
            {
                string outputPath = BakeDistanceFieldAndReport(sourcePath, sourcePixelsPerOutputPixel, sourceIsPackedMasks);
                if (outputPath == null)
                {
                    return;
                }

                // A flipbook's bake keeps its layout as a new flipbook; a bare texture's bake stays a texture.
                if (sourceFlipbook == null)
                {
                    RescanProject();
                    Texture2DArray bakedArray = AssetDatabase.LoadAssetAtPath<Texture2DArray>(outputPath);
                    if (bakedArray != null)
                    {
                        sidebar.SetMode(TexturesModeName);
                        LoadArray(bakedArray);
                    }

                    return;
                }

                FlipbookAsset bakedFlipbook = FlipbookDistanceFieldBuilder.ConfigureFlipbookForBakedGrid(outputPath, sourceFlipbook);
                RescanProject();
                if (bakedFlipbook != null)
                {
                    LoadFlipbook(bakedFlipbook);
                }
            });
        }

        private void OpenBakeDistanceFieldMenuForSelectedImages()
        {
            IReadOnlyList<ImageCatalogEntry> selectedImages = images.SelectedEntries;
            if (selectedImages.Count == 0)
            {
                ToolkitChrome.SetStatus(statusLabel, "Select an image in the list first.", ToolkitStatusTone.Warning);
                return;
            }

            ShowDistanceFieldSizeMenu((int sourcePixelsPerOutputPixel, bool sourceIsPackedMasks) =>
            {
                for (int imageIndex = 0; imageIndex < selectedImages.Count; imageIndex++)
                {
                    BakeDistanceFieldAndReport(selectedImages[imageIndex].AssetPath, sourcePixelsPerOutputPixel, sourceIsPackedMasks);
                }

                RescanProject();
            });
        }

        private static readonly string[] DistanceFieldSourceKindLabels =
        {
            "Plain art (fill and outline)", "Packed masks (a shape in each channel)",
        };

        private static void ShowDistanceFieldSizeMenu(Action<int, bool> onChosen)
        {
            GenericMenu sizeMenu = new GenericMenu();
            for (int kindIndex = 0; kindIndex < DistanceFieldSourceKindLabels.Length; kindIndex++)
            {
                bool sourceIsPackedMasks = kindIndex == 1;
                for (int sizeIndex = 0; sizeIndex < DistanceFieldSizeLabels.Length; sizeIndex++)
                {
                    int sourcePixelsPerOutputPixel = DistanceFieldSourcePixelsPerOutputPixel[sizeIndex];
                    sizeMenu.AddItem(
                        new GUIContent(DistanceFieldSourceKindLabels[kindIndex] + "/" + DistanceFieldSizeLabels[sizeIndex]), false,
                        () => onChosen(sourcePixelsPerOutputPixel, sourceIsPackedMasks));
                }
            }

            sizeMenu.ShowAsContext();
        }

        private string BakeDistanceFieldAndReport(string sourcePath, int sourcePixelsPerOutputPixel, bool sourceIsPackedMasks)
        {
            string outputPath = FlipbookDistanceFieldBuilder.Bake(sourcePath, sourcePixelsPerOutputPixel, sourceIsPackedMasks, out string error);
            if (outputPath == null)
            {
                ToolkitChrome.SetStatus(statusLabel, error, ToolkitStatusTone.Error);
                Debug.LogWarning("Bake SDF: " + error);
                return null;
            }

            ToolkitChrome.SetStatus(statusLabel, "Baked " + System.IO.Path.GetFileName(outputPath), ToolkitStatusTone.Ok);
            return outputPath;
        }

        private static readonly string[] ReadModeLabels = { "Colour", "Distance field", "Two shapes" };

        private void OnReadModeChanged(int selectedIndex)
        {
            if (workingCopy == null || (int)workingCopy.readMode == selectedIndex)
            {
                return;
            }

            workingCopy.readMode = (FlipbookReadMode)selectedIndex;
            MarkUnsaved();
            RefreshSheetLayoutControls();
            frames.RefreshRows();
            preview.Refresh();
        }

        private void OnSheetLayoutCountChanged(bool isDrawings, int newValue)
        {
            if (workingCopy == null)
            {
                return;
            }

            int clampedValue = Mathf.Clamp(newValue, 1, 64);
            if (isDrawings)
            {
                workingCopy.drawingsPerLook = clampedValue;
                if (workingCopy.drawingNames.Count > clampedValue)
                {
                    workingCopy.drawingNames.RemoveRange(clampedValue, workingCopy.drawingNames.Count - clampedValue);
                }
            }
            else
            {
                workingCopy.statesPerLook = clampedValue;
            }

            MarkUnsaved();
            RefreshSheetLayoutControls();
            preview.Refresh();
        }

        private void OnDrawingNameChanged(int drawingIndex, string newName)
        {
            if (workingCopy == null)
            {
                return;
            }

            while (workingCopy.drawingNames.Count <= drawingIndex)
            {
                workingCopy.drawingNames.Add(string.Empty);
            }

            workingCopy.drawingNames[drawingIndex] = newName.Trim();
            MarkUnsaved();
            preview.Refresh();
        }

        private void OnFrameSelected(int frameIndex)
        {
            selectedFrameListPosition = frameIndex;
            preview.HighlightFrame(frameIndex);
        }

        private void OnFrameClicked(int frameIndex)
        {
            frames.SelectFrame(frameIndex);
        }

        private void OnFilterModeChanged(ChangeEvent<Enum> changeEvent)
        {
            if (workingCopy == null)
            {
                return;
            }

            if (workingCopy.IsImportedArray)
            {
                FilterMode newFilterMode = (FilterMode)changeEvent.newValue;
                WriteToImportedArrayImporter(arrayImporter => arrayImporter.filterMode = newFilterMode);
                return;
            }

            workingCopy.filterMode = (FilterMode)changeEvent.newValue;
            MarkUnsaved();
        }

        private void WriteToImportedArrayImporter(Action<TextureImporter> applySetting)
        {
            TextureImporter arrayImporter =
                AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(workingCopy.texture)) as TextureImporter;
            if (arrayImporter != null)
            {
                applySetting(arrayImporter);
                arrayImporter.SaveAndReimport();
            }

            RefreshModeControls();
        }

        private void OnMakeEditableClicked()
        {
            if (workingCopy == null || !workingCopy.IsImportedArray || !ConfirmDiscardIfUnsaved())
            {
                return;
            }

            FlipbookAsset editable = FlipbookAssetUtility.ExtractArrayLayersToEditableFlipbook(workingCopy.texture);
            if (editable == null)
            {
                return;
            }

            LoadFlipbook(editable);
            RescanProject();
        }

        private void OnWrapModeChanged(ChangeEvent<Enum> changeEvent)
        {
            if (workingCopy == null)
            {
                return;
            }

            if (workingCopy.IsImportedArray)
            {
                TextureWrapMode newWrapMode = (TextureWrapMode)changeEvent.newValue;
                WriteToImportedArrayImporter(arrayImporter => arrayImporter.wrapMode = newWrapMode);
                return;
            }

            workingCopy.wrapMode = (TextureWrapMode)changeEvent.newValue;
            MarkUnsaved();
        }

        private void OnGenerateMipsChanged(ChangeEvent<bool> changeEvent)
        {
            if (workingCopy == null)
            {
                return;
            }

            if (workingCopy.IsImportedArray)
            {
                bool newMipmapEnabled = changeEvent.newValue;
                WriteToImportedArrayImporter(arrayImporter => arrayImporter.mipmapEnabled = newMipmapEnabled);
                return;
            }

            workingCopy.generateMips = changeEvent.newValue;
            MarkUnsaved();
        }

        private void OnLinearChanged(ChangeEvent<bool> changeEvent)
        {
            if (workingCopy == null)
            {
                return;
            }

            if (workingCopy.IsImportedArray)
            {
                bool newSrgbTexture = !changeEvent.newValue;
                WriteToImportedArrayImporter(arrayImporter => arrayImporter.sRGBTexture = newSrgbTexture);
                return;
            }

            workingCopy.linear = changeEvent.newValue;
            MarkUnsaved();
        }

        private void OnImportSettingsSourceChanged(ChangeEvent<UnityEngine.Object> changeEvent)
        {
            if (workingCopy == null)
            {
                return;
            }

            workingCopy.importSettingsSource = changeEvent.newValue as Texture2DArray;
            MarkUnsaved();
        }

        private void OnChooseOutputPathClicked()
        {
            if (workingCopy == null)
            {
                return;
            }

            string startDirectory = "Assets";
            string startName = string.IsNullOrEmpty(workingCopy.outputPath)
                ? "T_Flipbook_Array"
                : System.IO.Path.GetFileNameWithoutExtension(workingCopy.outputPath);

            if (!string.IsNullOrEmpty(workingCopy.outputPath))
            {
                string existingDirectory = System.IO.Path.GetDirectoryName(workingCopy.outputPath);
                if (!string.IsNullOrEmpty(existingDirectory))
                {
                    startDirectory = existingDirectory.Replace('\\', '/');
                }
            }

            string chosenPath = EditorUtility.SaveFilePanelInProject(
                "Flipbook output", startName, "png",
                "Choose where the grid PNG is written; it imports as a Texture2DArray.", startDirectory);

            if (string.IsNullOrEmpty(chosenPath))
            {
                return;
            }

            workingCopy.outputPath = chosenPath;
            outputPathRow.Path = workingCopy.outputPath;
            MarkUnsaved();
        }

        private void Bake()
        {
            if (workingCopy == null || workingCopy.IsImportedArray)
            {
                return;
            }

            if (string.IsNullOrEmpty(workingCopy.outputPath))
            {
                workingCopy.outputPath = FlipbookBaker.DefaultOutputPathFor(AssetDatabase.GetAssetPath(LoadedFlipbook));
                outputPathRow.Path = workingCopy.outputPath;
            }

            if (!baker.Bake(workingCopy, out string error))
            {
                EditorUtility.DisplayDialog("Bake failed", error, "OK");
                return;
            }

            MarkUnsaved();
            frames.RefreshRows();
            preview.Refresh();
            RefreshInfoLabel();
            RefreshModeControls();
            EditorGUIUtility.PingObject(workingCopy.texture);
        }

        private void Save()
        {
            if (workingCopy == null)
            {
                return;
            }

            if (LoadedArray != null)
            {
                FlipbookAsset existingFlipbook = FlipbookAssetUtility.FindFlipbookForArray(LoadedArray);
                if (existingFlipbook != null)
                {
                    // Open it as saved: writing this bare view over it would wipe its layout.
                    sidebar.SetMode(FlipbooksModeName);
                    LoadFlipbook(existingFlipbook);
                    return;
                }

                FlipbookAsset namesFlipbook = FlipbookAssetUtility.GetOrCreateFlipbookForArray(LoadedArray);
                if (namesFlipbook == null)
                {
                    EditorUtility.DisplayDialog(
                        "Save failed",
                        "Could not create a names asset beside '" + LoadedArray.name + "'.",
                        "OK");
                    return;
                }

                workingCopy.name = namesFlipbook.name;
                FlipbookAssetUtility.SaveWorkingCopy(workingCopy, namesFlipbook);
                LoadedFlipbook = namesFlipbook;
                LoadedArray = null;
                catalog.RescanProject();
                sidebar.SetMode(FlipbooksModeName);
                catalog.SetSelectedFlipbook(namesFlipbook);
            }
            else
            {
                FlipbookAssetUtility.SaveWorkingCopy(workingCopy, LoadedFlipbook);
            }

            HasUnsavedChanges = false;
            RefreshFlipbookLabel();
            RefreshInfoLabel();
            RefreshModeControls();
            catalog.RefreshRows();
        }

        private bool ConfirmDiscardIfUnsaved()
        {
            if (!HasUnsavedChanges)
            {
                return true;
            }

            string message = LoadedFlipbook != null
                ? "'" + LoadedFlipbook.name + "' has unsaved changes. Discard them?"
                : "The flipbook has unsaved changes.";

            return EditorUtility.DisplayDialog("Unsaved changes", message, "Discard", "Cancel");
        }

        private void MarkUnsaved()
        {
            HasUnsavedChanges = true;
            RefreshFlipbookLabel();
            RefreshModeControls();
        }

        private void RefreshFlipbookLabel()
        {
            string baseText = LoadedFlipbook != null
                ? LoadedFlipbook.name
                : LoadedArray != null ? LoadedArray.name : viewedImage != null ? viewedImage.name : "Textures";
            flipbookLabel.text = HasUnsavedChanges ? baseText + "  ●" : baseText;
        }

        private void RefreshModeControls()
        {
            bool importedMode = workingCopy != null && workingCopy.IsImportedArray;
            bool viewingImage = viewedImage != null;
            bool bareTexture = LoadedArray != null;
            FlipbookAsset flipbookOfBareTexture = bareTexture ? FlipbookAssetUtility.FindFlipbookForArray(LoadedArray) : null;

            bakeButton.style.display = viewingImage || bareTexture ? DisplayStyle.None : DisplayStyle.Flex;
            saveButton.style.display = viewingImage ? DisplayStyle.None : DisplayStyle.Flex;
            useAsTextureButton.style.display = viewingImage ? DisplayStyle.Flex : DisplayStyle.None;
            if (viewingImage)
            {
                bool isTexture = ToolkitTextureLabelUtility.IsMarkedAsTexture(viewedImage);
                ToolkitIcons.SetButtonIconAndText(
                    useAsTextureButton, isTexture ? "d_Toolbar Minus" : "d_Toolbar Plus", isTexture ? "Remove from textures" : "Use as texture");
            }

            ToolkitIcons.SetButtonIconAndText(
                saveButton, "d_SaveAs", !bareTexture ? "Save" : flipbookOfBareTexture != null ? "Open flipbook" : "Make flipbook");
            sheetLayoutRow.style.display = bareTexture ? DisplayStyle.None : DisplayStyle.Flex;
            sheetLayoutNamesHost.style.display = bareTexture ? DisplayStyle.None : DisplayStyle.Flex;
            importedHintLabel.text = bareTexture ? BareTextureHint : ImportedFlipbookHint;

            bakeButton.SetEnabled(workingCopy != null && !importedMode);
            bakeButton.tooltip = workingCopy == null
                ? NothingSelectedTooltip
                : importedMode ? BakeButtonImportedTooltip : BakeButtonNormalTooltip;
            importSettingsSourceField.SetEnabled(!importedMode);
            importSettingsSourceField.tooltip = importedMode
                ? "An imported array takes its settings from its own importer."
                : "Bake copies this array's import settings (compression, filter, mips, sRGB). Empty uses the project defaults.";
            makeEditableButton.style.display = importedMode && !bareTexture ? DisplayStyle.Flex : DisplayStyle.None;
            bool canBakeDistanceField = viewingImage
                || (workingCopy != null && workingCopy.texture != null && workingCopy.readMode == FlipbookReadMode.Colour);
            bakeDistanceFieldButton.style.display = canBakeDistanceField ? DisplayStyle.Flex : DisplayStyle.None;

            outputCard.style.display = importedMode ? DisplayStyle.None : DisplayStyle.Flex;
            importedHintLabel.style.display = importedMode ? DisplayStyle.Flex : DisplayStyle.None;

            if (importedMode)
            {
                TextureImporter arrayImporter =
                    AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(workingCopy.texture)) as TextureImporter;

                if (arrayImporter != null)
                {
                    filterModeField.SetValueWithoutNotify(arrayImporter.filterMode);
                    wrapModeField.SetValueWithoutNotify(arrayImporter.wrapMode);
                    generateMipsToggle.SetValueWithoutNotify(arrayImporter.mipmapEnabled);
                    linearToggle.SetValueWithoutNotify(!arrayImporter.sRGBTexture);
                }
                else if (workingCopy.texture != null)
                {
                    filterModeField.SetValueWithoutNotify(workingCopy.texture.filterMode);
                    wrapModeField.SetValueWithoutNotify(workingCopy.texture.wrapMode);
                    generateMipsToggle.SetValueWithoutNotify(workingCopy.texture.mipmapCount > 1);
                    linearToggle.SetValueWithoutNotify(false);
                }
            }

            bool saveEnabled = workingCopy != null;
            saveButton.SetEnabled(saveEnabled);
            saveButton.tooltip = workingCopy == null
                ? NothingSelectedTooltip
                : bareTexture
                ? (flipbookOfBareTexture != null
                    ? "This texture already has a flipbook. Open it."
                    : "Make a flipbook for this texture, saved beside it. It then shows under Flipbooks.")
                : importedMode && !saveEnabled
                ? SaveButtonImportedDisabledTooltip
                : SaveButtonNormalTooltip;
        }

        private static bool AnyFrameNameDiffersFromLayerIndex(FlipbookAsset flipbook)
        {
            for (int frameListPosition = 0; frameListPosition < flipbook.frames.Count; frameListPosition++)
            {
                FlipbookFrame frame = flipbook.frames[frameListPosition];
                if (frame.name != frame.index.ToString())
                {
                    return true;
                }
            }

            return false;
        }

        // Folded by default: the card is set once a sheet, and unfolded it takes the height the contact sheet needs.
        private static void MakeImportSettingsCardFoldable(VisualElement card, VisualElement cardBody)
        {
            Label cardTitle = card.Q<Label>(className: "toolkit-card__title");
            VisualElement cardHeader = cardTitle.parent;
            string titleText = cardTitle.text;
            cardHeader.tooltip = "Filter, wrap, mips and colour space of the baked array. Click to fold or unfold.";

            void ApplyFolded(bool folded)
            {
                cardBody.style.display = folded ? DisplayStyle.None : DisplayStyle.Flex;
                cardTitle.text = (folded ? FoldedGlyph : UnfoldedGlyph) + titleText;
            }

            ApplyFolded(EditorPrefs.GetBool(ImportSettingsFoldedPrefsKey, true));
            cardHeader.RegisterCallback<ClickEvent>(clickEvent =>
            {
                bool folded = !EditorPrefs.GetBool(ImportSettingsFoldedPrefsKey, true);
                EditorPrefs.SetBool(ImportSettingsFoldedPrefsKey, folded);
                ApplyFolded(folded);
            });
        }

        private void RefreshInfoLabel()
        {
            string infoText = BuildInfoText();
            infoLabel.text = infoText;
            infoLabel.style.display = infoText.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
        }

        private string BuildInfoText()
        {
            if (viewedImage != null)
            {
                return viewedImage.width + "x" + viewedImage.height;
            }

            if (workingCopy == null)
            {
                return string.Empty;
            }

            if (workingCopy.texture != null)
            {
                return workingCopy.layerSize.x + "x" + workingCopy.layerSize.y;
            }

            if (workingCopy.frames.Count > 0 && workingCopy.frames[0].source != null)
            {
                Texture2D firstSource = workingCopy.frames[0].source;
                return firstSource.width + "x" + firstSource.height;
            }

            return string.Empty;
        }

        private void SetControlsEnabled(bool enabled)
        {
            bool viewingImage = viewedImage != null;
            flipbookContent.style.display = enabled && !viewingImage ? DisplayStyle.Flex : DisplayStyle.None;
            textureViewer.style.display = viewingImage ? DisplayStyle.Flex : DisplayStyle.None;
            noFlipbookEmptyState.style.display = enabled || viewingImage ? DisplayStyle.None : DisplayStyle.Flex;
        }
    }
}
