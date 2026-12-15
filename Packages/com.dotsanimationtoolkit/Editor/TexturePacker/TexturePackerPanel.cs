// Copyright (c) 2026 Spencer Park. All rights reserved.

using System;
using System.IO;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace DotsAnimationToolkit.Editor
{
    /// <summary>Hosts the texture packer sidebar and graph, and owns baking, preview refresh, and recipe load/save/discard.</summary>
    public sealed class TexturePackerPanel : VisualElement, IDisposable
    {
        private const int PreviewDebounceMilliseconds = 250;
        private const int PreviewMaxDimension = 128;
        private const int SourceChannelPreviewMaxDimension = 96;

        public TexturePackRecipeAsset LoadedRecipe { get; private set; }
        public TexturePackerSidebar Sidebar { get; }
        public TexturePackerGraphView Graph { get; }

        private readonly VisualElement graphHost;
        private readonly VisualElement emptyGraphHint;
        private readonly Label recipeLabel;
        private readonly Label unsavedChangesBadge;
        private readonly TexturePackBaker baker = new TexturePackBaker();
        private readonly TextureArrayEditingSession arraySession;
        private readonly TexturePackRecipeAsset singleRecipeGraphSnapshot;
        private Button bakeButton;
        private Button bakeAsButton;
        private Button saveButton;
        private Button clearButton;
        private bool isArrayDocumentActive;

        private string outputAssetPath = string.Empty;
        private bool resolutionAssigned;
        private bool hasUnsavedChanges;
        private bool isRestoringGraph;
        private IVisualElementScheduledItem scheduledPreview;

        public TexturePackerPanel()
        {
            style.flexGrow = 1f;

            recipeLabel = new Label();
            recipeLabel.name = "texture-packer-recipe-label";
            recipeLabel.AddToClassList("toolkit-pane-title");

            unsavedChangesBadge = ToolkitChrome.MakeBadge("modified", ToolkitStatusTone.Neutral);
            unsavedChangesBadge.name = "texture-packer-unsaved-badge";
            unsavedChangesBadge.tooltip = "This setup has changes that are not saved to a recipe asset.";
            unsavedChangesBadge.style.marginLeft = 6f;
            unsavedChangesBadge.style.display = DisplayStyle.None;

            Sidebar = new TexturePackerSidebar();
            Sidebar.Images.ImagesActivated += textures => Graph.AddSourcesAtVisibleCenter(textures);
            Sidebar.Recipes.RecipeSelected += OnRecipeSelected;
            Sidebar.Recipes.NewRequested += OnNewRequested;
            Sidebar.Recipes.SaveRequested += SaveRecipe;
            Sidebar.Recipes.RecipeRenameRequested += OnRecipeRenameRequested;
            Sidebar.Recipes.RecipeDeleteRequested += OnRecipeDeleteRequested;
            Sidebar.ModeChanged += OnSidebarModeChanged;
            Sidebar.Arrays.ArrayRecipeSelected += OnArrayRecipeSelected;
            Sidebar.Arrays.NewRequested += OnArrayNewRequested;
            Sidebar.Arrays.SaveRequested += SaveArray;
            Sidebar.Arrays.ArrayRecipeRenameRequested += OnArrayRecipeRenameRequested;
            Sidebar.Arrays.ArrayRecipeDeleteRequested += OnArrayRecipeDeleteRequested;

            Graph = new TexturePackerGraphView();
            Graph.style.flexGrow = 1f;
            Graph.GraphChanged += OnGraphChanged;
            Graph.OutputNode.SettingsChanged += OnOutputSettingsChanged;
            Graph.OutputNode.MatchLargestSourceRequested += OnMatchLargestSourceRequested;
            Graph.SourceChannelViewChanged += OnSourceChannelViewChanged;

            arraySession = new TextureArrayEditingSession(Graph);
            arraySession.StateChanged += RefreshRecipeLabel;
            singleRecipeGraphSnapshot = ScriptableObject.CreateInstance<TexturePackRecipeAsset>();
            singleRecipeGraphSnapshot.hideFlags = HideFlags.HideAndDontSave;

            graphHost = new VisualElement();
            graphHost.name = "texture-packer-graph-host";
            graphHost.style.flexGrow = 1f;
            graphHost.Add(Graph);

            // Over the graph but never in its way: pointer events fall through to the canvas.
            emptyGraphHint = ToolkitChrome.MakeEmptyState(
                "texture-packer-empty",
                "Nothing to pack yet",
                "Double-click an image on the left to put it on the canvas, then drag from one of its channels to R, G, B or A on Pack Output.",
                null,
                null);
            emptyGraphHint.pickingMode = PickingMode.Ignore;
            emptyGraphHint.Query<VisualElement>().ForEach(child => child.pickingMode = PickingMode.Ignore);
            graphHost.Add(emptyGraphHint);

            VisualElement graphColumn = new VisualElement();
            graphColumn.name = "texture-packer-graph-column";
            graphColumn.style.flexGrow = 1f;
            graphColumn.style.minWidth = 480f;
            graphColumn.Add(BuildHeader());
            VisualElement workRow = new VisualElement();
            workRow.name = "texture-packer-work-row";
            workRow.style.flexDirection = FlexDirection.Row;
            workRow.style.flexGrow = 1f;
            arraySession.SidePane.style.display = DisplayStyle.None;
            workRow.Add(arraySession.SidePane);
            workRow.Add(graphHost);
            graphColumn.Add(workRow);

            CoverPaneSplitView splitView = new CoverPaneSplitView("TexturePacker.Sidebar", 0, 280f, TwoPaneSplitViewOrientation.Horizontal);
            splitView.style.flexGrow = 1f;
            splitView.Add(Sidebar);
            splitView.Add(graphColumn);
            Add(splitView);

            RefreshRecipeLabel();
            RefreshEmptyGraphHint();
            SchedulePreviewRefresh();
        }

        private void RefreshEmptyGraphHint()
        {
            emptyGraphHint.style.display = Graph.CollectSourceGuids().Count == 0 ? DisplayStyle.Flex : DisplayStyle.None;
        }

        private VisualElement BuildHeader()
        {
            VisualElement header = new VisualElement();
            header.name = "texture-packer-header";
            header.AddToClassList("toolkit-pane-header");
            // The graph column is flush, so the header insets itself (#texture-packer-header in the
            // window sheet) or its buttons sit on the window edge.
            header.Add(recipeLabel);
            header.Add(unsavedChangesBadge);

            VisualElement actions = new VisualElement();
            actions.AddToClassList("toolkit-pane-actions");
            actions.AddToClassList("toolkit-action-run");

            bakeButton = ToolkitChrome.MakePrimaryAction(
                OnBakeClicked, "d_PreTextureRGB", "Write the packed PNG to disk, overwriting the output asset in place.", "Bake");
            ToolkitIcons.SetButtonGlyph(bakeButton, ToolkitGlyphId.VatBake);
            bakeButton.name = "texture-packer-bake-button";
            actions.Add(bakeButton);

            bakeAsButton = ToolkitIcons.MakeIconTextButton(
                OnBakeAsClicked, "d_PreTextureRGB", "Choose a new output path, then bake.", "Bake As…");
            ToolkitIcons.SetButtonGlyph(bakeAsButton, ToolkitGlyphId.VatBake);
            bakeAsButton.name = "texture-packer-bake-as-button";
            actions.Add(bakeAsButton);

            saveButton = ToolkitIcons.MakeIconTextButton(
                OnSaveClicked, "d_SaveAs", "Save this node setup as a reusable recipe asset. Baking does not need one.", "Save as recipe");
            saveButton.name = "texture-packer-save-as-recipe-button";
            ToolkitChrome.StyleButton(saveButton, ToolkitButtonVariant.Secondary);
            actions.Add(saveButton);

            clearButton = ToolkitIcons.MakeIconTextButton(
                OnClearButtonClicked, ToolkitIcons.Trash, "Remove every source node and wire. The output node stays.", "Clear");
            clearButton.name = "texture-packer-clear-button";
            ToolkitChrome.StyleButton(clearButton, ToolkitButtonVariant.Destructive);
            actions.Add(clearButton);

            header.Add(actions);
            return header;
        }

        public void RescanProject()
        {
            Sidebar.RescanProject();
            Sidebar.Images.SetOnCanvasGuids(Graph.CollectSourceGuids());
        }

        public void LoadRecipe(TexturePackRecipeAsset recipe)
        {
            // First: the Recipes mode change at the end would otherwise restore the snapshot over this recipe.
            ExitArrayDocument();
            isRestoringGraph = true;
            // Before the load: the load raises GraphChanged, and an unassigned size would be replaced by the largest source's.
            resolutionAssigned = recipe.HasAnySource;
            Graph.LoadFromRecipe(recipe);
            isRestoringGraph = false;

            LoadedRecipe = recipe;
            outputAssetPath = recipe.outputAssetPath;
            Graph.OutputNode.SetOutputPathLabel(outputAssetPath);
            hasUnsavedChanges = false;
            RefreshRecipeLabel();
            Sidebar.Recipes.SetSelectedRecipe(recipe);
            Sidebar.SetMode(TexturePackerSidebar.SidebarMode.Recipes);
            TexturePackRecipeAssetUtility.RememberRecipeFolder(DirectoryOfOrAssets(AssetDatabase.GetAssetPath(recipe)));
            Sidebar.Images.SetOnCanvasGuids(Graph.CollectSourceGuids());
            SchedulePreviewRefresh();
        }

        public void LoadArrayRecipe(TextureArrayRecipeAsset recipe)
        {
            Sidebar.SetMode(TexturePackerSidebar.SidebarMode.Arrays);
            arraySession.LoadRecipe(recipe);
            Sidebar.Arrays.SetSelectedArrayRecipe(recipe);
            TextureArrayRecipeAssetEditing.RememberArrayRecipeFolder(DirectoryOfOrAssets(AssetDatabase.GetAssetPath(recipe)));
        }

        public void Dispose()
        {
            arraySession.Dispose();
            if (singleRecipeGraphSnapshot != null)
            {
                UnityEngine.Object.DestroyImmediate(singleRecipeGraphSnapshot);
            }
            Graph.OutputNode.DisposePreviewTexture();
            foreach (SourceImageNodeView sourceNode in Graph.EnumerateSourceNodes())
            {
                sourceNode.DisposeChannelPreview();
            }
            baker.ClearSourceCache();
            scheduledPreview?.Pause();
        }

        private void OnSidebarModeChanged(string modeName)
        {
            switch (Sidebar.ActiveMode)
            {
                case TexturePackerSidebar.SidebarMode.Arrays:
                    EnterArrayDocument();
                    break;
                case TexturePackerSidebar.SidebarMode.Recipes:
                    ExitArrayDocument();
                    break;
            }
        }

        private void EnterArrayDocument()
        {
            if (isArrayDocumentActive)
            {
                return;
            }

            Graph.WriteToRecipe(singleRecipeGraphSnapshot);
            singleRecipeGraphSnapshot.outputAssetPath = outputAssetPath;
            isArrayDocumentActive = true;
            isRestoringGraph = true;
            arraySession.Activate();
            isRestoringGraph = false;
            arraySession.SidePane.style.display = DisplayStyle.Flex;
            ApplyDocumentModeToHeader();
            RefreshRecipeLabel();
            RefreshEmptyGraphHint();
            SchedulePreviewRefresh();
        }

        private void ExitArrayDocument()
        {
            if (!isArrayDocumentActive)
            {
                return;
            }

            arraySession.Deactivate();
            isArrayDocumentActive = false;
            // isRestoringGraph keeps this restore from marking the single recipe unsaved; its flag survives the trip.
            isRestoringGraph = true;
            resolutionAssigned = singleRecipeGraphSnapshot.HasAnySource;
            Graph.LoadFromRecipe(singleRecipeGraphSnapshot);
            isRestoringGraph = false;
            Graph.OutputNode.SetOutputPathLabel(outputAssetPath);
            arraySession.SidePane.style.display = DisplayStyle.None;
            ApplyDocumentModeToHeader();
            RefreshRecipeLabel();
            Sidebar.Images.SetOnCanvasGuids(Graph.CollectSourceGuids());
            RefreshEmptyGraphHint();
            SchedulePreviewRefresh();
        }

        private void ApplyDocumentModeToHeader()
        {
            if (isArrayDocumentActive)
            {
                bakeButton.tooltip = "Bake every slice into the array PNG (rewritten in place) and refresh its flipbook.";
                bakeAsButton.tooltip = "Choose a new array PNG path, then bake.";
                saveButton.tooltip = "Write the array recipe to its asset. Baking does not save it.";
                ToolkitIcons.SetButtonIconAndText(saveButton, "d_SaveAs", "Save array");
                clearButton.tooltip = "Remove every image and wire from the selected slice.";
                return;
            }

            bakeButton.tooltip = "Write the packed PNG to disk, overwriting the output asset in place.";
            bakeAsButton.tooltip = "Choose a new output path, then bake.";
            saveButton.tooltip = "Save this node setup as a reusable recipe asset. Baking does not need one.";
            ToolkitIcons.SetButtonIconAndText(saveButton, "d_SaveAs", "Save as recipe");
            clearButton.tooltip = "Remove every source node and wire. The output node stays.";
        }

        private void OnBakeClicked()
        {
            if (isArrayDocumentActive)
            {
                arraySession.Bake();
                return;
            }
            Bake();
        }

        private void OnBakeAsClicked()
        {
            if (isArrayDocumentActive)
            {
                arraySession.BakeAs();
                return;
            }
            BakeAs();
        }

        private void OnSaveClicked()
        {
            if (isArrayDocumentActive)
            {
                SaveArray();
                return;
            }
            SaveRecipe();
        }

        private void SaveArray()
        {
            arraySession.Save();
            Sidebar.Arrays.RescanProject();
            Sidebar.Arrays.SetSelectedArrayRecipe(arraySession.LoadedRecipe);
        }

        private void OnArrayRecipeSelected(TextureArrayRecipeAsset recipe)
        {
            if (!arraySession.ConfirmDiscardIfUnsaved())
            {
                Sidebar.Arrays.SetSelectedArrayRecipe(arraySession.LoadedRecipe);
                return;
            }

            arraySession.LoadRecipe(recipe);
            TextureArrayRecipeAssetEditing.RememberArrayRecipeFolder(DirectoryOfOrAssets(AssetDatabase.GetAssetPath(recipe)));
        }

        private void OnArrayNewRequested()
        {
            if (!arraySession.ConfirmDiscardIfUnsaved())
            {
                return;
            }

            TextureArrayRecipeAsset newRecipe = TextureArrayRecipeAssetEditing.CreateArrayRecipeWithPrompt();
            if (newRecipe == null)
            {
                return;
            }

            Sidebar.Arrays.RescanProject();
            LoadArrayRecipe(newRecipe);
            EditorGUIUtility.PingObject(newRecipe);
        }

        private void OnArrayRecipeRenameRequested(TextureArrayRecipeAsset recipe, string newName)
        {
            TextureArrayRecipeAssetEditing.RenameArrayRecipe(recipe, newName);
            Sidebar.Arrays.RescanProject();
            Sidebar.Arrays.SetSelectedArrayRecipe(arraySession.LoadedRecipe);
            arraySession.HandleRecipeRenamed();
        }

        private void OnArrayRecipeDeleteRequested(TextureArrayRecipeAsset recipe)
        {
            bool confirmedDelete = EditorUtility.DisplayDialog(
                "Delete Array Recipe",
                "Delete '" + recipe.name + "'? The array texture and its flipbook are not touched.",
                "Delete", "Cancel");

            if (!confirmedDelete)
            {
                return;
            }

            TextureArrayRecipeAssetEditing.TrashArrayRecipe(recipe);
            arraySession.HandleRecipeTrashed(recipe);
            Sidebar.Arrays.RescanProject();
        }

        private void Bake()
        {
            if (string.IsNullOrEmpty(outputAssetPath))
            {
                BakeAs();
                return;
            }
            BakeTo(outputAssetPath);
        }

        private void BakeAs()
        {
            string startDirectory = DirectoryOfOrAssets(outputAssetPath);
            string startName = string.IsNullOrEmpty(outputAssetPath) ? "T_Packed" : Path.GetFileNameWithoutExtension(outputAssetPath);

            string chosenPath = EditorUtility.SaveFilePanelInProject(
                "Bake packed texture", startName, "png",
                "Choose where the packed texture is written.", startDirectory);

            if (string.IsNullOrEmpty(chosenPath))
            {
                return;
            }

            BakeTo(chosenPath);
        }

        // Folder of the given asset path, as a forward-slashed project-relative path. Falls back to "Assets".
        private static string DirectoryOfOrAssets(string assetPath)
        {
            if (string.IsNullOrEmpty(assetPath))
            {
                return "Assets";
            }

            string directory = Path.GetDirectoryName(assetPath);
            return string.IsNullOrEmpty(directory) ? "Assets" : directory.Replace('\\', '/');
        }

        private void BakeTo(string targetAssetPath)
        {
            PackRequest request = Graph.BuildPackRequest(targetAssetPath);

            if (!baker.Bake(request))
            {
                return;
            }

            outputAssetPath = targetAssetPath;
            Graph.OutputNode.SetOutputPathLabel(outputAssetPath);
            MarkUnsaved();

            Texture2D bakedTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(outputAssetPath);
            if (bakedTexture != null)
            {
                EditorGUIUtility.PingObject(bakedTexture);
            }

            SchedulePreviewRefresh();
        }

        private void OnGraphChanged()
        {
            if (isArrayDocumentActive)
            {
                Sidebar.Images.SetOnCanvasGuids(Graph.CollectSourceGuids());
                RefreshEmptyGraphHint();
                if (!isRestoringGraph && !arraySession.IsLoadingSliceIntoGraph)
                {
                    arraySession.HandleGraphChanged();
                }
                SchedulePreviewRefresh();
                return;
            }

            AutoAssignResolution();
            Sidebar.Images.SetOnCanvasGuids(Graph.CollectSourceGuids());
            RefreshEmptyGraphHint();
            MarkUnsaved();
            SchedulePreviewRefresh();
        }

        private void OnOutputSettingsChanged()
        {
            if (isArrayDocumentActive)
            {
                if (!isRestoringGraph && !arraySession.IsLoadingSliceIntoGraph)
                {
                    arraySession.HandleOutputSettingsChanged();
                }
                SchedulePreviewRefresh();
                return;
            }

            MarkUnsaved();
            SchedulePreviewRefresh();
        }

        private void OnMatchLargestSourceRequested()
        {
            resolutionAssigned = false;
            AutoAssignResolution();
            SchedulePreviewRefresh();
            MarkUnsaved();
            if (isArrayDocumentActive)
            {
                arraySession.HandleOutputSettingsChanged();
            }
        }

        private void OnSourceChannelViewChanged(SourceImageNodeView node, int channelIndex)
        {
            if (channelIndex < 0)
            {
                node.SetChannelPreview(null);
                return;
            }

            string sourcePath = AssetDatabase.GetAssetPath(node.SourceTexture);

            PackRequest request = new PackRequest
            {
                channels = new PackChannelBinding[PackChannelIndex.Count],
                resolution = new Vector2Int(node.SourceTexture.width, node.SourceTexture.height),
                outputAssetPath = string.Empty
            };
            request.channels[PackChannelIndex.Red] = new PackChannelBinding { sourceAssetPath = sourcePath, sourceChannel = channelIndex, defaultValue = 0f };
            request.channels[PackChannelIndex.Green] = new PackChannelBinding { sourceAssetPath = sourcePath, sourceChannel = channelIndex, defaultValue = 0f };
            request.channels[PackChannelIndex.Blue] = new PackChannelBinding { sourceAssetPath = sourcePath, sourceChannel = channelIndex, defaultValue = 0f };
            request.channels[PackChannelIndex.Alpha] = new PackChannelBinding { sourceAssetPath = string.Empty, sourceChannel = -1, defaultValue = 1f };

            node.SetChannelPreview(baker.BakePreview(request, SourceChannelPreviewMaxDimension, PackPreviewChannel.RGB));
        }

        // The first source dropped in sets the output size; after that the field is the user's.
        private void AutoAssignResolution()
        {
            if (resolutionAssigned)
            {
                return;
            }

            Vector2Int largestSourceSize = Vector2Int.zero;
            foreach (SourceImageNodeView sourceNode in Graph.EnumerateSourceNodes())
            {
                if (sourceNode.IsMissing)
                {
                    continue;
                }
                largestSourceSize.x = Mathf.Max(largestSourceSize.x, sourceNode.SourceTexture.width);
                largestSourceSize.y = Mathf.Max(largestSourceSize.y, sourceNode.SourceTexture.height);
            }

            if (largestSourceSize.x < 1 || largestSourceSize.y < 1)
            {
                return;
            }

            Graph.OutputNode.Resolution = largestSourceSize;
            resolutionAssigned = true;
        }

        private void SchedulePreviewRefresh()
        {
            scheduledPreview?.Pause();
            scheduledPreview = this.schedule
                .Execute(RefreshPreview)
                .StartingIn(PreviewDebounceMilliseconds);
        }

        private void RefreshPreview()
        {
            PackRequest request = Graph.BuildPackRequest(outputAssetPath);
            // An untouched canvas packs to a black square, which says nothing; a colour set on the sliders still shows.
            if (Graph.CollectSourceGuids().Count == 0 && PacksToBlack(request))
            {
                Graph.OutputNode.SetPreviewTexture(null);
                return;
            }

            Texture2D previewTexture = baker.BakePreview(request, PreviewMaxDimension, Graph.OutputNode.PreviewChannel);
            Graph.OutputNode.SetPreviewTexture(previewTexture);
        }

        private static bool PacksToBlack(PackRequest request)
        {
            return request.channels[PackChannelIndex.Red].defaultValue <= 0f
                && request.channels[PackChannelIndex.Green].defaultValue <= 0f
                && request.channels[PackChannelIndex.Blue].defaultValue <= 0f;
        }

        private void OnClearButtonClicked()
        {
            if (isArrayDocumentActive)
            {
                arraySession.ClearSelectedSlice();
                return;
            }

            if (!ConfirmDiscardIfUnsaved())
            {
                return;
            }

            ClearGraph();
        }

        private void ClearGraph()
        {
            isRestoringGraph = true;
            Graph.ClearSources();
            outputAssetPath = string.Empty;
            resolutionAssigned = false;
            Graph.OutputNode.SetOutputPathLabel(outputAssetPath);
            Graph.OutputNode.OutputAsSignedDistanceField = false;
            Graph.OutputNode.FlipbookCellCount = Vector2Int.one;
            Graph.OutputNode.SourcePixelsPerOutputPixel = 2;

            for (int channelIndex = 0; channelIndex < PackChannelIndex.Count; channelIndex++)
            {
                Graph.OutputNode.SetInvert(channelIndex, false);
                Graph.OutputNode.SetDefaultValue(channelIndex, channelIndex == PackChannelIndex.Alpha ? 1f : 0f);
            }

            Graph.OutputNode.RefreshChannelRows();
            isRestoringGraph = false;

            LoadedRecipe = null;
            Sidebar.Recipes.SetSelectedRecipe(null);
            hasUnsavedChanges = false;
            RefreshRecipeLabel();
        }

        private void OnRecipeSelected(TexturePackRecipeAsset recipe)
        {
            if (!ConfirmDiscardIfUnsaved())
            {
                Sidebar.Recipes.SetSelectedRecipe(LoadedRecipe);
                return;
            }

            LoadRecipe(recipe);
        }

        private void OnNewRequested()
        {
            if (!ConfirmDiscardIfUnsaved())
            {
                return;
            }

            TexturePackRecipeAsset newRecipe = TexturePackRecipeAssetUtility.CreateRecipeWithPrompt();
            if (newRecipe == null)
            {
                return;
            }

            RescanProject();
            LoadRecipe(newRecipe);
            EditorGUIUtility.PingObject(newRecipe);
        }

        private void SaveRecipe()
        {
            if (LoadedRecipe == null)
            {
                TexturePackRecipeAsset newRecipe = TexturePackRecipeAssetUtility.CreateRecipeWithPrompt();
                if (newRecipe == null)
                {
                    return;
                }

                LoadedRecipe = newRecipe;
                Sidebar.Recipes.SetSelectedRecipe(newRecipe);
            }

            Graph.WriteToRecipe(LoadedRecipe);
            LoadedRecipe.outputAssetPath = outputAssetPath;
            EditorUtility.SetDirty(LoadedRecipe);
            AssetDatabase.SaveAssets();
            hasUnsavedChanges = false;
            RefreshRecipeLabel();
            Sidebar.Recipes.RefreshRows();
            TexturePackRecipeAssetUtility.RememberRecipeFolder(DirectoryOfOrAssets(AssetDatabase.GetAssetPath(LoadedRecipe)));
            EditorGUIUtility.PingObject(LoadedRecipe);
            Debug.Log("[DOTS Animation Toolkit] Texture Packer: recipe saved to " + AssetDatabase.GetAssetPath(LoadedRecipe));
        }

        private void OnRecipeRenameRequested(TexturePackRecipeAsset recipe, string newName)
        {
            TexturePackRecipeAssetUtility.RenameRecipe(recipe, newName);
            Sidebar.Recipes.RescanProject();
            Sidebar.Recipes.SetSelectedRecipe(LoadedRecipe);
            // The header shows the recipe's name, and that is what just changed.
            RefreshRecipeLabel();
        }

        private void OnRecipeDeleteRequested(TexturePackRecipeAsset recipe)
        {
            bool confirmedDelete = EditorUtility.DisplayDialog(
                "Delete Recipe",
                "Delete '" + recipe.name + "'? The packed texture it produced is not touched.",
                "Delete", "Cancel");

            if (!confirmedDelete)
            {
                return;
            }

            TexturePackRecipeAssetUtility.TrashRecipe(recipe);

            // ReferenceEquals, not ==: Unity's == calls a trashed asset equal to null.
            if (ReferenceEquals(recipe, LoadedRecipe))
            {
                // The canvas outlived its recipe, so it is unsaved work again.
                LoadedRecipe = null;
                hasUnsavedChanges = true;
                RefreshRecipeLabel();
            }

            RescanProject();
        }

        private bool ConfirmDiscardIfUnsaved()
        {
            if (!hasUnsavedChanges)
            {
                return true;
            }

            string message = LoadedRecipe != null
                ? "'" + LoadedRecipe.name + "' has unsaved changes. Discard them?"
                : "The graph has unsaved changes.";

            return EditorUtility.DisplayDialog("Unsaved changes", message, "Discard", "Cancel");
        }

        private void MarkUnsaved()
        {
            if (isRestoringGraph)
            {
                return;
            }

            hasUnsavedChanges = true;
            RefreshRecipeLabel();
        }

        private void RefreshRecipeLabel()
        {
            if (isArrayDocumentActive)
            {
                recipeLabel.text = arraySession.HeaderTitle;
                unsavedChangesBadge.style.display = arraySession.HasUnsavedChanges ? DisplayStyle.Flex : DisplayStyle.None;
                return;
            }

            recipeLabel.text = LoadedRecipe != null ? "Recipe: " + LoadedRecipe.name : "Unsaved setup";
            unsavedChangesBadge.style.display = hasUnsavedChanges ? DisplayStyle.Flex : DisplayStyle.None;
        }
    }
}
