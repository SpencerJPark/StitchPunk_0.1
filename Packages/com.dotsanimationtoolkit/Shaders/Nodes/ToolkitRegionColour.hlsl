// ToolkitRegionColour — picks the colour of a merged group's colour region. A merged mesh built
// from a group with colour regions carries the region index in UV3.x; a mesh without that channel
// reads 0 and takes the main colour, so one graph draws both.

#include "ShaderApiReflectionSupport.hlsl"

///<funchints>
///     <sg:ProviderKey>DotsAnimationToolkit.ToolkitRegionColour</sg:ProviderKey>
///     <sg:DisplayName>Region Colour</sg:DisplayName>
///     <sg:SearchCategory>DOTS Animation Toolkit</sg:SearchCategory>
///</funchints>
///<paramhints name = "regionChannel">
///     <sg:DisplayName>Region Channel (UV3)</sg:DisplayName>
///</paramhints>
///<paramhints name = "mainColour">
///     <sg:DisplayName>Main Colour (Region A)</sg:DisplayName>
///</paramhints>
///<paramhints name = "regionColourB">
///     <sg:DisplayName>Region Colour B</sg:DisplayName>
///</paramhints>
///<paramhints name = "regionColourC">
///     <sg:DisplayName>Region Colour C</sg:DisplayName>
///</paramhints>
///<paramhints name = "regionColourD">
///     <sg:DisplayName>Region Colour D</sg:DisplayName>
///</paramhints>
UNITY_EXPORT_REFLECTION
void ToolkitRegionColour(
    float4 regionChannel,
    float4 mainColour,
    float4 regionColourB,
    float4 regionColourC,
    float4 regionColourD,
    out float4 regionColour)
{
    float regionIndex = round(regionChannel.x);
    regionColour = mainColour;
    regionColour = regionIndex > 0.5 ? regionColourB : regionColour;
    regionColour = regionIndex > 1.5 ? regionColourC : regionColour;
    regionColour = regionIndex > 2.5 ? regionColourD : regionColour;
}
