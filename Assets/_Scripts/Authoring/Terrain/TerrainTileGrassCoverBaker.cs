using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

[BakingVersion("stitchpunk", 3)]
public class TerrainTileGrassCoverBaker : Baker<TerrainTile>
{
    public override void Bake(TerrainTile authoring)
    {
        TerrainTileData tileData = authoring.tileData;
        DependsOn(tileData);
        if (tileData == null || !tileData.HasGrassCoverGrid) return;

        // Only the palette the editor wrote into the tile data counts, as on the authoring-list path: a tile's ground palette
        // may have no plants at all (RandomWorld wears TP_EdgeMock and grows the carpet's own palette).
        TerrainPalette tilePalette = tileData.palette;
        if (tilePalette != null) DependsOn(tilePalette);
        TerrainPalette firstOtherPalette = tileData.paletteFirstOtherBiome;
        TerrainPalette secondOtherPalette = tileData.paletteSecondOtherBiome;
        if (firstOtherPalette != null) DependsOn(firstOtherPalette);
        if (secondOtherPalette != null) DependsOn(secondOtherPalette);

        BlobAssetReference<TerrainTileGrassCoverBlob> blob = GrassCoverGrid.BuildBakedCoverBlob(tileData.grassCoverCells);

        AddBlobAsset(ref blob, out Unity.Entities.Hash128 blobHash);
        Vector2Int coordinate = GrassCarpetRenderer.ResolveTileCoordinate(tileData, authoring);
        AddComponent(GetEntity(TransformUsageFlags.None), new TerrainTileGrassCover
        {
            blob = blob,
            coordinate = new int2(coordinate.x, coordinate.y),
            palette = tilePalette,
            paletteFirstOtherBiome = firstOtherPalette,
            paletteSecondOtherBiome = secondOtherPalette
        });
    }
}
