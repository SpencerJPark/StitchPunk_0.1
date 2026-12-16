// ToolkitSliceReadMode — turns one array sample into colour and alpha the way the array says to read it.
//
// Read Mode is FlipbookReadMode: 0 = plain colour, 1 = distance field layers (R, G, B = three layers,
// A = outline), 2 = distance field with two shapes (R with A, G with B; Second Shape switches).
// Each extra layer's tint alpha is that layer's strength. FRAGMENT STAGE ONLY (uses fwidth).

#include "ShaderApiReflectionSupport.hlsl"

///<funchints>
///     <sg:ProviderKey>DotsAnimationToolkit.ToolkitSliceReadMode</sg:ProviderKey>
///     <sg:DisplayName>Slice Read Mode</sg:DisplayName>
///     <sg:SearchCategory>DOTS Animation Toolkit</sg:SearchCategory>
///</funchints>
///<paramhints name = "textureSample">
///     <sg:DisplayName>Texture Sample</sg:DisplayName>
///</paramhints>
///<paramhints name = "readMode">
///     <sg:DisplayName>Read Mode</sg:DisplayName>
///     <sg:Default>0</sg:Default>
///</paramhints>
///<paramhints name = "baseTint">
///     <sg:DisplayName>Base Tint</sg:DisplayName>
///</paramhints>
///<paramhints name = "secondLayerTint">
///     <sg:DisplayName>Second Layer Tint</sg:DisplayName>
///</paramhints>
///<paramhints name = "thirdLayerTint">
///     <sg:DisplayName>Third Layer Tint</sg:DisplayName>
///</paramhints>
///<paramhints name = "secondShape">
///     <sg:DisplayName>Second Shape</sg:DisplayName>
///     <sg:Default>0</sg:Default>
///</paramhints>
UNITY_EXPORT_REFLECTION
void ToolkitSliceReadMode(
    float4 textureSample,
    float readMode,
    float4 baseTint,
    float4 secondLayerTint,
    float4 thirdLayerTint,
    float secondShape,
    out float3 surfaceColour,
    out float surfaceAlpha)
{
    // Derivatives are taken before any branch: they are undefined inside one.
    float4 changePerPixel = max(fwidth(textureSample), 0.0001);
    float4 sharpened = saturate((textureSample - 0.5) / changePerPixel + 0.5);

    surfaceColour = textureSample.rgb * baseTint.rgb;
    surfaceAlpha = textureSample.a;
    if (readMode > 1.5 && readMode < 2.5)
    {
        float shapeSwitch = saturate(secondShape);
        surfaceColour = baseTint.rgb * lerp(sharpened.r, sharpened.g, shapeSwitch);
        surfaceAlpha = lerp(sharpened.a, sharpened.b, shapeSwitch);
    }
    else if (readMode > 0.5 && readMode < 1.5)
    {
        surfaceColour = baseTint.rgb * sharpened.r;
        surfaceColour = lerp(surfaceColour, secondLayerTint.rgb, sharpened.g * secondLayerTint.a);
        surfaceColour = lerp(surfaceColour, thirdLayerTint.rgb, sharpened.b * thirdLayerTint.a);
        surfaceAlpha = sharpened.a;
    }
    surfaceAlpha *= baseTint.a;
}
