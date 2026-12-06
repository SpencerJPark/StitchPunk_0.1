using UnityEngine;

// Per-tile Tile_x_z_RailMask.png pixel encoding: R and A = rail bed covers the texel, G = a road stamp also covers it, B unused.
public static class TerrainRailMaskCodec
{
    public const byte ChannelThreshold = 127;

    public static Color32 Encode(bool railCovers, bool roadCovers)
    {
        byte railChannel = railCovers ? (byte)255 : (byte)0;
        byte roadChannel = roadCovers ? (byte)255 : (byte)0;
        return new Color32(railChannel, roadChannel, 0, railChannel);
    }

    public static bool IsUnderRail(Color32 railMaskPixel)
    {
        return railMaskPixel.a > ChannelThreshold;
    }

    public static bool IsRoadAlsoCovering(Color32 railMaskPixel)
    {
        return railMaskPixel.g > ChannelThreshold;
    }

    // The road mask alpha is set by rail beds too (ballast ground), so a rail-only texel must be subtracted back out.
    public static bool ResolveOnRoad(Color32 roadMaskPixel, bool hasRailMask, Color32 railMaskPixel)
    {
        if (hasRailMask && IsUnderRail(railMaskPixel) && !IsRoadAlsoCovering(railMaskPixel))
        {
            return false;
        }
        return roadMaskPixel.a > ChannelThreshold;
    }

    public static bool ResolveOnRail(bool hasRailMask, Color32 railMaskPixel)
    {
        return hasRailMask && IsUnderRail(railMaskPixel);
    }
}
