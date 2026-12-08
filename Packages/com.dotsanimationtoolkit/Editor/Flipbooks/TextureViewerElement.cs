// Copyright (c) 2026 Spencer Park. All rights reserved.

using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace DotsAnimationToolkit.Editor
{
    // The big view of one image on the Textures tab: the picture as large as fits, and what it is underneath.
    public sealed class TextureViewerElement : VisualElement
    {
        private readonly Image image;
        private readonly Label detailLabel;

        public TextureViewerElement()
        {
            name = "texture-viewer";
            AddToClassList("texture-viewer");

            image = new Image { scaleMode = ScaleMode.ScaleToFit };
            image.AddToClassList("texture-viewer-image");
            Add(image);

            detailLabel = ToolkitChrome.MakeHint(string.Empty);
            detailLabel.AddToClassList("texture-viewer-detail");
            Add(detailLabel);
        }

        public void SetTexture(Texture2D texture)
        {
            image.image = texture;
            if (texture == null)
            {
                detailLabel.text = string.Empty;
                return;
            }

            detailLabel.text = texture.width + " × " + texture.height + "  ·  " + texture.format + "  ·  " + AssetDatabase.GetAssetPath(texture);
        }
    }
}
