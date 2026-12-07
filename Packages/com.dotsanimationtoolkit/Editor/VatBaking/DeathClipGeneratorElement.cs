// Copyright (c) 2026 Spencer Park. All rights reserved.

using System.Collections.Generic;
using DotsAnimationToolkit.Authoring;
using UnityEngine.UIElements;

namespace DotsAnimationToolkit.Editor
{
    // The "Deaths" card of the Bake tab: records the rig's ragdoll into Death_<d>_<v> clips (A115 U3).
    public sealed class DeathClipGeneratorElement : VisualElement
    {
        private const int DefaultDirections = 8;
        private const int DefaultVariants = 3;
        private const float DefaultSeconds = 1.5f;
        private const float FramesPerSecond = 30f;
        private const float LaunchSpeed = 4f;

        private readonly Button generateButton;
        private readonly IntegerField directionsField;
        private readonly IntegerField variantsField;
        private readonly FloatField secondsField;
        private readonly Label statusLabel;
        private readonly Label staleLabel;
        private RigAsset rig;
        private ClipSetAsset clipSet;

        public DeathClipGeneratorElement()
        {
            name = "vat-death-clip-generator";

            // Secondary variant: the Bake button already owns the tab's one primary action (R12).
            generateButton = ToolkitChrome.MakeSecondaryAction(
                Generate, "d_Animation.Play",
                "Record the rig's ragdoll into one Death clip per direction and variant, in this clip set.",
                "Generate deaths");
            generateButton.name = "vat-generate-deaths-button";
            Add(generateButton);

            directionsField = new IntegerField { value = DefaultDirections };
            variantsField = new IntegerField { value = DefaultVariants };
            secondsField = new FloatField { value = DefaultSeconds };
            directionsField.RegisterValueChangedCallback(changeEvent => RefreshStatus());
            variantsField.RegisterValueChangedCallback(changeEvent => RefreshStatus());
            secondsField.RegisterValueChangedCallback(changeEvent => RefreshStatus());
            Add(ToolkitChrome.MakePropertyRow("Directions", directionsField, "Evenly spaced launch directions; 0 degrees is +X."));
            Add(ToolkitChrome.MakePropertyRow("Variants", variantsField, "Different seeds per direction."));
            Add(ToolkitChrome.MakePropertyRow("Seconds", secondsField, "Length of each recorded death."));

            VisualElement statusRow = ToolkitChrome.MakeStatusRow(out statusLabel, out _, false);
            Add(statusRow);
            VisualElement staleRow = ToolkitChrome.MakeStatusRow(out staleLabel, out _, false);
            Add(staleRow);
            Add(ToolkitChrome.MakeHint("Animation names and profiles are registered by the game, not here."));
        }

        public void Refresh(RigAsset newRig, ClipSetAsset newClipSet)
        {
            rig = newRig;
            clipSet = newClipSet;
            ToolkitChrome.SetStatus(staleLabel, string.Empty, ToolkitStatusTone.Neutral);
            RefreshStatus();
        }

        private bool HasRagdollBodies()
        {
            return rig != null && rig.ragdollBodies != null && rig.ragdollBodies.Count > 0 && rig.sourcePrefab != null;
        }

        private void RefreshStatus()
        {
            bool canGenerate = HasRagdollBodies() && clipSet != null
                && directionsField.value > 0 && variantsField.value > 0 && secondsField.value > 0f;
            generateButton.SetEnabled(canGenerate);
            if (!HasRagdollBodies())
            {
                ToolkitChrome.SetStatus(statusLabel, "No ragdoll bodies on this rig", ToolkitStatusTone.Neutral);
                return;
            }
            ToolkitChrome.SetStatus(
                statusLabel,
                (directionsField.value * variantsField.value).ToString() + " clips, "
                + secondsField.value.ToString("0.#") + " s, " + FramesPerSecond.ToString("0") + " fps",
                ToolkitStatusTone.Neutral);
        }

        private void Generate()
        {
            List<ClipAsset> written = DeathClipWriter.WriteDeathClips(
                rig, clipSet, directionsField.value, variantsField.value, secondsField.value, FramesPerSecond, LaunchSpeed);
            ToolkitChrome.SetStatus(
                staleLabel,
                "Wrote " + written.Count.ToString() + " death clips. The set is stale: rebake to include them.",
                ToolkitStatusTone.Warning);
        }
    }
}
