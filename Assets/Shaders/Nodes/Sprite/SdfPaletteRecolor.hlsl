// SdfPaletteRecolor — colours a full-colour SDF sheet (eyes, mouths) baked by
// Tools/sdf_spike/sdf_bake_color.py. Zone Masks is the output of SDF Channel Sharpen: R = any
// colour zone, G = second-or-third zone, B = third zone; pixels in no zone stay black (the ink).
// The palette texture is 3 texels wide with one row per array slice (slice 0 on texel row 0),
// read with Load so it must be imported Point, no mips, uncompressed, non-power-of-two = None.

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
    float3 firstZoneColor = paletteTexture.Load(int3(0, paletteRow, 0)).rgb;
    float3 secondZoneColor = paletteTexture.Load(int3(1, paletteRow, 0)).rgb;
    float3 thirdZoneColor = paletteTexture.Load(int3(2, paletteRow, 0)).rgb;

    float3 composite = firstZoneColor * zoneMasks.r;
    composite = lerp(composite, secondZoneColor, zoneMasks.g);
    composite = lerp(composite, thirdZoneColor, zoneMasks.b);
    paletteColor = composite;
}
