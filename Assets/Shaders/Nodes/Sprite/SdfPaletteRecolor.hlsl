// SdfPaletteRecolor — colours a full-colour SDF sheet (eyes, mouths) baked by
// Tools/sdf_spike/sdf_bake_color.py. Zone Masks is the output of SDF Channel Sharpen: R, G, B are
// the three bits of a per-pixel colour code (0 = ink, 1..7 = palette colours).
// The palette texture is 8 texels wide (column = code) with one row per array slice (slice 0 on
// texel row 0), read with Load so it must be imported Point, no mips, uncompressed, NPOT = None.

#include "ShaderApiReflectionSupport.hlsl"

///<funchints>
///     <sg:ProviderKey>StitchPunk.SdfPaletteRecolor</sg:ProviderKey>
///     <sg:DisplayName>SDF Palette Recolor</sg:DisplayName>
///     <sg:SearchCategory>StitchPunk/Sprite</sg:SearchCategory>
///</funchints>
///<paramhints name = "zoneMasks">
///     <sg:DisplayName>Zone Masks</sg:DisplayName>
///     <sg:Default>0, 0, 0, 0</sg:Default>
///</paramhints>
///<paramhints name = "paletteTexture">
///     <sg:DisplayName>Palette Texture</sg:DisplayName>
///</paramhints>
///<paramhints name = "sliceIndex">
///     <sg:DisplayName>Slice Index</sg:DisplayName>
///     <sg:Default>0</sg:Default>
///</paramhints>
UNITY_EXPORT_REFLECTION
void SdfPaletteRecolor(
    float4 zoneMasks,
    UnityTexture2D paletteTexture,
    float sliceIndex,
    out float3 paletteColor)
{
    int paletteRow = (int)round(sliceIndex);
    float3 bitValue = zoneMasks.rgb;
    float3 bitChangeAcross = ddx(bitValue);
    float3 bitChangeDown = ddy(bitValue);
    float3 bitIsOnAnEdge = step(0.01, bitValue) * step(bitValue, 0.99);

    // Two colours that differ in several bits share one edge. Blending each bit on its own would pass
    // through unrelated codes there, so bits on an edge are paired by which way they rise.
    float3 bitIsReference = float3(
        bitIsOnAnEdge.r,
        bitIsOnAnEdge.g * (1.0 - bitIsOnAnEdge.r),
        bitIsOnAnEdge.b * (1.0 - bitIsOnAnEdge.r) * (1.0 - bitIsOnAnEdge.g));
    float2 referenceRise = float2(dot(bitIsReference, bitChangeAcross), dot(bitIsReference, bitChangeDown));
    float3 bitRisesWithReference = step(0.0, bitChangeAcross * referenceRise.x + bitChangeDown * referenceRise.y);

    float3 valueAlongReference = lerp(1.0 - bitValue, bitValue, bitRisesWithReference);
    float edgeBitCount = dot(bitIsOnAnEdge, float3(1.0, 1.0, 1.0));
    float blendTowardFarSide = dot(valueAlongReference, bitIsOnAnEdge) / max(edgeBitCount, 1.0);

    float3 settledBits = step(0.5, bitValue);
    float3 farSideBits = lerp(settledBits, bitRisesWithReference, bitIsOnAnEdge);
    float3 nearSideBits = lerp(settledBits, 1.0 - bitRisesWithReference, bitIsOnAnEdge);
    int farSideCode = (int)round(dot(farSideBits, float3(1.0, 2.0, 4.0)));
    int nearSideCode = (int)round(dot(nearSideBits, float3(1.0, 2.0, 4.0)));

    float3 farSideColor = paletteTexture.Load(int3(farSideCode, paletteRow, 0)).rgb;
    float3 nearSideColor = paletteTexture.Load(int3(nearSideCode, paletteRow, 0)).rgb;
    paletteColor = lerp(nearSideColor, farSideColor, blendTowardFarSide);
}
