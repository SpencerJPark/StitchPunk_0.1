using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

[BakingVersion("stitchpunk", 1)]
public class TerrainTileGrassCoverBaker : Baker<TerrainTile>
{
    public override void Bake(TerrainTile authoring)
    {
        TerrainTileData tileData = authoring.tileData;
        DependsOn(tileData);
        if (tileData == null || !tileData.HasGrassCoverGrid) return;

        TerrainPalette tilePalette = authoring.palette != null ? authoring.palette : tileData.palette;
        if (tilePalette != null) DependsOn(tilePalette);

        BlobAssetReference<TerrainTileGrassCoverBlob> blob = GrassCoverGrid.BuildBakedCoverBlob(tileData.grassCoverCells);

        AddBlobAsset(ref blob, out Unity.Entities.Hash128 blobHash);
        Vector2Int coordinate = GrassCarpetRenderer.ResolveTileCoordinate(tileData, authoring);
        AddComponent(GetEntity(TransformUsageFlags.None), new TerrainTileGrassCover
        {
            blob = blob,
            coordinate = new int2(coordinate.x, coordinate.y),
            palette = tilePalette
        });
    }
}
