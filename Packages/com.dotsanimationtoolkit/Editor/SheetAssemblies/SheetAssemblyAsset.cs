// Copyright (c) 2026 Spencer Park. All rights reserved.

using System;
using System.Collections.Generic;
using DotsAnimationToolkit.Authoring;
using UnityEngine;

namespace DotsAnimationToolkit.Editor
{
    public enum SheetAssemblyLookSource
    {
        RandomPerCharacter = 0,
        SetByGame = 1,
    }

    // One quad of the character part, drawing a layer of a flipbook.
    [Serializable]
    public sealed class SheetAssemblyPart
    {
        public string name;

        public FlipbookAsset flipbook;

        [Tooltip("The cutout whose outline trims this part, so empty corners are not drawn. None draws the whole square.")]
        public CutoutAsset cutout;

        [Tooltip("A named cut of the cutout, as slice/cut (Cuts mode). Empty uses the cutout's union outline, or the whole square.")]
        public string cutAddress = string.Empty;

        public bool UsesCut => cutout != null && !string.IsNullOrEmpty(cutAddress);

        // The cutout's outline as points inside the part's unit square (0..1, v up), with triangles. False draws the whole square.
        public bool TryBuildTrimmedShape(List<Vector2> unitSquarePoints, List<int> triangles)
        {
            unitSquarePoints.Clear();
            triangles.Clear();
            if (cutout == null || cutout.outlinePixels == null || cutout.outlinePixels.Count < CutoutAsset.MinimumVertexCount)
            {
                return false;
            }

            // A piece of an atlas, or a turned piece, does not map onto a whole layer of the sheet.
            Vector2Int frameSize = cutout.FrameSize;
            RectInt sourceRect = cutout.ResolveSourceRectPixels();
            bool coversWholeFrame = sourceRect.xMin == 0 && sourceRect.yMin == 0 && sourceRect.width == frameSize.x && sourceRect.height == frameSize.y;
            if (frameSize.x <= 0 || frameSize.y <= 0 || !coversWholeFrame || cutout.IsSheetFlipbook || !Mathf.Approximately(cutout.rotationDegrees, 0f))
            {
                return false;
            }

            if (!PolygonTriangulator.TryTriangulateWithEdges(cutout.outlinePixels, cutout.innerEdges, triangles, new List<int>()))
            {
                triangles.Clear();
                return false;
            }

            for (int pointIndex = 0; pointIndex < cutout.outlinePixels.Count; pointIndex++)
            {
                Vector2 pixel = cutout.outlinePixels[pointIndex];
                unitSquarePoints.Add(new Vector2(Mathf.Clamp01(pixel.x / frameSize.x), Mathf.Clamp01(pixel.y / frameSize.y)));
            }

            return true;
        }

        [Tooltip("Which of the character's colours tints this part. 0 is none; the host names the rest.")]
        public int colourChannel;

        [Tooltip("A character may have none of this part (no mustache).")]
        public bool canBeEmpty;

        public SheetAssemblyLookSource lookSource;

        [Tooltip("The look shown while posing. Not saved into the built character.")]
        public int previewLook;

        [Tooltip("The state (blink step, mouth shape) shown while posing. In the game a clip picks it.")]
        public int previewState;

        [Tooltip("The state the part shows in the game while no clip picks another (eyes open, mouth shut).")]
        public int restState;

        [Tooltip("Name of the rig target whose clip track picks this part's state (Eyes, Mouth). Empty for a part no clip animates.")]
        public string animatedByTargetName = string.Empty;

        // The flipbook layer the preview shows for a drawing, at the part's preview look and state.
        public int PreviewLayerFor(int drawing)
        {
            int drawingCount = Mathf.Max(1, flipbook.drawingsPerLook);
            int state = Mathf.Clamp(previewState, 0, Mathf.Max(1, flipbook.statesPerLook) - 1);
            return previewLook * flipbook.LayersPerLook + state * drawingCount + drawing;
        }

        [Tooltip("Drawn flat: no shading and no shadow falls on it (eyes).")]
        public bool unshaded;

        [Tooltip("This part throws no shadow.")]
        public bool castsNoShadow;
    }

    [Serializable]
    public sealed class SheetAssemblyPose
    {
        public Vector2 centre;
        public Vector2 size = Vector2.one;

        [Tooltip("Lower is nearer the viewer.")]
        public float depth;

        public bool flipped;

        [Tooltip("Anticlockwise, about the quad's centre.")]
        public float rotationDegrees;

        [Tooltip("Which drawing of the look this view shows.")]
        public int drawing;

        [Tooltip("Real distance toward the viewer, in posed units, on top of the draw-order depth. 0 on a flat 2D pose.")]
        public float forward;

        [Tooltip("Tilt about the piece's x axis, applied after the roll.")]
        public float pitchDegrees;

        [Tooltip("Turn about the piece's y axis, applied after the roll and the pitch.")]
        public float yawDegrees;

        public bool HasThreeDimensionalPose => forward != 0f || pitchDegrees != 0f || yawDegrees != 0f;

        // Piece space -> assembly space. Piece space: x right, y up, the piece in the z = 0 plane facing -z (toward the
        // front camera), its pivot at the origin, one unit = the whole slice. Assembly space: posed units, y up, -z toward
        // the viewer, so draw-order depth (lower = nearer) and forward (higher = nearer) share the z axis.
        // Unity's Euler order is z, then x, then y: roll, then pitch, then yaw. A mirrored facing mirrors the result in x.
        public Matrix4x4 PieceToAssemblyMatrix(bool mirroredFacing)
        {
            Vector3 position = new Vector3(centre.x, centre.y, depth - forward);
            Quaternion rotation = Quaternion.Euler(pitchDegrees, yawDegrees, rotationDegrees);
            Vector3 scale = new Vector3(flipped ? -size.x : size.x, size.y, 1f);
            Matrix4x4 pieceToAssembly = Matrix4x4.TRS(position, rotation, scale);
            return mirroredFacing ? Matrix4x4.Scale(new Vector3(-1f, 1f, 1f)) * pieceToAssembly : pieceToAssembly;
        }

        public SheetAssemblyPose Clone()
        {
            return (SheetAssemblyPose)MemberwiseClone();
        }
    }

    [Serializable]
    public sealed class SheetAssemblyView
    {
        public string name;

        // One pose a part, in part order.
        public List<SheetAssemblyPose> poses = new List<SheetAssemblyPose>();
    }

    [Serializable]
    public struct SheetAssemblyFacing
    {
        [Tooltip("Index into views; -1 when this facing is not posed yet.")]
        public int viewIndex;

        [Tooltip("The view is drawn mirrored left to right for this facing.")]
        public bool mirrored;
    }

    // A character part object (a head) as parts over flipbooks, posed once a drawn view.
    [CreateAssetMenu(fileName = "NewSheetAssembly", menuName = "DOTS Animation Toolkit/Sheet Assembly", order = 44)]
    public sealed class SheetAssemblyAsset : ScriptableObject
    {
        public const int DefaultFacingCount = 6;
        public const float DepthStep = 0.001f;

        // How many facings an assembly may have. Each count is a named set, not an even ring: six leans to the back.
        public static readonly int[] SupportedFacingCounts = { 1, 2, 4, 6, 8 };

        public int FacingCount => facings.Length;

        public static string[] FacingNamesFor(int facingCount)
        {
            switch (facingCount)
            {
                case 1: return new[] { "Front" };
                case 2: return new[] { "Front", "Back" };
                case 4: return new[] { "Front", "Left side", "Back", "Right side" };
                case 8:
                    return new[] { "Front", "Front left", "Left side", "Back left", "Back", "Back right", "Right side", "Front right" };
                default: return new[] { "Front", "Left side", "Back left", "Back", "Back right", "Right side" };
            }
        }

        // Where each facing sits on the picker ring, in clock degrees from the top. Front is at the bottom, toward the camera.
        public static float[] FacingClockDegreesFor(int facingCount)
        {
            switch (facingCount)
            {
                case 1: return new[] { 180f };
                case 2: return new[] { 180f, 0f };
                case 4: return new[] { 180f, 270f, 0f, 90f };
                case 8: return new[] { 180f, 225f, 270f, 315f, 0f, 45f, 90f, 135f };
                default: return new[] { 180f, 270f, 315f, 0f, 45f, 90f };
            }
        }

        public string FacingName(int facingIndex)
        {
            string[] facingNames = FacingNamesFor(FacingCount);
            return facingIndex >= 0 && facingIndex < facingNames.Length ? facingNames[facingIndex] : "Facing " + facingIndex;
        }

        private static int IndexOfClockDegrees(float[] clockDegrees, float wantedDegrees)
        {
            for (int facingIndex = 0; facingIndex < clockDegrees.Length; facingIndex++)
            {
                if (Mathf.Approximately(clockDegrees[facingIndex], wantedDegrees))
                {
                    return facingIndex;
                }
            }

            return -1;
        }

        // How many posed facings have no place in a set of newFacingCount.
        public int CountPosedFacingsLostBy(int newFacingCount)
        {
            float[] currentDegrees = FacingClockDegreesFor(FacingCount);
            float[] newDegrees = FacingClockDegreesFor(newFacingCount);
            int lostCount = 0;
            for (int facingIndex = 0; facingIndex < FacingCount; facingIndex++)
            {
                if (ViewForFacing(facingIndex) != null && IndexOfClockDegrees(newDegrees, currentDegrees[facingIndex]) < 0)
                {
                    lostCount++;
                }
            }

            return lostCount;
        }

        // A facing keeps its pose when the new set has the same direction. Views nothing points at any more are dropped.
        public void SetFacingCount(int newFacingCount)
        {
            if (newFacingCount == FacingCount || Array.IndexOf(SupportedFacingCounts, newFacingCount) < 0)
            {
                return;
            }

            float[] currentDegrees = FacingClockDegreesFor(FacingCount);
            float[] newDegrees = FacingClockDegreesFor(newFacingCount);
            SheetAssemblyFacing[] newFacings = new SheetAssemblyFacing[newFacingCount];
            for (int newFacingIndex = 0; newFacingIndex < newFacingCount; newFacingIndex++)
            {
                int currentFacingIndex = IndexOfClockDegrees(currentDegrees, newDegrees[newFacingIndex]);
                newFacings[newFacingIndex] = currentFacingIndex >= 0 && ViewForFacing(currentFacingIndex) != null
                    ? facings[currentFacingIndex]
                    : new SheetAssemblyFacing { viewIndex = -1 };
            }

            // A mirror whose source view lost its owner would have nothing to follow: it takes the view over, mirrored poses and all.
            List<SheetAssemblyView> keptViews = new List<SheetAssemblyView>();
            int[] keptIndexByOldIndex = new int[views.Count];
            for (int viewIndex = 0; viewIndex < views.Count; viewIndex++)
            {
                keptIndexByOldIndex[viewIndex] = -1;
            }

            for (int newFacingIndex = 0; newFacingIndex < newFacingCount; newFacingIndex++)
            {
                int oldViewIndex = newFacings[newFacingIndex].viewIndex;
                if (oldViewIndex < 0)
                {
                    continue;
                }

                if (keptIndexByOldIndex[oldViewIndex] < 0)
                {
                    keptIndexByOldIndex[oldViewIndex] = keptViews.Count;
                    keptViews.Add(views[oldViewIndex]);
                }

                newFacings[newFacingIndex].viewIndex = keptIndexByOldIndex[oldViewIndex];
            }

            views = keptViews;
            facings = newFacings;
            for (int viewIndex = 0; viewIndex < views.Count; viewIndex++)
            {
                bool hasOwner = false;
                int firstUser = -1;
                for (int facingIndex = 0; facingIndex < facings.Length; facingIndex++)
                {
                    if (facings[facingIndex].viewIndex != viewIndex)
                    {
                        continue;
                    }

                    firstUser = firstUser < 0 ? facingIndex : firstUser;
                    hasOwner |= !facings[facingIndex].mirrored;
                }

                if (!hasOwner && firstUser >= 0)
                {
                    MirrorViewInPlace(views[viewIndex]);
                    views[viewIndex].name = FacingName(firstUser);
                    for (int facingIndex = 0; facingIndex < facings.Length; facingIndex++)
                    {
                        if (facings[facingIndex].viewIndex == viewIndex)
                        {
                            facings[facingIndex].mirrored = !facings[facingIndex].mirrored;
                        }
                    }
                }
            }
        }

        public static void MirrorViewInPlace(SheetAssemblyView view)
        {
            for (int poseIndex = 0; poseIndex < view.poses.Count; poseIndex++)
            {
                SheetAssemblyPose pose = view.poses[poseIndex];
                pose.centre.x = -pose.centre.x;
                pose.flipped = !pose.flipped;
                pose.rotationDegrees = -pose.rotationDegrees;
            }
        }

        public List<SheetAssemblyPart> parts = new List<SheetAssemblyPart>();
        public List<SheetAssemblyView> views = new List<SheetAssemblyView>();
        public SheetAssemblyFacing[] facings = NewUnposedFacings();

        [Tooltip("The host's preview choices, by option order. Not saved into the built character.")]
        public List<int> previewOptionValues = new List<int>();

        public int PreviewOptionValue(int optionIndex)
        {
            return optionIndex >= 0 && optionIndex < previewOptionValues.Count ? previewOptionValues[optionIndex] : 0;
        }

        public void SetPreviewOptionValue(int optionIndex, int value)
        {
            while (previewOptionValues.Count <= optionIndex)
            {
                previewOptionValues.Add(0);
            }

            previewOptionValues[optionIndex] = value;
        }

        private static SheetAssemblyFacing[] NewUnposedFacings()
        {
            SheetAssemblyFacing[] unposedFacings = new SheetAssemblyFacing[DefaultFacingCount];
            for (int facingIndex = 0; facingIndex < DefaultFacingCount; facingIndex++)
            {
                unposedFacings[facingIndex].viewIndex = -1;
            }

            return unposedFacings;
        }

        // The facing across the left-right axis: left side <-> right side, back left <-> back right.
        public int OppositeSideFacing(int facingIndex)
        {
            float[] clockDegrees = FacingClockDegreesFor(FacingCount);
            int oppositeFacing = IndexOfClockDegrees(clockDegrees, (360f - clockDegrees[facingIndex]) % 360f);
            return oppositeFacing >= 0 ? oppositeFacing : facingIndex;
        }

        public SheetAssemblyView ViewForFacing(int facingIndex)
        {
            int viewIndex = facings[facingIndex].viewIndex;
            return viewIndex >= 0 && viewIndex < views.Count ? views[viewIndex] : null;
        }

        // A facing owns its view when it is the unmirrored user of it; only an owner is posed directly.
        public bool FacingOwnsItsView(int facingIndex)
        {
            return ViewForFacing(facingIndex) != null && !facings[facingIndex].mirrored;
        }

        public void AddPart(FlipbookAsset flipbook, string partName)
        {
            AddPart(flipbook, partName, null);
        }

        public void AddPart(FlipbookAsset flipbook, string partName, CutoutAsset cutout)
        {
            parts.Add(new SheetAssemblyPart { name = partName, flipbook = flipbook, cutout = cutout });
            for (int viewIndex = 0; viewIndex < views.Count; viewIndex++)
            {
                float nearestDepth = 0f;
                for (int poseIndex = 0; poseIndex < views[viewIndex].poses.Count; poseIndex++)
                {
                    nearestDepth = Mathf.Min(nearestDepth, views[viewIndex].poses[poseIndex].depth);
                }

                views[viewIndex].poses.Add(new SheetAssemblyPose { depth = nearestDepth - DepthStep });
            }
        }

        public void RemovePartAt(int partIndex)
        {
            parts.RemoveAt(partIndex);
            for (int viewIndex = 0; viewIndex < views.Count; viewIndex++)
            {
                views[viewIndex].poses.RemoveAt(partIndex);
            }
        }

        // Gives the facing a view of its own: a copy of sourceView's poses, or fresh poses when sourceView is null.
        public SheetAssemblyView CreateViewForFacing(int facingIndex, SheetAssemblyView sourceView, bool mirrorTheCopy)
        {
            SheetAssemblyView createdView = new SheetAssemblyView { name = FacingName(facingIndex) };
            for (int partIndex = 0; partIndex < parts.Count; partIndex++)
            {
                SheetAssemblyPose pose = sourceView != null
                    ? sourceView.poses[partIndex].Clone()
                    : new SheetAssemblyPose { depth = -partIndex * DepthStep };
                if (mirrorTheCopy)
                {
                    pose.centre.x = -pose.centre.x;
                    pose.flipped = !pose.flipped;
                    pose.rotationDegrees = -pose.rotationDegrees;
                }

                createdView.poses.Add(pose);
            }

            views.Add(createdView);
            facings[facingIndex] = new SheetAssemblyFacing { viewIndex = views.Count - 1, mirrored = false };
            return createdView;
        }

        public void SetFacingToMirrorOf(int facingIndex, int sourceFacingIndex)
        {
            facings[facingIndex] = new SheetAssemblyFacing
            {
                viewIndex = facings[sourceFacingIndex].viewIndex,
                mirrored = !facings[sourceFacingIndex].mirrored,
            };
        }

        // Null when the assembly can be built; otherwise the first thing to fix, in words for the footer.
        public string FindFirstProblem()
        {
            if (parts.Count == 0)
            {
                return "Add a part first.";
            }

            for (int partIndex = 0; partIndex < parts.Count; partIndex++)
            {
                if (parts[partIndex].flipbook == null || parts[partIndex].flipbook.texture == null)
                {
                    return "Part '" + parts[partIndex].name + "' has no sheet.";
                }

                // A cut that no longer resolves is named here, never drawn as slice 0.
                SheetAssemblyPart part = parts[partIndex];
                if (!string.IsNullOrEmpty(part.cutAddress))
                {
                    if (part.cutout == null)
                    {
                        return "Part '" + part.name + "' uses cut '" + part.cutAddress + "' but its cutout is missing.";
                    }

                    if (!CutoutCutLookupApi.TryResolve(part.cutout, part.cutAddress, out CutoutCutResolution _, out string failureReason))
                    {
                        return "Part '" + part.name + "': " + failureReason;
                    }
                }
            }

            for (int facingIndex = 0; facingIndex < FacingCount; facingIndex++)
            {
                if (ViewForFacing(facingIndex) == null)
                {
                    return FacingName(facingIndex) + " is not posed yet.";
                }
            }

            return null;
        }
    }
}
