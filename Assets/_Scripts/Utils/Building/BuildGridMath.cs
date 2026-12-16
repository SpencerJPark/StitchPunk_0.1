using Unity.Collections;
using Unity.Mathematics;

// World-aligned: cell (x, z) is centred on world (x * cellSize, z * cellSize), so buildings from different camps line up.
public static class BuildGridMath
{
    public static int2 WorldToCell(float3 worldPosition, float cellSize)
    {
        return new int2(
            (int)math.floor(worldPosition.x / cellSize + 0.5f),
            (int)math.floor(worldPosition.z / cellSize + 0.5f));
    }

    public static float3 CellCentre(int2 cell, float cellSize, float height)
    {
        return new float3(cell.x * cellSize, height, cell.y * cellSize);
    }

    public static int NormalizeQuarterTurns(int quarterTurns)
    {
        return ((quarterTurns % 4) + 4) % 4;
    }

    public static int2 RotatedFootprintSize(int2 footprintCells, int quarterTurns)
    {
        int normalizedTurns = NormalizeQuarterTurns(quarterTurns);
        return (normalizedTurns & 1) == 1 ? footprintCells.yx : footprintCells;
    }

    public static void FootprintCells(int2 originCell, int2 footprintCells, int quarterTurns, NativeList<int2> cellsOut)
    {
        cellsOut.Clear();
        int2 rotatedSize = RotatedFootprintSize(footprintCells, quarterTurns);
        for (int offsetZ = 0; offsetZ < rotatedSize.y; offsetZ++)
        {
            for (int offsetX = 0; offsetX < rotatedSize.x; offsetX++)
            {
                cellsOut.Add(originCell + new int2(offsetX, offsetZ));
            }
        }
    }

    public static int2 OriginCellForCursor(float3 cursorWorldPosition, int2 rotatedSize, float cellSize)
    {
        float3 halfExtentOffset = new float3((rotatedSize.x - 1) * 0.5f * cellSize, 0f, (rotatedSize.y - 1) * 0.5f * cellSize);
        return WorldToCell(cursorWorldPosition - halfExtentOffset, cellSize);
    }

    public static float3 FootprintCentre(int2 originCell, int2 rotatedSize, float cellSize, float height)
    {
        float2 centreCell = (float2)originCell + ((float2)rotatedSize - 1f) * 0.5f;
        return new float3(centreCell.x * cellSize, height, centreCell.y * cellSize);
    }

    public static quaternion RotationForQuarterTurns(int quarterTurns)
    {
        return quaternion.RotateY(quarterTurns * math.PI * 0.5f);
    }

    // OS-D32: the camp zone is a square of whole cells, halfSizeCells either side of the centre cell.
    public static bool IsCellInsideZone(int2 cell, int2 zoneCentreCell, int halfSizeCells)
    {
        return math.all(math.abs(cell - zoneCentreCell) <= halfSizeCells);
    }

    public static int2 ZoneMinCell(int2 zoneCentreCell, int halfSizeCells)
    {
        return zoneCentreCell - halfSizeCells;
    }

    public static int ZoneCellsPerSide(int halfSizeCells)
    {
        return 2 * halfSizeCells + 1;
    }

    public static int ZoneCornersPerSide(int halfSizeCells)
    {
        return ZoneCellsPerSide(halfSizeCells) + 1;
    }

    // Corner (0, 0) is the min-x, min-z corner of the zone's min cell; corner (x, z) is the min corner of zone cell (x, z).
    public static int ZoneCornerIndex(int2 cornerCoordinate, int halfSizeCells)
    {
        return cornerCoordinate.y * ZoneCornersPerSide(halfSizeCells) + cornerCoordinate.x;
    }

    public static float3 ZoneCornerWorldPosition(int2 cornerCoordinate, int2 zoneCentreCell, int halfSizeCells, float cellSize, float height)
    {
        float2 cornerInCells = (float2)(ZoneMinCell(zoneCentreCell, halfSizeCells) + cornerCoordinate) - 0.5f;
        return new float3(cornerInCells.x * cellSize, height, cornerInCells.y * cellSize);
    }

    // Order (min x, min z), (min x, max z), (max x, max z), (max x, min z): the winding that faces +Y.
    public static bool TryGetCellCornerIndices(int2 cell, int2 zoneCentreCell, int halfSizeCells, out int4 cornerIndices)
    {
        cornerIndices = default;
        if (!IsCellInsideZone(cell, zoneCentreCell, halfSizeCells))
        {
            return false;
        }
        int2 minCorner = cell - ZoneMinCell(zoneCentreCell, halfSizeCells);
        cornerIndices = new int4(
            ZoneCornerIndex(minCorner, halfSizeCells),
            ZoneCornerIndex(minCorner + new int2(0, 1), halfSizeCells),
            ZoneCornerIndex(minCorner + new int2(1, 1), halfSizeCells),
            ZoneCornerIndex(minCorner + new int2(1, 0), halfSizeCells));
        return true;
    }

    public static int WrapDefinitionIndex(int index, int count)
    {
        if (count <= 0)
        {
            return 0;
        }
        return ((index % count) + count) % count;
    }
}
