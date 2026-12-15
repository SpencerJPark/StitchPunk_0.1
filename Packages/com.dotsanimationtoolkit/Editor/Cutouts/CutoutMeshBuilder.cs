// Copyright (c) 2026 Spencer Park. All rights reserved.
using System.Collections.Generic;
using UnityEngine;

namespace DotsAnimationToolkit.Editor
{
    public static class CutoutMeshBuilder
    {
        private const float MaximumRoundedBendDegrees = 45f;

        public static bool TryBuild(IReadOnlyList<Vector2> outlinePixels, Vector2Int frameSize, Vector2 originPixels,
            float pixelsPerUnit, CutoutFacing facing, CutoutNormalMode normalMode, float roundness, Mesh target, out string failureReason)
        {
            return TryBuild(outlinePixels, frameSize, originPixels, pixelsPerUnit, facing, normalMode, roundness, null, target, out failureReason);
        }

        public static bool TryBuild(IReadOnlyList<Vector2> outlinePixels, Vector2Int frameSize, Vector2 originPixels,
            float pixelsPerUnit, CutoutFacing facing, CutoutNormalMode normalMode, float roundness,
            IReadOnlyList<Vector2Int> innerEdges, Mesh target, out string failureReason)
        {
            return TryBuildCore(outlinePixels, innerEdges, new RectInt(0, 0, frameSize.x, frameSize.y), frameSize, originPixels,
                0f, pixelsPerUnit, facing, normalMode, roundness, target, out failureReason);
        }

        public static bool TryBuild(IReadOnlyList<Vector2> outlinePixels, IReadOnlyList<Vector2Int> innerEdges,
            RectInt sourceRectPixels, Vector2Int sheetSizePixels, Vector2 originPixels, float rotationDegrees,
            float pixelsPerUnit, CutoutFacing facing, CutoutNormalMode normalMode, float roundness, Mesh target)
        {
            return TryBuildCore(outlinePixels, innerEdges, sourceRectPixels, sheetSizePixels, originPixels, rotationDegrees,
                pixelsPerUnit, facing, normalMode, roundness, target, out string ignoredFailureReason);
        }

        private static bool TryBuildCore(IReadOnlyList<Vector2> outlinePixels, IReadOnlyList<Vector2Int> innerEdges,
            RectInt sourceRectPixels, Vector2Int frameSize, Vector2 originPixels, float rotationDegrees,
            float pixelsPerUnit, CutoutFacing facing, CutoutNormalMode normalMode, float roundness, Mesh target, out string failureReason)
        {
            failureReason = string.Empty;
            if (outlinePixels == null || outlinePixels.Count < 3)
            {
                failureReason = "The outline needs at least three points.";
                return false;
            }
            if (frameSize.x <= 0 || frameSize.y <= 0)
            {
                failureReason = "The frame size must be larger than zero.";
                return false;
            }
            if (pixelsPerUnit <= 0f)
            {
                failureReason = "Pixels per unit must be larger than zero.";
                return false;
            }
            if (PolygonTriangulator.IsSelfIntersecting(outlinePixels))
            {
                failureReason = "The outline crosses itself — move a vertex so no edges cross.";
                return false;
            }
            List<int> triangles = new List<int>();
            List<int> skippedEdgeIndices = new List<int>();
            if (!PolygonTriangulator.TryTriangulateWithEdges(outlinePixels, innerEdges, triangles, skippedEdgeIndices))
            {
                failureReason = "The outline could not be triangulated — check for overlapping or duplicate points.";
                return false;
            }

            int vertexCount = outlinePixels.Count;
            Vector3[] positions = new Vector3[vertexCount];
            Vector2[] uvs = new Vector2[vertexCount];
            Vector3 positionSum = Vector3.zero;
            for (int index = 0; index < vertexCount; index++)
            {
                Vector2 pixel = outlinePixels[index];
                Vector2 unitPosition = (pixel - originPixels) / pixelsPerUnit;
                positions[index] = new Vector3(unitPosition.x, unitPosition.y, 0f);
                uvs[index] = new Vector2((sourceRectPixels.xMin + pixel.x) / frameSize.x, (sourceRectPixels.yMin + pixel.y) / frameSize.y);
                positionSum += positions[index];
            }
            Vector3 centroid = positionSum / vertexCount;

            Vector3 facingNormal = facing == CutoutFacing.NegativeZ ? new Vector3(0f, 0f, -1f) : new Vector3(0f, 0f, 1f);
            Vector3[] normals = new Vector3[vertexCount];
            float bendTangent = Mathf.Tan(Mathf.Clamp01(roundness) * MaximumRoundedBendDegrees * Mathf.Deg2Rad);
            for (int index = 0; index < vertexCount; index++)
            {
                if (normalMode == CutoutNormalMode.Flat)
                {
                    normals[index] = facingNormal;
                    continue;
                }
                Vector3 outward = positions[index] - centroid;
                outward.z = 0f;
                outward = outward.sqrMagnitude > 0f ? outward.normalized : Vector3.zero;
                normals[index] = (facingNormal + outward * bendTangent).normalized;
            }

            // Rotation happens after the roundness bend so the bulge stays attached to the outline.
            if (rotationDegrees != 0f)
            {
                float rotationRadians = rotationDegrees * Mathf.Deg2Rad;
                float cosine = Mathf.Cos(rotationRadians);
                float sine = Mathf.Sin(rotationRadians);
                for (int index = 0; index < vertexCount; index++)
                {
                    positions[index] = RotateInXY(positions[index], cosine, sine);
                    normals[index] = RotateInXY(normals[index], cosine, sine);
                }
            }

            // Ear clipping yields CCW in XY; Unity's -Z front face is clockwise in XY, so flip for NegativeZ.
            if (facing == CutoutFacing.NegativeZ)
            {
                for (int index = 0; index + 2 < triangles.Count; index += 3)
                {
                    int swapped = triangles[index + 1];
                    triangles[index + 1] = triangles[index + 2];
                    triangles[index + 2] = swapped;
                }
            }

            target.Clear();
            target.vertices = positions;
            target.uv = uvs;
            target.normals = normals;
            target.triangles = triangles.ToArray();
            target.RecalculateTangents();
            target.RecalculateBounds();
            return true;
        }

        // Several shapes become separate islands of one mesh: vertices of shape 0 first, then shape 1, and so on.
        public static bool TryBuildShapes(IReadOnlyList<IReadOnlyList<Vector2>> outlinesPixels,
            IReadOnlyList<IReadOnlyList<Vector2Int>> innerEdgesPerShape, Vector2Int frameSize, Vector2 originPixels,
            float pixelsPerUnit, CutoutFacing facing, CutoutNormalMode normalMode, float roundness, Mesh target, out string failureReason)
        {
            failureReason = string.Empty;
            if (outlinesPixels == null || outlinesPixels.Count == 0)
            {
                failureReason = "The cut has no shapes.";
                return false;
            }

            IReadOnlyList<Vector2Int> firstShapeInnerEdges = GetInnerEdgesOfShape(innerEdgesPerShape, 0);
            if (outlinesPixels.Count == 1)
            {
                return TryBuild(outlinesPixels[0], frameSize, originPixels, pixelsPerUnit, facing, normalMode, roundness,
                    firstShapeInnerEdges, target, out failureReason);
            }

            List<Mesh> shapeMeshes = new List<Mesh>(outlinesPixels.Count);
            try
            {
                CombineInstance[] combineInstances = new CombineInstance[outlinesPixels.Count];
                for (int shapeIndex = 0; shapeIndex < outlinesPixels.Count; shapeIndex++)
                {
                    Mesh shapeMesh = new Mesh();
                    shapeMeshes.Add(shapeMesh);
                    string shapeFailureReason;
                    if (!TryBuild(outlinesPixels[shapeIndex], frameSize, originPixels, pixelsPerUnit, facing, normalMode, roundness,
                        GetInnerEdgesOfShape(innerEdgesPerShape, shapeIndex), shapeMesh, out shapeFailureReason))
                    {
                        failureReason = "Shape " + shapeIndex + ": " + shapeFailureReason;
                        return false;
                    }
                    combineInstances[shapeIndex].mesh = shapeMesh;
                    combineInstances[shapeIndex].subMeshIndex = 0;
                }

                target.Clear();
                target.CombineMeshes(combineInstances, true, false);
                target.RecalculateBounds();
                return true;
            }
            finally
            {
                for (int meshIndex = 0; meshIndex < shapeMeshes.Count; meshIndex++)
                {
                    Object.DestroyImmediate(shapeMeshes[meshIndex]);
                }
            }
        }

        private static IReadOnlyList<Vector2Int> GetInnerEdgesOfShape(IReadOnlyList<IReadOnlyList<Vector2Int>> innerEdgesPerShape, int shapeIndex)
        {
            return innerEdgesPerShape != null && shapeIndex < innerEdgesPerShape.Count ? innerEdgesPerShape[shapeIndex] : null;
        }

        private static Vector3 RotateInXY(Vector3 value, float cosine, float sine)
        {
            return new Vector3(value.x * cosine - value.y * sine, value.x * sine + value.y * cosine, value.z);
        }

        // Ear clipping adds no Steiner points and inner edges only re-pick diagonals, so a simple outline always gives n - 2.
        public static int TriangleCountOfOutline(int outlinePointCount)
        {
            return Mathf.Max(0, outlinePointCount - 2);
        }

        public static float AreaFractionOfQuad(IReadOnlyList<Vector2> outlinePixels, Vector2Int frameSize)
        {
            if (outlinePixels == null || frameSize.x <= 0 || frameSize.y <= 0)
            {
                return 0f;
            }
            return Mathf.Abs(PolygonTriangulator.SignedArea(outlinePixels)) / ((float)frameSize.x * frameSize.y);
        }
    }
}
