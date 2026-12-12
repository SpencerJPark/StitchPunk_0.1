// DollhouseDitherAlpha — screen-door fade for the dollhouse view. Wire Screen Position (Pixel mode) into
// Pixel Position and the Dollhouse Fade property into Shown, then feed the result to Alpha with Alpha Clipping on
// (threshold ~0.0001): 1 when shown is 1 or more, otherwise shown minus the Bayer threshold, so <= 0 is clipped.

#include "ShaderApiReflectionSupport.hlsl"
#include "../../Terrain/Include/StitchDollhouse.hlsl"

///<funchints>
///     <sg:ProviderKey>StitchPunk.DollhouseDitherAlpha</sg:ProviderKey>
///     <sg:DisplayName>Dollhouse Dither Alpha</sg:DisplayName>
///     <sg:SearchCategory>StitchPunk/Utility</sg:SearchCategory>
///</funchints>
///<paramhints name = "shown01">
///     <sg:DisplayName>Shown</sg:DisplayName>
///     <sg:Default>1</sg:Default>
///</paramhints>
///<paramhints name = "pixelPositionSS">
///     <sg:DisplayName>Pixel Position</sg:DisplayName>
///</paramhints>
///<paramhints name = "ditherAlpha">
///     <sg:DisplayName>Dither Alpha</sg:DisplayName>
///</paramhints>
UNITY_EXPORT_REFLECTION
void DollhouseDitherAlpha(float shown01, float2 pixelPositionSS, out float ditherAlpha)
{
    ditherAlpha = StitchDollhouseDitherAlpha(shown01, pixelPositionSS);
}
