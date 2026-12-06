#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

public enum TerrainWorldCanvasMode
{
    Open,
    Paint,
    Select
}

// One painted element for the whole world rectangle; width follows the column, cells stay square.
public sealed class TerrainWorldCanvasElement : VisualElement
{
    const float FallbackCellSizePixels = 14f;
    const float OutlineMinimumCellSizePixels = 5f;
    const float WorldBoundsLineWidth = 2f;
    const float MarkerInsetFraction = 0.25f;

    public static readonly Color EmptyColor = new Color(0.14f, 0.14f, 0.14f, 1f);
    public static readonly Color ExistsColor = new Color(0.35f, 0.55f, 0.35f, 1f);
    public static readonly Color OpenColor = new Color(0.30f, 0.60f, 0.95f, 1f);
    public static readonly Color UnsavedColor = new Color(0.95f, 0.70f, 0.20f, 1f);
    public static readonly Color PlusColor = new Color(0.55f, 0.85f, 0.55f, 1f);
    static readonly Color CellOutlineColor = new Color(0.30f, 0.30f, 0.30f, 1f);
    static readonly Color WorldBoundsColor = new Color(0.85f, 0.85f, 0.85f, 1f);
    static readonly Color HoverColor = new Color(1f, 1f, 1f, 0.35f);

    public Func<Vector2Int, TerrainTileCellState> StateOfCell;
    public Func<Vector2Int, Color?> BiomeColourOfCell;
    public Func<Vector2Int, bool> IsCellLocked;

    public event Action<Vector2Int> CellPrimaryClicked;
    public event Action<Vector2Int> CellSecondaryClicked;
    public event Action<Vector2Int> CellDoubleClicked;
    public event Action HoverChanged;
    public event Action SelectionChanged;
    public event Action<List<Vector2Int>> cellsDragSelected;
    public event Action PaintStrokeBegan;
    public event Action<List<Vector2Int>> PaintCellsVisited;
    public event Action PaintStrokeEnded;

    Vector2Int originTile = new Vector2Int(-15, -15);
    int countX = 30;
    int countZ = 30;
    float cellSizePixels = FallbackCellSizePixels;
    TerrainWorldCanvasMode mode = TerrainWorldCanvasMode.Open;
    bool isHovering;
    Vector2Int hoveredCell;

    readonly HashSet<Vector2Int> selectedCells = new HashSet<Vector2Int>();
    readonly Label dragCountLabel;

    // Open mode: creatable-cell rectangle.
    bool isDragArmed;
    bool isDragSpanningCells;
    // Select mode: selection rectangle.
    bool isSelectArmed;
    bool isSelectSpanningCells;
    bool isSelectAdditive;
    // Paint mode.
    bool isPainting;
    Vector2Int lastPaintCell;
    readonly HashSet<Vector2Int> paintedCellsInStroke = new HashSet<Vector2Int>();

    int activePointerId;
    Vector2Int dragAnchorCell;
    Vector2Int dragCurrentCell;

    public bool IsHovering => isHovering;
    public Vector2Int HoveredCell => hoveredCell;
    public IReadOnlyCollection<Vector2Int> SelectedCells => selectedCells;

    public TerrainWorldCanvasMode Mode
    {
        get { return mode; }
        set
        {
            if (mode == value) return;
            CancelAllGestures();
            mode = value;
            MarkDirtyRepaint();
        }
    }

    public TerrainWorldCanvasElement()
    {
        AddToClassList("terrain-world-canvas");
        generateVisualContent += DrawMap;
        RegisterCallback<GeometryChangedEvent>(OnGeometryChanged);
        RegisterCallback<PointerMoveEvent>(OnPointerMove);
        RegisterCallback<PointerLeaveEvent>(OnPointerLeave);
        RegisterCallback<PointerDownEvent>(OnPointerDown);
        RegisterCallback<PointerUpEvent>(OnPointerUp);
        RegisterCallback<PointerCaptureOutEvent>(OnPointerCaptureOut);
        RegisterCallback<KeyDownEvent>(OnKeyDown);
        focusable = true;

        dragCountLabel = new Label();
        dragCountLabel.pickingMode = PickingMode.Ignore;
        dragCountLabel.style.position = Position.Absolute;
        dragCountLabel.style.display = DisplayStyle.None;
        dragCountLabel.style.color = PlusColor;
        dragCountLabel.style.backgroundColor = EmptyColor;
        dragCountLabel.style.paddingLeft = 4f;
        dragCountLabel.style.paddingRight = 4f;
        Add(dragCountLabel);

        style.width = new Length(100f, LengthUnit.Percent);
        style.flexGrow = 0f;
        style.flexShrink = 0f;
        RecomputeCellSize();
    }

    public void Configure(Vector2Int newOriginTile, int newCountX, int newCountZ)
    {
        originTile = newOriginTile;
        countX = Mathf.Max(1, newCountX);
        countZ = Mathf.Max(1, newCountZ);
        RecomputeCellSize();
        MarkDirtyRepaint();
    }

    void OnGeometryChanged(GeometryChangedEvent geometryEvent)
    {
        RecomputeCellSize();
        MarkDirtyRepaint();
    }

    void RecomputeCellSize()
    {
        float width = resolvedStyle.width;
        float newCellSize = (float.IsNaN(width) || width <= 0f) ? FallbackCellSizePixels : width / countX;
        cellSizePixels = newCellSize;
        float newHeight = newCellSize * countZ;
        if (!Mathf.Approximately(style.height.value.value, newHeight) || style.height.value.unit != LengthUnit.Pixel)
            style.height = newHeight;
    }

    public void SetSelection(IEnumerable<Vector2Int> cells)
    {
        HashSet<Vector2Int> incoming = new HashSet<Vector2Int>();
        if (cells != null)
            foreach (Vector2Int cell in cells) incoming.Add(cell);
        if (incoming.SetEquals(selectedCells)) return;
        selectedCells.Clear();
        selectedCells.UnionWith(incoming);
        MarkDirtyRepaint();
        SelectionChanged?.Invoke();
    }

    public void ClearSelection()
    {
        if (selectedCells.Count == 0) return;
        selectedCells.Clear();
        MarkDirtyRepaint();
        SelectionChanged?.Invoke();
    }

    Vector2 CellTopLeft(Vector2Int cell)
    {
        int column = cell.x - originTile.x;
        int row = countZ - 1 - (cell.y - originTile.y);
        return new Vector2(column * cellSizePixels, row * cellSizePixels);
    }

    bool TryCellAt(Vector2 localPosition, out Vector2Int cell)
    {
        int column = Mathf.FloorToInt(localPosition.x / cellSizePixels);
        int row = Mathf.FloorToInt(localPosition.y / cellSizePixels);
        cell = new Vector2Int(originTile.x + column, originTile.y + (countZ - 1 - row));
        return column >= 0 && column < countX && row >= 0 && row < countZ;
    }

    Vector2Int CellAtClamped(Vector2 localPosition)
    {
        int column = Mathf.Clamp(Mathf.FloorToInt(localPosition.x / cellSizePixels), 0, countX - 1);
        int row = Mathf.Clamp(Mathf.FloorToInt(localPosition.y / cellSizePixels), 0, countZ - 1);
        return new Vector2Int(originTile.x + column, originTile.y + (countZ - 1 - row));
    }

    TerrainTileCellState StateOf(Vector2Int cell)
    {
        return StateOfCell != null ? StateOfCell(cell) : TerrainTileCellState.Empty;
    }

    bool IsPlusCell(Vector2Int cell)
    {
        if (StateOf(cell) != TerrainTileCellState.Empty) return false;
        return StateOf(cell + Vector2Int.right) != TerrainTileCellState.Empty
            || StateOf(cell + Vector2Int.left) != TerrainTileCellState.Empty
            || StateOf(cell + Vector2Int.up) != TerrainTileCellState.Empty
            || StateOf(cell + Vector2Int.down) != TerrainTileCellState.Empty;
    }

    public bool IsCreatableCell(Vector2Int cell)
    {
        bool insideWorld = cell.x >= originTile.x && cell.x < originTile.x + countX
            && cell.y >= originTile.y && cell.y < originTile.y + countZ;
        return insideWorld && IsPlusCell(cell);
    }

    static Color MarkerColorOf(TerrainTileCellState state)
    {
        switch (state)
        {
            case TerrainTileCellState.Exists: return ExistsColor;
            case TerrainTileCellState.Open: return OpenColor;
            default: return UnsavedColor;
        }
    }

    static void FillRectangle(Painter2D painter, Vector2 topLeft, float width, float height, Color color)
    {
        painter.fillColor = color;
        painter.BeginPath();
        painter.MoveTo(topLeft);
        painter.LineTo(topLeft + new Vector2(width, 0f));
        painter.LineTo(topLeft + new Vector2(width, height));
        painter.LineTo(topLeft + new Vector2(0f, height));
        painter.ClosePath();
        painter.Fill();
    }

    static void StrokeRectangle(Painter2D painter, Vector2 topLeft, float width, float height, Color color, float lineWidth)
    {
        painter.strokeColor = color;
        painter.lineWidth = lineWidth;
        painter.BeginPath();
        painter.MoveTo(topLeft);
        painter.LineTo(topLeft + new Vector2(width, 0f));
        painter.LineTo(topLeft + new Vector2(width, height));
        painter.LineTo(topLeft + new Vector2(0f, height));
        painter.ClosePath();
        painter.Stroke();
    }

    void DrawMap(MeshGenerationContext context)
    {
        Painter2D painter = context.painter2D;
        bool drawOutlines = cellSizePixels >= OutlineMinimumCellSizePixels;
        float markerInset = cellSizePixels * MarkerInsetFraction;
        float markerSize = cellSizePixels - markerInset * 2f;
        float lockSize = Mathf.Max(2f, cellSizePixels * 0.3f);
        for (int column = 0; column < countX; column++)
        {
            for (int row = 0; row < countZ; row++)
            {
                Vector2Int cell = new Vector2Int(originTile.x + column, originTile.y + (countZ - 1 - row));
                Vector2 topLeft = new Vector2(column * cellSizePixels, row * cellSizePixels);
                TerrainTileCellState state = StateOf(cell);
                Color? biomeColour = BiomeColourOfCell != null ? BiomeColourOfCell(cell) : null;
                FillRectangle(painter, topLeft, cellSizePixels, cellSizePixels, biomeColour.HasValue ? biomeColour.Value : EmptyColor);
                if (drawOutlines) StrokeRectangle(painter, topLeft, cellSizePixels, cellSizePixels, CellOutlineColor, 1f);
                if (state != TerrainTileCellState.Empty)
                    FillRectangle(painter, topLeft + new Vector2(markerInset, markerInset), markerSize, markerSize, MarkerColorOf(state));
                else if (IsPlusCell(cell)) DrawPlus(painter, topLeft);
                if (IsCellLocked != null && IsCellLocked(cell))
                    FillRectangle(painter, topLeft, lockSize, lockSize, WorldBoundsColor);
            }
        }

        foreach (Vector2Int selectedCell in selectedCells)
        {
            int column = selectedCell.x - originTile.x;
            int row = countZ - 1 - (selectedCell.y - originTile.y);
            if (column < 0 || column >= countX || row < 0 || row >= countZ) continue;
            StrokeRectangle(painter, new Vector2(column * cellSizePixels + 1f, row * cellSizePixels + 1f),
                cellSizePixels - 2f, cellSizePixels - 2f, PlusColor, 2f);
        }

        if ((isDragArmed && isDragSpanningCells) || (isSelectArmed && isSelectSpanningCells)) DrawDragRectangle(painter);
        else if (isHovering)
            FillRectangle(painter, CellTopLeft(hoveredCell), cellSizePixels, cellSizePixels, HoverColor);

        float inset = WorldBoundsLineWidth * 0.5f;
        StrokeRectangle(painter, new Vector2(inset, inset), countX * cellSizePixels - WorldBoundsLineWidth, countZ * cellSizePixels - WorldBoundsLineWidth, WorldBoundsColor, WorldBoundsLineWidth);
    }

    void DrawPlus(Painter2D painter, Vector2 topLeft)
    {
        float middle = cellSizePixels * 0.5f;
        float arm = cellSizePixels * 0.25f;
        painter.strokeColor = PlusColor;
        painter.lineWidth = 2f;
        painter.BeginPath();
        painter.MoveTo(topLeft + new Vector2(middle - arm, middle));
        painter.LineTo(topLeft + new Vector2(middle + arm, middle));
        painter.MoveTo(topLeft + new Vector2(middle, middle - arm));
        painter.LineTo(topLeft + new Vector2(middle, middle + arm));
        painter.Stroke();
    }

    void DrawDragRectangle(Painter2D painter)
    {
        Vector2 anchorTopLeft = CellTopLeft(dragAnchorCell);
        Vector2 currentTopLeft = CellTopLeft(dragCurrentCell);
        Vector2 rectangleTopLeft = new Vector2(Mathf.Min(anchorTopLeft.x, currentTopLeft.x), Mathf.Min(anchorTopLeft.y, currentTopLeft.y));
        float width = Mathf.Abs(anchorTopLeft.x - currentTopLeft.x) + cellSizePixels;
        float height = Mathf.Abs(anchorTopLeft.y - currentTopLeft.y) + cellSizePixels;
        FillRectangle(painter, rectangleTopLeft, width, height, HoverColor);
        StrokeRectangle(painter, rectangleTopLeft, width, height, PlusColor, 2f);
    }

    void OnPointerLeave(PointerLeaveEvent pointerEvent)
    {
        if (!isHovering) return;
        isHovering = false;
        MarkDirtyRepaint();
        HoverChanged?.Invoke();
    }

    void OnPointerMove(PointerMoveEvent pointerEvent)
    {
        Vector2Int cell;
        bool insideMap = TryCellAt(pointerEvent.localPosition, out cell);
        if (insideMap != isHovering || (insideMap && cell != hoveredCell))
        {
            isHovering = insideMap;
            hoveredCell = cell;
            MarkDirtyRepaint();
            HoverChanged?.Invoke();
        }

        if (isPainting) ContinuePaintStroke(pointerEvent.localPosition);
        else if (isDragArmed || isSelectArmed) ContinueRectangleDrag(pointerEvent.localPosition);
    }

    void OnPointerDown(PointerDownEvent pointerEvent)
    {
        if (isDragArmed || isSelectArmed || isPainting)
        {
            if (pointerEvent.button == 1) CancelAllGestures();
            return;
        }

        Vector2Int cell;
        if (!TryCellAt(pointerEvent.localPosition, out cell)) return;

        if (pointerEvent.button == 1)
        {
            CellSecondaryClicked?.Invoke(cell);
            return;
        }
        if (pointerEvent.button != 0) return;

        if (pointerEvent.clickCount == 2 && mode != TerrainWorldCanvasMode.Paint)
        {
            CellDoubleClicked?.Invoke(cell);
            return;
        }

        activePointerId = pointerEvent.pointerId;
        dragAnchorCell = cell;
        dragCurrentCell = cell;
        switch (mode)
        {
            case TerrainWorldCanvasMode.Open:
                if (!IsCreatableCell(cell))
                {
                    CellPrimaryClicked?.Invoke(cell);
                    return;
                }
                // A creatable cell waits for pointer up: no movement past one cell is a plain click.
                isDragArmed = true;
                isDragSpanningCells = false;
                break;
            case TerrainWorldCanvasMode.Select:
                isSelectArmed = true;
                isSelectSpanningCells = false;
                isSelectAdditive = pointerEvent.shiftKey;
                break;
            case TerrainWorldCanvasMode.Paint:
                isPainting = true;
                paintedCellsInStroke.Clear();
                paintedCellsInStroke.Add(cell);
                lastPaintCell = cell;
                PaintStrokeBegan?.Invoke();
                PaintCellsVisited?.Invoke(new List<Vector2Int> { cell });
                break;
        }
        this.CapturePointer(activePointerId);
        Focus();
        pointerEvent.StopPropagation();
    }

    void ContinuePaintStroke(Vector2 localPosition)
    {
        Vector2Int cell;
        if (!TryCellAt(localPosition, out cell)) return;
        if (cell == lastPaintCell) return;
        List<Vector2Int> newCells = new List<Vector2Int>();
        foreach (Vector2Int segmentCell in CellsAlongSegment(lastPaintCell, cell))
            if (paintedCellsInStroke.Add(segmentCell)) newCells.Add(segmentCell);
        lastPaintCell = cell;
        if (newCells.Count > 0) PaintCellsVisited?.Invoke(newCells);
    }

    static IEnumerable<Vector2Int> CellsAlongSegment(Vector2Int from, Vector2Int to)
    {
        int deltaX = Mathf.Abs(to.x - from.x);
        int deltaY = Mathf.Abs(to.y - from.y);
        int stepX = from.x < to.x ? 1 : -1;
        int stepY = from.y < to.y ? 1 : -1;
        int error = deltaX - deltaY;
        int cellX = from.x;
        int cellY = from.y;
        while (true)
        {
            yield return new Vector2Int(cellX, cellY);
            if (cellX == to.x && cellY == to.y) yield break;
            int doubledError = error * 2;
            if (doubledError > -deltaY)
            {
                error -= deltaY;
                cellX += stepX;
            }
            if (doubledError < deltaX)
            {
                error += deltaX;
                cellY += stepY;
            }
        }
    }

    void ContinueRectangleDrag(Vector2 localPosition)
    {
        Vector2Int cell = CellAtClamped(localPosition);
        bool isSpanning = isDragArmed ? isDragSpanningCells : isSelectSpanningCells;
        if (cell != dragCurrentCell || !isSpanning)
        {
            dragCurrentCell = cell;
            if (cell != dragAnchorCell)
            {
                if (isDragArmed) isDragSpanningCells = true;
                else isSelectSpanningCells = true;
            }
            if (isDragArmed) UpdateDragCountLabel(localPosition);
            MarkDirtyRepaint();
        }
        else if (isDragArmed && isDragSpanningCells) UpdateDragCountLabel(localPosition);
    }

    void OnPointerUp(PointerUpEvent pointerEvent)
    {
        if (pointerEvent.button != 0) return;
        if (isPainting)
        {
            EndPaintStroke();
            return;
        }
        if (isSelectArmed)
        {
            FinishSelectGesture();
            return;
        }
        if (!isDragArmed) return;
        bool wasSpanningCells = isDragSpanningCells;
        Vector2Int anchorCell = dragAnchorCell;
        List<Vector2Int> cellsToCreate = CellsInDragRectangle(true);
        CancelAllGestures();
        if (!wasSpanningCells) CellPrimaryClicked?.Invoke(anchorCell);
        else if (cellsToCreate.Count > 0) cellsDragSelected?.Invoke(cellsToCreate);
    }

    void FinishSelectGesture()
    {
        bool wasSpanningCells = isSelectSpanningCells;
        bool wasAdditive = isSelectAdditive;
        Vector2Int anchorCell = dragAnchorCell;
        List<Vector2Int> cellsInRectangle = CellsInDragRectangle(false);
        CancelAllGestures();

        HashSet<Vector2Int> result = new HashSet<Vector2Int>();
        if (wasAdditive) result.UnionWith(selectedCells);
        if (!wasSpanningCells)
        {
            if (wasAdditive && !result.Add(anchorCell)) result.Remove(anchorCell);
            else result.Add(anchorCell);
        }
        else result.UnionWith(cellsInRectangle);
        SetSelection(result);
    }

    void OnPointerCaptureOut(PointerCaptureOutEvent captureEvent)
    {
        CancelAllGestures();
    }

    void OnKeyDown(KeyDownEvent keyEvent)
    {
        if ((isDragArmed || isSelectArmed) && keyEvent.keyCode == KeyCode.Escape)
        {
            CancelAllGestures();
            keyEvent.StopPropagation();
        }
    }

    void EndPaintStroke()
    {
        if (!isPainting) return;
        isPainting = false;
        paintedCellsInStroke.Clear();
        if (this.HasPointerCapture(activePointerId)) this.ReleasePointer(activePointerId);
        PaintStrokeEnded?.Invoke();
    }

    void CancelAllGestures()
    {
        bool hadRectangleGesture = isDragArmed || isSelectArmed;
        isDragArmed = false;
        isDragSpanningCells = false;
        isSelectArmed = false;
        isSelectSpanningCells = false;
        dragCountLabel.style.display = DisplayStyle.None;
        if (hadRectangleGesture && this.HasPointerCapture(activePointerId)) this.ReleasePointer(activePointerId);
        EndPaintStroke();
        MarkDirtyRepaint();
    }

    List<Vector2Int> CellsInDragRectangle(bool emptyCellsOnly)
    {
        List<Vector2Int> cells = new List<Vector2Int>();
        int minX = Mathf.Min(dragAnchorCell.x, dragCurrentCell.x);
        int maxX = Mathf.Max(dragAnchorCell.x, dragCurrentCell.x);
        int minZ = Mathf.Min(dragAnchorCell.y, dragCurrentCell.y);
        int maxZ = Mathf.Max(dragAnchorCell.y, dragCurrentCell.y);
        for (int cellZ = minZ; cellZ <= maxZ; cellZ++)
            for (int cellX = minX; cellX <= maxX; cellX++)
            {
                Vector2Int cell = new Vector2Int(cellX, cellZ);
                if (!emptyCellsOnly || StateOf(cell) == TerrainTileCellState.Empty) cells.Add(cell);
            }
        return cells;
    }

    void UpdateDragCountLabel(Vector2 localPosition)
    {
        int tileCount = CellsInDragRectangle(true).Count;
        dragCountLabel.text = tileCount + (tileCount == 1 ? " tile" : " tiles");
        dragCountLabel.style.left = localPosition.x + 12f;
        dragCountLabel.style.top = localPosition.y + 12f;
        dragCountLabel.style.display = DisplayStyle.Flex;
    }
}
#endif
