using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

// layerSettings holds 3 x LayerCount entries per tile slot (LayerSettingsIndex: own, first other, second other biome palette); enabled == 0 means the layer grows nothing there.
public struct GrassLayerPlacement
{
    public byte enabled;
    public float cardsPerSquareMetre;
    public float accentChance;
    public int shapeSliceCount;
    public int accentSliceCount;
    public float plantId;
}

// Field order is the Unity vertex stream order: Position, Color, TexCoord0, TexCoord1.
public struct GrassCardVertex
{
    public float3 position;
    public Color32 color;
    public float2 corner;
    public float4 cardData;
}

// Card width and height are not baked here; the plant table carries them.
public static class GrassCardPlacement
{
    public const float ChunkSizeMetres = 8f;
    public const int LayerCount = 5;
    public const int VerticesPerCard = 4;
    public const int IndicesPerCard = 6;

    // layerSettings holds BiomeSlotCount x LayerCount entries per tile slot; slot 0 first, so a tile with no other biome indexes as it always did.
    public static int LayerSettingsIndex(int tileSlotIndex, int biomeSlot, int layerIndex)
    {
        return (tileSlotIndex * TerrainTileData.GrassCoverBiomeSlotCount + biomeSlot) * LayerCount + layerIndex;
    }

    public static int2 ChunkCoordinateOf(float2 worldXZ)
    {
        return (int2)math.floor(worldXZ / ChunkSizeMetres);
    }

    public static int GridCellsPerSide(float gridCardsPerSquareMetre)
    {
        return math.max(1, (int)math.ceil(ChunkSizeMetres * math.sqrt(math.max(gridCardsPerSquareMetre, 0f))));
    }

    public static int MaxCardsPerChunk(float gridCardsPerSquareMetre)
    {
        int cellsPerSide = GridCellsPerSide(gridCardsPerSquareMetre);
        return cellsPerSide * cellsPerSide;
    }

    public static VertexAttributeDescriptor[] CreateVertexLayout()
    {
        return new VertexAttributeDescriptor[]
        {
            new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
            new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.UNorm8, 4),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 2),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord1, VertexAttributeFormat.Float32, 4),
        };
    }

    public static int FillChunk(
        int2 chunkCoordinate,
        int seed,
        float gridCardsPerSquareMetre,
        in NativeArray<GrassLayerPlacement> layerSettings,
        in NativeArray<int2> coverTileCoordinates,
        in NativeArray<byte> coverCells,
        in NativeArray<TerrainTileHeightField> loadedTiles,
        NativeArray<GrassCardVertex> vertices,
        NativeArray<ushort> indices)
    {
        int cellsPerSide = GridCellsPerSide(gridCardsPerSquareMetre);
        int capacity = cellsPerSide * cellsPerSide;
        float spacing = ChunkSizeMetres / cellsPerSide;
        float actualGridDensity = capacity / (ChunkSizeMetres * ChunkSizeMetres);
        float2 chunkOrigin = (float2)chunkCoordinate * ChunkSizeMetres;

        int cardCount = 0;
        for (int cellZ = 0; cellZ < cellsPerSide; cellZ++)
        {
            for (int cellX = 0; cellX < cellsPerSide; cellX++)
            {
                if (cardCount >= capacity) return cardCount;

                uint hash = math.hash(new int4(chunkCoordinate.x, chunkCoordinate.y, seed, cellZ * 65537 + cellX));
                Unity.Mathematics.Random random = Unity.Mathematics.Random.CreateFromIndex(hash);
                float jitterX = random.NextFloat();
                float jitterZ = random.NextFloat();
                float2 candidate = chunkOrigin + new float2(cellX + jitterX, cellZ + jitterZ) * spacing;

                if (!GrassCoverGrid.TryGetLayerAndArea(coverTileCoordinates, coverCells, candidate, out int tileSlotIndex, out byte layerIndex, out byte areaId, out int biomeSlot)) continue;
                if (layerIndex >= LayerCount) continue;

                Color32 cardTint = new Color32(255, 255, 255, 0);
                if (GrassParcelCode.TryDecode(areaId, out int rowDirectionIndex, out int toneIndex))
                {
                    // Wheat only: the draw happens inside this branch so cards of old grids keep their random sequence.
                    float rowJitter = random.NextFloat() - 0.5f;
                    candidate = GrassParcelCode.SnapOntoRow(candidate, GrassParcelCode.RowDirectionOf(rowDirectionIndex), rowJitter);
                    if (!GrassCoverGrid.TryGetLayerAndArea(coverTileCoordinates, coverCells, candidate, out tileSlotIndex, out layerIndex, out areaId, out biomeSlot)) continue;
                    if (layerIndex >= LayerCount) continue;
                    cardTint = GrassParcelCode.TintOf(toneIndex);
                }
                GrassLayerPlacement layer = layerSettings[LayerSettingsIndex(tileSlotIndex, biomeSlot, layerIndex)];
                if (layer.enabled == 0 || layer.cardsPerSquareMetre <= 0f) continue;

                float keepRoll = random.NextFloat();
                if (keepRoll >= math.min(1f, layer.cardsPerSquareMetre / actualGridDensity)) continue;

                if (!TerrainHeightSampler.TrySampleGroundHeight(loadedTiles, new float3(candidate.x, 0f, candidate.y), out float groundHeight)) continue;

                float accentRoll = random.NextFloat();
                float sliceRoll = random.NextFloat();
                float sizeRoll = random.NextFloat();
                float randomValue = random.NextFloat();

                float slice;
                if (layer.accentSliceCount > 0 && accentRoll < layer.accentChance)
                    slice = layer.shapeSliceCount + math.floor(sliceRoll * layer.accentSliceCount);
                else
                    slice = math.floor(sliceRoll * math.max(layer.shapeSliceCount, 1));

                float4 cardData = new float4(slice, 0.85f + 0.3f * sizeRoll, randomValue, layer.plantId);
                float3 root = new float3(candidate.x, groundHeight, candidate.y);
                Color32 reservedTint = cardTint;

                int vertexBase = cardCount * VerticesPerCard;
                vertices[vertexBase + 0] = new GrassCardVertex { position = root, color = reservedTint, corner = new float2(-0.5f, 0f), cardData = cardData };
                vertices[vertexBase + 1] = new GrassCardVertex { position = root, color = reservedTint, corner = new float2(0.5f, 0f), cardData = cardData };
                vertices[vertexBase + 2] = new GrassCardVertex { position = root, color = reservedTint, corner = new float2(0.5f, 1f), cardData = cardData };
                vertices[vertexBase + 3] = new GrassCardVertex { position = root, color = reservedTint, corner = new float2(-0.5f, 1f), cardData = cardData };

                int indexBase = cardCount * IndicesPerCard;
                indices[indexBase + 0] = (ushort)vertexBase;
                indices[indexBase + 1] = (ushort)(vertexBase + 1);
                indices[indexBase + 2] = (ushort)(vertexBase + 2);
                indices[indexBase + 3] = (ushort)vertexBase;
                indices[indexBase + 4] = (ushort)(vertexBase + 2);
                indices[indexBase + 5] = (ushort)(vertexBase + 3);
                cardCount++;
            }
        }
        return cardCount;
    }

    [BurstCompile]
    public struct FillChunkJob : IJob
    {
        public int2 chunkCoordinate;
        public int seed;
        public float gridCardsPerSquareMetre;
        [ReadOnly] public NativeArray<GrassLayerPlacement> layerSettings;
        [ReadOnly] public NativeArray<int2> coverTileCoordinates;
        [ReadOnly] public NativeArray<byte> coverCells;
        [ReadOnly] public NativeArray<TerrainTileHeightField> loadedTiles;
        public NativeArray<GrassCardVertex> vertices;
        public NativeArray<ushort> indices;
        public NativeArray<int> cardCountOut;

        public void Execute()
        {
            cardCountOut[0] = FillChunk(chunkCoordinate, seed, gridCardsPerSquareMetre, layerSettings, coverTileCoordinates, coverCells, loadedTiles, vertices, indices);
        }
    }
}
