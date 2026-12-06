using Unity.Entities;
using Unity.Mathematics;

public struct TerrainTileGrassCoverBlob
{
    // Same layout as TerrainTileData.grassCoverCells: [(z * 200 + x) * 2 + channel].
    public BlobArray<byte> cells;
}

// Baked beside TerrainTileHeightField so the grass carpet reads cover from streamed-in tiles, never from the authoring asset.
public struct TerrainTileGrassCover : IComponentData
{
    public BlobAssetReference<TerrainTileGrassCoverBlob> blob;
    public int2 coordinate;
    // TerrainTileData.palette (written by the editor on purpose); null = the carpet's palette.
    public UnityObjectRef<TerrainPalette> palette;
    // TerrainTileData.paletteFirstOtherBiome / paletteSecondOtherBiome; null = that biome slot grows the tile's own palette.
    public UnityObjectRef<TerrainPalette> paletteFirstOtherBiome;
    public UnityObjectRef<TerrainPalette> paletteSecondOtherBiome;
}
