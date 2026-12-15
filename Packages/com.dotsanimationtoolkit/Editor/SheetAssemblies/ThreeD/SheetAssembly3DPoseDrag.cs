// Copyright (c) 2026 Spencer Park. All rights reserved.

using UnityEngine;

namespace DotsAnimationToolkit.Editor
{
    // One drag of a move arrow or a rotate ring on the selected piece, written straight into its pose.
    public sealed class SheetAssembly3DPoseDrag
    {
        // SKELETON (lead): a worker replaces every body below; the signatures are pinned.
        public GizmoHandle ActiveHandle { get; private set; }

        public bool IsDragging => ActiveHandle != GizmoHandle.None;

        public static GizmoHandle PickHandle(Ray ray, GizmoMode mode, SheetAssemblyPose pose, float handleLength)
        {
            return GizmoHandle.None;
        }

        public bool TryBegin(Ray ray, GizmoMode mode, SheetAssemblyPose pose, float handleLength)
        {
            return false;
        }

        public void Continue(Ray ray, SheetAssemblyPose pose, bool snapping)
        {
        }

        public void End()
        {
            ActiveHandle = GizmoHandle.None;
        }
    }
}
