using Unity.Mathematics;

// Pure maths for the square trample-field window that follows the camera focus in whole-texel steps.
public static class GrassTrampleWindow
{
    // 128 m at 0.25 m a texel: wide enough that a trail walked in the far view is still there well behind the walker.
    public const int DefaultTexelsPerSide = 512;
    public const float DefaultWindowSizeMetres = 128f;

    public static float TexelSizeMetres(float windowSizeMetres, int texelsPerSide)
    {
        return windowSizeMetres / texelsPerSide;
    }

    // Origin is built as integer texel index * texel so repeated scrolls never accumulate drift.
    public static float2 SnapOriginForFocus(float2 focusXZ, float windowSizeMetres, int texelsPerSide)
    {
        float texelSizeMetres = TexelSizeMetres(windowSizeMetres, texelsPerSide);
        float2 unsnappedOrigin = focusXZ - windowSizeMetres * 0.5f;
        int2 originTexelIndex = (int2)math.floor(unsnappedOrigin / texelSizeMetres);
        return (float2)originTexelIndex * texelSizeMetres;
    }

    public static int2 ScrollTexels(float2 oldOrigin, float2 newOrigin, float windowSizeMetres, int texelsPerSide)
    {
        float texelSizeMetres = TexelSizeMetres(windowSizeMetres, texelsPerSide);
        return (int2)math.round((newOrigin - oldOrigin) / texelSizeMetres);
    }

    // Add to a new-texture uv to get the uv of the same world point in the old texture.
    public static float2 ScrollUvOffset(int2 scrollTexels, int texelsPerSide)
    {
        return (float2)scrollTexels / texelsPerSide;
    }

    public static float2 WorldToUv(float2 worldXZ, float2 origin, float windowSizeMetres)
    {
        return (worldXZ - origin) / windowSizeMetres;
    }

    public static bool ContainsWorld(float2 worldXZ, float2 origin, float windowSizeMetres)
    {
        float2 uv = WorldToUv(worldXZ, origin, windowSizeMetres);
        return math.all(uv >= 0f) && math.all(uv < 1f);
    }
}
