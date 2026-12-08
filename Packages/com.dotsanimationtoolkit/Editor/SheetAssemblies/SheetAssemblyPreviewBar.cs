// Copyright (c) 2026 Spencer Park. All rights reserved.

using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace DotsAnimationToolkit.Editor
{
    // The host's preview choices as swatches and switches over the canvas. They change the preview only.
    public sealed class SheetAssemblyPreviewBar : VisualElement
    {
        private SheetAssemblyAsset assembly;

        public event Action PreviewChanged;

        public SheetAssemblyPreviewBar()
        {
            AddToClassList("sheet-assembly-preview-bar");
            tooltip = "How the preview is coloured. Changes nothing in the built character.";
        }

        public void SetAssembly(SheetAssemblyAsset newAssembly)
        {
            assembly = newAssembly;
            Refresh();
        }

        public void Refresh()
        {
            Clear();
            ISheetAssemblyHost host = SheetAssemblyHostApi.Current;
            if (assembly == null || host == null)
            {
                return;
            }

            IReadOnlyList<SheetAssemblyPreviewOption> options = host.PreviewOptions;
            for (int optionIndex = 0; optionIndex < options.Count; optionIndex++)
            {
                SheetAssemblyPreviewOption option = options[optionIndex];
                if (option.swatches == null || option.swatches.Length == 0)
                {
                    Add(MakeSwitch(option, optionIndex));
                }
                else
                {
                    Add(MakeSwatchGroup(option, optionIndex));
                }
            }
        }

        private VisualElement MakeSwatchGroup(SheetAssemblyPreviewOption option, int optionIndex)
        {
            VisualElement group = new VisualElement();
            group.AddToClassList("sheet-assembly-preview-group");
            Label groupLabel = new Label(option.name);
            groupLabel.AddToClassList("sheet-assembly-preview-label");
            group.Add(groupLabel);

            int chosenSwatch = Mathf.Clamp(assembly.PreviewOptionValue(optionIndex), 0, option.swatches.Length - 1);
            for (int swatchIndex = 0; swatchIndex < option.swatches.Length; swatchIndex++)
            {
                int capturedSwatchIndex = swatchIndex;
                VisualElement swatch = new VisualElement();
                swatch.AddToClassList("sheet-assembly-preview-swatch");
                swatch.EnableInClassList("sheet-assembly-preview-swatch--chosen", swatchIndex == chosenSwatch);
                swatch.tooltip = option.name + " " + (swatchIndex + 1) + (string.IsNullOrEmpty(option.tooltip) ? string.Empty : ". " + option.tooltip);
                Color swatchColour = option.swatches[swatchIndex];
                swatchColour.a = 1f;
                swatch.style.backgroundColor = swatchColour; // colour from data
                swatch.RegisterCallback<ClickEvent>((ClickEvent clickEvent) => SetValue(optionIndex, capturedSwatchIndex));
                group.Add(swatch);
            }

            return group;
        }

        private VisualElement MakeSwitch(SheetAssemblyPreviewOption option, int optionIndex)
        {
            bool isOn = assembly.PreviewOptionValue(optionIndex) != 0;
            Button switchButton = new Button(() => SetValue(optionIndex, isOn ? 0 : 1)) { text = option.name };
            switchButton.AddToClassList("sheet-assembly-preview-switch");
            switchButton.EnableInClassList("sheet-assembly-preview-switch--on", isOn);
            switchButton.tooltip = option.tooltip;
            return switchButton;
        }

        private void SetValue(int optionIndex, int value)
        {
            if (assembly == null || assembly.PreviewOptionValue(optionIndex) == value)
            {
                return;
            }

            Undo.RecordObject(assembly, "Change Preview Colours");
            assembly.SetPreviewOptionValue(optionIndex, value);
            EditorUtility.SetDirty(assembly);
            Refresh();
            PreviewChanged?.Invoke();
        }
    }
}
