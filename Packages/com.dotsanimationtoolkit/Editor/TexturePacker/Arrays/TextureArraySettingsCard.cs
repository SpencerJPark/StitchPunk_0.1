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
    /// <summary>The array-wide settings of an array recipe: profile, colour space, compression, mips, filter, wrap, edge detail and output path.</summary>
    public sealed class TextureArraySettingsCard : VisualElement
    {
        private const string SrgbChoice = "sRGB (colour art)";
        private const string LinearChoice = "Linear (data)";
        private const string NotChosenText = "Not chosen yet";

        private static readonly List<string> ColourSpaceChoices = new List<string> { SrgbChoice, LinearChoice };
        private static readonly List<string> EdgeDetailChoices = new List<string> { "1×", "2×", "4×" };

        public event Action SettingsChanged;
        public event Action ChooseOutputPathRequested;

        private readonly EnumField profileField;
        private readonly DropdownField colourSpaceField;
        private readonly EnumField compressionField;
        private readonly Toggle mipsToggle;
        private readonly EnumField filterField;
        private readonly EnumField wrapField;
        private readonly DropdownField edgeDetailField;
        private readonly VisualElement edgeDetailRow;
        private readonly Label outputLabel;

        private TextureArrayRecipeAsset boundRecipe;

        public TextureArraySettingsCard()
        {
            VisualElement card = ToolkitChrome.MakeCard("texture-array-settings-card-inner", "Array", out VisualElement body, out VisualElement headerActions);
            name = "texture-array-settings-card";
            style.flexShrink = 0f;

            profileField = new EnumField(FlipbookReadMode.Colour) { name = "texture-array-profile-field" };
            colourSpaceField = new DropdownField(ColourSpaceChoices, 0) { name = "texture-array-colour-space-field" };
            compressionField = new EnumField(TextureImporterCompression.Compressed) { name = "texture-array-compression-field" };
            mipsToggle = new Toggle { name = "texture-array-mips-toggle" };
            filterField = new EnumField(FilterMode.Bilinear) { name = "texture-array-filter-field" };
            wrapField = new EnumField(TextureWrapMode.Clamp) { name = "texture-array-wrap-field" };
            edgeDetailField = new DropdownField(EdgeDetailChoices, 1) { name = "texture-array-edge-detail-field" };

            body.Add(ToolkitChrome.MakePropertyRow("Profile", profileField,
                "What the channels mean. Colour is sRGB and compressed; distance fields and data are linear and uncompressed, because block compression breaks packed channels."));
            body.Add(ToolkitChrome.MakePropertyRow("Colour space", colourSpaceField, "sRGB for colour art, linear for packed data."));
            body.Add(ToolkitChrome.MakePropertyRow("Compression", compressionField, "Texture compression of the written array."));
            body.Add(ToolkitChrome.MakePropertyRow("Mipmaps", mipsToggle, "Generate mipmaps for the array."));
            body.Add(ToolkitChrome.MakePropertyRow("Filter", filterField, "Texture filter mode."));
            body.Add(ToolkitChrome.MakePropertyRow("Wrap", wrapField, "Texture wrap mode."));
            edgeDetailRow = ToolkitChrome.MakePropertyRow("Edge detail", edgeDetailField,
                "How much larger the composed masks are than the baked distance field.");
            body.Add(edgeDetailRow);

            VisualElement outputField = new VisualElement();
            outputField.style.flexDirection = FlexDirection.Row;
            outputField.style.alignItems = Align.Center;
            outputLabel = new Label(NotChosenText) { name = "texture-array-output-label" };
            outputLabel.style.flexGrow = 1f;
            outputLabel.style.flexShrink = 1f;
            outputLabel.style.minWidth = 0f;
            outputLabel.style.overflow = Overflow.Hidden;
            outputLabel.style.textOverflow = TextOverflow.Ellipsis;
            outputLabel.style.whiteSpace = WhiteSpace.NoWrap;
            Button chooseButton = ToolkitChrome.MakeIconSquare(
                RaiseChooseOutputPathRequested, "d_Folder Icon", "Choose where the array PNG is written");
            chooseButton.style.flexShrink = 0f;
            outputField.Add(outputLabel);
            outputField.Add(chooseButton);
            body.Add(ToolkitChrome.MakePropertyRow("Output", outputField, "Where the array PNG is written."));

            Add(card);

            profileField.RegisterValueChangedCallback(changeEvent =>
            {
                if (boundRecipe == null)
                {
                    return;
                }

                boundRecipe.profile = (FlipbookReadMode)changeEvent.newValue;
                boundRecipe.ApplyProfileDefaults();
                RefreshFromRecipe();
                SettingsChanged?.Invoke();
            });
            colourSpaceField.RegisterValueChangedCallback(changeEvent =>
            {
                if (boundRecipe != null)
                {
                    boundRecipe.linear = changeEvent.newValue == LinearChoice;
                    SettingsChanged?.Invoke();
                }
            });
            compressionField.RegisterValueChangedCallback(changeEvent =>
            {
                if (boundRecipe != null)
                {
                    boundRecipe.compression = (TextureImporterCompression)changeEvent.newValue;
                    SettingsChanged?.Invoke();
                }
            });
            mipsToggle.RegisterValueChangedCallback(changeEvent =>
            {
                if (boundRecipe != null)
                {
                    boundRecipe.generateMips = changeEvent.newValue;
                    SettingsChanged?.Invoke();
                }
            });
            filterField.RegisterValueChangedCallback(changeEvent =>
            {
                if (boundRecipe != null)
                {
                    boundRecipe.filterMode = (FilterMode)changeEvent.newValue;
                    SettingsChanged?.Invoke();
                }
            });
            wrapField.RegisterValueChangedCallback(changeEvent =>
            {
                if (boundRecipe != null)
                {
                    boundRecipe.wrapMode = (TextureWrapMode)changeEvent.newValue;
                    SettingsChanged?.Invoke();
                }
            });
            edgeDetailField.RegisterValueChangedCallback(changeEvent =>
            {
                if (boundRecipe != null)
                {
                    boundRecipe.sourcePixelsPerOutputPixel = EdgeDetailChoices.IndexOf(changeEvent.newValue) == 0 ? 1
                        : EdgeDetailChoices.IndexOf(changeEvent.newValue) == 2 ? 4 : 2;
                    SettingsChanged?.Invoke();
                }
            });

            Bind(null);
        }

        public void Bind(TextureArrayRecipeAsset workingRecipe)
        {
            boundRecipe = workingRecipe;
            SetEnabled(workingRecipe != null);
            RefreshFromRecipe();
        }

        public void RefreshFromRecipe()
        {
            if (boundRecipe == null)
            {
                outputLabel.text = NotChosenText;
                outputLabel.tooltip = string.Empty;
                return;
            }

            profileField.SetValueWithoutNotify(boundRecipe.profile);
            colourSpaceField.SetValueWithoutNotify(boundRecipe.linear ? LinearChoice : SrgbChoice);
            compressionField.SetValueWithoutNotify(boundRecipe.compression);
            mipsToggle.SetValueWithoutNotify(boundRecipe.generateMips);
            filterField.SetValueWithoutNotify(boundRecipe.filterMode);
            wrapField.SetValueWithoutNotify(boundRecipe.wrapMode);

            int edgeDetailIndex = boundRecipe.sourcePixelsPerOutputPixel >= 4 ? 2 : boundRecipe.sourcePixelsPerOutputPixel >= 2 ? 1 : 0;
            edgeDetailField.SetValueWithoutNotify(EdgeDetailChoices[edgeDetailIndex]);
            edgeDetailRow.style.display = TextureArrayRecipeAsset.ProfileBakesDistanceField(boundRecipe.profile)
                ? DisplayStyle.Flex
                : DisplayStyle.None;

            bool hasOutputPath = !string.IsNullOrEmpty(boundRecipe.outputAssetPath);
            outputLabel.text = hasOutputPath ? Path.GetFileName(boundRecipe.outputAssetPath) : NotChosenText;
            outputLabel.tooltip = hasOutputPath ? boundRecipe.outputAssetPath : string.Empty;
        }

        private void RaiseChooseOutputPathRequested()
        {
            ChooseOutputPathRequested?.Invoke();
        }
    }
}
