using System.Collections.Generic;
using Unity.Mathematics;

// The plateau brush's ground truth (MC-D11a): outlines and brush dabs are drawn into one cell mask, and the mask is traced back
// into closed outlines with a control point every few metres. Grow, carve, merge and split all fall out of the same two steps.
public sealed class TerrainPlateauFootprint
{
    public const float CellSizeMetres = 0.5f;
    public const float ControlPointSpacingMetres = 8f;
    public const int MinimumControlPointCount = 5;

    private const int ContourSmoothingPasses = 3;

    private readonly float2 minimumCornerWorld;
    private readonly int cellsWide;
    private readonly int cellsDeep;
    private readonly bool[] filled;

    public TerrainPlateauFootprint(float2 boundsMinimumWorld, float2 boundsMaximumWorld)
    {
        // One empty cell all round, so every outline closes inside the mask.
        minimumCornerWorld = math.floor(boundsMinimumWorld / CellSizeMetres) * CellSizeMetres - CellSizeMetres;
        cellsWide = math.max(1, (int)math.ceil((boundsMaximumWorld.x - minimumCornerWorld.x) / CellSizeMetres) + 1);
        cellsDeep = math.max(1, (int)math.ceil((boundsMaximumWorld.y - minimumCornerWorld.y) / CellSizeMetres) + 1);
        filled = new bool[cellsWide * cellsDeep];
    }

    private TerrainPlateauFootprint(TerrainPlateauFootprint sameBoundsAs)
    {
        minimumCornerWorld = sameBoundsAs.minimumCornerWorld;
        cellsWide = sameBoundsAs.cellsWide;
        cellsDeep = sameBoundsAs.cellsDeep;
        filled = new bool[cellsWide * cellsDeep];
    }

    public TerrainPlateauFootprint EmptyWithSameBounds()
    {
        return new TerrainPlateauFootprint(this);
    }

    public bool IsEmpty
    {
        get
        {
            for (int cellIndex = 0; cellIndex < filled.Length; cellIndex++)
                if (filled[cellIndex]) return false;
            return true;
        }
    }

    // Both masks must come from the same bounds (EmptyWithSameBounds).
    public void KeepOnlyWhereAlsoFilledIn(TerrainPlateauFootprint other)
    {
        for (int cellIndex = 0; cellIndex < filled.Length; cellIndex++) filled[cellIndex] = filled[cellIndex] && other.filled[cellIndex];
    }

    public void ClearWhereFilledIn(TerrainPlateauFootprint other)
    {
        for (int cellIndex = 0; cellIndex < filled.Length; cellIndex++) filled[cellIndex] = filled[cellIndex] && !other.filled[cellIndex];
    }

    public int FilledCellCount
    {
        get
        {
            int count = 0;
            for (int cellIndex = 0; cellIndex < filled.Length; cellIndex++)
                if (filled[cellIndex]) count++;
            return count;
        }
    }

    public bool IsFilledAt(float2 worldPoint)
    {
        int cellX = (int)math.floor((worldPoint.x - minimumCornerWorld.x) / CellSizeMetres);
        int cellZ = (int)math.floor((worldPoint.y - minimumCornerWorld.y) / CellSizeMetres);
        return cellX >= 0 && cellZ >= 0 && cellX < cellsWide && cellZ < cellsDeep && filled[cellZ * cellsWide + cellX];
    }

    public void StampPolygon(IReadOnlyList<float2> polygonWorld, bool fill)
    {
        if (polygonWorld == null || polygonWorld.Count < 3) return;
        List<float> crossings = new List<float>();
        for (int cellZ = 0; cellZ < cellsDeep; cellZ++)
        {
            float rowWorldZ = minimumCornerWorld.y + (cellZ + 0.5f) * CellSizeMetres;
            crossings.Clear();
            for (int pointIndex = 0, previousIndex = polygonWorld.Count - 1; pointIndex < polygonWorld.Count; previousIndex = pointIndex++)
            {
                float2 current = polygonWorld[pointIndex];
                float2 previous = polygonWorld[previousIndex];
                if ((current.y > rowWorldZ) == (previous.y > rowWorldZ)) continue;
                crossings.Add((previous.x - current.x) * (rowWorldZ - current.y) / (previous.y - current.y) + current.x);
            }
            crossings.Sort();
            for (int crossingIndex = 0; crossingIndex + 1 < crossings.Count; crossingIndex += 2)
            {
                int firstCell = math.max(0, (int)math.ceil((crossings[crossingIndex] - minimumCornerWorld.x) / CellSizeMetres - 0.5f));
                int lastCell = math.min(cellsWide - 1, (int)math.ceil((crossings[crossingIndex + 1] - minimumCornerWorld.x) / CellSizeMetres - 0.5f) - 1);
                for (int cellX = firstCell; cellX <= lastCell; cellX++) filled[cellZ * cellsWide + cellX] = fill;
            }
        }
    }

    public void StampDisc(float2 centreWorld, float radiusMetres, bool fill)
    {
        int firstCellX = math.max(0, (int)math.floor((centreWorld.x - radiusMetres - minimumCornerWorld.x) / CellSizeMetres));
        int lastCellX = math.min(cellsWide - 1, (int)math.ceil((centreWorld.x + radiusMetres - minimumCornerWorld.x) / CellSizeMetres));
        int firstCellZ = math.max(0, (int)math.floor((centreWorld.y - radiusMetres - minimumCornerWorld.y) / CellSizeMetres));
        int lastCellZ = math.min(cellsDeep - 1, (int)math.ceil((centreWorld.y + radiusMetres - minimumCornerWorld.y) / CellSizeMetres));
        float radiusSquared = radiusMetres * radiusMetres;
        for (int cellZ = firstCellZ; cellZ <= lastCellZ; cellZ++)
        {
            for (int cellX = firstCellX; cellX <= lastCellX; cellX++)
            {
                float2 cellCentre = minimumCornerWorld + (new float2(cellX, cellZ) + 0.5f) * CellSizeMetres;
                if (math.lengthsq(cellCentre - centreWorld) <= radiusSquared) filled[cellZ * cellsWide + cellX] = fill;
            }
        }
    }

    // A stroke is a run of dabs; filling the gap between two dabs keeps a fast drag from leaving a row of separate discs.
    public void StampStroke(IReadOnlyList<float2> dabCentresWorld, float radiusMetres, bool fill)
    {
        for (int dabIndex = 0; dabIndex < dabCentresWorld.Count; dabIndex++)
        {
            StampDisc(dabCentresWorld[dabIndex], radiusMetres, fill);
            if (dabIndex == 0) continue;
            float gapMetres = math.distance(dabCentresWorld[dabIndex - 1], dabCentresWorld[dabIndex]);
            int extraDabs = (int)math.floor(gapMetres / (radiusMetres * 0.5f));
            for (int extraIndex = 1; extraIndex <= extraDabs; extraIndex++)
                StampDisc(math.lerp(dabCentresWorld[dabIndex - 1], dabCentresWorld[dabIndex], extraIndex / (float)(extraDabs + 1)), radiusMetres, fill);
        }
    }

    // One counter-clockwise outline per connected piece, largest first. Holes are dropped: a plateau is one outline, so a carve
    // that does not reach the edge leaves the plateau whole.
    public List<List<float2>> TraceControlOutlines()
    {
        Dictionary<long, List<int2>> edgeEndsByStart = new Dictionary<long, List<int2>>();
        for (int cellZ = 0; cellZ < cellsDeep; cellZ++)
        {
            for (int cellX = 0; cellX < cellsWide; cellX++)
            {
                if (!filled[cellZ * cellsWide + cellX]) continue;
                // Directed so the filled cell is on the left: bottom runs +x, right runs +z, top runs -x, left runs -z.
                if (!IsFilledCell(cellX, cellZ - 1)) AddBoundaryEdge(edgeEndsByStart, new int2(cellX, cellZ), new int2(cellX + 1, cellZ));
                if (!IsFilledCell(cellX + 1, cellZ)) AddBoundaryEdge(edgeEndsByStart, new int2(cellX + 1, cellZ), new int2(cellX + 1, cellZ + 1));
                if (!IsFilledCell(cellX, cellZ + 1)) AddBoundaryEdge(edgeEndsByStart, new int2(cellX + 1, cellZ + 1), new int2(cellX, cellZ + 1));
                if (!IsFilledCell(cellX - 1, cellZ)) AddBoundaryEdge(edgeEndsByStart, new int2(cellX, cellZ + 1), new int2(cellX, cellZ));
            }
        }

        List<List<float2>> outlines = new List<List<float2>>();
        List<float> outlineAreas = new List<float>();
        while (edgeEndsByStart.Count > 0)
        {
            List<float2> contour = FollowOneLoop(edgeEndsByStart);
            float area = SignedArea(contour);
            if (area <= 0f) continue;
            List<float2> controlPoints = ResampleToControlPoints(contour);
            int insertAt = 0;
            while (insertAt < outlineAreas.Count && outlineAreas[insertAt] >= area) insertAt++;
            outlines.Insert(insertAt, controlPoints);
            outlineAreas.Insert(insertAt, area);
        }
        return outlines;
    }

    private bool IsFilledCell(int cellX, int cellZ)
    {
        return cellX >= 0 && cellZ >= 0 && cellX < cellsWide && cellZ < cellsDeep && filled[cellZ * cellsWide + cellX];
    }

    private static long CornerKey(int2 corner)
    {
        return ((long)corner.x << 32) | (uint)corner.y;
    }

    private static void AddBoundaryEdge(Dictionary<long, List<int2>> edgeEndsByStart, int2 start, int2 end)
    {
        long key = CornerKey(start);
        if (!edgeEndsByStart.TryGetValue(key, out List<int2> ends))
        {
            ends = new List<int2>(1);
            edgeEndsByStart.Add(key, ends);
        }
        // Stored as (end, start) pairs.
        ends.Add(end);
        ends.Add(start);
    }

    private List<float2> FollowOneLoop(Dictionary<long, List<int2>> edgeEndsByStart)
    {
        long firstKey = 0;
        foreach (long key in edgeEndsByStart.Keys)
        {
            firstKey = key;
            break;
        }

        List<float2> contour = new List<float2>();
        List<int2> firstEnds = edgeEndsByStart[firstKey];
        int2 start = firstEnds[1];
        int2 current = start;
        int2 incomingDirection = new int2(0, 0);
        do
        {
            List<int2> ends = edgeEndsByStart[CornerKey(current)];
            // Two pieces touching only at this corner: take the leftmost turn, which stays on the piece being traced.
            int chosen = 0;
            if (ends.Count > 2)
            {
                float bestTurn = float.MinValue;
                for (int endIndex = 0; endIndex < ends.Count; endIndex += 2)
                {
                    int2 outgoingDirection = ends[endIndex] - current;
                    float turn = incomingDirection.x * outgoingDirection.y - incomingDirection.y * outgoingDirection.x;
                    if (turn > bestTurn)
                    {
                        bestTurn = turn;
                        chosen = endIndex;
                    }
                }
            }

            int2 next = ends[chosen];
            ends.RemoveRange(chosen, 2);
            if (ends.Count == 0) edgeEndsByStart.Remove(CornerKey(current));
            contour.Add(minimumCornerWorld + new float2(current.x, current.y) * CellSizeMetres);
            incomingDirection = next - current;
            current = next;
        }
        while (!current.Equals(start) && edgeEndsByStart.ContainsKey(CornerKey(current)));
        return contour;
    }

    // The cell-edge contour is a staircase: smooth it, then keep one point per ControlPointSpacingMetres of outline. The plateau
    // joins its control points with a smooth closed curve, so evenly spaced points on the smoothed contour reproduce the footprint.
    private static List<float2> ResampleToControlPoints(List<float2> contour)
    {
        List<float2> smoothed = new List<float2>(contour);
        float2[] scratch = new float2[contour.Count];
        for (int pass = 0; pass < ContourSmoothingPasses; pass++)
        {
            for (int pointIndex = 0; pointIndex < smoothed.Count; pointIndex++)
            {
                float2 previous = smoothed[(pointIndex + smoothed.Count - 1) % smoothed.Count];
                float2 next = smoothed[(pointIndex + 1) % smoothed.Count];
                scratch[pointIndex] = smoothed[pointIndex] * 0.5f + (previous + next) * 0.25f;
            }
            for (int pointIndex = 0; pointIndex < smoothed.Count; pointIndex++) smoothed[pointIndex] = scratch[pointIndex];
        }

        float perimeterMetres = 0f;
        for (int pointIndex = 0; pointIndex < smoothed.Count; pointIndex++)
            perimeterMetres += math.distance(smoothed[pointIndex], smoothed[(pointIndex + 1) % smoothed.Count]);
        int controlPointCount = math.max(MinimumControlPointCount, (int)math.round(perimeterMetres / ControlPointSpacingMetres));
        float stepMetres = perimeterMetres / controlPointCount;

        List<float2> controlPoints = new List<float2>(controlPointCount);
        float travelledMetres = 0f;
        float nextSampleAtMetres = 0f;
        for (int pointIndex = 0; pointIndex < smoothed.Count && controlPoints.Count < controlPointCount; pointIndex++)
        {
            float2 from = smoothed[pointIndex];
            float2 to = smoothed[(pointIndex + 1) % smoothed.Count];
            float segmentMetres = math.distance(from, to);
            while (controlPoints.Count < controlPointCount && nextSampleAtMetres <= travelledMetres + segmentMetres)
            {
                float along = segmentMetres > 1e-6f ? (nextSampleAtMetres - travelledMetres) / segmentMetres : 0f;
                controlPoints.Add(math.lerp(from, to, along));
                nextSampleAtMetres += stepMetres;
            }
            travelledMetres += segmentMetres;
        }
        return controlPoints;
    }

    public static float SignedArea(IReadOnlyList<float2> polygon)
    {
        float area = 0f;
        for (int pointIndex = 0; pointIndex < polygon.Count; pointIndex++)
        {
            float2 current = polygon[pointIndex];
            float2 next = polygon[(pointIndex + 1) % polygon.Count];
            area += current.x * next.y - next.x * current.y;
        }
        return area * 0.5f;
    }
}
