// Copyright (c) 2026 Spencer Park. All rights reserved.

using UnityEditor;
using UnityEditor.Callbacks;
using UnityEngine;

namespace DotsAnimationToolkit.Editor
{
    /// <summary>Makes double-clicking a <see cref="TexturePackRecipeAsset"/> or <see cref="TextureArrayRecipeAsset"/> open the Clip Editor on its Texture Packer tab with that recipe loaded (array recipes in Arrays mode).</summary>
    // Mirrors CutsceneAssetOpener — one entry path per asset kind, never a second that can disagree about which one is open.
    internal static class TexturePackRecipeAssetOpener
    {
        [OnOpenAsset]
        private static bool OnOpenTexturePackRecipeAsset(EntityId entityId, int line)
        {
            UnityEngine.Object openedObject = EditorUtility.EntityIdToObject(entityId);
            if (openedObject is TexturePackRecipeAsset openedRecipe)
            {
                ClipEditorWindow.FocusTexturePackerTab(openedRecipe);
                return true;
            }

            if (openedObject is TextureArrayRecipeAsset openedArrayRecipe)
            {
                ClipEditorWindow.FocusTexturePackerTab(openedArrayRecipe);
                return true;
            }

            return false;
        }
    }
}
