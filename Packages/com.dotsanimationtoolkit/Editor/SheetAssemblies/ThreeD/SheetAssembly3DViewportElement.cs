// Copyright (c) 2026 Spencer Park. All rights reserved.

using System;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace DotsAnimationToolkit.Editor
{
    // The Assemblies tab's 3D mode: the view's pieces in an orbit viewport, picked by clicking, posed with move and
    // rotate handles. Lives inside SheetAssemblyCanvasElement, which disposes it.
    public sealed class SheetAssembly3DViewportElement : VisualElement, IDisposable
    {
        private enum DragKind
        {
            None,
            CameraGesture,
            PendingClick,
            Handle
        }

        private const float ClickTravelThresholdPixels = 3f;
        private const float ToolStripClearance = 44f;
        private const float HandleLengthPerCameraDistance = 0.18f;

        public event Action<int> PartSelected;
        public event Action AssemblyEdited;
        public event Action<GizmoMode> GizmoModeChanged;

        private readonly Image viewportImage;
        private readonly VisualElement problemsRow;
        private readonly Label problemsLabel;
        private readonly SheetAssemblyPieceRenderer renderer = new SheetAssemblyPieceRenderer();
        private readonly PreviewOrbitCameraRig cameraRig = new PreviewOrbitCameraRig();
        private readonly PreviewCameraNavigation cameraNavigation = new PreviewCameraNavigation();
        private readonly SheetAssembly3DSceneFurniture furniture = new SheetAssembly3DSceneFurniture();
        private readonly PreviewTransformGizmo gizmo = new PreviewTransformGizmo();
        private readonly SheetAssembly3DPoseDrag poseDrag = new SheetAssembly3DPoseDrag();

        private SheetAssemblyAsset assembly;
        private int facingIndex;
        private int selectedPartIndex = -1;
        private GizmoMode gizmoMode = GizmoMode.Move;
        private bool needsRebuild;
        private bool needsRender;
        private bool needsFrame;
        private bool disposed;
        private bool tickSubscribed;
        private double lastTickTime;

        private DragKind dragKind;
        private bool undoRecorded;
        private Vector2 pressPoint;

        public SheetAssembly3DViewportElement()
        {
            AddToClassList("sheet-assembly-canvas__layer");
            pickingMode = PickingMode.Ignore;

            viewportImage = new Image();
            viewportImage.AddToClassList("sheet-assembly-canvas__layer");
            viewportImage.pickingMode = PickingMode.Position;
            viewportImage.focusable = true;
            viewportImage.scaleMode = ScaleMode.StretchToFill;
            Add(viewportImage);

            problemsRow = ToolkitChrome.MakeStatusRow(out problemsLabel, out VisualElement problemsActions, false);
            problemsRow.style.position = Position.Absolute;
            problemsRow.style.left = ToolStripClearance;
            problemsRow.style.right = 8f;
            problemsRow.style.top = 40f;
            problemsRow.style.display = DisplayStyle.None;
            problemsRow.pickingMode = PickingMode.Ignore;
            problemsActions.pickingMode = PickingMode.Ignore;
            problemsLabel.pickingMode = PickingMode.Ignore;
            problemsLabel.style.whiteSpace = WhiteSpace.Normal;
            Add(problemsRow);

            cameraNavigation.Rig = cameraRig;
            cameraNavigation.CameraChanged += MarkNeedsRender;

            viewportImage.RegisterCallback<PointerDownEvent>(OnPointerDown);
            viewportImage.RegisterCallback<PointerMoveEvent>(OnPointerMove);
            viewportImage.RegisterCallback<PointerUpEvent>(OnPointerUp);
            viewportImage.RegisterCallback<PointerCaptureOutEvent>(OnPointerCaptureOut);
            viewportImage.RegisterCallback<WheelEvent>(cameraNavigation.HandleWheel);
            viewportImage.RegisterCallback<KeyDownEvent>(OnKeyDown);
            viewportImage.RegisterCallback<KeyUpEvent>(cameraNavigation.HandleKeyUp);

            RegisterCallback<AttachToPanelEvent>(OnAttachToPanel);
            RegisterCallback<DetachFromPanelEvent>(OnDetachFromPanel);
        }

        public void SetAssembly(SheetAssemblyAsset newAssembly)
        {
            assembly = newAssembly;
            selectedPartIndex = -1;
            poseDrag.End();
            needsRebuild = true;
            needsFrame = true;
        }

        public void SetFacing(int newFacingIndex)
        {
            facingIndex = newFacingIndex;
            needsRebuild = true;
        }

        public void SetSelectedPart(int partIndex)
        {
            selectedPartIndex = partIndex;
            needsRender = true;
        }

        public void SetGizmoMode(GizmoMode newGizmoMode)
        {
            if (gizmoMode == newGizmoMode)
            {
                return;
            }
            gizmoMode = newGizmoMode;
            needsRender = true;
            GizmoModeChanged?.Invoke(newGizmoMode);
        }

        public void Refresh()
        {
            needsRebuild = true;
        }

        public void FrameAll()
        {
            if (needsRebuild)
            {
                RebuildPieces();
            }
            Bounds bounds = renderer.MeasureAssemblyBounds();
            float radius = Mathf.Max(bounds.extents.magnitude, 0.25f);
            float distance = radius / Mathf.Tan(22.5f * Mathf.Deg2Rad) * 1.2f;
            // Not cameraRig.Frame: it lifts the focus to chest height for a standing rig, and these pieces sit on the ground plane.
            cameraRig.RestorePose(new PreviewCameraPose
            {
                yawDegrees = -25f,
                pitchDegrees = 15f,
                distance = distance,
                focus = bounds.center
            });
            needsFrame = false;
            needsRender = true;
        }

        public void Dispose()
        {
            if (disposed)
            {
                return;
            }
            // First, or the next tick re-creates a render utility nobody owns.
            UnsubscribeTick();
            disposed = true;
            poseDrag.End();
            gizmo.Dispose();
            furniture.Dispose();
            renderer.Dispose();
            viewportImage.image = null;
        }

        private void MarkNeedsRender()
        {
            needsRender = true;
        }

        private void OnAttachToPanel(AttachToPanelEvent attachEvent)
        {
            if (disposed || tickSubscribed)
            {
                return;
            }
            tickSubscribed = true;
            lastTickTime = EditorApplication.timeSinceStartup;
            EditorApplication.update += Tick;
        }

        private void OnDetachFromPanel(DetachFromPanelEvent detachEvent)
        {
            UnsubscribeTick();
        }

        private void UnsubscribeTick()
        {
            if (!tickSubscribed)
            {
                return;
            }
            tickSubscribed = false;
            EditorApplication.update -= Tick;
        }

        private void Tick()
        {
            Rect rect = viewportImage.contentRect;
            if (disposed || resolvedStyle.display == DisplayStyle.None
                || float.IsNaN(rect.width) || float.IsNaN(rect.height) || rect.width < 1f || rect.height < 1f)
            {
                return;
            }

            double now = EditorApplication.timeSinceStartup;
            float deltaSeconds = (float)(now - lastTickTime);
            lastTickTime = now;
            cameraNavigation.StepFly(deltaSeconds);
            if (cameraNavigation.IsFlying)
            {
                needsRender = true;
            }

            if (needsRebuild)
            {
                RebuildPieces();
                needsRender = true;
                if (needsFrame)
                {
                    FrameAll();
                }
            }

            if (needsRender)
            {
                RenderViewport(rect);
                needsRender = false;
            }
        }

        private void RebuildPieces()
        {
            renderer.Rebuild(assembly, facingIndex);
            furniture.PlaceReferenceBeside(renderer.MeasureAssemblyBounds());
            UpdateProblemsLabel();
            needsRebuild = false;
            needsRender = true;
        }

        private void UpdateProblemsLabel()
        {
            if (renderer.Problems.Count == 0)
            {
                problemsRow.style.display = DisplayStyle.None;
                return;
            }
            string extra = renderer.Problems.Count > 1 ? " (+" + (renderer.Problems.Count - 1) + " more)" : string.Empty;
            ToolkitChrome.SetStatus(problemsLabel, renderer.Problems[0] + extra, ToolkitStatusTone.Error);
            problemsRow.style.display = DisplayStyle.Flex;
        }

        private void RenderViewport(Rect rect)
        {
            furniture.EnsureBuilt();
            gizmo.DrawOverScene();
            renderer.AddSceneObject(furniture.GridObject);
            renderer.AddSceneObject(furniture.ReferenceObject);
            renderer.AddSceneObject(gizmo.GizmoObject);

            PlaceCamera(rect);

            SheetAssemblyPose selectedPose = GetEditableSelectedPose();
            if (selectedPose != null)
            {
                Vector3 pivot = SheetAssembly3DMath.PivotInAssemblySpace(selectedPose, false);
                gizmo.Rebuild(gizmoMode, pivot, HandleLengthAt(pivot), poseDrag.ActiveHandle);
            }
            else
            {
                gizmo.Hide();
            }

            viewportImage.image = renderer.Render(rect);
            viewportImage.MarkDirtyRepaint();
        }

        private Camera PlaceCamera(Rect rect)
        {
            Camera camera = renderer.Camera;
            cameraRig.ApplyTo(camera);
            camera.orthographic = false;
            camera.fieldOfView = 45f;
            camera.nearClipPlane = 0.01f;
            camera.farClipPlane = 200f;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.aspect = rect.width / rect.height;
            return camera;
        }

        private Ray RayAt(Vector2 localPoint)
        {
            Rect rect = viewportImage.contentRect;
            Camera camera = PlaceCamera(rect);
            return camera.ViewportPointToRay(new Vector3(localPoint.x / rect.width, 1f - localPoint.y / rect.height, 0f));
        }

        private float HandleLengthAt(Vector3 pivot)
        {
            return Vector3.Distance(cameraRig.CameraPosition, pivot) * HandleLengthPerCameraDistance;
        }

        private bool CanEdit()
        {
            return assembly != null
                && facingIndex >= 0
                && facingIndex < assembly.facings.Length
                && assembly.FacingOwnsItsView(facingIndex);
        }

        private SheetAssemblyPose GetEditableSelectedPose()
        {
            if (!CanEdit() || selectedPartIndex < 0)
            {
                return null;
            }
            SheetAssemblyView view = assembly.ViewForFacing(facingIndex);
            if (view == null || view.poses == null || selectedPartIndex >= view.poses.Count)
            {
                return null;
            }
            return view.poses[selectedPartIndex];
        }

        private void SelectPart(int partIndex)
        {
            selectedPartIndex = partIndex;
            needsRender = true;
            PartSelected?.Invoke(partIndex);
        }

        private void OnPointerDown(PointerDownEvent pointerEvent)
        {
            viewportImage.Focus();
            if (pointerEvent.button == 0 && pointerEvent.clickCount >= 2)
            {
                FrameAll();
                pointerEvent.StopPropagation();
                return;
            }

            Vector2 localPoint = pointerEvent.localPosition;
            if (pointerEvent.button == 1 || pointerEvent.button == 2)
            {
                if (cameraNavigation.TryBeginExclusiveGesture(pointerEvent))
                {
                    viewportImage.CapturePointer(pointerEvent.pointerId);
                    dragKind = DragKind.CameraGesture;
                    pointerEvent.StopPropagation();
                }
                return;
            }
            if (pointerEvent.button != 0)
            {
                return;
            }

            SheetAssemblyPose selectedPose = GetEditableSelectedPose();
            if (selectedPose != null)
            {
                Vector3 pivot = SheetAssembly3DMath.PivotInAssemblySpace(selectedPose, false);
                if (poseDrag.TryBegin(RayAt(localPoint), gizmoMode, selectedPose, HandleLengthAt(pivot)))
                {
                    viewportImage.CapturePointer(pointerEvent.pointerId);
                    dragKind = DragKind.Handle;
                    undoRecorded = false;
                    needsRender = true;
                    pointerEvent.StopPropagation();
                    return;
                }
            }

            viewportImage.CapturePointer(pointerEvent.pointerId);
            dragKind = DragKind.PendingClick;
            pressPoint = localPoint;
            pointerEvent.StopPropagation();
        }

        private void OnPointerMove(PointerMoveEvent moveEvent)
        {
            if (!viewportImage.HasPointerCapture(moveEvent.pointerId) || dragKind == DragKind.None)
            {
                return;
            }
            Vector2 localPoint = moveEvent.localPosition;
            float viewportHeight = viewportImage.contentRect.height;

            if (dragKind == DragKind.PendingClick)
            {
                if (Vector2.Distance(localPoint, pressPoint) <= ClickTravelThresholdPixels)
                {
                    moveEvent.StopPropagation();
                    return;
                }
                cameraNavigation.BeginOrbit();
                dragKind = DragKind.CameraGesture;
            }

            if (dragKind == DragKind.CameraGesture)
            {
                cameraNavigation.ContinueGesture(moveEvent.deltaPosition, viewportHeight);
                moveEvent.StopPropagation();
                return;
            }

            SheetAssemblyPose selectedPose = GetEditableSelectedPose();
            if (selectedPose == null)
            {
                return;
            }
            if (!undoRecorded)
            {
                Undo.RecordObject(assembly, gizmoMode == GizmoMode.Move ? "Move Part" : "Rotate Part");
                undoRecorded = true;
            }
            poseDrag.Continue(RayAt(localPoint), selectedPose, !(moveEvent.ctrlKey || moveEvent.commandKey));
            EditorUtility.SetDirty(assembly);
            needsRebuild = true;
            AssemblyEdited?.Invoke();
            moveEvent.StopPropagation();
        }

        private void OnPointerUp(PointerUpEvent upEvent)
        {
            DragKind finishedKind = dragKind;
            if (viewportImage.HasPointerCapture(upEvent.pointerId))
            {
                viewportImage.ReleasePointer(upEvent.pointerId);
            }
            // ReleasePointer raises capture-out, which ends the gesture; the press kind is kept locally for the click.
            if (finishedKind == DragKind.PendingClick)
            {
                Rect rect = viewportImage.contentRect;
                Camera camera = PlaceCamera(rect);
                int pickedIndex = SheetAssembly3DMath.PickNearestPiece(
                    renderer.Pieces,
                    camera.projectionMatrix * camera.worldToCameraMatrix,
                    rect.size,
                    upEvent.localPosition);
                SelectPart(pickedIndex >= 0 ? renderer.Pieces[pickedIndex].partIndex : -1);
            }
            if (finishedKind != DragKind.None)
            {
                upEvent.StopPropagation();
            }
        }

        private void OnPointerCaptureOut(PointerCaptureOutEvent captureEvent)
        {
            if (dragKind == DragKind.Handle)
            {
                poseDrag.End();
                needsRender = true;
            }
            cameraNavigation.EndGesture();
            dragKind = DragKind.None;
        }

        private void OnKeyDown(KeyDownEvent keyEvent)
        {
            if (keyEvent.keyCode == KeyCode.F)
            {
                FrameAll();
                keyEvent.StopPropagation();
                return;
            }
            if (!cameraNavigation.IsFlying)
            {
                if (keyEvent.keyCode == KeyCode.W)
                {
                    SetGizmoMode(GizmoMode.Move);
                    keyEvent.StopPropagation();
                    return;
                }
                if (keyEvent.keyCode == KeyCode.E)
                {
                    SetGizmoMode(GizmoMode.Rotate);
                    keyEvent.StopPropagation();
                    return;
                }
            }
            if (cameraNavigation.TryHandleKeyDown(keyEvent))
            {
                keyEvent.StopPropagation();
            }
        }
    }
}
