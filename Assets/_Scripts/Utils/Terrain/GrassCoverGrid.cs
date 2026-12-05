using Unity.Collections;
using Unity.Mathematics;

public static class GrassCoverGrid
{
    private const float TileSizeMetres = 100f;

    // Tile slot i owns bytes [i * GrassCoverByteCount, (i + 1) * GrassCoverByteCount) of coverCells.
    public static bool TryGetLayerAndArea(in NativeArray<int2> coverTileCoordinates, in NativeArray<byte> coverCells, float2 worldXZ, out int tileSlotIndex, out byte layerIndex, out byte areaId)
    {
        int2 tileCoordinate = TerrainNavWindowMath.TileCoordinateOf(new float3(worldXZ.x, 0f, worldXZ.y), TileSizeMetres);
        for (int slotIndex = 0; slotIndex < coverTileCoordinates.Length; slotIndex++)
        {
            if (!math.all(coverTileCoordinates[slotIndex] == tileCoordinate)) continue;
            int byteIndex = slotIndex * TerrainTileData.GrassCoverByteCount + CellByteOffsetInTile(worldXZ, tileCoordinate);
            byte layerByte = coverCells[byteIndex];
            if (layerByte == TerrainTileData.GrassCoverNoLayer) break;
            tileSlotIndex = slotIndex;
            layerIndex = layerByte;
            areaId = coverCells[byteIndex + 1];
            return true;
        }
        tileSlotIndex = -1;
        layerIndex = TerrainTileData.GrassCoverNoLayer;
        areaId = 0;
        return false;
    }

    public static int CellByteOffsetInTile(float2 worldXZ, int2 tileCoordinate)
    {
        float2 minCorner = (float2)tileCoordinate * TileSizeMetres - TileSizeMetres * 0.5f;
        float2 local = (worldXZ - minCorner) / TerrainTileData.GrassCoverCellSizeMetres;
        int2 cell = math.clamp((int2)math.floor(local), 0, TerrainTileData.GrassCoverCellsPerSide - 1);
        return (cell.y * TerrainTileData.GrassCoverCellsPerSide + cell.x) * TerrainTileData.GrassCoverBytesPerCell;
    }

    public static void CopyTileCellsIntoSlot(TerrainTileData tileData, NativeArray<byte> coverCells, int slotIndex)
    {
        int slotStart = slotIndex * TerrainTileData.GrassCoverByteCount;
        if (tileData != null && tileData.HasGrassCoverGrid)
        {
            NativeArray<byte>.Copy(tileData.grassCoverCells, 0, coverCells, slotStart, TerrainTileData.GrassCoverByteCount);
            return;
        }
        for (int byteIndex = 0; byteIndex < TerrainTileData.GrassCoverByteCount; byteIndex += TerrainTileData.GrassCoverBytesPerCell)
        {
            coverCells[slotStart + byteIndex] = TerrainTileData.GrassCoverNoLayer;
            coverCells[slotStart + byteIndex + 1] = 0;
        }
    }
}
