// Copyright (c) 2026 Spencer Park. All rights reserved.

using System.Collections.Generic;
using DotsAnimationToolkit.Authoring;
using UnityEngine;

namespace DotsAnimationToolkit.Editor
{
    // Fuses posed pieces into one triangle list so a shape set draws an assembly view as a single mesh.
    public static class ShapeSetFuseBuilder
    {
        public static bool TryFusePieces(IReadOnlyList<SheetAssemblyPosedPiece> pieces, Texture2DArray requiredArray,
            List<ShapeSetCorner> fusedCorners, out string refusal)
        {
            fusedCorners.Clear();
            if (pieces == null || pieces.Count == 0)
            {
                refusal = "Nothing to fuse: there are no pieces.";
                return false;
            }

            // Insertion sort keeps equal part indices in their given order (a stable sort).
            List<SheetAssemblyPosedPiece> orderedPieces = new List<SheetAssemblyPosedPiece>(pieces.Count);
            for (int pieceIndex = 0; pieceIndex < pieces.Count; pieceIndex++)
            {
                SheetAssemblyPosedPiece piece = pieces[pieceIndex];
                int insertAt = orderedPieces.Count;
                while (insertAt > 0 && orderedPieces[insertAt - 1].partIndex > piece.partIndex)
                {
                    insertAt--;
                }

                orderedPieces.Insert(insertAt, piece);
            }

            Texture2DArray expectedArray = requiredArray != null ? requiredArray : orderedPieces[0].array;
            for (int pieceIndex = 0; pieceIndex < orderedPieces.Count; pieceIndex++)
            {
                SheetAssemblyPosedPiece piece = orderedPieces[pieceIndex];
                if (piece.array == null || piece.array != expectedArray)
                {
                    string drawnFrom = piece.array != null ? piece.array.name : "no array";
                    string expectedName = expectedArray != null ? expectedArray.name : "no array";
                    refusal = "Part '" + piece.partName + "' draws from '" + drawnFrom + "', but this shape set uses '" + expectedName + "'.";
                    return false;
                }
            }

            for (int pieceIndex = 0; pieceIndex < orderedPieces.Count; pieceIndex++)
            {
                SheetAssemblyPosedPiece piece = orderedPieces[pieceIndex];
                Vector3 assemblyNormal = piece.AssemblyNormal;
                for (int cornerIndex = 0; cornerIndex < piece.triangles.Count; cornerIndex++)
                {
                    int pointIndex = piece.triangles[cornerIndex];
                    fusedCorners.Add(new ShapeSetCorner
                    {
                        position = piece.AssemblyPosition(pointIndex),
                        uv = piece.sliceUvs[pointIndex],
                        sliceIndex = piece.sliceIndex,
                        normal = assemblyNormal,
                        partId = piece.partIndex,
                    });
                }
            }

            if (fusedCorners.Count == 0)
            {
                refusal = "Nothing to fuse: the pieces have no triangles.";
                return false;
            }

            refusal = string.Empty;
            return true;
        }

        public static bool TryFuseAssemblyView(SheetAssemblyAsset assembly, int facingIndex, Texture2DArray requiredArray,
            List<ShapeSetCorner> fusedCorners, out Texture2DArray usedArray, out string refusal)
        {
            fusedCorners.Clear();
            usedArray = null;
            if (assembly == null)
            {
                refusal = "Nothing to fuse: there is no assembly.";
                return false;
            }

            if (facingIndex < 0 || facingIndex >= assembly.FacingCount)
            {
                refusal = "Nothing to fuse: facing " + facingIndex + " does not exist.";
                return false;
            }

            List<SheetAssemblyPosedPiece> pieces = new List<SheetAssemblyPosedPiece>();
            List<string> problems = new List<string>();
            SheetAssemblyPieceBuilder.BuildPosedPieces(assembly, facingIndex, pieces, problems);
            if (problems.Count > 0)
            {
                refusal = "Cannot fuse " + assembly.FacingName(facingIndex) + ": " + string.Join(" ", problems);
                return false;
            }

            if (!TryFusePieces(pieces, requiredArray, fusedCorners, out refusal))
            {
                return false;
            }

            usedArray = requiredArray != null ? requiredArray : pieces[0].array;
            return true;
        }

        public static bool TryFuseStandaloneCut(CutoutAsset cutout, string cutAddress, Texture2DArray requiredArray,
            List<ShapeSetCorner> fusedCorners, out Texture2DArray usedArray, out string refusal)
        {
            fusedCorners.Clear();
            usedArray = null;
            if (!CutoutCutLookupApi.TryResolve(cutout, cutAddress, out CutoutCutResolution resolution, out string failureReason))
            {
                refusal = failureReason;
                return false;
            }

            Vector2Int frameSize = resolution.frameSize;
            if (frameSize.x <= 0 || frameSize.y <= 0)
            {
                refusal = "Its cutout has no art.";
                return false;
            }

            SheetAssemblyPart part = new SheetAssemblyPart { name = cutAddress, cutout = cutout, cutAddress = cutAddress };
            // One unit is the slice height, so the cut keeps its aspect.
            SheetAssemblyPose pose = new SheetAssemblyPose { size = new Vector2((float)frameSize.x / frameSize.y, 1f) };
            SheetAssemblyPosedPiece piece = new SheetAssemblyPosedPiece();
            if (!SheetAssemblyPieceBuilder.TryBuildPiece(part, pose, false, piece, out string problem))
            {
                refusal = "Cannot fuse '" + cutAddress + "': " + problem;
                return false;
            }

            piece.partIndex = 0;
            if (!TryFusePieces(new List<SheetAssemblyPosedPiece> { piece }, requiredArray, fusedCorners, out refusal))
            {
                return false;
            }

            usedArray = piece.array;
            return true;
        }

        public static Bounds MeasureBounds(IReadOnlyList<ShapeSetCorner> corners)
        {
            if (corners == null || corners.Count == 0)
            {
                return default(Bounds);
            }

            Bounds bounds = new Bounds(corners[0].position, Vector3.zero);
            for (int cornerIndex = 1; cornerIndex < corners.Count; cornerIndex++)
            {
                bounds.Encapsulate(corners[cornerIndex].position);
            }

            return bounds;
        }
    }
}
