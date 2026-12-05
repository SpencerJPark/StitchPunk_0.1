#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

public sealed class TerrainBiomeBandStrip : VisualElement
{
    public const int ColourCount = 8;
    public const float MinimumBandWidth01 = 0.02f;

    const float HandleGrabRadiusPixels = 6f;
    const float HandleBarWidthPixels = 2f;
    const float HandleGripSizePixels = 8f;

    static readonly CustomStyleProperty<Color> HandleColourProperty = new CustomStyleProperty<Color>("--terrain-look-biome-handle");
    static readonly CustomStyleProperty<Color>[] BandColourProperties = CreateBandColourProperties();

    public event Action<int, float> BoundaryMoved;
    public event Action BoundaryDragFinished;
    public event Action ColoursResolved;

    readonly List<float> upperBounds = new List<float>();
    readonly Color[] bandColours = new Color[ColourCount];
    Color handleColour;
    bool coloursAreResolved;
    int draggedBoundaryIndex = -1;
    int dragPointerId = -1;

    public TerrainBiomeBandStrip()
    {
        AddToClassList("terrain-look-biome-strip");
        generateVisualContent += DrawStrip;
        RegisterCallback<CustomStyleResolvedEvent>(OnCustomStyleResolved);
        RegisterCallback<PointerDownEvent>(OnPointerDown);
        RegisterCallback<PointerMoveEvent>(OnPointerMove);
        RegisterCallback<PointerUpEvent>(OnPointerUp);
        RegisterCallback<PointerCaptureOutEvent>(OnPointerCaptureOut);
    }

    public void SetBoundaries(IReadOnlyList<float> upperBounds01)
    {
        upperBounds.Clear();
        if (upperBounds01 != null)
            for (int index = 0; index < upperBounds01.Count; index++) upperBounds.Add(upperBounds01[index]);
        MarkDirtyRepaint();
    }

    public bool TryGetBandColour(int bandIndex, out Color colour)
    {
        colour = coloursAreResolved ? bandColours[Mathf.Abs(bandIndex) % ColourCount] : default;
        return coloursAreResolved;
    }

    static CustomStyleProperty<Color>[] CreateBandColourProperties()
    {
        CustomStyleProperty<Color>[] properties = new CustomStyleProperty<Color>[ColourCount];
        for (int index = 0; index < ColourCount; index++)
            properties[index] = new CustomStyleProperty<Color>("--terrain-look-biome-band-" + index);
        return properties;
    }

    void OnCustomStyleResolved(CustomStyleResolvedEvent resolvedEvent)
    {
        bool allResolved = true;
        for (int index = 0; index < ColourCount; index++)
        {
            Color resolved;
            if (resolvedEvent.customStyle.TryGetValue(BandColourProperties[index], out resolved)) bandColours[index] = resolved;
            else allResolved = false;
        }

        Color resolvedHandle;
        if (resolvedEvent.customStyle.TryGetValue(HandleColourProperty, out resolvedHandle)) handleColour = resolvedHandle;
        else allResolved = false;

        coloursAreResolved = allResolved;
        MarkDirtyRepaint();
        if (allResolved) ColoursResolved?.Invoke();
    }

    void DrawStrip(MeshGenerationContext context)
    {
        if (!coloursAreResolved || upperBounds.Count == 0) return;
        Painter2D painter = context.painter2D;
        float width = contentRect.width;
        float height = contentRect.height;

        float lowerPixels = 0f;
        for (int bandIndex = 0; bandIndex < upperBounds.Count; bandIndex++)
        {
            float upperPixels = Mathf.Clamp01(upperBounds[bandIndex]) * width;
            FillRectangle(painter, lowerPixels, 0f, upperPixels - lowerPixels, height, bandColours[bandIndex % ColourCount]);
            lowerPixels = upperPixels;
        }

        for (int boundaryIndex = 0; boundaryIndex < upperBounds.Count - 1; boundaryIndex++)
        {
            float centrePixels = upperBounds[boundaryIndex] * width;
            FillRectangle(painter, centrePixels - HandleBarWidthPixels * 0.5f, 0f, HandleBarWidthPixels, height, handleColour);
            FillRectangle(painter, centrePixels - HandleGripSizePixels * 0.5f, (height - HandleGripSizePixels) * 0.5f, HandleGripSizePixels, HandleGripSizePixels, handleColour);
        }
    }

    static void FillRectangle(Painter2D painter, float left, float top, float width, float height, Color colour)
    {
        if (width <= 0f) return;
        painter.fillColor = colour;
        painter.BeginPath();
        painter.MoveTo(new Vector2(left, top));
        painter.LineTo(new Vector2(left + width, top));
        painter.LineTo(new Vector2(left + width, top + height));
        painter.LineTo(new Vector2(left, top + height));
        painter.ClosePath();
        painter.Fill();
    }

    int FindBoundaryNear(float localX)
    {
        float width = contentRect.width;
        int nearestIndex = -1;
        float nearestDistance = HandleGrabRadiusPixels;
        for (int boundaryIndex = 0; boundaryIndex < upperBounds.Count - 1; boundaryIndex++)
        {
            float distance = Mathf.Abs(upperBounds[boundaryIndex] * width - localX);
            if (distance > nearestDistance) continue;
            nearestDistance = distance;
            nearestIndex = boundaryIndex;
        }
        return nearestIndex;
    }

    void OnPointerDown(PointerDownEvent pointerEvent)
    {
        if (pointerEvent.button != 0) return;
        int boundaryIndex = FindBoundaryNear(pointerEvent.localPosition.x);
        if (boundaryIndex < 0) return;
        draggedBoundaryIndex = boundaryIndex;
        dragPointerId = pointerEvent.pointerId;
        this.CapturePointer(dragPointerId);
        pointerEvent.StopPropagation();
    }

    void OnPointerMove(PointerMoveEvent pointerEvent)
    {
        if (draggedBoundaryIndex < 0 || contentRect.width <= 0f) return;
        float lowerLimit = draggedBoundaryIndex > 0 ? upperBounds[draggedBoundaryIndex - 1] + MinimumBandWidth01 : MinimumBandWidth01;
        float upperLimit = upperBounds[draggedBoundaryIndex + 1] - MinimumBandWidth01;
        float moved = Mathf.Clamp(pointerEvent.localPosition.x / contentRect.width, lowerLimit, Mathf.Max(lowerLimit, upperLimit));
        upperBounds[draggedBoundaryIndex] = moved;
        MarkDirtyRepaint();
        BoundaryMoved?.Invoke(draggedBoundaryIndex, moved);
        pointerEvent.StopPropagation();
    }

    void OnPointerUp(PointerUpEvent pointerEvent)
    {
        if (draggedBoundaryIndex < 0) return;
        FinishDrag();
        pointerEvent.StopPropagation();
    }

    void OnPointerCaptureOut(PointerCaptureOutEvent captureEvent)
    {
        if (draggedBoundaryIndex >= 0) FinishDrag();
    }

    void FinishDrag()
    {
        int releasedPointerId = dragPointerId;
        draggedBoundaryIndex = -1;
        dragPointerId = -1;
        if (this.HasPointerCapture(releasedPointerId)) this.ReleasePointer(releasedPointerId);
        BoundaryDragFinished?.Invoke();
    }
}
#endif
