// Copyright (c) 2026 Spencer Park. All rights reserved.

using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace DotsAnimationToolkit.Editor
{
    public sealed class SheetAssemblyCanvasElement : VisualElement, IDisposable
    {
        private const float DefaultPixelsPerUnit = 200f;
        private const float MinimumPixelsPerUnit = 5f;
        private const float MaximumPixelsPerUnit = 5000f;
        private const float FrameAllMarginFactor = 1.12f;
        private const float MinimumPartSize = 0.02f;
        private const float CornerHandleSizePixels = 8f;
        private const float CornerHandleHitRadiusPixels = 9f;
        private const float TurnKnobDistancePixels = 18f;
        private const float TurnKnobRadiusPixels = 5f;
        private const float TurnKnobHitRadiusPixels = 9f;
        private const float ClickCycleTolerancePixels = 3f;
        private const float RotationSnapDegrees = 15f;
        private const float OriginCrossHalfLengthPixels = 6f;

        private enum DragKind
        {
            None,
            Pan,
            Move,
            Scale,
            Turn,
        }

        private enum HandleKind
        {
            None,
            Corner,
            Turn,
        }

        private readonly VisualElement fallbackLayer;
        private readonly Image renderImage;
        private readonly VisualElement overlayLayer;
        private readonly SheetAssembly3DViewportElement threeDimensionalViewport;
        private readonly VisualElement modeBar;
        private readonly VisualElement dimensionSegmented;
        private readonly VisualElement gizmoSegmented;
        private bool isThreeDimensionalMode;
        private readonly List<Image> fallbackImagesByPartIndex = new List<Image>();
        private readonly FlipbookLayerThumbnailCache thumbnailCache = new FlipbookLayerThumbnailCache();
        private readonly List<int> partsUnderPointer = new List<int>();
        private readonly SheetPartAlphaMaskCache alphaMaskCache = new SheetPartAlphaMaskCache();
        private const float ArtPickReachPixels = 4f;
        private readonly List<int> partsInDrawOrder = new List<int>();
        private readonly Vector2[] cornerElementPoints = new Vector2[4];

        private SheetAssemblyAsset assembly;
        private int facingIndex;
        private int selectedPartIndex = -1;
        private Vector2 panPosedUnits;
        private float pixelsPerUnit = DefaultPixelsPerUnit;
        private bool needsFrameAllOnLayout;
        private RenderTexture renderTexture;
        private SheetAssemblyPieceRenderer cutPartRenderer;
        private IVisualElementScheduledItem scheduledRefresh;
        private bool disposed;
        private readonly SheetAssemblyPosedPiece pickPiece = new SheetAssemblyPosedPiece();

        private DragKind dragKind;
        private int dragPointerId;
        private int dragCornerSignX;
        private int dragCornerSignY;
        private Vector2 dragStartElementPoint;
        private Vector2 dragStartPosedPoint;
        private Vector2 dragStartCentre;
        private Vector2 dragStartSize;
        private bool dragHasMoved;
        private bool dragRecordedUndo;
        private bool dragSelectionWasAlreadyUnderPointer;
        private bool hasLastClickPoint;
        private Vector2 lastClickElementPoint;

        public event Action<int> PartSelected;
        public event Action AssemblyEdited;

        public SheetAssemblyCanvasElement()
        {
            AddToClassList("sheet-assembly-canvas");
            focusable = true;
            pickingMode = PickingMode.Position;

            fallbackLayer = MakeLayer();
            Add(fallbackLayer);
            renderImage = new Image();
            renderImage.AddToClassList("sheet-assembly-canvas__layer");
            renderImage.pickingMode = PickingMode.Ignore;
            renderImage.scaleMode = ScaleMode.StretchToFill;
            renderImage.style.display = DisplayStyle.None;
            Add(renderImage);
            overlayLayer = MakeLayer();
            overlayLayer.generateVisualContent += OnGenerateOverlay;
            Add(overlayLayer);

            threeDimensionalViewport = new SheetAssembly3DViewportElement();
            threeDimensionalViewport.style.display = DisplayStyle.None;
            Add(threeDimensionalViewport);
            threeDimensionalViewport.PartSelected += index =>
            {
                selectedPartIndex = index;
                RequestRefresh();
                PartSelected?.Invoke(index);
            };
            threeDimensionalViewport.AssemblyEdited += () => AssemblyEdited?.Invoke();
            threeDimensionalViewport.GizmoModeChanged += mode => ToolkitChrome.SetSegmentedSelection(gizmoSegmented, (int)mode);

            modeBar = new VisualElement();
            modeBar.name = "sheet-assembly-mode-bar";
            modeBar.AddToClassList("sheet-assembly-mode-bar");
            dimensionSegmented = ToolkitChrome.MakeSegmentedControl(
                "sheet-assembly-dimension-mode",
                new List<string> { "2D", "3D" },
                0,
                index => SheetAssemblyViewModeApi.SetThreeDimensional(index == 1));
            dimensionSegmented.tooltip = "2D poses the front view; 3D shows the same view in an orbit viewport with move and rotate handles";
            gizmoSegmented = ToolkitChrome.MakeSegmentedControl(
                "sheet-assembly-gizmo-mode",
                new List<string> { "Move", "Rotate" },
                0,
                index => threeDimensionalViewport.SetGizmoMode(index == 0 ? GizmoMode.Move : GizmoMode.Rotate));
            gizmoSegmented.tooltip = "Handles on the selected piece (W / E). Moves snap to 0.05 units and turns to 15°; hold Ctrl for free";
            modeBar.Add(dimensionSegmented);
            modeBar.Add(gizmoSegmented);
            Add(modeBar);

            RegisterCallback<GeometryChangedEvent>(OnGeometryChanged);
            RegisterCallback<AttachToPanelEvent>(OnAttachToPanel);
            RegisterCallback<WheelEvent>(OnWheel);
            RegisterCallback<PointerDownEvent>(OnPointerDown);
            RegisterCallback<PointerMoveEvent>(OnPointerMove);
            RegisterCallback<PointerUpEvent>(OnPointerUp);
            RegisterCallback<PointerCaptureOutEvent>(OnPointerCaptureOut);
            RegisterCallback<KeyDownEvent>(OnKeyDown);
            Undo.undoRedoPerformed += RefreshPreview;
            SheetAssemblyViewModeApi.Changed += ApplyViewMode;
            ApplyViewMode();
        }

        public void SetAssembly(SheetAssemblyAsset newAssembly)
        {
            assembly = newAssembly;
            selectedPartIndex = -1;
            threeDimensionalViewport.SetAssembly(newAssembly);
            FrameAll();
            RequestRefresh();
        }

        private void ApplyViewMode()
        {
            isThreeDimensionalMode = SheetAssemblyViewModeApi.IsThreeDimensional;
            ToolkitChrome.SetSegmentedSelection(dimensionSegmented, isThreeDimensionalMode ? 1 : 0);
            gizmoSegmented.style.display = isThreeDimensionalMode ? DisplayStyle.Flex : DisplayStyle.None;
            threeDimensionalViewport.style.display = isThreeDimensionalMode ? DisplayStyle.Flex : DisplayStyle.None;
            overlayLayer.style.display = isThreeDimensionalMode ? DisplayStyle.None : DisplayStyle.Flex;
            if (isThreeDimensionalMode)
            {
                fallbackLayer.style.display = DisplayStyle.None;
                renderImage.style.display = DisplayStyle.None;
                threeDimensionalViewport.Refresh();
                threeDimensionalViewport.FrameAll();
                return;
            }

            RequestRefresh();
        }

        public void SetFacing(int newFacingIndex)
        {
            facingIndex = newFacingIndex;
            threeDimensionalViewport.SetFacing(newFacingIndex);
            RequestRefresh();
        }

        public void SetSelectedPart(int partIndex)
        {
            selectedPartIndex = partIndex;
            threeDimensionalViewport.SetSelectedPart(partIndex);
            RequestRefresh();
        }

        public void RefreshPreview()
        {
            RequestRefresh();
        }

        public void FrameAll()
        {
            if (isThreeDimensionalMode)
            {
                threeDimensionalViewport.FrameAll();
                return;
            }

            // NaN before the first layout, and NaN fails every "too small" comparison.
            bool hasLayout = layout.width >= 1f && layout.height >= 1f;
            if (!hasLayout)
            {
                needsFrameAllOnLayout = true;
                return;
            }

            needsFrameAllOnLayout = false;
            Rect boundsPosed = Rect.MinMaxRect(-1f, -1f, 1f, 1f);
            SheetAssemblyView view = CurrentView();
            if (view != null)
            {
                bool hasBounds = false;
                int usablePartCount = UsablePartCount(view);
                for (int partIndex = 0; partIndex < usablePartCount; partIndex++)
                {
                    FillCornerPosedPoints(view.poses[partIndex], cornerElementPoints);
                    for (int cornerIndex = 0; cornerIndex < 4; cornerIndex++)
                    {
                        Vector2 corner = cornerElementPoints[cornerIndex];
                        if (!hasBounds)
                        {
                            boundsPosed = Rect.MinMaxRect(corner.x, corner.y, corner.x, corner.y);
                            hasBounds = true;
                        }
                        else
                        {
                            boundsPosed = Rect.MinMaxRect(
                                Mathf.Min(boundsPosed.xMin, corner.x), Mathf.Min(boundsPosed.yMin, corner.y),
                                Mathf.Max(boundsPosed.xMax, corner.x), Mathf.Max(boundsPosed.yMax, corner.y));
                        }
                    }
                }
            }

            float fitWidth = Mathf.Max(boundsPosed.width, 0.0001f) * FrameAllMarginFactor;
            float fitHeight = Mathf.Max(boundsPosed.height, 0.0001f) * FrameAllMarginFactor;
            pixelsPerUnit = Mathf.Clamp(Mathf.Min(layout.width / fitWidth, layout.height / fitHeight), MinimumPixelsPerUnit, MaximumPixelsPerUnit);
            panPosedUnits = boundsPosed.center;
            RequestRefresh();
        }

        public void Dispose()
        {
            if (disposed)
            {
                return;
            }

            disposed = true;
            Undo.undoRedoPerformed -= RefreshPreview;
            SheetAssemblyViewModeApi.Changed -= ApplyViewMode;
            threeDimensionalViewport.Dispose();
            ReleaseRenderTexture();
            if (cutPartRenderer != null)
            {
                cutPartRenderer.Dispose();
                cutPartRenderer = null;
            }

            thumbnailCache.Dispose();
            alphaMaskCache.Dispose();
        }

        private static VisualElement MakeLayer()
        {
            VisualElement layer = new VisualElement();
            layer.AddToClassList("sheet-assembly-canvas__layer");
            layer.pickingMode = PickingMode.Ignore;
            return layer;
        }

        private SheetAssemblyView CurrentView()
        {
            if (assembly == null || assembly.facings == null || facingIndex < 0 || facingIndex >= assembly.facings.Length)
            {
                return null;
            }

            return assembly.ViewForFacing(facingIndex);
        }

        private bool CurrentFacingIsMirrored()
        {
            return assembly != null && facingIndex >= 0 && facingIndex < assembly.facings.Length && assembly.facings[facingIndex].mirrored;
        }

        private bool CanEdit()
        {
            return assembly != null && facingIndex >= 0 && facingIndex < assembly.facings.Length && assembly.FacingOwnsItsView(facingIndex);
        }

        private int UsablePartCount(SheetAssemblyView view)
        {
            return Mathf.Min(view.poses.Count, assembly.parts.Count);
        }

        private bool IsSelectedPartValid(SheetAssemblyView view)
        {
            return view != null && selectedPartIndex >= 0 && selectedPartIndex < UsablePartCount(view);
        }

        private Vector2 PosedToElement(Vector2 posedPoint)
        {
            Vector2 elementCentre = new Vector2(layout.width * 0.5f, layout.height * 0.5f);
            Vector2 offsetPosed = posedPoint - panPosedUnits;
            return elementCentre + new Vector2(offsetPosed.x, -offsetPosed.y) * pixelsPerUnit;
        }

        private Vector2 ElementToPosed(Vector2 elementPoint)
        {
            Vector2 elementCentre = new Vector2(layout.width * 0.5f, layout.height * 0.5f);
            Vector2 offsetElement = (elementPoint - elementCentre) / pixelsPerUnit;
            return panPosedUnits + new Vector2(offsetElement.x, -offsetElement.y);
        }

        private static Vector2 RotateVector(Vector2 vector, float degrees)
        {
            float radians = degrees * Mathf.Deg2Rad;
            float cosine = Mathf.Cos(radians);
            float sine = Mathf.Sin(radians);
            return new Vector2(vector.x * cosine - vector.y * sine, vector.x * sine + vector.y * cosine);
        }

        private Vector2 DisplayedCentre(SheetAssemblyPose pose)
        {
            return new Vector2(CurrentFacingIsMirrored() ? -pose.centre.x : pose.centre.x, pose.centre.y);
        }

        private float DisplayedRotationDegrees(SheetAssemblyPose pose)
        {
            return CurrentFacingIsMirrored() ? -pose.rotationDegrees : pose.rotationDegrees;
        }

        // Corner order: (-,-), (+,-), (+,+), (-,+) in the part's own frame; results are in posed units.
        private void FillCornerPosedPoints(SheetAssemblyPose pose, Vector2[] corners)
        {
            Vector2 centre = DisplayedCentre(pose);
            float rotation = DisplayedRotationDegrees(pose);
            Vector2 halfSize = pose.size * 0.5f;
            Vector2 squareOffset = SquareCentreOffsetLocal(pose);
            corners[0] = centre + RotateVector(squareOffset + new Vector2(-halfSize.x, -halfSize.y), rotation);
            corners[1] = centre + RotateVector(squareOffset + new Vector2(halfSize.x, -halfSize.y), rotation);
            corners[2] = centre + RotateVector(squareOffset + new Vector2(halfSize.x, halfSize.y), rotation);
            corners[3] = centre + RotateVector(squareOffset + new Vector2(-halfSize.x, halfSize.y), rotation);
        }

        // A cut part's pose.centre is the cut's pivot, so its slice square sits off-centre from it.
        private Vector2 SquareCentreOffsetLocal(SheetAssemblyPose pose)
        {
            SheetAssemblyView view = CurrentView();
            if (view == null || assembly == null)
            {
                return Vector2.zero;
            }

            int partIndex = view.poses.IndexOf(pose);
            if (partIndex < 0 || partIndex >= assembly.parts.Count)
            {
                return Vector2.zero;
            }

            SheetAssemblyPart part = assembly.parts[partIndex];
            if (!part.UsesCut || !CutoutCutLookupApi.TryResolve(part.cutout, part.cutAddress, out CutoutCutResolution resolution, out string failureReason)
                || resolution.frameSize.x <= 0 || resolution.frameSize.y <= 0)
            {
                return Vector2.zero;
            }

            float offsetX = (0.5f - resolution.pivotPixels.x / resolution.frameSize.x) * pose.size.x;
            float offsetY = (0.5f - resolution.pivotPixels.y / resolution.frameSize.y) * pose.size.y;
            if (pose.flipped != CurrentFacingIsMirrored())
            {
                offsetX = -offsetX;
            }

            return new Vector2(offsetX, offsetY);
        }

        private bool ViewHasCutPart(SheetAssemblyView view)
        {
            int usablePartCount = UsablePartCount(view);
            for (int partIndex = 0; partIndex < usablePartCount; partIndex++)
            {
                if (assembly.parts[partIndex].UsesCut)
                {
                    return true;
                }
            }

            return false;
        }

        private bool CutPartArtIsUnderPosedPoint(SheetAssemblyPart part, SheetAssemblyPose pose, Vector2 posedPoint)
        {
            if (!SheetAssemblyPieceBuilder.TryBuildPiece(part, pose, CurrentFacingIsMirrored(), pickPiece, out string problem))
            {
                return false;
            }

            for (int triangleStart = 0; triangleStart + 2 < pickPiece.triangles.Count; triangleStart += 3)
            {
                Vector2 cornerA = pickPiece.AssemblyPosition(pickPiece.triangles[triangleStart]);
                Vector2 cornerB = pickPiece.AssemblyPosition(pickPiece.triangles[triangleStart + 1]);
                Vector2 cornerC = pickPiece.AssemblyPosition(pickPiece.triangles[triangleStart + 2]);
                float sideAB = Cross2D(cornerB - cornerA, posedPoint - cornerA);
                float sideBC = Cross2D(cornerC - cornerB, posedPoint - cornerB);
                float sideCA = Cross2D(cornerA - cornerC, posedPoint - cornerC);
                bool anyNegative = sideAB < 0f || sideBC < 0f || sideCA < 0f;
                bool anyPositive = sideAB > 0f || sideBC > 0f || sideCA > 0f;
                if (!(anyNegative && anyPositive))
                {
                    return true;
                }
            }

            return false;
        }

        private static float Cross2D(Vector2 edge, Vector2 toPoint)
        {
            return edge.x * toPoint.y - edge.y * toPoint.x;
        }

        private bool PartContainsPosedPoint(SheetAssemblyPose pose, Vector2 posedPoint)
        {
            Vector2 local = RotateVector(posedPoint - DisplayedCentre(pose), -DisplayedRotationDegrees(pose)) - SquareCentreOffsetLocal(pose);
            return Mathf.Abs(local.x) <= pose.size.x * 0.5f && Mathf.Abs(local.y) <= pose.size.y * 0.5f;
        }

        // True where the part's drawing is solid, not anywhere in its square.
        private bool PartArtIsUnderPosedPoint(SheetAssemblyPart part, SheetAssemblyPose pose, Vector2 posedPoint)
        {
            if (part.UsesCut)
            {
                return CutPartArtIsUnderPosedPoint(part, pose, posedPoint);
            }

            if (!PartContainsPosedPoint(pose, posedPoint) || part.flipbook == null || part.flipbook.texture == null
                || pose.size.x <= 0f || pose.size.y <= 0f)
            {
                return false;
            }

            Vector2 local = RotateVector(posedPoint - DisplayedCentre(pose), -DisplayedRotationDegrees(pose));
            Vector2 unitPoint = new Vector2(local.x / pose.size.x + 0.5f, local.y / pose.size.y + 0.5f);
            if (pose.flipped != CurrentFacingIsMirrored())
            {
                unitPoint.x = 1f - unitPoint.x;
            }

            Texture2D partArt = thumbnailCache.GetLayerThumbnail(part.flipbook.texture, part.PreviewLayerFor(pose.drawing), part.flipbook.readMode);
            float reachInUnits = ArtPickReachPixels / Mathf.Max(1f, Mathf.Min(pose.size.x, pose.size.y) * pixelsPerUnit);
            return alphaMaskCache.IsSolidNear(partArt, unitPoint, reachInUnits);
        }

        private Vector2 CornerElementPoint(SheetAssemblyPose pose, int signX, int signY)
        {
            Vector2 local = SquareCentreOffsetLocal(pose) + new Vector2(signX * pose.size.x * 0.5f, signY * pose.size.y * 0.5f);
            return PosedToElement(DisplayedCentre(pose) + RotateVector(local, DisplayedRotationDegrees(pose)));
        }

        private Vector2 TurnKnobElementPoint(SheetAssemblyPose pose)
        {
            Vector2 topCentreElement = PosedToElement(DisplayedCentre(pose) + RotateVector(SquareCentreOffsetLocal(pose) + new Vector2(0f, pose.size.y * 0.5f), DisplayedRotationDegrees(pose)));
            float radians = DisplayedRotationDegrees(pose) * Mathf.Deg2Rad;
            Vector2 upDirectionElement = new Vector2(-Mathf.Sin(radians), -Mathf.Cos(radians));
            return topCentreElement + upDirectionElement * TurnKnobDistancePixels;
        }

        private void RequestRefresh()
        {
            overlayLayer.MarkDirtyRepaint();
            if (scheduledRefresh != null)
            {
                return;
            }

            scheduledRefresh = schedule.Execute(RunScheduledRefresh);
        }

        private void RunScheduledRefresh()
        {
            scheduledRefresh = null;
            if (disposed)
            {
                return;
            }

            if (isThreeDimensionalMode)
            {
                renderImage.style.display = DisplayStyle.None;
                fallbackLayer.style.display = DisplayStyle.None;
                threeDimensionalViewport.Refresh();
                return;
            }

            SheetAssemblyView view = CurrentView();
            if (assembly != null && selectedPartIndex >= assembly.parts.Count)
            {
                selectedPartIndex = -1;
            }

            if (view == null || layout.width < 1f || layout.height < 1f)
            {
                renderImage.style.display = DisplayStyle.None;
                fallbackLayer.style.display = DisplayStyle.None;
                overlayLayer.MarkDirtyRepaint();
                return;
            }

            bool renderedByHost = ViewHasCutPart(view) ? TryRenderWithPieceRenderer() : TryRenderWithHost(view);
            renderImage.style.display = renderedByHost ? DisplayStyle.Flex : DisplayStyle.None;
            fallbackLayer.style.display = renderedByHost ? DisplayStyle.None : DisplayStyle.Flex;
            if (!renderedByHost)
            {
                UpdateFallbackImages(view);
            }

            overlayLayer.MarkDirtyRepaint();
        }

        private bool TryRenderWithHost(SheetAssemblyView view)
        {
            ISheetAssemblyHost host = SheetAssemblyHostApi.Current;
            if (host == null)
            {
                return false;
            }

            float pixelsPerPoint = panel != null ? panel.scaledPixelsPerPoint : 1f;
            int textureWidth = Mathf.Max(1, Mathf.RoundToInt(layout.width * pixelsPerPoint));
            int textureHeight = Mathf.Max(1, Mathf.RoundToInt(layout.height * pixelsPerPoint));
            if (renderTexture == null || renderTexture.width != textureWidth || renderTexture.height != textureHeight)
            {
                ReleaseRenderTexture();
                // Without a depth buffer the parts draw in part order, not by their depth.
                renderTexture = new RenderTexture(textureWidth, textureHeight, 24, RenderTextureFormat.ARGB32);
                renderTexture.hideFlags = HideFlags.DontSave;
            }

            renderImage.image = renderTexture;
            float visibleWidth = layout.width / pixelsPerUnit;
            float visibleHeight = layout.height / pixelsPerUnit;
            Rect visibleRect = new Rect(panPosedUnits.x - visibleWidth * 0.5f, panPosedUnits.y - visibleHeight * 0.5f, visibleWidth, visibleHeight);
            return host.RenderPreview(assembly, assembly.facings[facingIndex].viewIndex, CurrentFacingIsMirrored(), visibleRect, renderTexture);
        }

        private bool TryRenderWithPieceRenderer()
        {
            if (cutPartRenderer == null)
            {
                cutPartRenderer = new SheetAssemblyPieceRenderer();
            }

            cutPartRenderer.Rebuild(assembly, facingIndex);
            Camera camera = cutPartRenderer.Camera;
            camera.orthographic = true;
            camera.orthographicSize = layout.height / pixelsPerUnit * 0.5f;
            camera.transform.position = new Vector3(panPosedUnits.x, panPosedUnits.y, -50f);
            camera.transform.rotation = Quaternion.identity;
            camera.nearClipPlane = 0.01f;
            camera.farClipPlane = 100f;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.clear;
            camera.aspect = layout.width / layout.height;
            Texture texture = cutPartRenderer.Render(new Rect(0f, 0f, layout.width, layout.height));
            renderImage.image = texture;
            return texture != null;
        }

        private void ReleaseRenderTexture()
        {
            if (renderTexture == null)
            {
                return;
            }

            renderImage.image = null;
            renderTexture.Release();
            UnityEngine.Object.DestroyImmediate(renderTexture);
            renderTexture = null;
        }

        private void UpdateFallbackImages(SheetAssemblyView view)
        {
            int usablePartCount = UsablePartCount(view);
            while (fallbackImagesByPartIndex.Count < usablePartCount)
            {
                Image partImage = new Image();
                partImage.pickingMode = PickingMode.Ignore;
                partImage.scaleMode = ScaleMode.StretchToFill;
                partImage.style.position = Position.Absolute;
                fallbackImagesByPartIndex.Add(partImage);
                fallbackLayer.Add(partImage);
            }

            partsInDrawOrder.Clear();
            bool mirrored = CurrentFacingIsMirrored();
            for (int partIndex = 0; partIndex < fallbackImagesByPartIndex.Count; partIndex++)
            {
                Image partImage = fallbackImagesByPartIndex[partIndex];
                SheetAssemblyPart part = partIndex < usablePartCount ? assembly.parts[partIndex] : null;
                if (part == null || part.flipbook == null || part.flipbook.texture == null)
                {
                    partImage.style.display = DisplayStyle.None;
                    continue;
                }

                SheetAssemblyPose pose = view.poses[partIndex];
                int layerIndex = part.PreviewLayerFor(pose.drawing);
                partImage.image = thumbnailCache.GetLayerThumbnail(part.flipbook.texture, layerIndex, part.flipbook.readMode);
                Vector2 centreElement = PosedToElement(DisplayedCentre(pose));
                float widthPixels = pose.size.x * pixelsPerUnit;
                float heightPixels = pose.size.y * pixelsPerUnit;
                partImage.style.display = DisplayStyle.Flex;
                partImage.style.left = centreElement.x - widthPixels * 0.5f;
                partImage.style.top = centreElement.y - heightPixels * 0.5f;
                partImage.style.width = widthPixels;
                partImage.style.height = heightPixels;
                partImage.style.rotate = new Rotate(new Angle(-DisplayedRotationDegrees(pose), AngleUnit.Degree));
                bool drawnFlipped = pose.flipped != mirrored;
                partImage.style.scale = new Scale(new Vector3(drawnFlipped ? -1f : 1f, 1f, 1f));
                partsInDrawOrder.Add(partIndex);
            }

            // Highest depth first, so the nearest (lowest depth) part ends up last and on top.
            partsInDrawOrder.Sort((int leftIndex, int rightIndex) =>
            {
                int depthComparison = view.poses[rightIndex].depth.CompareTo(view.poses[leftIndex].depth);
                return depthComparison != 0 ? depthComparison : leftIndex.CompareTo(rightIndex);
            });
            for (int orderIndex = 0; orderIndex < partsInDrawOrder.Count; orderIndex++)
            {
                fallbackImagesByPartIndex[partsInDrawOrder[orderIndex]].BringToFront();
            }
        }

        private void OnAttachToPanel(AttachToPanelEvent attachToPanelEvent)
        {
            RequestRefresh();
        }

        private void OnGeometryChanged(GeometryChangedEvent geometryChangedEvent)
        {
            if (needsFrameAllOnLayout)
            {
                FrameAll();
                return;
            }

            RequestRefresh();
        }

        private void OnWheel(WheelEvent wheelEvent)
        {
            if (isThreeDimensionalMode)
            {
                return;
            }

            float clampedDelta = Mathf.Clamp(wheelEvent.delta.y, -3f, 3f);
            Vector2 cursorElement = wheelEvent.localMousePosition;
            Vector2 posedUnderCursor = ElementToPosed(cursorElement);
            pixelsPerUnit = Mathf.Clamp(pixelsPerUnit * Mathf.Pow(1.1f, -clampedDelta), MinimumPixelsPerUnit, MaximumPixelsPerUnit);

            Vector2 elementCentre = new Vector2(layout.width * 0.5f, layout.height * 0.5f);
            Vector2 cursorOffsetPosed = (cursorElement - elementCentre) / pixelsPerUnit;
            panPosedUnits = posedUnderCursor - new Vector2(cursorOffsetPosed.x, -cursorOffsetPosed.y);
            RequestRefresh();
            wheelEvent.StopPropagation();
        }

        private void FindPartsUnderPosedPoint(SheetAssemblyView view, Vector2 posedPoint)
        {
            partsUnderPointer.Clear();
            int usablePartCount = UsablePartCount(view);
            for (int partIndex = 0; partIndex < usablePartCount; partIndex++)
            {
                if (PartArtIsUnderPosedPoint(assembly.parts[partIndex], view.poses[partIndex], posedPoint))
                {
                    partsUnderPointer.Add(partIndex);
                }
            }

            // Empty space inside the selected part's frame still drags it, so a thin part is not lost mid-pose.
            if (partsUnderPointer.Count == 0 && IsSelectedPartValid(view) && PartContainsPosedPoint(view.poses[selectedPartIndex], posedPoint))
            {
                partsUnderPointer.Add(selectedPartIndex);
            }

            partsUnderPointer.Sort((int leftIndex, int rightIndex) =>
            {
                int depthComparison = view.poses[leftIndex].depth.CompareTo(view.poses[rightIndex].depth);
                return depthComparison != 0 ? depthComparison : rightIndex.CompareTo(leftIndex);
            });
        }

        private HandleKind FindHandleAtElementPoint(SheetAssemblyView view, Vector2 elementPoint, out int cornerSignX, out int cornerSignY)
        {
            cornerSignX = 0;
            cornerSignY = 0;
            if (!CanEdit() || !IsSelectedPartValid(view))
            {
                return HandleKind.None;
            }

            SheetAssemblyPose pose = view.poses[selectedPartIndex];
            if (Vector2.Distance(elementPoint, TurnKnobElementPoint(pose)) <= TurnKnobHitRadiusPixels)
            {
                return HandleKind.Turn;
            }

            for (int signY = -1; signY <= 1; signY += 2)
            {
                for (int signX = -1; signX <= 1; signX += 2)
                {
                    if (Vector2.Distance(elementPoint, CornerElementPoint(pose, signX, signY)) <= CornerHandleHitRadiusPixels)
                    {
                        cornerSignX = signX;
                        cornerSignY = signY;
                        return HandleKind.Corner;
                    }
                }
            }

            return HandleKind.None;
        }

        private void SelectPart(int partIndex)
        {
            selectedPartIndex = partIndex;
            RequestRefresh();
            PartSelected?.Invoke(partIndex);
        }

        private void OnPointerDown(PointerDownEvent pointerDownEvent)
        {
            if (isThreeDimensionalMode)
            {
                return;
            }

            Focus();
            bool isMiddleButton = pointerDownEvent.button == 2;
            bool isAltLeftButton = pointerDownEvent.button == 0 && pointerDownEvent.altKey;
            if (isMiddleButton || isAltLeftButton)
            {
                BeginDrag(DragKind.Pan, pointerDownEvent);
                pointerDownEvent.StopPropagation();
                return;
            }

            SheetAssemblyView view = CurrentView();
            if (pointerDownEvent.button != 0 || view == null)
            {
                return;
            }

            Vector2 elementPoint = pointerDownEvent.localPosition;
            HandleKind handleKind = FindHandleAtElementPoint(view, elementPoint, out int cornerSignX, out int cornerSignY);
            if (handleKind != HandleKind.None)
            {
                dragCornerSignX = cornerSignX;
                dragCornerSignY = cornerSignY;
                BeginDrag(handleKind == HandleKind.Corner ? DragKind.Scale : DragKind.Turn, pointerDownEvent);
                pointerDownEvent.StopPropagation();
                return;
            }

            Vector2 posedPoint = ElementToPosed(elementPoint);
            FindPartsUnderPosedPoint(view, posedPoint);
            if (partsUnderPointer.Count == 0)
            {
                hasLastClickPoint = false;
                if (selectedPartIndex != -1)
                {
                    SelectPart(-1);
                }

                pointerDownEvent.StopPropagation();
                return;
            }

            dragSelectionWasAlreadyUnderPointer = partsUnderPointer.Contains(selectedPartIndex);
            if (!dragSelectionWasAlreadyUnderPointer)
            {
                SelectPart(partsUnderPointer[0]);
            }

            BeginDrag(DragKind.Move, pointerDownEvent);
            pointerDownEvent.StopPropagation();
        }

        private void BeginDrag(DragKind newDragKind, PointerDownEvent pointerDownEvent)
        {
            dragKind = newDragKind;
            dragPointerId = pointerDownEvent.pointerId;
            dragStartElementPoint = pointerDownEvent.localPosition;
            dragStartPosedPoint = ElementToPosed(dragStartElementPoint);
            dragHasMoved = false;
            dragRecordedUndo = false;
            SheetAssemblyView view = CurrentView();
            if (newDragKind != DragKind.Pan && IsSelectedPartValid(view))
            {
                dragStartCentre = view.poses[selectedPartIndex].centre;
                dragStartSize = view.poses[selectedPartIndex].size;
            }

            this.CapturePointer(dragPointerId);
        }

        private void OnPointerMove(PointerMoveEvent pointerMoveEvent)
        {
            if (isThreeDimensionalMode)
            {
                return;
            }

            if (dragKind == DragKind.None || pointerMoveEvent.pointerId != dragPointerId)
            {
                return;
            }

            Vector2 elementPoint = pointerMoveEvent.localPosition;
            if (dragKind == DragKind.Pan)
            {
                Vector2 deltaElement = (Vector2)pointerMoveEvent.deltaPosition;
                panPosedUnits += new Vector2(-deltaElement.x, deltaElement.y) / pixelsPerUnit;
                RequestRefresh();
                return;
            }

            if (Vector2.Distance(elementPoint, dragStartElementPoint) > ClickCycleTolerancePixels)
            {
                dragHasMoved = true;
            }

            SheetAssemblyView view = CurrentView();
            if (!CanEdit() || !dragHasMoved || !IsSelectedPartValid(view))
            {
                return;
            }

            SheetAssemblyPose pose = view.poses[selectedPartIndex];
            Vector2 posedPoint = ElementToPosed(elementPoint);
            if (dragKind == DragKind.Move)
            {
                BeginEditOnce("Move Sheet Part");
                pose.centre = dragStartCentre + (posedPoint - dragStartPosedPoint);
            }
            else if (dragKind == DragKind.Scale)
            {
                BeginEditOnce("Scale Sheet Part");
                pose.size = ComputeScaledSize(pose, posedPoint, pointerMoveEvent.shiftKey);
            }
            else if (dragKind == DragKind.Turn)
            {
                BeginEditOnce("Turn Sheet Part");
                Vector2 fromCentre = posedPoint - pose.centre;
                float degrees = Mathf.Atan2(fromCentre.y, fromCentre.x) * Mathf.Rad2Deg - 90f;
                if (pointerMoveEvent.ctrlKey)
                {
                    degrees = Mathf.Round(degrees / RotationSnapDegrees) * RotationSnapDegrees;
                }

                pose.rotationDegrees = Mathf.Repeat(degrees + 180f, 360f) - 180f;
            }

            CommitEdit();
        }

        private Vector2 ComputeScaledSize(SheetAssemblyPose pose, Vector2 posedPoint, bool freeScale)
        {
            Vector2 localPointer = RotateVector(posedPoint - pose.centre, -pose.rotationDegrees) - SquareCentreOffsetLocal(pose);
            if (freeScale)
            {
                return new Vector2(Mathf.Max(Mathf.Abs(localPointer.x) * 2f, MinimumPartSize), Mathf.Max(Mathf.Abs(localPointer.y) * 2f, MinimumPartSize));
            }

            float startHalfDiagonal = (dragStartSize * 0.5f).magnitude;
            float factor = startHalfDiagonal > 0.0001f ? localPointer.magnitude / startHalfDiagonal : 1f;
            float smallestStartSide = Mathf.Max(Mathf.Min(dragStartSize.x, dragStartSize.y), 0.0001f);
            factor = Mathf.Max(factor, MinimumPartSize / smallestStartSide);
            return dragStartSize * factor;
        }

        private void OnPointerUp(PointerUpEvent pointerUpEvent)
        {
            if (isThreeDimensionalMode)
            {
                return;
            }

            if (dragKind == DragKind.None || pointerUpEvent.pointerId != dragPointerId)
            {
                return;
            }

            DragKind finishedDragKind = dragKind;
            bool wasClick = !dragHasMoved;
            dragKind = DragKind.None;
            this.ReleasePointer(pointerUpEvent.pointerId);
            if (finishedDragKind == DragKind.Move && wasClick)
            {
                FinishClick(pointerUpEvent.localPosition);
            }
        }

        private void FinishClick(Vector2 elementPoint)
        {
            bool sameSpotAsLastClick = hasLastClickPoint && Vector2.Distance(elementPoint, lastClickElementPoint) <= ClickCycleTolerancePixels;
            lastClickElementPoint = elementPoint;
            hasLastClickPoint = true;
            if (!sameSpotAsLastClick || !dragSelectionWasAlreadyUnderPointer || partsUnderPointer.Count < 2)
            {
                return;
            }

            int currentPosition = partsUnderPointer.IndexOf(selectedPartIndex);
            SelectPart(partsUnderPointer[(currentPosition + 1) % partsUnderPointer.Count]);
        }

        private void OnPointerCaptureOut(PointerCaptureOutEvent pointerCaptureOutEvent)
        {
            dragKind = DragKind.None;
        }

        private void OnKeyDown(KeyDownEvent keyDownEvent)
        {
            if (keyDownEvent.keyCode == KeyCode.F)
            {
                FrameAll();
                keyDownEvent.StopPropagation();
                return;
            }

            if (keyDownEvent.keyCode == KeyCode.X && !keyDownEvent.actionKey)
            {
                if (keyDownEvent.shiftKey)
                {
                    FlipWholeView();
                }
                else
                {
                    FlipSelectedPart();
                }

                keyDownEvent.StopPropagation();
                return;
            }

            if (isThreeDimensionalMode)
            {
                return;
            }

            Vector2 nudgeDirection = Vector2.zero;
            switch (keyDownEvent.keyCode)
            {
                case KeyCode.LeftArrow:
                    nudgeDirection = Vector2.left;
                    break;
                case KeyCode.RightArrow:
                    nudgeDirection = Vector2.right;
                    break;
                case KeyCode.UpArrow:
                    nudgeDirection = Vector2.up;
                    break;
                case KeyCode.DownArrow:
                    nudgeDirection = Vector2.down;
                    break;
            }

            SheetAssemblyView view = CurrentView();
            if (nudgeDirection == Vector2.zero || !CanEdit() || !IsSelectedPartValid(view))
            {
                return;
            }

            float nudgePixels = keyDownEvent.shiftKey ? 10f : 1f;
            Undo.RecordObject(assembly, "Nudge Sheet Part");
            view.poses[selectedPartIndex].centre += nudgeDirection * (nudgePixels / pixelsPerUnit);
            CommitEdit();
            keyDownEvent.StopPropagation();
        }

        // Mirrors the selected part's art left to right in this view. False when there is nothing to flip.
        public bool FlipSelectedPart()
        {
            SheetAssemblyView view = CurrentView();
            if (!CanEdit() || !IsSelectedPartValid(view))
            {
                return false;
            }

            Undo.RecordObject(assembly, "Flip Part");
            view.poses[selectedPartIndex].flipped = !view.poses[selectedPartIndex].flipped;
            CommitEdit();
            return true;
        }

        // Mirrors every part of this view about the centre line, so the whole character faces the other way.
        public bool FlipWholeView()
        {
            SheetAssemblyView view = CurrentView();
            if (!CanEdit() || view == null)
            {
                return false;
            }

            Undo.RecordObject(assembly, "Flip Whole View");
            SheetAssemblyAsset.MirrorViewInPlace(view);
            CommitEdit();
            return true;
        }

        private void BeginEditOnce(string undoName)
        {
            if (dragRecordedUndo)
            {
                return;
            }

            dragRecordedUndo = true;
            Undo.RecordObject(assembly, undoName);
        }

        private void CommitEdit()
        {
            EditorUtility.SetDirty(assembly);
            AssemblyEdited?.Invoke();
            RequestRefresh();
        }

        private void OnGenerateOverlay(MeshGenerationContext context)
        {
            SheetAssemblyView view = CurrentView();
            if (view == null)
            {
                return;
            }

            Painter2D painter = context.painter2D;
            PaintOriginCross(painter);

            // Only the selected part shows its frame: a click lands on the art itself, so the other squares say nothing.
            if (!IsSelectedPartValid(view))
            {
                return;
            }

            SheetAssemblyPose selectedPose = view.poses[selectedPartIndex];
            painter.strokeColor = ToolkitPalette.Selected;
            painter.lineWidth = 2f;
            PaintPartOutline(painter, selectedPose);
            if (CanEdit())
            {
                PaintHandles(painter, selectedPose);
            }
        }

        private void PaintOriginCross(Painter2D painter)
        {
            Color faintCross = ToolkitPalette.MarkerPart;
            faintCross.a = 0.3f;
            painter.strokeColor = faintCross;
            painter.lineWidth = 1f;
            Vector2 originElement = PosedToElement(Vector2.zero);
            painter.BeginPath();
            painter.MoveTo(originElement + Vector2.left * OriginCrossHalfLengthPixels);
            painter.LineTo(originElement + Vector2.right * OriginCrossHalfLengthPixels);
            painter.MoveTo(originElement + Vector2.up * OriginCrossHalfLengthPixels);
            painter.LineTo(originElement + Vector2.down * OriginCrossHalfLengthPixels);
            painter.Stroke();
        }

        private void PaintPartOutline(Painter2D painter, SheetAssemblyPose pose)
        {
            FillCornerPosedPoints(pose, cornerElementPoints);
            painter.BeginPath();
            for (int cornerIndex = 0; cornerIndex < 4; cornerIndex++)
            {
                Vector2 cornerElement = PosedToElement(cornerElementPoints[cornerIndex]);
                if (cornerIndex == 0)
                {
                    painter.MoveTo(cornerElement);
                }
                else
                {
                    painter.LineTo(cornerElement);
                }
            }

            painter.ClosePath();
            painter.Stroke();
        }

        private void PaintHandles(Painter2D painter, SheetAssemblyPose pose)
        {
            painter.fillColor = ToolkitPalette.Selected;
            float halfHandle = CornerHandleSizePixels * 0.5f;
            for (int signY = -1; signY <= 1; signY += 2)
            {
                for (int signX = -1; signX <= 1; signX += 2)
                {
                    Vector2 cornerElement = CornerElementPoint(pose, signX, signY);
                    painter.BeginPath();
                    painter.MoveTo(cornerElement + new Vector2(-halfHandle, -halfHandle));
                    painter.LineTo(cornerElement + new Vector2(halfHandle, -halfHandle));
                    painter.LineTo(cornerElement + new Vector2(halfHandle, halfHandle));
                    painter.LineTo(cornerElement + new Vector2(-halfHandle, halfHandle));
                    painter.ClosePath();
                    painter.Fill(FillRule.NonZero);
                }
            }

            Vector2 knobElement = TurnKnobElementPoint(pose);
            Vector2 topCentreElement = PosedToElement(DisplayedCentre(pose) + RotateVector(SquareCentreOffsetLocal(pose) + new Vector2(0f, pose.size.y * 0.5f), DisplayedRotationDegrees(pose)));
            painter.strokeColor = ToolkitPalette.Selected;
            painter.lineWidth = 1f;
            painter.BeginPath();
            painter.MoveTo(topCentreElement);
            painter.LineTo(knobElement);
            painter.Stroke();
            painter.BeginPath();
            painter.Arc(knobElement, TurnKnobRadiusPixels, Angle.Degrees(0f), Angle.Degrees(360f), ArcDirection.Clockwise);
            painter.Fill(FillRule.NonZero);
        }
    }
}
