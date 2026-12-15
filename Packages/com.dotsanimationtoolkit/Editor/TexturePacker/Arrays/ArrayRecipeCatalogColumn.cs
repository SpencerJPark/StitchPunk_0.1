// Copyright (c) 2026 Spencer Park. All rights reserved.

using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine.UIElements;

namespace DotsAnimationToolkit.Editor
{
    /// <summary>The Texture Packer's array recipe catalog: the shared column configured for TextureArrayRecipeAsset, headerless so the sidebar hosts its New/Save/Refresh actions.</summary>
    public sealed class ArrayRecipeCatalogColumn : ToolkitCatalogColumn<TextureArrayRecipeAsset>
    {
        public event Action<TextureArrayRecipeAsset> ArrayRecipeSelected;
        public event Action SaveRequested;
        public event Action<TextureArrayRecipeAsset, string> ArrayRecipeRenameRequested;
        public event Action<TextureArrayRecipeAsset> ArrayRecipeDeleteRequested;

        public TextureArrayRecipeAsset SelectedArrayRecipe => SelectedAsset;

        public ArrayRecipeCatalogColumn() : base(BuildOptions())
        {
            Button saveButton = ToolkitChrome.MakeIconSquare(
                RaiseSaveRequested, "d_SaveAs", "Save the open array recipe");
            saveButton.name = "array-recipes-save-button";
            HeaderActions.Insert(1, saveButton);

            AssetSelected += RaiseArrayRecipeSelected;
            RenameRequested += RaiseArrayRecipeRenameRequested;
            DeleteRequested += RaiseArrayRecipeDeleteRequested;
        }

        public void RescanProject()
        {
            Rescan();
        }

        public void SetSelectedArrayRecipe(TextureArrayRecipeAsset arrayRecipe)
        {
            Select(arrayRecipe);
        }

        private static CatalogColumnOptions<TextureArrayRecipeAsset> BuildOptions()
        {
            return new CatalogColumnOptions<TextureArrayRecipeAsset>
            {
                elementName = "array-recipe-catalog-column",
                namePrefix = "array-recipes",
                title = null,
                newButtonIconName = "d_Toolbar Plus",
                newButtonTooltip = "Create an array recipe: choose its name and folder",
                refreshButtonIconName = "d_Refresh",
                refreshButtonTooltip = "Rescan the project for array recipes",
                emptyProjectTitle = "No array recipes yet",
                emptyProjectMessage = "An array recipe stacks packed slices into one texture array.",
                emptyProjectActionText = "New Array",
                emptySearchMessage = "No array recipes match your search.",
                scan = ScanProjectArrayRecipes,
                secondLine = DescribeArrayRecipe,
                tooltip = DescribeArrayRecipeOutput,
                allowRename = true,
                allowDelete = true,
            };
        }

        private static IReadOnlyList<TextureArrayRecipeAsset> ScanProjectArrayRecipes()
        {
            List<TextureArrayRecipeAsset> foundRecipes = new List<TextureArrayRecipeAsset>();
            string[] recipeGuids = AssetDatabase.FindAssets("t:TextureArrayRecipeAsset");
            for (int guidIndex = 0; guidIndex < recipeGuids.Length; guidIndex++)
            {
                string assetPath = AssetDatabase.GUIDToAssetPath(recipeGuids[guidIndex]);
                TextureArrayRecipeAsset arrayRecipe = AssetDatabase.LoadAssetAtPath<TextureArrayRecipeAsset>(assetPath);
                if (arrayRecipe != null)
                {
                    foundRecipes.Add(arrayRecipe);
                }
            }

            foundRecipes.Sort((firstRecipe, secondRecipe) =>
                string.Compare(firstRecipe.name, secondRecipe.name, StringComparison.OrdinalIgnoreCase));

            return foundRecipes;
        }

        private static string DescribeArrayRecipe(TextureArrayRecipeAsset arrayRecipe)
        {
            int sliceCount = arrayRecipe != null && arrayRecipe.slices != null ? arrayRecipe.slices.Count : 0;
            string sliceText = sliceCount == 1 ? "1 slice" : sliceCount.ToString() + " slices";
            string profileText = arrayRecipe != null ? arrayRecipe.profile.ToString() : string.Empty;
            string outputFileName = arrayRecipe != null && !string.IsNullOrEmpty(arrayRecipe.outputAssetPath)
                ? Path.GetFileName(arrayRecipe.outputAssetPath)
                : string.Empty;
            return sliceText + " · " + profileText + " · "
                + (string.IsNullOrEmpty(outputFileName) ? "no output yet" : outputFileName);
        }

        private static string DescribeArrayRecipeOutput(TextureArrayRecipeAsset arrayRecipe)
        {
            return arrayRecipe != null ? arrayRecipe.outputAssetPath : string.Empty;
        }

        private void RaiseSaveRequested()
        {
            SaveRequested?.Invoke();
        }

        private void RaiseArrayRecipeSelected(TextureArrayRecipeAsset arrayRecipe)
        {
            ArrayRecipeSelected?.Invoke(arrayRecipe);
        }

        private void RaiseArrayRecipeRenameRequested(TextureArrayRecipeAsset arrayRecipe, string newName)
        {
            ArrayRecipeRenameRequested?.Invoke(arrayRecipe, newName);
        }

        private void RaiseArrayRecipeDeleteRequested(TextureArrayRecipeAsset arrayRecipe)
        {
            ArrayRecipeDeleteRequested?.Invoke(arrayRecipe);
        }
    }
}
