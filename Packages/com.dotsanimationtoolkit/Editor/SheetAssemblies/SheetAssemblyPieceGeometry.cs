// Copyright (c) 2026 Spencer Park. All rights reserved.

using System.Collections.Generic;
using UnityEngine;

namespace DotsAnimationToolkit.Editor
{
    // One part of one view, ready to draw or fuse: its outline in piece space, triangles, slice and placement.
    public sealed class SheetAssemblyPosedPiece
    {
        public int partIndex;

        public string partName = string.Empty;

        public Texture2DArray array;

        public int sliceIndex;

        // Piece space (see SheetAssemblyPose.PieceToAssemblyMatrix): pivot at the origin, one unit = the whole slice.
        public readonly List<Vector3> piecePositions = new List<Vector3>();

        // The same points as UVs of the slice, 0..1, v up.
        public readonly List<Vector2> sliceUvs = new List<Vector2>();

        // Front faces toward the viewer in assembly space (Unity's clockwise rule), mirroring already accounted for.
        public readonly List<int> triangles = new List<int>();

        public Matrix4x4 pieceToAssembly;

        public Vector3 AssemblyPosition(int pointIndex)
        {
            return pieceToAssembly.MultiplyPoint3x4(piecePositions[pointIndex]);
        }

        // The direction the piece's front faces, in assembly space.
        public Vector3 AssemblyNormal
        {
            get
            {
                // Normals transform by the inverse transpose, so a mirror or an unequal size keeps the front facing out.
                Vector3 normal = pieceToAssembly.inverse.transpose.MultiplyVector(new Vector3(0f, 0f, -1f));
                return normal.sqrMagnitude > 0f ? normal.normalized : new Vector3(0f, 0f, -1f);
            }
        }
    }

    // The one place a view's parts become geometry. The Assemblies 3D viewport draws these and Fuse writes them into a
    // shape set, so what is posed is what is fused.
    public static class SheetAssemblyPieceGeometry
    {
        // Pieces in part order. A part that cannot be built (no sheet, a cut that does not resolve) is skipped and named
        // in problems, never drawn at slice 0.
        public static void BuildPosedPieces(SheetAssemblyAsset assembly, int facingIndex,
            List<SheetAssemblyPosedPiece> pieces, List<string> problems)
        {
            pieces.Clear();
            problems.Clear();
            if (assembly == null || facingIndex < 0 || facingIndex >= assembly.FacingCount)
            {
                return;
            }

            SheetAssemblyView view = assembly.ViewForFacing(facingIndex);
            if (view == null)
            {
                problems.Add(assembly.FacingName(facingIndex) + " is not posed yet.");
                return;
            }

            bool mirroredFacing = assembly.facings[facingIndex].mirrored;
            for (int partIndex = 0; partIndex < assembly.parts.Count && partIndex < view.poses.Count; partIndex++)
            {
                SheetAssemblyPosedPiece piece = new SheetAssemblyPosedPiece();
                if (!TryBuildPiece(assembly.parts[partIndex], view.poses[partIndex], mirroredFacing, piece, out string problem))
                {
                    problems.Add("Part '" + assembly.parts[partIndex].name + "': " + problem);
                    continue;
                }

                piece.partIndex = partIndex;
                pieces.Add(piece);
            }
        }

        public static bool TryBuildPiece(SheetAssemblyPart part, SheetAssemblyPose pose, bool mirroredFacing,
            SheetAssemblyPosedPiece piece, out string problem)
        {
            piece.partName = part.name;
            piece.piecePositions.Clear();
            piece.sliceUvs.Clear();
            piece.triangles.Clear();
            piece.pieceToAssembly = pose.PieceToAssemblyMatrix(mirroredFacing);

            bool builtShape = part.UsesCut
                ? TryAddCutShape(part, piece, out problem)
                : TryAddSheetShape(part, pose, piece, out problem);
            if (!builtShape)
            {
                return false;
            }

            // The outlines are counter-clockwise seen from the viewer; Unity's front face is clockwise, and a mirror flips it back.
            bool keepsCounterClockwise = piece.pieceToAssembly.determinant < 0f;
            if (!keepsCounterClockwise)
            {
                for (int triangleStart = 0; triangleStart + 2 < piece.triangles.Count; triangleStart += 3)
                {
                    int secondCorner = piece.triangles[triangleStart + 1];
                    piece.triangles[triangleStart + 1] = piece.triangles[triangleStart + 2];
                    piece.triangles[triangleStart + 2] = secondCorner;
                }
            }

            return true;
        }

        private static bool TryAddCutShape(SheetAssemblyPart part, SheetAssemblyPosedPiece piece, out string problem)
        {
            if (!CutoutCutLookupApi.TryResolve(part.cutout, part.cutAddress, out CutoutCutResolution resolution, out string failureReason))
            {
                problem = failureReason;
                return false;
            }

            Vector2Int frameSize = resolution.frameSize;
            if (frameSize.x <= 0 || frameSize.y <= 0)
            {
                problem = "its cutout has no art.";
                return false;
            }

            piece.array = part.cutout.ResolveArray();
            piece.sliceIndex = resolution.sliceIndex;
            List<int> shapeTriangles = new List<int>();
            for (int shapeIndex = 0; shapeIndex < resolution.shapeOutlinesPixels.Count; shapeIndex++)
            {
                IReadOnlyList<Vector2> outlinePixels = resolution.shapeOutlinesPixels[shapeIndex];
                List<Vector2> outline = new List<Vector2>(outlinePixels);
                List<Vector2Int> innerEdges = resolution.cut.InnerEdgesOfShape(shapeIndex);
                if (!PolygonTriangulator.TryTriangulateWithEdges(outline, innerEdges ?? new List<Vector2Int>(), shapeTriangles, new List<int>()))
                {
                    problem = "cut '" + part.cutAddress + "' shape " + (shapeIndex + 1) + " does not triangulate.";
                    return false;
                }

                int firstPointOfShape = piece.piecePositions.Count;
                for (int pointIndex = 0; pointIndex < outline.Count; pointIndex++)
                {
                    Vector2 pixel = outline[pointIndex];
                    piece.piecePositions.Add(new Vector3(
                        (pixel.x - resolution.pivotPixels.x) / frameSize.x,
                        (pixel.y - resolution.pivotPixels.y) / frameSize.y,
                        0f));
                    piece.sliceUvs.Add(new Vector2(pixel.x / frameSize.x, pixel.y / frameSize.y));
                }

                for (int cornerIndex = 0; cornerIndex < shapeTriangles.Count; cornerIndex++)
                {
                    piece.triangles.Add(firstPointOfShape + shapeTriangles[cornerIndex]);
                }
            }

            problem = string.Empty;
            return true;
        }

        // Today's parts: a flipbook layer, trimmed by the cutout's union outline when there is one, else the whole square.
        // The pivot is the slice centre, as the 2D canvas has always placed them.
        private static bool TryAddSheetShape(SheetAssemblyPart part, SheetAssemblyPose pose, SheetAssemblyPosedPiece piece, out string problem)
        {
            if (part.flipbook == null || part.flipbook.texture == null)
            {
                problem = "it has no sheet.";
                return false;
            }

            piece.array = part.flipbook.texture;
            piece.sliceIndex = part.PreviewLayerFor(pose.drawing);
            List<Vector2> unitSquarePoints = new List<Vector2>();
            List<int> trimmedTriangles = new List<int>();
            if (!part.TryBuildTrimmedShape(unitSquarePoints, trimmedTriangles))
            {
                unitSquarePoints.Clear();
                unitSquarePoints.Add(new Vector2(0f, 0f));
                unitSquarePoints.Add(new Vector2(1f, 0f));
                unitSquarePoints.Add(new Vector2(1f, 1f));
                unitSquarePoints.Add(new Vector2(0f, 1f));
                trimmedTriangles.Clear();
                trimmedTriangles.AddRange(new[] { 0, 1, 2, 0, 2, 3 });
            }

            for (int pointIndex = 0; pointIndex < unitSquarePoints.Count; pointIndex++)
            {
                Vector2 unitPoint = unitSquarePoints[pointIndex];
                piece.piecePositions.Add(new Vector3(unitPoint.x - 0.5f, unitPoint.y - 0.5f, 0f));
                piece.sliceUvs.Add(unitPoint);
            }

            piece.triangles.AddRange(trimmedTriangles);
            problem = string.Empty;
            return true;
        }
    }
}
