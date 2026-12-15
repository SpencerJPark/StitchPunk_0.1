using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Entities;
using Unity.Mathematics;

public static class GrassCoverGrid
{
    private const float TileSizeMetres = TerrainTileData.TileSizeMetres;

    // Tile slot i owns bytes [i * GrassCoverByteCount, (i + 1) * GrassCoverByteCount) of coverCells.
    public static byte LayerOf(byte layerByte)
    {
        return layerByte == TerrainTileData.GrassCoverNoLayer ? layerByte : (byte)(layerByte & TerrainTileData.GrassCoverLayerMask);
    }

    public static int BiomeSlotOf(byte layerByte)
    {
        return layerByte == TerrainTileData.GrassCoverNoLayer ? 0 : math.min(layerByte >> TerrainTileData.GrassCoverBiomeShift, TerrainTileData.GrassCoverBiomeSlotCount - 1);
    }

    public static byte WithBiomeSlot(byte layerIndex, int biomeSlot)
    {
        return layerIndex == TerrainTileData.GrassCoverNoLayer ? layerIndex : (byte)(layerIndex | (biomeSlot << TerrainTileData.GrassCoverBiomeShift));
    }

    // biomeSlot: 0 = the tile's own palette, 1 / 2 = first / second other biome (TerrainTileData.GrassCoverBiomeShift bits of the layer byte).
    public static bool TryGetLayerAndArea(in NativeArray<int2> coverTileCoordinates, in NativeArray<byte> coverCells, float2 worldXZ, out int tileSlotIndex, out byte layerIndex, out byte areaId, out int biomeSlot)
    {
        int2 tileCoordinate = TerrainNavWindowMath.TileCoordinateOf(new float3(worldXZ.x, 0f, worldXZ.y), TileSizeMetres);
        for (int slotIndex = 0; slotIndex < coverTileCoordinates.Length; slotIndex++)
        {
            if (!math.all(coverTileCoordinates[slotIndex] == tileCoordinate)) continue;
            int byteIndex = slotIndex * TerrainTileData.GrassCoverByteCount + CellByteOffsetInTile(worldXZ, tileCoordinate);
            byte layerByte = coverCells[byteIndex];
            if (layerByte == TerrainTileData.GrassCoverNoLayer) break;
            tileSlotIndex = slotIndex;
            layerIndex = LayerOf(layerByte);
            biomeSlot = BiomeSlotOf(layerByte);
            areaId = coverCells[byteIndex + 1];
            return true;
        }
        tileSlotIndex = -1;
        layerIndex = TerrainTileData.GrassCoverNoLayer;
        biomeSlot = 0;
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

    public static BlobAssetReference<TerrainTileGrassCoverBlob> BuildBakedCoverBlob(byte[] grassCoverCells)
    {
        BlobBuilder builder = new BlobBuilder(Allocator.Temp);
        ref TerrainTileGrassCoverBlob root = ref builder.ConstructRoot<TerrainTileGrassCoverBlob>();
        BlobBuilderArray<byte> cells = builder.Allocate(ref root.cells, grassCoverCells.Length);
        for (int byteIndex = 0; byteIndex < grassCoverCells.Length; byteIndex++) cells[byteIndex] = grassCoverCells[byteIndex];
        BlobAssetReference<TerrainTileGrassCoverBlob> blob = builder.CreateBlobAssetReference<TerrainTileGrassCoverBlob>(Allocator.Persistent);
        builder.Dispose();
        return blob;
    }

    // Baked cover wins; the authoring asset is the fallback for worlds not yet re-baked; neither = nothing grows.
    public static void CopyPreferringBakedCellsIntoSlot(BlobAssetReference<TerrainTileGrassCoverBlob> bakedCover, TerrainTileData fallbackTileData, NativeArray<byte> coverCells, int slotIndex)
    {
        if (bakedCover.IsCreated && bakedCover.Value.cells.Length == TerrainTileData.GrassCoverByteCount)
        {
            int slotStart = slotIndex * TerrainTileData.GrassCoverByteCount;
            // One block copy: a per-byte loop here cost 40 ms on the main thread per tile load with 21 tiles resident.
            unsafe
            {
                UnsafeUtility.MemCpy((byte*)coverCells.GetUnsafePtr() + slotStart, bakedCover.Value.cells.GetUnsafePtr(), TerrainTileData.GrassCoverByteCount);
            }
            return;
        }
        CopyTileCellsIntoSlot(fallbackTileData, coverCells, slotIndex);
    }
}
