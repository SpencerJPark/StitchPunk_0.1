// Copyright (c) 2026 Spencer Park. All rights reserved.

using System.IO;
using UnityEditor;
using UnityEngine;

namespace DotsAnimationToolkit.Editor
{
    /// <summary>Creates, renames and trashes <see cref="TextureArrayRecipeAsset"/> assets, the write path behind the Texture Packer's array catalog.</summary>
    public static class TextureArrayRecipeAssetEditing
    {
        public const string ArrayRecipeFolderPrefsKey = "DotsAnimationToolkit.TexturePacker.ArrayRecipeFolder";
        public const string DefaultAssetName = "NewTextureArrayRecipe";

        // The last folder an array recipe was made in, when it still exists; otherwise "Assets".
        public static string RecallArrayRecipeFolder()
        {
            string storedFolder = EditorPrefs.GetString(ArrayRecipeFolderPrefsKey, string.Empty);
            return !string.IsNullOrEmpty(storedFolder) && AssetDatabase.IsValidFolder(storedFolder)
                ? storedFolder
                : "Assets";
        }

        public static void RememberArrayRecipeFolder(string projectRelativeFolder)
        {
            EditorPrefs.SetString(ArrayRecipeFolderPrefsKey, projectRelativeFolder);
        }

        // Null when the owner cancels the panel.
        public static TextureArrayRecipeAsset CreateArrayRecipeWithPrompt()
        {
            string chosenPath = EditorUtility.SaveFilePanelInProject(
                "New texture array recipe",
                DefaultAssetName,
                "asset",
                "Choose the recipe's name and folder.",
                RecallArrayRecipeFolder());

            return string.IsNullOrEmpty(chosenPath) ? null : CreateArrayRecipe(chosenPath);
        }

        // Null when the path is unusable. The output PNG defaults to sit beside the recipe.
        public static TextureArrayRecipeAsset CreateArrayRecipe(string assetPath)
        {
            if (string.IsNullOrEmpty(assetPath) ||
                !assetPath.StartsWith("Assets/", System.StringComparison.Ordinal) ||
                !assetPath.EndsWith(".asset", System.StringComparison.Ordinal))
            {
                Debug.LogWarning(
                    "[DOTS Animation Toolkit] Texture Packer: Cannot create a recipe at '" + assetPath + "'.");
                return null;
            }

            string directoryName = Path.GetDirectoryName(assetPath);
            string containingFolder = directoryName != null ? directoryName.Replace('\\', '/') : "Assets";

            TextureArrayRecipeAsset newRecipe = ScriptableObject.CreateInstance<TextureArrayRecipeAsset>();
            newRecipe.outputAssetPath = containingFolder + "/" + FlipbookBaker.OutputFilePrefix +
                                        Path.GetFileNameWithoutExtension(assetPath) + FlipbookBaker.OutputFileSuffix;

            AssetDatabase.CreateAsset(newRecipe, assetPath);
            AssetDatabase.SaveAssets();

            RememberArrayRecipeFolder(containingFolder);
            return newRecipe;
        }

        public static bool RenameArrayRecipe(TextureArrayRecipeAsset recipe, string newName)
        {
            if (recipe == null || string.IsNullOrWhiteSpace(newName))
            {
                return false;
            }

            string sanitizedName = ClipSetSaveLocation.SanitizeAssetName(newName);
            if (recipe.name == sanitizedName)
            {
                return false;
            }

            string assetPath = AssetDatabase.GetAssetPath(recipe);
            if (string.IsNullOrEmpty(assetPath))
            {
                return false;
            }

            string failureReason = AssetDatabase.RenameAsset(assetPath, sanitizedName);
            if (!string.IsNullOrEmpty(failureReason))
            {
                Debug.LogWarning(
                    "[DOTS Animation Toolkit] Texture Packer: Could not rename recipe to '" + sanitizedName +
                    "': " + failureReason, recipe);
                return false;
            }

            AssetDatabase.SaveAssets();
            return true;
        }

        public static bool TrashArrayRecipe(TextureArrayRecipeAsset recipe)
        {
            if (recipe == null)
            {
                return false;
            }

            string assetPath = AssetDatabase.GetAssetPath(recipe);
            if (string.IsNullOrEmpty(assetPath))
            {
                return false;
            }

            if (!AssetDatabase.MoveAssetToTrash(assetPath))
            {
                Debug.LogWarning(
                    "[DOTS Animation Toolkit] Texture Packer: Could not move recipe '" + assetPath +
                    "' to the trash.", recipe);
                return false;
            }

            return true;
        }
    }
}
