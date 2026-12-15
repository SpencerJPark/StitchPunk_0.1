// Copyright (c) 2026 Spencer Park. All rights reserved.
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace DotsAnimationToolkit.Editor
{
    /// <summary>Draws every cut of the selected slice over the canvas and owns the polygon, rectangle and split-line draw tools.</summary>
    public sealed class CutoutCutsOverlay : VisualElement
    {
        private const float OutlineWidthPoints = 1f;
        private const float ProblemOutlineWidthPoints = 2f;
        private const float DrawWidthPoints = 1.5f;
        private const float CloseDistancePoints = 8f;
        private const float MinimumSplitLinePoints = 4f;
        private const float PointMarkerRadiusPoints = 3f;

        private static readonly Color[] CutColors = new Color[]
        {
            ToolkitPalette.LaneProp,
            ToolkitPalette.LaneEvents,
            ToolkitPalette.MarkerPart,
            ToolkitPalette.LaneCamera,
            ToolkitPalette.MarkerFacing,
            ToolkitPalette.MarkerCut,
        };

        private readonly List<IReadOnlyList<IReadOnlyList<Vector2>>> shapesByCut = new List<IReadOnlyList<IReadOnlyList<Vector2>>>();
        private readonly List<bool> problems = new List<bool>();
        private readonly List<Vector2> polygonPointsPixels = new List<Vector2>();

        private int selectedIndex = -1;
        private CutoutCutsDrawTool tool;
        private bool dragActive;
        private int dragPointerId;
        private Vector2 dragStartPixel;
        private Vector2 dragCurrentPixel;
        private bool hoverKnown;
        private Vector2 hoverPixel;

        public Func<Vector2, Vector2> PixelToElement { get; set; }

        public Func<Vector2, Vector2> ElementToPixel { get; set; }

        public CutoutCutsDrawTool Tool
        {
            get => tool;
            set
            {
                tool = value;
                ClearDrawState();
                MarkDirtyRepaint();
            }
        }

        public event Action<int> CutClicked;

        public event Action<List<Vector2>> PolygonDrawn;

        public event Action<Rect> RectangleDrawn;

        public event Action<Vector2, Vector2> SplitLineDrawn;

        public event Action DrawCancelled;

        public CutoutCutsOverlay()
        {
            name = "cutouts-cuts-overlay";
            pickingMode = PickingMode.Position;
            focusable = true;
            style.position = Position.Absolute;
            style.left = 0f;
            style.top = 0f;
            style.right = 0f;
            style.bottom = 0f;
            generateVisualContent += PaintContent;
            RegisterCallback<PointerDownEvent>(OnPointerDown);
            RegisterCallback<PointerMoveEvent>(OnPointerMove);
            RegisterCallback<PointerUpEvent>(OnPointerUp);
            RegisterCallback<PointerCaptureOutEvent>(OnPointerCaptureOut);
            RegisterCallback<KeyDownEvent>(OnKeyDown);
        }

        public void SetCuts(IReadOnlyList<IReadOnlyList<Vector2>> outlinesPixels, int newSelectedIndex, IReadOnlyList<bool> cutHasProblem)
        {
            List<IReadOnlyList<IReadOnlyList<Vector2>>> oneShapePerCut = new List<IReadOnlyList<IReadOnlyList<Vector2>>>();
            int outlineCount = outlinesPixels != null ? outlinesPixels.Count : 0;
            for (int outlineIndex = 0; outlineIndex < outlineCount; outlineIndex++)
            {
                oneShapePerCut.Add(new IReadOnlyList<Vector2>[] { outlinesPixels[outlineIndex] });
            }

            SetCutShapes(oneShapePerCut, newSelectedIndex, cutHasProblem);
        }

        public void SetCutShapes(IReadOnlyList<IReadOnlyList<IReadOnlyList<Vector2>>> shapesPerCut, int newSelectedIndex, IReadOnlyList<bool> cutHasProblem)
        {
            shapesByCut.Clear();
            problems.Clear();
            int cutCount = shapesPerCut != null ? shapesPerCut.Count : 0;
            for (int cutIndex = 0; cutIndex < cutCount; cutIndex++)
            {
                shapesByCut.Add(shapesPerCut[cutIndex]);
                problems.Add(cutHasProblem != null && cutIndex < cutHasProblem.Count && cutHasProblem[cutIndex]);
            }

            selectedIndex = newSelectedIndex;
            Refresh();
        }

        public void Refresh()
        {
            MarkDirtyRepaint();
        }

        private static bool IsCanvasGesture(IPointerEvent pointerEvent)
        {
            return pointerEvent.button == 2 || (pointerEvent.button == 0 && pointerEvent.altKey);
        }

        private bool CanConvert()
        {
            return PixelToElement != null && ElementToPixel != null;
        }

        private void ClearDrawState()
        {
            polygonPointsPixels.Clear();
            dragActive = false;
            hoverKnown = false;
        }

        private void CancelDrawing()
        {
            if (dragActive)
            {
                dragActive = false;
                if (this.HasPointerCapture(dragPointerId))
                {
                    this.ReleasePointer(dragPointerId);
                }
            }

            ClearDrawState();
            MarkDirtyRepaint();
            DrawCancelled?.Invoke();
        }

        private void OnPointerDown(PointerDownEvent pointerEvent)
        {
            if (!CanConvert() || IsCanvasGesture(pointerEvent))
            {
                return;
            }

            if (tool == CutoutCutsDrawTool.None)
            {
                if (pointerEvent.button == 0)
                {
                    TryClickCut(pointerEvent);
                }

                return;
            }

            Focus();
            if (pointerEvent.button == 1)
            {
                CancelDrawing();
                pointerEvent.StopPropagation();
                return;
            }

            if (pointerEvent.button != 0)
            {
                return;
            }

            Vector2 pixel = ElementToPixel(pointerEvent.localPosition);
            hoverPixel = pixel;
            hoverKnown = true;
            if (tool == CutoutCutsDrawTool.Polygon)
            {
                HandlePolygonClick(pointerEvent, pixel);
            }
            else
            {
                dragActive = true;
                dragPointerId = pointerEvent.pointerId;
                dragStartPixel = pixel;
                dragCurrentPixel = pixel;
                this.CapturePointer(pointerEvent.pointerId);
            }

            MarkDirtyRepaint();
            pointerEvent.StopPropagation();
        }

        private void TryClickCut(PointerDownEvent pointerEvent)
        {
            Vector2 pixel = ElementToPixel(pointerEvent.localPosition);
            bool insideSelected = selectedIndex >= 0 && selectedIndex < shapesByCut.Count
                && IsPixelInsideAnyShape(shapesByCut[selectedIndex], pixel);
            if (insideSelected)
            {
                return;
            }

            for (int cutIndex = shapesByCut.Count - 1; cutIndex >= 0; cutIndex--)
            {
                if (cutIndex != selectedIndex && IsPixelInsideAnyShape(shapesByCut[cutIndex], pixel))
                {
                    CutClicked?.Invoke(cutIndex);
                    pointerEvent.StopPropagation();
                    return;
                }
            }
        }

        private static bool IsPixelInsideAnyShape(IReadOnlyList<IReadOnlyList<Vector2>> shapes, Vector2 pixel)
        {
            for (int shapeIndex = 0; shapeIndex < shapes.Count; shapeIndex++)
            {
                if (CutoutAlphaTracer.ContainsPoint(shapes[shapeIndex], pixel))
                {
                    return true;
                }
            }

            return false;
        }

        private void HandlePolygonClick(PointerDownEvent pointerEvent, Vector2 pixel)
        {
            if (pointerEvent.clickCount >= 2)
            {
                TryClosePolygon();
                return;
            }

            if (polygonPointsPixels.Count >= 3)
            {
                Vector2 firstElementPoint = PixelToElement(polygonPointsPixels[0]);
                if (Vector2.Distance(firstElementPoint, pointerEvent.localPosition) <= CloseDistancePoints)
                {
                    TryClosePolygon();
                    return;
                }
            }

            polygonPointsPixels.Add(pixel);
        }

        private void TryClosePolygon()
        {
            if (polygonPointsPixels.Count < 3)
            {
                return;
            }

            List<Vector2> finished = new List<Vector2>(polygonPointsPixels);
            polygonPointsPixels.Clear();
            MarkDirtyRepaint();
            PolygonDrawn?.Invoke(finished);
        }

        private void OnPointerMove(PointerMoveEvent pointerEvent)
        {
            if (!CanConvert() || tool == CutoutCutsDrawTool.None)
            {
                return;
            }

            Vector2 pixel = ElementToPixel(pointerEvent.localPosition);
            hoverPixel = pixel;
            hoverKnown = true;
            if (dragActive)
            {
                dragCurrentPixel = pixel;
                pointerEvent.StopPropagation();
            }

            MarkDirtyRepaint();
        }

        private void OnPointerUp(PointerUpEvent pointerEvent)
        {
            if (!dragActive || pointerEvent.button != 0 || !CanConvert())
            {
                return;
            }

            dragCurrentPixel = ElementToPixel(pointerEvent.localPosition);
            Vector2 startPixel = dragStartPixel;
            Vector2 endPixel = dragCurrentPixel;
            dragActive = false;
            this.ReleasePointer(pointerEvent.pointerId);
            MarkDirtyRepaint();
            pointerEvent.StopPropagation();

            if (tool == CutoutCutsDrawTool.Rectangle)
            {
                Rect rectPixels = Rect.MinMaxRect(
                    Mathf.Min(startPixel.x, endPixel.x),
                    Mathf.Min(startPixel.y, endPixel.y),
                    Mathf.Max(startPixel.x, endPixel.x),
                    Mathf.Max(startPixel.y, endPixel.y));
                if (rectPixels.width >= 1f && rectPixels.height >= 1f)
                {
                    RectangleDrawn?.Invoke(rectPixels);
                }
            }
            else if (tool == CutoutCutsDrawTool.SplitLine)
            {
                float lengthPoints = Vector2.Distance(PixelToElement(startPixel), PixelToElement(endPixel));
                if (lengthPoints >= MinimumSplitLinePoints)
                {
                    SplitLineDrawn?.Invoke(startPixel, endPixel);
                }
            }
        }

        private void OnPointerCaptureOut(PointerCaptureOutEvent pointerEvent)
        {
            if (dragActive)
            {
                dragActive = false;
                MarkDirtyRepaint();
            }
        }

        private void OnKeyDown(KeyDownEvent keyEvent)
        {
            if (tool == CutoutCutsDrawTool.None)
            {
                return;
            }

            if (keyEvent.keyCode == KeyCode.Escape)
            {
                CancelDrawing();
                keyEvent.StopPropagation();
            }
            else if (tool == CutoutCutsDrawTool.Polygon
                && (keyEvent.keyCode == KeyCode.Return || keyEvent.keyCode == KeyCode.KeypadEnter))
            {
                TryClosePolygon();
                keyEvent.StopPropagation();
            }
            else if (tool == CutoutCutsDrawTool.Polygon && keyEvent.keyCode == KeyCode.Backspace)
            {
                if (polygonPointsPixels.Count > 0)
                {
                    polygonPointsPixels.RemoveAt(polygonPointsPixels.Count - 1);
                    MarkDirtyRepaint();
                }

                keyEvent.StopPropagation();
            }
        }

        private void PaintContent(MeshGenerationContext context)
        {
            if (!CanConvert())
            {
                return;
            }

            Painter2D painter = context.painter2D;
            for (int cutIndex = 0; cutIndex < shapesByCut.Count; cutIndex++)
            {
                bool isSelectedCut = cutIndex == selectedIndex;
                bool hasProblem = problems[cutIndex];
                Color color = isSelectedCut ? ToolkitPalette.Selected
                    : hasProblem ? ToolkitPalette.Error : CutColors[cutIndex % CutColors.Length];
                IReadOnlyList<IReadOnlyList<Vector2>> shapes = shapesByCut[cutIndex];
                // The canvas draws and edits the selected cut's first shape; only its other shapes are drawn here.
                int firstShapeToDraw = isSelectedCut ? 1 : 0;
                for (int shapeIndex = firstShapeToDraw; shapeIndex < shapes.Count; shapeIndex++)
                {
                    StrokePolyline(painter, shapes[shapeIndex], true, color, hasProblem ? ProblemOutlineWidthPoints : OutlineWidthPoints);
                }
            }

            PaintDrawState(painter);
        }

        private void PaintDrawState(Painter2D painter)
        {
            if (tool == CutoutCutsDrawTool.Polygon)
            {
                List<Vector2> path = new List<Vector2>(polygonPointsPixels);
                if (hoverKnown && path.Count > 0)
                {
                    path.Add(hoverPixel);
                }

                StrokePolyline(painter, path, false, ToolkitPalette.Selected, DrawWidthPoints);
                painter.fillColor = ToolkitPalette.Selected;
                for (int pointIndex = 0; pointIndex < polygonPointsPixels.Count; pointIndex++)
                {
                    float radius = pointIndex == 0 && polygonPointsPixels.Count >= 3 ? CloseDistancePoints * 0.5f : PointMarkerRadiusPoints;
                    FillCircle(painter, PixelToElement(polygonPointsPixels[pointIndex]), radius);
                }
            }
            else if (dragActive && tool == CutoutCutsDrawTool.Rectangle)
            {
                Vector2 startElement = PixelToElement(dragStartPixel);
                Vector2 currentElement = PixelToElement(dragCurrentPixel);
                List<Vector2> corners = new List<Vector2>
                {
                    startElement,
                    new Vector2(currentElement.x, startElement.y),
                    currentElement,
                    new Vector2(startElement.x, currentElement.y),
                };
                painter.fillColor = ToolkitPalette.BoxSelectFill;
                TracePolyline(painter, corners, true);
                painter.Fill();
                StrokeElementPolyline(painter, corners, true, ToolkitPalette.BoxSelectOutline, 1f);
            }
            else if (dragActive && tool == CutoutCutsDrawTool.SplitLine)
            {
                List<Vector2> line = new List<Vector2> { PixelToElement(dragStartPixel), PixelToElement(dragCurrentPixel) };
                StrokeElementPolyline(painter, line, false, ToolkitPalette.Selected, DrawWidthPoints);
            }
        }

        private void StrokePolyline(Painter2D painter, IReadOnlyList<Vector2> pointsPixels, bool closed, Color color, float width)
        {
            if (pointsPixels == null || pointsPixels.Count < 2)
            {
                return;
            }

            List<Vector2> elementPoints = new List<Vector2>(pointsPixels.Count);
            for (int pointIndex = 0; pointIndex < pointsPixels.Count; pointIndex++)
            {
                elementPoints.Add(PixelToElement(pointsPixels[pointIndex]));
            }

            StrokeElementPolyline(painter, elementPoints, closed, color, width);
        }

        private static void StrokeElementPolyline(Painter2D painter, IReadOnlyList<Vector2> elementPoints, bool closed, Color color, float width)
        {
            painter.strokeColor = color;
            painter.lineWidth = width;
            TracePolyline(painter, elementPoints, closed);
            painter.Stroke();
        }

        private static void TracePolyline(Painter2D painter, IReadOnlyList<Vector2> elementPoints, bool closed)
        {
            painter.BeginPath();
            painter.MoveTo(elementPoints[0]);
            for (int pointIndex = 1; pointIndex < elementPoints.Count; pointIndex++)
            {
                painter.LineTo(elementPoints[pointIndex]);
            }

            if (closed)
            {
                painter.ClosePath();
            }
        }

        private static void FillCircle(Painter2D painter, Vector2 centre, float radius)
        {
            painter.BeginPath();
            painter.Arc(centre, radius, 0f, 360f);
            painter.Fill();
        }
    }
}
