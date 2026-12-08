// Copyright (c) 2026 Spencer Park. All rights reserved.

using System;
using System.Collections.Generic;
using UnityEditor;

namespace DotsAnimationToolkit.Editor
{
    // An image becomes a texture on the Textures tab by carrying this asset label. A label is indexed, so listing them is one search.
    public static class ToolkitTextureLabelUtility
    {
        public const string TextureLabel = "DotsAnimationToolkitTexture";

        public static bool IsMarkedAsTexture(UnityEngine.Object asset)
        {
            return asset != null && Array.IndexOf(AssetDatabase.GetLabels(asset), TextureLabel) >= 0;
        }

        public static void SetMarkedAsTexture(UnityEngine.Object asset, bool marked)
        {
            if (asset == null)
            {
                return;
            }

            List<string> labels = new List<string>(AssetDatabase.GetLabels(asset));
            bool alreadyMarked = labels.Contains(TextureLabel);
            if (alreadyMarked == marked)
            {
                return;
            }

            if (marked)
            {
                labels.Add(TextureLabel);
            }
            else
            {
                labels.Remove(TextureLabel);
            }

            AssetDatabase.SetLabels(asset, labels.ToArray());
        }
    }
}
