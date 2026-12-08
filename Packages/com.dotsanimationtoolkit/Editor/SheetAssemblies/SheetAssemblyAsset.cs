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

        [Tooltip("Which of the character's colours tints this part. 0 is none; the host names the rest.")]
        public int colourChannel;

        [Tooltip("A character may have none of this part (no mustache).")]
        public bool canBeEmpty;

        public SheetAssemblyLookSource lookSource;

        [Tooltip("The look shown while posing. Not saved into the built character.")]
        public int previewLook;

        [Tooltip("The state (blink step, mouth shape) shown while posing. In the game a clip picks it.")]
        public int previewState;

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
        public const int FacingCount = 6;
        public const float DepthStep = 0.001f;

        public static readonly string[] FacingNames =
        {
            "Front", "Left side", "Back left", "Back", "Back right", "Right side",
        };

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
            SheetAssemblyFacing[] unposedFacings = new SheetAssemblyFacing[FacingCount];
            for (int facingIndex = 0; facingIndex < FacingCount; facingIndex++)
            {
                unposedFacings[facingIndex].viewIndex = -1;
            }

            return unposedFacings;
        }

        // The facing across the left-right axis: left side <-> right side, back left <-> back right.
        public static int OppositeSideFacing(int facingIndex)
        {
            return (FacingCount - facingIndex) % FacingCount;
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
            parts.Add(new SheetAssemblyPart { name = partName, flipbook = flipbook });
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
            SheetAssemblyView createdView = new SheetAssemblyView { name = FacingNames[facingIndex] };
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
            }

            for (int facingIndex = 0; facingIndex < FacingCount; facingIndex++)
            {
                if (ViewForFacing(facingIndex) == null)
                {
                    return FacingNames[facingIndex] + " is not posed yet.";
                }
            }

            return null;
        }
    }
}
