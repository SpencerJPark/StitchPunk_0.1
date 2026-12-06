// SdfChannelSharpen — turns a sample of a per-channel signed-distance sheet (0.5 = edge, baked
// by Tools/sdf_spike/sdf_bake.py with 4 texels of spread) back into crisp 0..1 masks, one per
// channel, anti-aliased by the screen-space derivative. Wire it between the texture sample and
// Packed Channel Recolor / Packed Channel Switch, which then work unchanged. Fragment stage only.
//
// Outline Grow (texels) shrinks the colour zones (RGB) and grows the silhouette (A) by the same
// distance, which thickens the black band between them; negative thins it.

#include "ShaderApiReflectionSupport.hlsl"

///<funchints>
///     <sg:ProviderKey>StitchPunk.SdfChannelSharpen</sg:ProviderKey>
///     <sg:DisplayName>SDF Channel Sharpen</sg:DisplayName>
///     <sg:SearchCategory>StitchPunk/Sprite</sg:SearchCategory>
///</funchints>
///<paramhints name = "distanceSample">
///     <sg:DisplayName>Distance Sample</sg:DisplayName>
///     <sg:Default>0, 0, 0, 0</sg:Default>
///</paramhints>
///<paramhints name = "outlineGrowTexels">
///     <sg:DisplayName>Outline Grow (texels)</sg:DisplayName>
///     <sg:Default>0</sg:Default>
///</paramhints>
UNITY_EXPORT_REFLECTION
void SdfChannelSharpen(
    float4 distanceSample,
    float outlineGrowTexels,
    out float4 sharpenedSample,
    out float sharpenedAlpha)
{
    // Must match SignedDistanceFieldMath.SpreadInOutputTexels (Texture Packer bake): 4 texels either side of the edge.
    const float bakedSpreadTexels = 4.0;
    float thresholdShift = outlineGrowTexels / (2.0 * bakedSpreadTexels);
    float4 edgeThreshold = float4(0.5 + thresholdShift, 0.5 + thresholdShift, 0.5 + thresholdShift, 0.5 - thresholdShift);
    float4 changePerPixel = max(fwidth(distanceSample), 0.0001);

    sharpenedSample = saturate((distanceSample - edgeThreshold) / changePerPixel + 0.5);
    sharpenedAlpha = sharpenedSample.a;
}
