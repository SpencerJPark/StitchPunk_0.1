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

    public static bool IsCellInsideZone(int2 cell, float3 zoneCentre, float zoneRadius, float cellSize)
    {
        float2 offsetFromCentre = new float2(cell.x * cellSize - zoneCentre.x, cell.y * cellSize - zoneCentre.z);
        return math.lengthsq(offsetFromCentre) <= zoneRadius * zoneRadius;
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
