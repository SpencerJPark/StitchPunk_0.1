#if UNITY_EDITOR
using Unity.Mathematics;

// Farmland as a patchwork (Tasks/References/Farm.png): square blocks of land, each ploughed into strips running one of two ways,
// and every strip one crop. Everything sits on the world axes because the ground textures (and the furrow rows drawn in them) do.
public static class TerrainFieldPattern
{
    public const int StripsPerBlock = 7;

    // Stepping a 0..1 value by this each strip lands the next strip in a different crop's slice almost every time.
    private const float CropStepPerStrip = 0.61803399f;

    public static float BlockSizeMetres(float stripWidthMetres)
    {
        return stripWidthMetres * StripsPerBlock;
    }

    public static int2 BlockOf(float2 worldPositionXZ, float stripWidthMetres)
    {
        return (int2)math.floor(worldPositionXZ / BlockSizeMetres(stripWidthMetres));
    }

    public static uint BlockHash(int2 block, float2 seedOffset)
    {
        return math.hash(new int3(block, (int)math.hash(seedOffset)));
    }

    public static bool BlockStripsRunAlongX(uint blockHash)
    {
        return (blockHash & 1u) == 0u;
    }

    // One value in 0..1 per strip, the same over the whole strip; neighbouring strips in a block differ by CropStepPerStrip.
    public static float FieldValue01(float2 worldPositionXZ, float stripWidthMetres, float2 seedOffset)
    {
        int2 block = BlockOf(worldPositionXZ, stripWidthMetres);
        uint blockHash = BlockHash(block, seedOffset);
        float2 positionInBlock = worldPositionXZ - (float2)block * BlockSizeMetres(stripWidthMetres);
        float acrossStripsMetres = BlockStripsRunAlongX(blockHash) ? positionInBlock.y : positionInBlock.x;
        int stripIndex = math.clamp((int)math.floor(acrossStripsMetres / stripWidthMetres), 0, StripsPerBlock - 1);
        float blockStartValue01 = ((blockHash >> 8) & 0xFFFFu) / 65535f;
        return math.frac(blockStartValue01 + stripIndex * CropStepPerStrip);
    }
}
#endif
