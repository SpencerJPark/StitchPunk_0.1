// ToolkitRegionLayers — colours a merged group whose sheet holds one texture per colour region.
// The region index rides in UV3.x (a mesh without that channel reads region A). Each region has three
// layer tints packed one float each (PackedTintMath in MergedGroupComponents.cs must match the unpack below) and a mode in w:
// 0 draws the texture's own colours, 1 reads the texture as distance fields (R, G, B = three layers,
// A = outline, 0.5 = edge, 4 texels of spread) and tints each layer. The overall tint multiplies both.
// Fragment stage only.

#include "ShaderApiReflectionSupport.hlsl"

///<funchints>
///     <sg:ProviderKey>DotsAnimationToolkit.ToolkitRegionLayers</sg:ProviderKey>
///     <sg:DisplayName>Region Layers</sg:DisplayName>
///     <sg:SearchCategory>DOTS Animation Toolkit</sg:SearchCategory>
///</funchints>
///<paramhints name = "regionChannel">
///     <sg:DisplayName>Region Channel (UV3)</sg:DisplayName>
///</paramhints>
///<paramhints name = "textureSample">
///     <sg:DisplayName>Texture Sample</sg:DisplayName>
///</paramhints>
///<paramhints name = "overallTint">
///     <sg:DisplayName>Overall Tint</sg:DisplayName>
///</paramhints>
///<paramhints name = "regionTintsA">
///     <sg:DisplayName>Region Tints A</sg:DisplayName>
///</paramhints>
///<paramhints name = "regionTintsB">
///     <sg:DisplayName>Region Tints B</sg:DisplayName>
///</paramhints>
///<paramhints name = "regionTintsC">
///     <sg:DisplayName>Region Tints C</sg:DisplayName>
///</paramhints>
///<paramhints name = "regionTintsD">
///     <sg:DisplayName>Region Tints D</sg:DisplayName>
///</paramhints>
UNITY_EXPORT_REFLECTION
void ToolkitRegionLayers(
    float4 regionChannel,
    float4 textureSample,
    float4 overallTint,
    float4 regionTintsA,
    float4 regionTintsB,
    float4 regionTintsC,
    float4 regionTintsD,
    out float4 layeredColour,
    out float layeredAlpha)
{
    float regionIndex = round(regionChannel.x);
    float4 regionTints = regionTintsA;
    regionTints = regionIndex > 0.5 ? regionTintsB : regionTints;
    regionTints = regionIndex > 1.5 ? regionTintsC : regionTints;
    regionTints = regionIndex > 2.5 ? regionTintsD : regionTints;

    // Derivatives are taken before the branch: they are undefined inside one.
    float4 changePerPixel = max(fwidth(textureSample), 0.0001);
    float4 sharpened = saturate((textureSample - 0.5) / changePerPixel + 0.5);

    // Each tint is 8 bits a channel in one float: red * 65536 + green * 256 + blue, display gamma 2.2.
    float3 redBytes = floor(regionTints.xyz / 65536.0);
    float3 greenBytes = floor((regionTints.xyz - redBytes * 65536.0) / 256.0);
    float3 blueBytes = regionTints.xyz - redBytes * 65536.0 - greenBytes * 256.0;
    float3 firstLayerTint = pow(float3(redBytes.x, greenBytes.x, blueBytes.x) / 255.0, 2.2);
    float3 secondLayerTint = pow(float3(redBytes.y, greenBytes.y, blueBytes.y) / 255.0, 2.2);
    float3 thirdLayerTint = pow(float3(redBytes.z, greenBytes.z, blueBytes.z) / 255.0, 2.2);

    float3 colour = textureSample.rgb;
    float alpha = textureSample.a;
    if (regionTints.w > 0.5)
    {
        colour = firstLayerTint * sharpened.r;
        colour = lerp(colour, secondLayerTint, sharpened.g);
        colour = lerp(colour, thirdLayerTint, sharpened.b);
        alpha = sharpened.a;
    }

    layeredColour = float4(colour * overallTint.rgb, alpha * overallTint.a);
    layeredAlpha = layeredColour.a;
}
