using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

// One entry per palette layer index (0..LayerCount-1); enabled == 0 means the layer grows nothing.
public struct GrassLayerPlacement
{
    public byte enabled;
    public float cardsPerSquareMetre;
    public float accentChance;
    public int shapeSliceCount;
    public int accentSliceCount;
    public float plantKind;
}

// Field order is the Unity vertex stream order: Position, Color, TexCoord0, TexCoord1.
public struct GrassCardVertex
{
    public float3 position;
    public Color32 color;
    public float2 corner;
    public float4 cardData;
}

// Card width and height are not baked here; the material carries them.
public static class GrassCardPlacement
{
    public const float ChunkSizeMetres = 8f;
    public const int LayerCount = 5;
    public const int VerticesPerCard = 4;
    public const int IndicesPerCard = 6;
    public const int PlantKindCount = 2;

    public static int IndexRangeStart(int plantKind, int chunkCapacity)
    {
        return plantKind * chunkCapacity * IndicesPerCard;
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
        NativeArray<ushort> indices,
        NativeArray<int> cardCountPerKind)
    {
        for (int kindIndex = 0; kindIndex < PlantKindCount; kindIndex++) cardCountPerKind[kindIndex] = 0;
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

                if (!GrassCoverGrid.TryGetLayerAndArea(coverTileCoordinates, coverCells, candidate, out byte layerIndex, out byte areaId)) continue;
                if (layerIndex >= LayerCount) continue;
                GrassLayerPlacement layer = layerSettings[layerIndex];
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

                float4 cardData = new float4(slice, 0.85f + 0.3f * sizeRoll, randomValue, layer.plantKind);
                float3 root = new float3(candidate.x, groundHeight, candidate.y);
                Color32 reservedTint = new Color32(255, 255, 255, 0);

                int vertexBase = cardCount * VerticesPerCard;
                vertices[vertexBase + 0] = new GrassCardVertex { position = root, color = reservedTint, corner = new float2(-0.5f, 0f), cardData = cardData };
                vertices[vertexBase + 1] = new GrassCardVertex { position = root, color = reservedTint, corner = new float2(0.5f, 0f), cardData = cardData };
                vertices[vertexBase + 2] = new GrassCardVertex { position = root, color = reservedTint, corner = new float2(0.5f, 1f), cardData = cardData };
                vertices[vertexBase + 3] = new GrassCardVertex { position = root, color = reservedTint, corner = new float2(-0.5f, 1f), cardData = cardData };

                int plantKind = math.clamp((int)layer.plantKind, 0, PlantKindCount - 1);
                int indexBase = IndexRangeStart(plantKind, capacity) + cardCountPerKind[plantKind] * IndicesPerCard;
                cardCountPerKind[plantKind]++;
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
        public NativeArray<int> cardCountPerKind;
        public NativeArray<int> cardCountOut;

        public void Execute()
        {
            cardCountOut[0] = FillChunk(chunkCoordinate, seed, gridCardsPerSquareMetre, layerSettings, coverTileCoordinates, coverCells, loadedTiles, vertices, indices, cardCountPerKind);
        }
    }
}
