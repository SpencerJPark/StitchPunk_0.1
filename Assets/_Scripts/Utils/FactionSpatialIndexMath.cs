using Unity.Mathematics;

public static class FactionSpatialIndexMath
{
    // About a quarter of a unit's awareness range (20 m): a search out to full range reads 81 cells.
    public const float CellSizeMetres = 5f;

    public static int2 CellOf(float3 position)
    {
        return (int2)math.floor(position.xz / CellSizeMetres);
    }

    public static int KeyOf(byte faction, int2 cell)
    {
        return (int)math.hash(new int3(cell.x, cell.y, faction));
    }

    public static int RingCountCovering(float rangeMetres)
    {
        return (int)math.ceil(math.max(rangeMetres, 0f) / CellSizeMetres);
    }

    // Any point in a cell of this ring is at least this far from any point in the centre cell.
    public static float NearestPossibleDistanceInRing(int ring)
    {
        return math.max(ring - 1, 0) * CellSizeMetres;
    }
}
