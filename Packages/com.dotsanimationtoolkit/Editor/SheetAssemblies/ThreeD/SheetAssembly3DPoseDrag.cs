// Copyright (c) 2026 Spencer Park. All rights reserved.

using UnityEngine;

namespace DotsAnimationToolkit.Editor
{
    // One drag of a move arrow or a rotate ring on the selected piece, written straight into its pose.
    public sealed class SheetAssembly3DPoseDrag
    {
        private GizmoMode startMode;
        private Vector3 startPivot;
        private Vector2 startCentre;
        private float startDepth;
        private float startForward;
        private float startPitchDegrees;
        private float startYawDegrees;
        private float startRollDegrees;
        private float startAxisParameter;
        private float lastAngleDegrees;
        private float accumulatedTurnDegrees;

        public GizmoHandle ActiveHandle { get; private set; }

        public bool IsDragging => ActiveHandle != GizmoHandle.None;

        public static GizmoHandle PickHandle(Ray ray, GizmoMode mode, SheetAssemblyPose pose, float handleLength)
        {
            Vector3 pivot = SheetAssembly3DMath.PivotInAssemblySpace(pose, false);
            return PreviewGizmoMath.PickHandle(ray, mode, pivot, handleLength);
        }

        public bool TryBegin(Ray ray, GizmoMode mode, SheetAssemblyPose pose, float handleLength)
        {
            GizmoHandle handle = PickHandle(ray, mode, pose, handleLength);
            if (handle == GizmoHandle.None)
            {
                return false;
            }

            Vector3 pivot = SheetAssembly3DMath.PivotInAssemblySpace(pose, false);
            float axisParameter = 0f;
            float angleDegrees = 0f;

            if (mode == GizmoMode.Move)
            {
                if (!PreviewGizmoMath.TryGetClosestAxisParameter(
                        ray, pivot, PreviewGizmoMath.GetHandleAxis(handle), out axisParameter))
                {
                    return false;
                }
            }
            else if (mode == GizmoMode.Rotate)
            {
                Vector3 planeHit;
                if (!PreviewGizmoMath.TryIntersectPlane(
                        ray, pivot, PreviewGizmoMath.GetRotationPlaneNormal(handle), out planeHit))
                {
                    return false;
                }
                angleDegrees = PreviewGizmoMath.AngleAroundPivotDegrees(planeHit, pivot, handle);
            }

            startMode = mode;
            startPivot = pivot;
            startCentre = pose.centre;
            startDepth = pose.depth;
            startForward = pose.forward;
            startPitchDegrees = pose.pitchDegrees;
            startYawDegrees = pose.yawDegrees;
            startRollDegrees = pose.rotationDegrees;
            startAxisParameter = axisParameter;
            lastAngleDegrees = angleDegrees;
            accumulatedTurnDegrees = 0f;
            ActiveHandle = handle;
            return true;
        }

        public void Continue(Ray ray, SheetAssemblyPose pose, bool snapping)
        {
            if (!IsDragging)
            {
                return;
            }

            if (startMode == GizmoMode.Move)
            {
                ContinueMove(ray, pose, snapping);
            }
            else if (startMode == GizmoMode.Rotate)
            {
                ContinueRotate(ray, pose, snapping);
            }
        }

        public void End()
        {
            ActiveHandle = GizmoHandle.None;
        }

        private void ContinueMove(Ray ray, SheetAssemblyPose pose, bool snapping)
        {
            float axisParameter;
            if (!PreviewGizmoMath.TryGetClosestAxisParameter(
                    ray, startPivot, PreviewGizmoMath.GetHandleAxis(ActiveHandle), out axisParameter))
            {
                return;
            }

            float delta = axisParameter - startAxisParameter;
            switch (ActiveHandle)
            {
                case GizmoHandle.AxisX:
                {
                    float newX = startCentre.x + delta;
                    pose.centre = new Vector2(SnapIfRequested(newX, snapping), startCentre.y);
                    break;
                }
                case GizmoHandle.AxisY:
                {
                    float newY = startCentre.y + delta;
                    pose.centre = new Vector2(startCentre.x, SnapIfRequested(newY, snapping));
                    break;
                }
                case GizmoHandle.AxisZ:
                {
                    float newZ = (startDepth - startForward) + delta;
                    pose.forward = startDepth - SnapIfRequested(newZ, snapping);
                    break;
                }
            }
        }

        private void ContinueRotate(Ray ray, SheetAssemblyPose pose, bool snapping)
        {
            Vector3 planeNormal = PreviewGizmoMath.GetRotationPlaneNormal(ActiveHandle);
            Vector3 planeHit;
            if (!PreviewGizmoMath.TryIntersectPlane(ray, startPivot, planeNormal, out planeHit))
            {
                return;
            }

            float angleDegrees = PreviewGizmoMath.AngleAroundPivotDegrees(planeHit, startPivot, ActiveHandle);
            accumulatedTurnDegrees += Mathf.DeltaAngle(lastAngleDegrees, angleDegrees);
            lastAngleDegrees = angleDegrees;

            float turnDegrees = snapping
                ? SheetAssembly3DMath.SnapToStep(accumulatedTurnDegrees, SheetAssembly3DMath.TurnSnapStepDegrees)
                : accumulatedTurnDegrees;

            float newPitchDegrees;
            float newYawDegrees;
            float newRollDegrees;
            SheetAssembly3DMath.TurnAboutAssemblyAxis(
                startPitchDegrees, startYawDegrees, startRollDegrees, planeNormal, turnDegrees,
                out newPitchDegrees, out newYawDegrees, out newRollDegrees);

            pose.pitchDegrees = newPitchDegrees;
            pose.yawDegrees = newYawDegrees;
            pose.rotationDegrees = newRollDegrees;
        }

        private static float SnapIfRequested(float value, bool snapping)
        {
            return snapping ? SheetAssembly3DMath.SnapToStep(value, SheetAssembly3DMath.MoveSnapStepUnits) : value;
        }
    }
}
