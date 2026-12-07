// Copyright (c) 2026 Spencer Park. All rights reserved.

using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace DotsAnimationToolkit.Editor
{
    // Six round buttons on a ring, one a facing, shown over the viewport.
    public sealed class SheetAssemblyFacingPicker : VisualElement
    {
        private const float PickerSize = 96f;
        private const float ButtonSize = 24f;
        private const float DotSize = 6f;

        // Ring slot of each facing in clock degrees from the top, indexed like SheetAssemblyAsset.FacingNames.
        private static readonly float[] RingClockDegreesPerFacing = { 180f, 270f, 315f, 0f, 45f, 90f };

        private readonly Button[] facingButtons = new Button[SheetAssemblyAsset.FacingCount];
        private SheetAssemblyAsset assembly;
        private int activeFacing = -1;

        public event Action<int> FacingPicked;

        public SheetAssemblyFacingPicker()
        {
            name = "sheet-assembly-facing-picker";
            AddToClassList("sheet-assembly-facing-picker");
            pickingMode = PickingMode.Position;
            style.width = PickerSize;
            style.height = PickerSize;
            style.position = Position.Absolute;

            VisualElement centreDot = new VisualElement();
            centreDot.AddToClassList("sheet-assembly-facing-dot");
            centreDot.pickingMode = PickingMode.Ignore;
            centreDot.style.position = Position.Absolute;
            centreDot.style.width = DotSize;
            centreDot.style.height = DotSize;
            centreDot.style.left = (PickerSize - DotSize) * 0.5f;
            centreDot.style.top = (PickerSize - DotSize) * 0.5f;
            Add(centreDot);

            float ringRadius = (PickerSize - ButtonSize) * 0.5f;
            for (int facingIndex = 0; facingIndex < SheetAssemblyAsset.FacingCount; facingIndex++)
            {
                float radians = RingClockDegreesPerFacing[facingIndex] * Mathf.Deg2Rad;
                int capturedFacingIndex = facingIndex;
                Button facingButton = new Button(() => FacingPicked?.Invoke(capturedFacingIndex));
                facingButton.name = "sheet-assembly-facing-" + facingIndex;
                facingButton.AddToClassList("sheet-assembly-facing");
                facingButton.AddToClassList("sheet-assembly-facing--unposed");
                facingButton.style.position = Position.Absolute;
                facingButton.style.width = ButtonSize;
                facingButton.style.height = ButtonSize;
                facingButton.style.left = ringRadius + Mathf.Sin(radians) * ringRadius;
                facingButton.style.top = ringRadius - Mathf.Cos(radians) * ringRadius;
                facingButtons[facingIndex] = facingButton;
                Add(facingButton);
            }

            Refresh();
        }

        public void SetAssembly(SheetAssemblyAsset newAssembly)
        {
            assembly = newAssembly;
            Refresh();
        }

        public void SetActiveFacing(int facingIndex)
        {
            activeFacing = facingIndex;
            Refresh();
        }

        public void Refresh()
        {
            for (int facingIndex = 0; facingIndex < SheetAssemblyAsset.FacingCount; facingIndex++)
            {
                Button facingButton = facingButtons[facingIndex];
                bool hasView = assembly != null && assembly.ViewForFacing(facingIndex) != null;
                bool isMirror = hasView && assembly.facings[facingIndex].mirrored;
                bool isPosed = hasView && !isMirror;

                facingButton.EnableInClassList("sheet-assembly-facing--posed", isPosed);
                facingButton.EnableInClassList("sheet-assembly-facing--mirror", isMirror);
                facingButton.EnableInClassList("sheet-assembly-facing--unposed", !hasView);
                facingButton.EnableInClassList("sheet-assembly-facing--active", facingIndex == activeFacing);

                string facingName = SheetAssemblyAsset.FacingNames[facingIndex];
                if (isMirror)
                {
                    int oppositeFacing = SheetAssemblyAsset.OppositeSideFacing(facingIndex);
                    facingButton.tooltip = facingName + ": mirror of " + SheetAssemblyAsset.FacingNames[oppositeFacing];
                }
                else
                {
                    facingButton.tooltip = hasView ? facingName : facingName + ": not posed yet";
                }
            }
        }
    }
}
