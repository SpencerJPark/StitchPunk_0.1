// Copyright (c) 2026 Spencer Park. All rights reserved.

using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace DotsAnimationToolkit.Editor
{
    // Bones over the Cutouts canvas. Click to add a joint, drag a joint to move it, drag a bone to swing it:
    // the swing is a try-out that bends the art live and is never saved.
    public sealed class CutoutBonesOverlay : VisualElement
    {
        private const float JointRadiusPoints = 6f;
        private const float JointPickRadiusPoints = 10f;
        private const float BonePickDistancePoints = 8f;
        private const float BoneWidthPoints = 3f;
        private const float DragThresholdPoints = 3f;

        private readonly List<float> boneTurnDegrees = new List<float>();
        private readonly List<Vector2> deformedPixels = new List<Vector2>();
        private readonly List<Vector2> posedJoints = new List<Vector2>();
        private readonly List<float> boneWorldTurnDegrees = new List<float>();
        private readonly List<int> triangles = new List<int>();

        private List<Vector2> joints;
        private IReadOnlyList<Vector2> outlinePixels;
        private IReadOnlyList<Vector2Int> innerEdges;
        private Texture frameTexture;
        private Rect frameSourceUvRect = new Rect(0f, 0f, 1f, 1f);
        private Vector2Int frameSize;

        private bool pressActive;
        private bool dragActive;
        private Vector2 pressPoint;
        private int pressedJointIndex = -1;
        private int pressedBoneIndex = -1;
        private float pressedBoneTurnAtPress;
        private float pressedPointerAngleAtPress;

        public event Action EditStarting;
        public event Action JointsChanged;
        public event Action PoseChanged;

        public Func<Vector2, Vector2> PixelToElement { get; set; }

        public Func<Vector2, Vector2> ElementToPixel { get; set; }

        public bool IsPosed
        {
            get
            {
                for (int boneIndex = 0; boneIndex < boneTurnDegrees.Count; boneIndex++)
                {
                    if (!Mathf.Approximately(boneTurnDegrees[boneIndex], 0f))
                    {
                        return true;
                    }
                }

                return false;
            }
        }

        public CutoutBonesOverlay()
        {
            pickingMode = PickingMode.Position;
            style.position = Position.Absolute;
            style.left = 0f;
            style.top = 0f;
            style.right = 0f;
            style.bottom = 0f;
            generateVisualContent += PaintContent;
            RegisterCallback<PointerDownEvent>(OnPointerDown);
            RegisterCallback<PointerMoveEvent>(OnPointerMove);
            RegisterCallback<PointerUpEvent>(OnPointerUp);
            RegisterCallback<PointerCaptureOutEvent>(captureOutEvent => EndPress());
        }

        public void SetCutout(List<Vector2> jointPixels, IReadOnlyList<Vector2> newOutlinePixels, IReadOnlyList<Vector2Int> newInnerEdges, Vector2Int newFrameSize)
        {
            joints = jointPixels;
            outlinePixels = newOutlinePixels;
            innerEdges = newInnerEdges;
            frameSize = newFrameSize;
            RestPose();
        }

        public void SetFrameTexture(Texture newFrameTexture, Rect newFrameSourceUvRect)
        {
            frameTexture = newFrameTexture;
            frameSourceUvRect = newFrameSourceUvRect;
            MarkDirtyRepaint();
        }

        public void RestPose()
        {
            boneTurnDegrees.Clear();
            MarkDirtyRepaint();
            PoseChanged?.Invoke();
        }

        public void SetBoneTurn(int boneIndex, float degrees)
        {
            while (boneTurnDegrees.Count <= boneIndex)
            {
                boneTurnDegrees.Add(0f);
            }

            boneTurnDegrees[boneIndex] = degrees;
            MarkDirtyRepaint();
            PoseChanged?.Invoke();
        }

        public void Refresh()
        {
            MarkDirtyRepaint();
        }

        private bool CanDraw => joints != null && outlinePixels != null && PixelToElement != null && ElementToPixel != null;

        private void OnPointerDown(PointerDownEvent pointerDownEvent)
        {
            // Middle and Alt drags pan the canvas underneath.
            if (!CanDraw || pointerDownEvent.button != 0 || pointerDownEvent.altKey)
            {
                return;
            }

            pressActive = true;
            dragActive = false;
            pressPoint = pointerDownEvent.localPosition;
            CutoutSkinMath.PoseJoints(joints, boneTurnDegrees, posedJoints, boneWorldTurnDegrees);
            pressedJointIndex = FindJointAt(pressPoint);
            pressedBoneIndex = pressedJointIndex >= 0 ? -1 : FindBoneAt(pressPoint);
            if (pressedBoneIndex >= 0)
            {
                pressedBoneTurnAtPress = pressedBoneIndex < boneTurnDegrees.Count ? boneTurnDegrees[pressedBoneIndex] : 0f;
                pressedPointerAngleAtPress = PointerAngleAbout(posedJoints[pressedBoneIndex], pressPoint);
            }

            this.CapturePointer(pointerDownEvent.pointerId);
            pointerDownEvent.StopPropagation();
        }

        private void OnPointerMove(PointerMoveEvent pointerMoveEvent)
        {
            if (!pressActive)
            {
                return;
            }

            Vector2 pointer = pointerMoveEvent.localPosition;
            if (!dragActive)
            {
                if ((pointer - pressPoint).magnitude < DragThresholdPoints)
                {
                    return;
                }

                dragActive = true;
                if (pressedJointIndex >= 0)
                {
                    // Joints are placed on the art at rest.
                    RestPose();
                    EditStarting?.Invoke();
                }
            }

            if (pressedJointIndex >= 0)
            {
                joints[pressedJointIndex] = ClampToFrame(ElementToPixel(pointer));
                JointsChanged?.Invoke();
                MarkDirtyRepaint();
            }
            else if (pressedBoneIndex >= 0)
            {
                float swing = PointerAngleAbout(posedJoints[pressedBoneIndex], pointer) - pressedPointerAngleAtPress;
                SetBoneTurn(pressedBoneIndex, pressedBoneTurnAtPress + Mathf.DeltaAngle(0f, swing));
            }

            pointerMoveEvent.StopPropagation();
        }

        private void OnPointerUp(PointerUpEvent pointerUpEvent)
        {
            if (!pressActive)
            {
                return;
            }

            bool wasClick = !dragActive && pressedJointIndex < 0 && pressedBoneIndex < 0;
            Vector2 releasePoint = pointerUpEvent.localPosition;
            this.ReleasePointer(pointerUpEvent.pointerId);
            EndPress();
            if (wasClick)
            {
                RestPose();
                EditStarting?.Invoke();
                joints.Add(ClampToFrame(ElementToPixel(releasePoint)));
                JointsChanged?.Invoke();
                MarkDirtyRepaint();
            }

            pointerUpEvent.StopPropagation();
        }

        private void EndPress()
        {
            pressActive = false;
            dragActive = false;
            pressedJointIndex = -1;
            pressedBoneIndex = -1;
        }

        private Vector2 ClampToFrame(Vector2 pixel)
        {
            return new Vector2(Mathf.Clamp(pixel.x, 0f, frameSize.x), Mathf.Clamp(pixel.y, 0f, frameSize.y));
        }

        // Screen angle, turned so it grows the same way the art's own (y up) angle does.
        private float PointerAngleAbout(Vector2 jointPixel, Vector2 pointerElement)
        {
            Vector2 offset = ElementToPixel(pointerElement) - jointPixel;
            return Mathf.Atan2(offset.y, offset.x) * Mathf.Rad2Deg;
        }

        private int FindJointAt(Vector2 elementPoint)
        {
            for (int jointIndex = posedJoints.Count - 1; jointIndex >= 0; jointIndex--)
            {
                if ((PixelToElement(posedJoints[jointIndex]) - elementPoint).magnitude <= JointPickRadiusPoints)
                {
                    return jointIndex;
                }
            }

            return -1;
        }

        private int FindBoneAt(Vector2 elementPoint)
        {
            for (int boneIndex = posedJoints.Count - 2; boneIndex >= 0; boneIndex--)
            {
                Vector2 start = PixelToElement(posedJoints[boneIndex]);
                Vector2 boneVector = PixelToElement(posedJoints[boneIndex + 1]) - start;
                float along = Mathf.Clamp01(Vector2.Dot(elementPoint - start, boneVector) / Mathf.Max(boneVector.sqrMagnitude, 0.0001f));
                if ((elementPoint - (start + boneVector * along)).magnitude <= BonePickDistancePoints)
                {
                    return boneIndex;
                }
            }

            return -1;
        }

        private void PaintContent(MeshGenerationContext context)
        {
            if (!CanDraw || joints.Count == 0)
            {
                return;
            }

            CutoutSkinMath.PoseJoints(joints, boneTurnDegrees, posedJoints, boneWorldTurnDegrees);
            if (joints.Count >= 2 && IsPosed)
            {
                PaintBentArt(context);
            }

            Painter2D painter = context.painter2D;
            painter.lineWidth = BoneWidthPoints;
            painter.lineCap = LineCap.Round;
            painter.strokeColor = ToolkitPalette.RigEdit;
            for (int boneIndex = 0; boneIndex < posedJoints.Count - 1; boneIndex++)
            {
                painter.BeginPath();
                painter.MoveTo(PixelToElement(posedJoints[boneIndex]));
                painter.LineTo(PixelToElement(posedJoints[boneIndex + 1]));
                painter.Stroke();
            }

            for (int jointIndex = 0; jointIndex < posedJoints.Count; jointIndex++)
            {
                painter.fillColor = jointIndex == 0 ? ToolkitPalette.MarkerRoot : ToolkitPalette.RigEdit;
                painter.BeginPath();
                painter.Arc(PixelToElement(posedJoints[jointIndex]), JointRadiusPoints, 0f, 360f);
                painter.Fill();
            }
        }

        private void PaintBentArt(MeshGenerationContext context)
        {
            if (frameTexture == null || outlinePixels.Count < 3 || frameSize.x <= 0 || frameSize.y <= 0
                || !PolygonTriangulator.TryTriangulateWithEdges(outlinePixels, innerEdges, triangles, new List<int>()))
            {
                return;
            }

            CutoutSkinMath.Deform(outlinePixels, joints, boneTurnDegrees, deformedPixels);
            MeshWriteData bentMesh = context.Allocate(outlinePixels.Count, triangles.Count, frameTexture);
            Rect uvRegion = bentMesh.uvRegion;
            Vector2[] elementPoints = new Vector2[outlinePixels.Count];
            for (int pointIndex = 0; pointIndex < outlinePixels.Count; pointIndex++)
            {
                elementPoints[pointIndex] = PixelToElement(deformedPixels[pointIndex]);
                Vector2 frameUv = new Vector2(outlinePixels[pointIndex].x / frameSize.x, outlinePixels[pointIndex].y / frameSize.y);
                Vector2 textureUv = frameSourceUvRect.min + Vector2.Scale(frameUv, frameSourceUvRect.size);
                bentMesh.SetNextVertex(new Vertex
                {
                    position = new Vector3(elementPoints[pointIndex].x, elementPoints[pointIndex].y, Vertex.nearZ),
                    tint = Color.white,
                    uv = uvRegion.min + Vector2.Scale(textureUv, uvRegion.size),
                });
            }

            for (int triangleStart = 0; triangleStart + 2 < triangles.Count; triangleStart += 3)
            {
                Vector2 first = elementPoints[triangles[triangleStart]];
                Vector2 second = elementPoints[triangles[triangleStart + 1]];
                Vector2 third = elementPoints[triangles[triangleStart + 2]];
                // The panel draws clockwise triangles only (y runs down the screen).
                bool isClockwise = (second.x - first.x) * (third.y - first.y) - (second.y - first.y) * (third.x - first.x) > 0f;
                bentMesh.SetNextIndex((ushort)triangles[triangleStart]);
                bentMesh.SetNextIndex((ushort)triangles[triangleStart + (isClockwise ? 1 : 2)]);
                bentMesh.SetNextIndex((ushort)triangles[triangleStart + (isClockwise ? 2 : 1)]);
            }
        }
    }
}
