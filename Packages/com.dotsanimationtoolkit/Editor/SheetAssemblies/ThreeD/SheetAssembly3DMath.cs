// Copyright (c) 2026 Spencer Park. All rights reserved.

using System.Collections.Generic;
using UnityEngine;

namespace DotsAnimationToolkit.Editor
{
    // The arithmetic behind the Assemblies 3D viewport: snapping, turning a pose about an assembly axis, and picking the
    // nearest piece under a viewport point. Pure, so it is tested without a render utility.
    public static class SheetAssembly3DMath
    {
        public const float MoveSnapStepUnits = 0.05f;
        public const float TurnSnapStepDegrees = 15f;

        // SKELETON (lead): a worker replaces every body below; the signatures are pinned.
        public static float SnapToStep(float value, float step)
        {
            return value;
        }

        public static float NormalizeDegrees(float degrees)
        {
            return degrees;
        }

        public static void TurnAboutAssemblyAxis(float pitchDegrees, float yawDegrees, float rollDegrees, Vector3 assemblyAxis,
            float turnDegrees, out float newPitchDegrees, out float newYawDegrees, out float newRollDegrees)
        {
            newPitchDegrees = pitchDegrees;
            newYawDegrees = yawDegrees;
            newRollDegrees = rollDegrees;
        }

        public static Vector3 PivotInAssemblySpace(SheetAssemblyPose pose, bool mirroredFacing)
        {
            return Vector3.zero;
        }

        public static bool TryProjectToViewport(Matrix4x4 worldToClip, Vector2 viewportSizePixels, Vector3 assemblyPoint,
            out Vector2 viewportPointPixels, out float normalizedDepth)
        {
            viewportPointPixels = Vector2.zero;
            normalizedDepth = 0f;
            return false;
        }

        public static int PickNearestPiece(IReadOnlyList<SheetAssemblyPosedPiece> pieces, Matrix4x4 worldToClip,
            Vector2 viewportSizePixels, Vector2 viewportPointPixels)
        {
            return -1;
        }
    }
}
