// Copyright (c) 2026 Spencer Park. All rights reserved.

using System;
using UnityEngine.UIElements;

namespace DotsAnimationToolkit.Editor
{
    // The Assemblies tab's 3D mode: the view's pieces in an orbit viewport, picked by clicking, posed with move and
    // rotate handles. Lives inside SheetAssemblyCanvasElement, which disposes it.
    public sealed class SheetAssembly3DViewportElement : VisualElement, IDisposable
    {
        // SKELETON (lead): a worker replaces every body below; the signatures are pinned.
        public event Action<int> PartSelected;
        public event Action AssemblyEdited;

        public void SetAssembly(SheetAssemblyAsset newAssembly)
        {
        }

        public void SetFacing(int newFacingIndex)
        {
        }

        public void SetSelectedPart(int partIndex)
        {
        }

        public void SetGizmoMode(GizmoMode newGizmoMode)
        {
        }

        public void Refresh()
        {
        }

        public void FrameAll()
        {
        }

        public void Dispose()
        {
        }

        private void RaiseEventsSoTheSkeletonCompiles()
        {
            PartSelected?.Invoke(-1);
            AssemblyEdited?.Invoke();
        }
    }
}
