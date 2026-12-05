using Unity.Mathematics;

// The two trample masks: a close one around the focus and a far one that remembers the trail. Both take the same stamps.
public static class GrassTrampleLayers
{
    public const float CloseWindowSizeMetres = 64f;
    public const int CloseTexelsPerSide = 256;
    public const float FarWindowSizeMetres = 256f;
    public const int FarTexelsPerSide = 256;
    // Share of the close window, measured in from each edge, over which the sample cross-fades from the close mask to the far one.
    public const float CloseEdgeBandShare = 0.1f;

    // Mirror of StitchTrampleAt in StitchWeather.hlsl: 1 = fully the close mask, 0 = fully the far mask.
    public static float CloseMaskWeight(float2 worldXZ, float2 closeOrigin, float closeWindowSizeMetres)
    {
        float2 windowUv = (worldXZ - closeOrigin) / closeWindowSizeMetres;
        float edgeDistanceShare = math.min(math.min(windowUv.x, 1f - windowUv.x), math.min(windowUv.y, 1f - windowUv.y));
        return math.saturate(edgeDistanceShare / CloseEdgeBandShare);
    }

    // A stamp smaller than one far texel can miss every texel centre, so the far pass widens it to this.
    public static float MinimumStampRadiusMetres(float windowSizeMetres, int texelsPerSide)
    {
        return 1.5f * windowSizeMetres / texelsPerSide;
    }
}
