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

        public static float SnapToStep(float value, float step)
        {
            if (step <= 0f)
            {
                return value;
            }
            return Mathf.Round(value / step) * step;
        }

        public static float NormalizeDegrees(float degrees)
        {
            float wrapped = degrees % 360f;
            if (wrapped > 180f)
            {
                wrapped -= 360f;
            }
            else if (wrapped <= -180f)
            {
                wrapped += 360f;
            }
            return wrapped;
        }

        public static void TurnAboutAssemblyAxis(float pitchDegrees, float yawDegrees, float rollDegrees, Vector3 assemblyAxis,
            float turnDegrees, out float newPitchDegrees, out float newYawDegrees, out float newRollDegrees)
        {
            Quaternion turned = Quaternion.AngleAxis(turnDegrees, assemblyAxis.normalized) *
                Quaternion.Euler(pitchDegrees, yawDegrees, rollDegrees);
            Vector3 euler = turned.eulerAngles;
            newPitchDegrees = RoundToThousandthDegree(NormalizeDegrees(euler.x));
            newYawDegrees = RoundToThousandthDegree(NormalizeDegrees(euler.y));
            newRollDegrees = RoundToThousandthDegree(NormalizeDegrees(euler.z));
        }

        public static Vector3 PivotInAssemblySpace(SheetAssemblyPose pose, bool mirroredFacing)
        {
            return new Vector3(mirroredFacing ? -pose.centre.x : pose.centre.x, pose.centre.y, pose.depth - pose.forward);
        }

        public static bool TryProjectToViewport(Matrix4x4 worldToClip, Vector2 viewportSizePixels, Vector3 assemblyPoint,
            out Vector2 viewportPointPixels, out float normalizedDepth)
        {
            Vector4 clip = worldToClip * new Vector4(assemblyPoint.x, assemblyPoint.y, assemblyPoint.z, 1f);
            if (clip.w <= 1e-6f)
            {
                viewportPointPixels = Vector2.zero;
                normalizedDepth = 0f;
                return false;
            }
            float normalizedX = clip.x / clip.w;
            float normalizedY = clip.y / clip.w;
            normalizedDepth = clip.z / clip.w;
            viewportPointPixels = new Vector2((normalizedX * 0.5f + 0.5f) * viewportSizePixels.x,
                (0.5f - normalizedY * 0.5f) * viewportSizePixels.y);
            return true;
        }

        public static int PickNearestPiece(IReadOnlyList<SheetAssemblyPosedPiece> pieces, Matrix4x4 worldToClip,
            Vector2 viewportSizePixels, Vector2 viewportPointPixels)
        {
            int nearestPieceIndex = -1;
            float nearestDepth = float.MaxValue;
            for (int pieceIndex = 0; pieceIndex < pieces.Count; pieceIndex++)
            {
                SheetAssemblyPosedPiece piece = pieces[pieceIndex];
                for (int triangleStart = 0; triangleStart + 2 < piece.triangles.Count; triangleStart += 3)
                {
                    if (!TryProjectToViewport(worldToClip, viewportSizePixels, piece.AssemblyPosition(piece.triangles[triangleStart]),
                            out Vector2 cornerA, out float depthA) ||
                        !TryProjectToViewport(worldToClip, viewportSizePixels, piece.AssemblyPosition(piece.triangles[triangleStart + 1]),
                            out Vector2 cornerB, out float depthB) ||
                        !TryProjectToViewport(worldToClip, viewportSizePixels, piece.AssemblyPosition(piece.triangles[triangleStart + 2]),
                            out Vector2 cornerC, out float depthC))
                    {
                        continue;
                    }

                    float doubledArea = CrossProduct(cornerB - cornerA, cornerC - cornerA);
                    if (Mathf.Abs(doubledArea) * 0.5f < 1e-8f)
                    {
                        continue;
                    }

                    float weightA = CrossProduct(cornerB - viewportPointPixels, cornerC - viewportPointPixels) / doubledArea;
                    float weightB = CrossProduct(cornerC - viewportPointPixels, cornerA - viewportPointPixels) / doubledArea;
                    float weightC = 1f - weightA - weightB;
                    if (weightA < 0f || weightB < 0f || weightC < 0f)
                    {
                        continue;
                    }

                    float depth = weightA * depthA + weightB * depthB + weightC * depthC;
                    if (depth < nearestDepth)
                    {
                        nearestDepth = depth;
                        nearestPieceIndex = pieceIndex;
                    }
                }
            }
            return nearestPieceIndex;
        }

        // Snapping a turn by 15 degrees must land on exactly 45, not 44.99998, or the inspector fields show float noise.
        private static float RoundToThousandthDegree(float degrees)
        {
            return Mathf.Round(degrees * 1000f) / 1000f;
        }

        private static float CrossProduct(Vector2 first, Vector2 second)
        {
            return first.x * second.y - first.y * second.x;
        }
    }
}
