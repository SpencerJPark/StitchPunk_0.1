// Copyright (c) 2026 Spencer Park. All rights reserved.

using System;
using System.Collections.Generic;
using System.IO;
using DotsAnimationToolkit.Authoring;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace DotsAnimationToolkit.Editor
{
    /// <summary>The Texture Packer's Arrays mode: the open array recipe's working copy, which slice the graph edits, the slice list and settings card, Save and Bake.</summary>
    public sealed class TextureArrayEditingSession : IDisposable
    {
        private const string LogPrefix = "[DOTS Animation Toolkit] Texture Packer: ";
        private const int ThumbnailSize = 48;
        private const long ThumbnailDebounceMilliseconds = 300;

        public event Action StateChanged;

        public TextureArrayRecipeAsset LoadedRecipe { get; private set; }
        public TextureArrayRecipeAsset WorkingCopy { get; private set; }
        public bool HasUnsavedChanges { get; private set; }
        public bool IsLoadingSliceIntoGraph { get; private set; }
        public VisualElement SidePane { get; }
        public TextureArraySliceListColumn SliceList { get; }
        public TextureArraySettingsCard SettingsCard { get; }

        private readonly TexturePackerGraphView graph;
        private readonly TextureArrayRecipeBaker baker = new TextureArrayRecipeBaker();
        private readonly TexturePackRecipeAsset scratch;
        private readonly Dictionary<string, Texture2D> thumbnailsByStableId = new Dictionary<string, Texture2D>();
        private readonly IVisualElementScheduledItem thumbnailRefreshItem;

        private string selectedStableId = string.Empty;

        public string HeaderTitle
        {
            get
            {
                if (WorkingCopy == null)
                {
                    return "No array open";
                }

                return LoadedRecipe == null
                    ? "Array: " + WorkingCopy.name + " (deleted)"
                    : "Array: " + WorkingCopy.name;
            }
        }

        public TextureArrayEditingSession(TexturePackerGraphView graph)
        {
            this.graph = graph;

            scratch = ScriptableObject.CreateInstance<TexturePackRecipeAsset>();
            scratch.hideFlags = HideFlags.HideAndDontSave;

            SliceList = new TextureArraySliceListColumn();
            SliceList.style.flexGrow = 1f;
            SliceList.style.width = StyleKeyword.Auto;
            SettingsCard = new TextureArraySettingsCard();

            SidePane = new VisualElement { name = "texture-array-side-pane" };
            SidePane.style.width = 240f;
            SidePane.style.flexShrink = 0f;
            SidePane.style.flexDirection = FlexDirection.Column;
            SidePane.Add(SliceList);
            SidePane.Add(SettingsCard);

            SliceList.ThumbnailProvider = ProvideThumbnail;
            SliceList.SliceSelected += OnSliceSelected;
            SliceList.SliceRenameRequested += OnSliceRenameRequested;
            SliceList.SliceDeleteRequested += OnSliceDeleteRequested;
            SliceList.SliceDuplicateRequested += OnSliceDuplicateRequested;
            SliceList.SliceMoved += OnSliceMoved;
            SliceList.ImagesDropped += OnImagesDropped;
            SliceList.AddEmptySliceRequested += OnAddEmptySliceRequested;
            SettingsCard.SettingsChanged += OnSettingsChanged;
            SettingsCard.ChooseOutputPathRequested += OnChooseOutputPathRequested;

            thumbnailRefreshItem = SidePane.schedule.Execute(SliceList.RefreshRows);
            thumbnailRefreshItem.Pause();
        }

        public void Activate()
        {
            LoadSelectedSliceIntoGraph();
            MirrorProfileOntoOutputNode();
        }

        public void Deactivate()
        {
            WriteSelectedSliceFromGraph();
        }

        public void LoadRecipe(TextureArrayRecipeAsset recipe)
        {
            DestroyObject(WorkingCopy);
            WorkingCopy = null;
            ClearThumbnails();
            baker.ClearSourceCache();

            LoadedRecipe = recipe;
            selectedStableId = string.Empty;
            if (recipe != null)
            {
                WorkingCopy = UnityEngine.Object.Instantiate(recipe);
                WorkingCopy.hideFlags = HideFlags.HideAndDontSave;
                WorkingCopy.name = recipe.name;
                if (WorkingCopy.slices.Count > 0)
                {
                    selectedStableId = WorkingCopy.slices[0].stableId;
                }
            }

            BindViews();
            LoadSelectedSliceIntoGraph();
            HasUnsavedChanges = false;
            StateChanged?.Invoke();
        }

        public bool ConfirmDiscardIfUnsaved()
        {
            if (!HasUnsavedChanges)
            {
                return true;
            }

            return EditorUtility.DisplayDialog(
                "Unsaved array changes",
                "The open array recipe has unsaved changes. Discard them?",
                "Discard", "Cancel");
        }

        public void HandleGraphChanged()
        {
            if (WorkingCopy == null)
            {
                return;
            }

            if (FindSelectedSlice() == null)
            {
                graph.WriteToRecipe(scratch);
                if (scratch.HasAnySource)
                {
                    TextureArraySliceRecipe newSlice = TextureArraySliceRecipe.Create(MakeUniqueSliceName("Slice"));
                    CopyScratchIntoSlice(newSlice);
                    WorkingCopy.slices.Add(newSlice);
                    selectedStableId = newSlice.stableId;
                    SliceList.RefreshRows();
                    SliceList.SelectSliceWithoutNotify(WorkingCopy.slices.Count - 1);
                    RefreshValidation();
                }
            }
            else
            {
                WriteSelectedSliceFromGraph();
            }

            MarkUnsaved();
            ScheduleSelectedThumbnailRefresh();
        }

        public void HandleOutputSettingsChanged()
        {
            if (WorkingCopy == null)
            {
                return;
            }

            WriteSelectedSliceFromGraph();

            // Pack Output's distance-field toggle picks the array's profile: on = distance field layers, off = colour.
            if (graph.OutputNode.OutputAsSignedDistanceField != WorkingCopy.BakesDistanceField)
            {
                WorkingCopy.profile = graph.OutputNode.OutputAsSignedDistanceField
                    ? FlipbookReadMode.DistanceFieldLayers
                    : FlipbookReadMode.Colour;
                WorkingCopy.ApplyProfileDefaults();
                SettingsCard.RefreshFromRecipe();
                InvalidateAllThumbnails();
                SliceList.RefreshRows();
            }

            if (graph.OutputNode.SourcePixelsPerOutputPixel != WorkingCopy.sourcePixelsPerOutputPixel)
            {
                graph.OutputNode.SourcePixelsPerOutputPixel = WorkingCopy.sourcePixelsPerOutputPixel;
            }

            MarkUnsaved();
            ScheduleSelectedThumbnailRefresh();
        }

        public void Save()
        {
            if (WorkingCopy == null)
            {
                return;
            }

            WriteSelectedSliceFromGraph();

            if (LoadedRecipe == null)
            {
                TextureArrayRecipeAsset createdRecipe = TextureArrayRecipeAssetEditing.CreateArrayRecipeWithPrompt();
                if (createdRecipe == null)
                {
                    return;
                }

                LoadedRecipe = createdRecipe;
                if (string.IsNullOrEmpty(WorkingCopy.outputAssetPath))
                {
                    WorkingCopy.outputAssetPath = createdRecipe.outputAssetPath;
                    SettingsCard.RefreshFromRecipe();
                }

                WorkingCopy.name = createdRecipe.name;
            }

            string keptName = LoadedRecipe.name;
            EditorUtility.CopySerialized(WorkingCopy, LoadedRecipe);
            LoadedRecipe.name = keptName;
            EditorUtility.SetDirty(LoadedRecipe);
            AssetDatabase.SaveAssetIfDirty(LoadedRecipe);

            HasUnsavedChanges = false;
            StateChanged?.Invoke();
            Debug.Log(LogPrefix + "array recipe saved to " + AssetDatabase.GetAssetPath(LoadedRecipe));
        }

        public void Bake()
        {
            if (WorkingCopy == null)
            {
                return;
            }

            WriteSelectedSliceFromGraph();

            List<string> bakeErrors = TextureArrayRecipeValidation.CollectBakeErrors(WorkingCopy);
            if (bakeErrors.Count > 0)
            {
                RefreshValidation();
                EditorUtility.DisplayDialog("Cannot bake the array", string.Join("\n", bakeErrors), "OK");
                return;
            }

            if (string.IsNullOrEmpty(WorkingCopy.outputAssetPath))
            {
                BakeAs();
                return;
            }

            if (!baker.Bake(WorkingCopy, out FlipbookAsset writtenFlipbook, out string bakeError))
            {
                EditorUtility.DisplayDialog("Bake failed", bakeError, "OK");
                Debug.LogWarning(LogPrefix + "array bake failed: " + bakeError);
                return;
            }

            Texture2DArray bakedArray = AssetDatabase.LoadAssetAtPath<Texture2DArray>(WorkingCopy.outputAssetPath);
            if (bakedArray != null)
            {
                EditorGUIUtility.PingObject(bakedArray);
            }

            InvalidateAllThumbnails();
            SliceList.RefreshRows();
        }

        public void BakeAs()
        {
            if (WorkingCopy == null)
            {
                return;
            }

            if (!PromptForOutputPath())
            {
                return;
            }

            MarkUnsaved();
            Bake();
        }

        public void ClearSelectedSlice()
        {
            TextureArraySliceRecipe slice = FindSelectedSlice();
            if (slice == null)
            {
                return;
            }

            if (!EditorUtility.DisplayDialog(
                    "Clear Slice", "Remove every image and wire from '" + slice.name + "'?", "Clear", "Cancel"))
            {
                return;
            }

            slice.channels = TexturePackRecipeAsset.CreateDefaultChannels();
            slice.sourceLayouts = new List<SourceNodeLayout>();
            InvalidateThumbnail(slice.stableId);
            LoadSelectedSliceIntoGraph();
            SliceList.RefreshRows();
            MarkUnsaved();
        }

        public void HandleRecipeRenamed()
        {
            if (WorkingCopy != null && LoadedRecipe != null)
            {
                WorkingCopy.name = LoadedRecipe.name;
            }

            StateChanged?.Invoke();
        }

        public void HandleRecipeTrashed(TextureArrayRecipeAsset trashedRecipe)
        {
            // Unity's == calls a trashed asset null, so compare references.
            if (!ReferenceEquals(trashedRecipe, LoadedRecipe))
            {
                return;
            }

            LoadedRecipe = null;
            HasUnsavedChanges = true;
            StateChanged?.Invoke();
        }

        public void Dispose()
        {
            thumbnailRefreshItem.Pause();
            SliceList.ThumbnailProvider = null;
            SliceList.SliceSelected -= OnSliceSelected;
            SliceList.SliceRenameRequested -= OnSliceRenameRequested;
            SliceList.SliceDeleteRequested -= OnSliceDeleteRequested;
            SliceList.SliceDuplicateRequested -= OnSliceDuplicateRequested;
            SliceList.SliceMoved -= OnSliceMoved;
            SliceList.ImagesDropped -= OnImagesDropped;
            SliceList.AddEmptySliceRequested -= OnAddEmptySliceRequested;
            SettingsCard.SettingsChanged -= OnSettingsChanged;
            SettingsCard.ChooseOutputPathRequested -= OnChooseOutputPathRequested;

            ClearThumbnails();
            DestroyObject(WorkingCopy);
            WorkingCopy = null;
            DestroyObject(scratch);
            baker.ClearSourceCache();
        }

        private void MarkUnsaved()
        {
            HasUnsavedChanges = true;
            StateChanged?.Invoke();
        }

        private static void DestroyObject(UnityEngine.Object objectToDestroy)
        {
            if (objectToDestroy != null)
            {
                UnityEngine.Object.DestroyImmediate(objectToDestroy);
            }
        }

        private TextureArraySliceRecipe FindSelectedSlice()
        {
            if (WorkingCopy == null || string.IsNullOrEmpty(selectedStableId))
            {
                return null;
            }

            int slicePosition = WorkingCopy.IndexOfSlice(selectedStableId);
            return slicePosition >= 0 ? WorkingCopy.slices[slicePosition] : null;
        }

        private string MakeUniqueSliceName(string preferredName)
        {
            return TextureArrayRecipeValidation.MakeUniqueSliceName(preferredName, WorkingCopy.slices);
        }

        private void BindViews()
        {
            SliceList.SetSlices(WorkingCopy != null ? WorkingCopy.slices : null);
            SliceList.SelectSliceWithoutNotify(WorkingCopy != null ? WorkingCopy.IndexOfSlice(selectedStableId) : -1);
            SettingsCard.Bind(WorkingCopy);
            MirrorProfileOntoOutputNode();
            RefreshValidation();
        }

        // Keeps Pack Output's toggle equal to the profile, so a differing toggle in HandleOutputSettingsChanged is always the owner's click.
        private void MirrorProfileOntoOutputNode()
        {
            if (WorkingCopy != null && graph.OutputNode.OutputAsSignedDistanceField != WorkingCopy.BakesDistanceField)
            {
                graph.OutputNode.OutputAsSignedDistanceField = WorkingCopy.BakesDistanceField;
            }
        }

        private void RefreshValidation()
        {
            if (WorkingCopy == null)
            {
                SliceList.SetInvalidSliceIds(null);
                SliceList.SetValidationMessages(Array.Empty<string>());
                return;
            }

            SliceList.SetInvalidSliceIds(TextureArrayRecipeValidation.FindSlicesWithInvalidNames(WorkingCopy.slices));
            SliceList.SetValidationMessages(TextureArrayRecipeValidation.CollectBakeErrors(WorkingCopy));
        }

        private void SelectSliceByPosition(int slicePosition)
        {
            bool inRange = WorkingCopy != null && slicePosition >= 0 && slicePosition < WorkingCopy.slices.Count;
            selectedStableId = inRange ? WorkingCopy.slices[slicePosition].stableId : string.Empty;
            SliceList.SelectSliceWithoutNotify(inRange ? slicePosition : -1);
        }

        private void LoadSelectedSliceIntoGraph()
        {
            TextureArraySliceRecipe slice = FindSelectedSlice();
            if (slice == null)
            {
                scratch.channels = TexturePackRecipeAsset.CreateDefaultChannels();
                scratch.sourceLayouts = new List<SourceNodeLayout>();
                if (WorkingCopy != null)
                {
                    ApplyArraySettingsToScratch();
                }
            }
            else
            {
                scratch.channels = (PackChannel[])slice.channels.Clone();
                scratch.sourceLayouts = new List<SourceNodeLayout>(slice.sourceLayouts);
                scratch.outputNodePosition = slice.outputNodePosition;
                ApplyArraySettingsToScratch();
            }

            IsLoadingSliceIntoGraph = true;
            try
            {
                graph.LoadFromRecipe(scratch);
            }
            finally
            {
                IsLoadingSliceIntoGraph = false;
            }
        }

        private void ApplyArraySettingsToScratch()
        {
            scratch.resolution = WorkingCopy.resolution;
            scratch.outputAsSignedDistanceField = WorkingCopy.BakesDistanceField;
            scratch.flipbookCellCount = Vector2Int.one;
            scratch.sourcePixelsPerOutputPixel = WorkingCopy.sourcePixelsPerOutputPixel;
            scratch.outputAssetPath = WorkingCopy.outputAssetPath;
        }

        private void WriteSelectedSliceFromGraph()
        {
            TextureArraySliceRecipe slice = FindSelectedSlice();
            if (slice == null)
            {
                return;
            }

            graph.WriteToRecipe(scratch);
            CopyScratchIntoSlice(slice);
        }

        private void CopyScratchIntoSlice(TextureArraySliceRecipe slice)
        {
            slice.channels = (PackChannel[])scratch.channels.Clone();
            slice.sourceLayouts = new List<SourceNodeLayout>(scratch.sourceLayouts);
            slice.outputNodePosition = scratch.outputNodePosition;

            if (WorkingCopy.resolution != scratch.resolution)
            {
                WorkingCopy.resolution = scratch.resolution;
                InvalidateAllThumbnails();
            }
        }

        private Texture ProvideThumbnail(TextureArraySliceRecipe slice)
        {
            if (WorkingCopy == null || slice == null)
            {
                return null;
            }

            if (!thumbnailsByStableId.TryGetValue(slice.stableId, out Texture2D thumbnail))
            {
                thumbnail = baker.BakeSliceThumbnail(WorkingCopy, slice, ThumbnailSize);
                thumbnailsByStableId[slice.stableId] = thumbnail;
            }

            return thumbnail;
        }

        private void InvalidateThumbnail(string stableId)
        {
            if (string.IsNullOrEmpty(stableId))
            {
                return;
            }

            if (thumbnailsByStableId.TryGetValue(stableId, out Texture2D thumbnail))
            {
                DestroyObject(thumbnail);
                thumbnailsByStableId.Remove(stableId);
            }
        }

        private void InvalidateAllThumbnails()
        {
            ClearThumbnails();
        }

        private void ClearThumbnails()
        {
            foreach (KeyValuePair<string, Texture2D> thumbnailEntry in thumbnailsByStableId)
            {
                DestroyObject(thumbnailEntry.Value);
            }

            thumbnailsByStableId.Clear();
        }

        private void ScheduleSelectedThumbnailRefresh()
        {
            InvalidateThumbnail(selectedStableId);
            thumbnailRefreshItem.ExecuteLater(ThumbnailDebounceMilliseconds);
        }

        private void OnSliceSelected(int slicePosition)
        {
            if (WorkingCopy == null)
            {
                return;
            }

            WriteSelectedSliceFromGraph();
            SelectSliceByPosition(slicePosition);
            LoadSelectedSliceIntoGraph();
        }

        private void OnSliceRenameRequested(int slicePosition, string typedName)
        {
            if (WorkingCopy == null || slicePosition < 0 || slicePosition >= WorkingCopy.slices.Count)
            {
                return;
            }

            WorkingCopy.slices[slicePosition].name = typedName.Trim();
            MarkUnsaved();
            RefreshValidation();
            SliceList.RefreshRows();
        }

        private void OnSliceDeleteRequested(int slicePosition)
        {
            if (WorkingCopy == null || slicePosition < 0 || slicePosition >= WorkingCopy.slices.Count)
            {
                return;
            }

            TextureArraySliceRecipe slice = WorkingCopy.slices[slicePosition];
            if (!EditorUtility.DisplayDialog(
                    "Delete Slice",
                    "Delete '" + slice.name + "'? Anything that uses it by name reports it missing after the next bake.",
                    "Delete", "Cancel"))
            {
                return;
            }

            WriteSelectedSliceFromGraph();
            bool deletedSelected = slice.stableId == selectedStableId;
            WorkingCopy.slices.RemoveAt(slicePosition);
            InvalidateThumbnail(slice.stableId);

            if (deletedSelected)
            {
                SelectSliceByPosition(WorkingCopy.slices.Count == 0 ? -1 : Mathf.Min(slicePosition, WorkingCopy.slices.Count - 1));
                LoadSelectedSliceIntoGraph();
            }

            SliceList.RefreshRows();
            SliceList.SelectSliceWithoutNotify(WorkingCopy.IndexOfSlice(selectedStableId));
            RefreshValidation();
            MarkUnsaved();
        }

        private void OnSliceDuplicateRequested(int slicePosition)
        {
            if (WorkingCopy == null || slicePosition < 0 || slicePosition >= WorkingCopy.slices.Count)
            {
                return;
            }

            WriteSelectedSliceFromGraph();
            TextureArraySliceRecipe source = WorkingCopy.slices[slicePosition];
            TextureArraySliceRecipe duplicate = source.Duplicate(MakeUniqueSliceName(source.name + " copy"));
            WorkingCopy.slices.Insert(slicePosition + 1, duplicate);

            selectedStableId = duplicate.stableId;
            LoadSelectedSliceIntoGraph();
            SliceList.RefreshRows();
            SliceList.SelectSliceWithoutNotify(slicePosition + 1);
            RefreshValidation();
            MarkUnsaved();
        }

        private void OnSliceMoved(string stableId, int newPosition)
        {
            if (WorkingCopy == null)
            {
                return;
            }

            MarkUnsaved();
            SliceList.RefreshRows();
            SliceList.SelectSliceWithoutNotify(WorkingCopy.IndexOfSlice(selectedStableId));
        }

        private void OnImagesDropped(IReadOnlyList<Texture2D> textures)
        {
            if (WorkingCopy == null || textures == null || textures.Count == 0)
            {
                return;
            }

            WriteSelectedSliceFromGraph();

            if (!WorkingCopy.HasAnySource)
            {
                WorkingCopy.resolution = new Vector2Int(textures[0].width, textures[0].height);
                InvalidateAllThumbnails();
            }

            string firstNewStableId = string.Empty;
            foreach (Texture2D texture in textures)
            {
                string textureGuid = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(texture));
                TextureArraySliceRecipe newSlice = TextureArraySliceRecipe.CreateWiredStraightThrough(
                    MakeUniqueSliceName(texture.name), textureGuid);
                WorkingCopy.slices.Add(newSlice);
                if (firstNewStableId.Length == 0)
                {
                    firstNewStableId = newSlice.stableId;
                }
            }

            selectedStableId = firstNewStableId;
            LoadSelectedSliceIntoGraph();
            SliceList.RefreshRows();
            SliceList.SelectSliceWithoutNotify(WorkingCopy.IndexOfSlice(selectedStableId));
            MarkUnsaved();
            RefreshValidation();
        }

        private void OnAddEmptySliceRequested()
        {
            if (WorkingCopy == null)
            {
                return;
            }

            WriteSelectedSliceFromGraph();
            TextureArraySliceRecipe newSlice = TextureArraySliceRecipe.Create(MakeUniqueSliceName("Slice"));
            WorkingCopy.slices.Add(newSlice);
            selectedStableId = newSlice.stableId;
            LoadSelectedSliceIntoGraph();
            SliceList.RefreshRows();
            SliceList.SelectSliceWithoutNotify(WorkingCopy.slices.Count - 1);
            MarkUnsaved();
            RefreshValidation();
        }

        private void OnSettingsChanged()
        {
            if (WorkingCopy == null)
            {
                return;
            }

            WriteSelectedSliceFromGraph();
            LoadSelectedSliceIntoGraph();
            MirrorProfileOntoOutputNode();
            InvalidateAllThumbnails();
            SliceList.RefreshRows();
            MarkUnsaved();
        }

        private void OnChooseOutputPathRequested()
        {
            if (WorkingCopy != null && PromptForOutputPath())
            {
                MarkUnsaved();
            }
        }

        // True when a path was chosen and applied to the working copy and the views that show it.
        private bool PromptForOutputPath()
        {
            string currentPath = WorkingCopy.outputAssetPath;
            string defaultName = string.IsNullOrEmpty(currentPath)
                ? "T_" + WorkingCopy.name + "_Array"
                : Path.GetFileNameWithoutExtension(currentPath);

            string startFolder = "Assets";
            string folderSource = !string.IsNullOrEmpty(currentPath)
                ? currentPath
                : LoadedRecipe != null ? AssetDatabase.GetAssetPath(LoadedRecipe) : string.Empty;
            if (!string.IsNullOrEmpty(folderSource))
            {
                string folder = Path.GetDirectoryName(folderSource)?.Replace('\\', '/');
                if (!string.IsNullOrEmpty(folder) && AssetDatabase.IsValidFolder(folder))
                {
                    startFolder = folder;
                }
            }

            string chosenPath = EditorUtility.SaveFilePanelInProject(
                "Array output", defaultName, "png", "Choose where the array PNG is written.", startFolder);
            if (string.IsNullOrEmpty(chosenPath))
            {
                return false;
            }

            WorkingCopy.outputAssetPath = chosenPath;
            SettingsCard.RefreshFromRecipe();
            graph.OutputNode.SetOutputPathLabel(chosenPath);
            return true;
        }
    }
}
