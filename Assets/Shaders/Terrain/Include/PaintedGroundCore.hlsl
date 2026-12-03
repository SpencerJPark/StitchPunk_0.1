// PaintedGroundCore.hlsl
// The painted-ground maths, written as plain functions with no dependency on material
// globals so it can be used two ways:
//   1. by PaintedGround.shader (hand-written URP shader), and
//   2. from Shader Graph: PaintedGroundNodes.hlsl wraps these as reflected nodes (Unity 6.5+,
//      they show up in the Create Node menu under Painted/). On older Shader Graph, use
//      Custom Function nodes (Type = File, this file, Name without the _float suffix).
//
// All positions are world-space XZ in metres.

#ifndef PAINTED_GROUND_CORE_INCLUDED
#define PAINTED_GROUND_CORE_INCLUDED

// Lighting.hlsl gives Light / InputData / GetMainLight / the light loop. PaintedGround.shader
// includes it already; Shader Graph (Unlit target) does not, so pull it in here, except in
// the graph's node previews where it is unavailable.
#ifndef SHADERGRAPH_PREVIEW
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
#endif

// ---------------------------------------------------------------------------------------------
// 1. Layer sampling with anti-tiling.
//    The texture is projected top-down from world XZ, then sampled a second time rotated 37
//    degrees at another scale, and the two are swapped by patchMask (a large-scale noise cut
//    to 0/1 patches). Because the swap is by patches, contrast is preserved.
// ---------------------------------------------------------------------------------------------
void PaintedLayer_float(Texture2D tex, SamplerState ss, float2 wxz, float tileSize,
                        float secondScale, float patchMask, out float3 col)
{
    const float2x2 kRot = float2x2(0.7986, -0.6018, 0.6018, 0.7986);
    float2 uv = wxz / max(tileSize, 0.01);
    float3 a = tex.Sample(ss, uv).rgb;
    float2 uv2 = mul(kRot, uv) * secondScale + float2(0.37, 0.71);
    float3 b = tex.Sample(ss, uv2).rgb;
    col = lerp(a, b, patchMask);
}

// ---------------------------------------------------------------------------------------------
// 2. Splat weights + their world-space gradients from a world-space splat texture.
//    Central differences at +-step metres. The baked map is a signed distance field per
//    channel (0.5 = border, +-4 m = 1/0), so the gradient is continuous and (w-0.5)/|grad|
//    is true metres from the border. No per-triangle seams.
//    bounds = (minX, minZ, sizeX, sizeZ) of the texture's world rectangle.
// ---------------------------------------------------------------------------------------------
void SplatGradient_float(Texture2D splat, SamplerState ss, float2 wxz, float4 bounds, float step,
                         out float3 w, out float2 gradR, out float2 gradG, out float2 gradB)
{
    float2 inv = 1.0 / max(bounds.zw, 0.001);
    float2 uv  = (wxz - bounds.xy) * inv;
    float2 dx  = float2(step, 0) * inv;
    float2 dy  = float2(0, step) * inv;
    w = splat.Sample(ss, uv).rgb;
    float3 px = splat.Sample(ss, uv + dx).rgb, mx = splat.Sample(ss, uv - dx).rgb;
    float3 pz = splat.Sample(ss, uv + dy).rgb, mz = splat.Sample(ss, uv - dy).rgb;
    float k = 0.5 / max(step, 0.001);
    gradR = float2(px.r - mx.r, pz.r - mz.r) * k;
    gradG = float2(px.g - mx.g, pz.g - mz.g) * k;
    gradB = float2(px.b - mx.b, pz.b - mz.b) * k;
}

// Fallback for vertex-colour splats: gradient from screen derivatives (per triangle, seams).
void DerivativeGradient_float(float w, float2 wxz, out float2 grad)
{
    float2 dPx = ddx(wxz), dPy = ddy(wxz);
    float  dwx = ddx(w),   dwy = ddy(w);
    float  det = dPx.x * dPy.y - dPx.y * dPy.x;
    grad = abs(det) > 1e-9 ? float2(dwx * dPy.y - dwy * dPx.y, dwy * dPx.x - dwx * dPy.x) / det : float2(0, 0);
}

// ---------------------------------------------------------------------------------------------
// 3. Painted border ("fringe").
//    Paints layerCol over colIn where w > 0.5, but the border is drawn from a strip texture:
//    the strip is sampled ACROSS the edge (row top = inside, bottom = outside) and ALONG it,
//    so whatever silhouette is painted in the strip becomes the shape of the border.
//    Strip channels: R = coverage, G = highlight rim, B = ink line. `rows` strips stacked
//    vertically, `row` selects one (0 = top).
// ---------------------------------------------------------------------------------------------
void PaintedFringe_float(Texture2D fringe, SamplerState ss,
                         float w, float2 grad, float2 wxz,
                         float row, float rows, float widthM, float lengthM,
                         float wobble, float wobbleAmount,
                         float3 layerCol, float3 colIn, float inkIn, float rimIn,
                         out float3 colOut, out float inkOut, out float rimOut)
{
    float  gl   = length(grad);
    float  dist = (w - 0.5) / max(gl, 1e-4);                 // metres inside (+) / outside (-)
    float2 tang = gl > 1e-5 ? float2(-grad.y, grad.x) / gl : float2(1, 0);
    float  s = dot(wxz, tang) / max(lengthM, 0.01);          // along the border
    float  v = 0.5 - dist / max(widthM, 0.01);               // 0 inside .. 1 outside
    v += (wobble - 0.5) * wobbleAmount;
    v = saturate(v) * 0.96 + 0.02;                           // stay inside this row
    float2 uv = float2(s, 1.0 - (row + v) / rows);
    float3 f = fringe.Sample(ss, uv).rgb;

    float a = f.r;
    colOut = lerp(colIn, layerCol, a);
    rimOut = max(rimIn * (1.0 - a), f.g);
    inkOut = max(inkIn * (1.0 - a), f.b);
}

// ---------------------------------------------------------------------------------------------
// 3b. Tile transition (Don't Starve style), same in/out shape as PaintedFringe_float.
//     The border art is drawn in tile space so it never bends round a curve: each grid cell takes
//     the 16-case marching-squares pattern of its 4 corner weights and samples that pre-drawn cell.
//     cornerWeights = (top-left, top-right, bottom-right, bottom-left), top = +Z. Corners are shared
//     with the neighbouring cells, so neighbours always agree and no seam can open.
//     Atlas: 8 x 4 cells, case c variant v at column c % 8, row c / 8 + 2v. R coverage, G rim, B ink.
// ---------------------------------------------------------------------------------------------
// Case/variant/inset/atlas-uv math shared by every 8 x 4 case atlas sample (Texture2D atlas and cliff Texture2DArray slices).
void PaintedTransitionTileAtlasLookup(float caseIndex, float2 cellCoordinate, float variantSeed,
                                      out float2 atlasUV, out float2 atlasDdx, out float2 atlasDdy)
{
    float2 cellIndex = floor(cellCoordinate);
    float2 cellLocal = frac(cellCoordinate);
    // Integer hash, mirrored in TerrainEdgeTileCases.VariantFor: terrace outlines pick the same variant on the CPU.
    int2   hashCell = (int2)cellIndex;
    uint   variantHash = (uint)(hashCell.x * 73856093) ^ (uint)(hashCell.y * 19349663) ^ (uint)((int)variantSeed * 83492791);
    variantHash ^= variantHash >> 13;
    variantHash *= 0x5bd1e995u;
    variantHash ^= variantHash >> 15;
    float  variant = (float)(variantHash & 1u);

    // Gradients from the continuous coordinate: the frac() jump at cell borders would pick the smallest mip in a one-pixel line.
    atlasDdx = ddx(cellCoordinate) / float2(8.0, 4.0);
    atlasDdy = ddy(cellCoordinate) / float2(8.0, 4.0);
    // Inset by half a texel of the mip actually sampled (128 px cells at mip 0), so filtering never reads the neighbouring cell.
    float  texelsPerPixel = max(length(ddx(cellCoordinate)), length(ddy(cellCoordinate))) * 128.0;
    float  insetInCell = min(0.5 * max(texelsPerPixel, 1.0) / 128.0, 0.25);
    float2 insetLocal = clamp(cellLocal, insetInCell, 1.0 - insetInCell);
    float  atlasColumn = fmod(caseIndex, 8.0);
    float  atlasRow = floor(caseIndex / 8.0) + 2.0 * variant;
    atlasUV = float2((atlasColumn + insetLocal.x) / 8.0, 1.0 - (atlasRow + 1.0 - insetLocal.y) / 4.0);
}

void PaintedTransitionTileCoverage_float(Texture2D atlas, SamplerState ss,
                                         float4 cornerWeights, float2 cellCoordinate, float variantSeed,
                                         float3 layerCol, float3 colIn, float inkIn, float rimIn,
                                         out float3 colOut, out float inkOut, out float rimOut, out float coverageOut)
{
    float4 cornerInside = step(0.5, cornerWeights);
    float  caseIndex = dot(cornerInside, float4(1, 2, 4, 8));
    // Fully outside / fully inside cells never sample: at low mips the atlas cells bleed into each other and drew a grid.
    if (caseIndex < 0.5)
    {
        colOut = colIn; inkOut = inkIn; rimOut = rimIn; coverageOut = 0.0;
        return;
    }
    if (caseIndex > 14.5)
    {
        colOut = layerCol; inkOut = 0.0; rimOut = 0.0; coverageOut = 1.0;
        return;
    }
    float2 atlasUV; float2 atlasDdx; float2 atlasDdy;
    PaintedTransitionTileAtlasLookup(caseIndex, cellCoordinate, variantSeed, atlasUV, atlasDdx, atlasDdy);
    float3 tile = atlas.SampleGrad(ss, atlasUV, atlasDdx, atlasDdy).rgb;

    float a = tile.r;
    colOut = lerp(colIn, layerCol, a);
    rimOut = max(rimIn * (1.0 - a), tile.g);
    inkOut = max(inkIn * (1.0 - a), tile.b);
    coverageOut = a;
}

void PaintedTransitionTile_float(Texture2D atlas, SamplerState ss,
                                 float4 cornerWeights, float2 cellCoordinate, float variantSeed,
                                 float3 layerCol, float3 colIn, float inkIn, float rimIn,
                                 out float3 colOut, out float inkOut, out float rimOut)
{
    float discardedCoverage;
    PaintedTransitionTileCoverage_float(atlas, ss, cornerWeights, cellCoordinate, variantSeed,
                                        layerCol, colIn, inkIn, rimIn, colOut, inkOut, rimOut, discardedCoverage);
}

// ---------------------------------------------------------------------------------------------
// 4. Macro variation, rim and ink, applied once at the end.
// ---------------------------------------------------------------------------------------------
void PaintedFinish_float(float3 col, float macroNoise, float3 macroDark, float3 macroLight,
                         float macroStrength, float rim, float4 rimColor, float ink, float4 inkColor,
                         out float3 outCol)
{
    float3 tint = lerp(macroDark, macroLight, macroNoise) * 2.0;
    col *= lerp(float3(1, 1, 1), tint, macroStrength);
    col  = lerp(col, rimColor.rgb * col * 1.6 + rimColor.rgb * 0.25, rim * rimColor.a);
    col  = lerp(col, col * inkColor.rgb, ink * inkColor.a);
    outCol = col;
}

// ---------------------------------------------------------------------------------------------
// 5. Flat "painted" lighting: ambient + shadowed main light (mostly no N.L) + soft point
//    light pools. For Shader Graph, use an Unlit graph, multiply your colour by this, and add
//    the Boolean keywords _MAIN_LIGHT_SHADOWS, _MAIN_LIGHT_SHADOWS_CASCADE,
//    _MAIN_LIGHT_SHADOWS_SCREEN, _ADDITIONAL_LIGHTS, _ADDITIONAL_LIGHT_SHADOWS,
//    _CLUSTER_LIGHT_LOOP, _SHADOWS_SOFT to the blackboard (Global, multi-compile) so URP
//    can drive them. screenUV = Screen Position node (Default).
// ---------------------------------------------------------------------------------------------
// Set by a C# bridge via Shader.SetGlobalVector/Float. Unset globals read (0,0,0,0): alpha 0 blends
// to no ambient change and flash 0 adds nothing, so the look is unchanged when the bridge is absent.
float4 _TerrainAmbientColor;   // rgb = ambient multiplier, a = blend amount (0 = off)
float _TerrainLightningFlash;  // added to the final lighting
float _TerrainGroundExposureBoost;  // lighting is multiplied by 1 + this (0 = off); set by WorldAtmosphereDriver

// Global look dials, pushed by TerrainLightingBridge. Both read 0 when unset, which changes nothing.
float _StitchShadowSoftening;     // 0 = each material's own shadow strength, 1 = no cast shadows anywhere
float _StitchShadowBandHardness;  // 0 = soft painted falloff, 1 = hard cel edge on shadows and form shading

// Cloud dapple (MC-L7), global and outside any CBUFFER; all 0 when unset = off.
float4 _TerrainCloudDapple;  // x = strength 0..1, y = metres per noise cell, z = scroll speed m/s, w unused
float4 _TerrainCloudWind;    // xy = direction on XZ (zero = (1, 0)), z = stretch along the wind (<1 = 1), w = ambient share 0..1

float4 _TerrainCloudHeight;  // x = cloud plane height m (0 = no projection along the light), y = max shift m (0 = 60), zw unused

// Coloured light through glass, written by TintedGlassShadowFeature. Params x = 0 when the feature is absent.
float4x4 _StitchTintedShadowWorldToLight;  // world position -> (u, v, depth01), depth01 = 0 nearest the sun
float4 _StitchTintedShadowParams;          // x = enabled, y = depth bias, z = strength

// Ink look, pushed by TerrainLightingBridge while the global STITCH_INK_LOOK keyword is on. Only the ground reads it.
float4 _StitchInkColor;        // rgb = the one ink colour

#ifndef SHADERGRAPH_PREVIEW
TEXTURE2D(_StitchTintedShadowTexture);     // rgb = colour the sunlight was filtered to, a = depth01 of the nearest glass

float3 StitchTintedSunlight(float3 positionWS)
{
    if (_StitchTintedShadowParams.x < 0.5)
        return float3(1, 1, 1);

    float3 lightCoord = mul(_StitchTintedShadowWorldToLight, float4(positionWS, 1.0)).xyz;
    if (any(lightCoord.xy < 0.0) || any(lightCoord.xy > 1.0))
        return float3(1, 1, 1);

    float4 glass = SAMPLE_TEXTURE2D_LOD(_StitchTintedShadowTexture, sampler_LinearClamp, lightCoord.xy, 0);
    // Only surfaces further from the sun than the glass are tinted, so the glass itself and anything above it stay clean.
    float behindGlass = step(glass.a + _StitchTintedShadowParams.y, lightCoord.z);
    return lerp(float3(1, 1, 1), glass.rgb, behindGlass * _StitchTintedShadowParams.z);
}

float StitchBandedLightAmount(float lightAmount, float bandCentre, float bandHalfWidth)
{
    float banded = smoothstep(bandCentre - bandHalfWidth, bandCentre + bandHalfWidth, lightAmount);
    return lerp(lightAmount, banded, saturate(_StitchShadowBandHardness));
}

// Smooth 0-1 value noise for bending the edge-tile lattice (PaintedGround _GroundEdgeWarp).
float GroundEdgeWarpHash(float2 cell)
{
    return frac(sin(dot(cell, float2(127.1, 311.7))) * 43758.5453);
}

float GroundEdgeWarpNoise(float2 position)
{
    float2 cell = floor(position);
    float2 local = position - cell;
    float2 eased = local * local * (3.0 - 2.0 * local);
    float lowerRow = lerp(GroundEdgeWarpHash(cell), GroundEdgeWarpHash(cell + float2(1.0, 0.0)), eased.x);
    float upperRow = lerp(GroundEdgeWarpHash(cell + float2(0.0, 1.0)), GroundEdgeWarpHash(cell + float2(1.0, 1.0)), eased.x);
    return lerp(lowerRow, upperRow, eased.y);
}

float StitchCloudHash(float2 cell)
{
    return frac(sin(dot(cell, float2(127.1, 311.7))) * 43758.5453);
}

float StitchCloudValueNoise(float2 position)
{
    float2 cell = floor(position);
    float2 local = frac(position);
    float2 smoothLocal = local * local * (3.0 - 2.0 * local);
    float bottom = lerp(StitchCloudHash(cell), StitchCloudHash(cell + float2(1, 0)), smoothLocal.x);
    float top = lerp(StitchCloudHash(cell + float2(0, 1)), StitchCloudHash(cell + float2(1, 1)), smoothLocal.x);
    return lerp(bottom, top, smoothLocal.y);
}

// 1 = fully sunlit, 1 - strength = deep inside a cloud shadow. Returns 1 when the dial is unset.
float StitchCloudSunMultiplier(float3 positionWS, float3 lightDirectionWS)
{
    if (_TerrainCloudDapple.x <= 0.0 || _TerrainCloudDapple.y <= 0.0)
        return 1.0;

    // Project along the light onto the cloud plane so shadows line up across plateau tops and feet. x = 0 = no projection.
    if (_TerrainCloudHeight.x > 0.0)
    {
        float2 projectionShift = lightDirectionWS.xz * ((_TerrainCloudHeight.x - positionWS.y) / max(lightDirectionWS.y, 0.2));
        float maxShift = _TerrainCloudHeight.y > 0.0 ? _TerrainCloudHeight.y : 60.0;
        float shiftLength = length(projectionShift);
        if (shiftLength > maxShift)
            projectionShift *= maxShift / shiftLength;
        positionWS.xz += projectionShift;
    }

    float2 wind = _TerrainCloudWind.xy;
    wind = dot(wind, wind) < 1e-6 ? float2(1, 0) : normalize(wind);
    float2 samplePosition = (positionWS.xz + wind * (_Time.y * _TerrainCloudDapple.z)) / _TerrainCloudDapple.y;
    float windStretch = _TerrainCloudWind.z;
    if (windStretch > 1.0)
    {
        float alongWind = dot(samplePosition, wind);
        float acrossWind = dot(samplePosition, float2(-wind.y, wind.x));
        samplePosition = wind * (alongWind / windStretch) + float2(-wind.y, wind.x) * acrossWind;
    }
    float noise = StitchCloudValueNoise(samplePosition) * 0.65 + StitchCloudValueNoise(samplePosition * 2.3 + 17.0) * 0.35;
    float cloudShadow = smoothstep(0.45, 0.7, noise);
    return lerp(1.0, 1.0 - saturate(_TerrainCloudDapple.x), cloudShadow);
}

float StitchCloudSunMultiplier(float3 positionWS)
{
    return StitchCloudSunMultiplier(positionWS, float3(0, 1, 0));
}

float StitchCloudAmbientMultiplier(float3 positionWS)
{
    return lerp(1.0, StitchCloudSunMultiplier(positionWS), saturate(_TerrainCloudWind.w));
}
#endif

// ignoreMainShadowMap > 0.5: no shadow-map term, and ambient + main light are scaled by one uniform factor (uniformMainLightShade); used by cliff walls so they never self-shadow.
void PaintedLightingCore(float3 positionWS, float3 normalWS, float2 screenUV,
                         float3 ambientTint, float shadowStrength, float ndotlInfluence,
                         float pointBoost, float ignoreMainShadowMap, float uniformMainLightShade, float mainShadowMapMute, out float3 lighting)
{
#ifdef SHADERGRAPH_PREVIEW
    lighting = float3(1, 1, 1);
#else
    InputData inputData = (InputData)0;                       // name required by LIGHT_LOOP_BEGIN
    inputData.positionWS = positionWS;
    inputData.normalWS = normalWS;
    inputData.viewDirectionWS = GetWorldSpaceNormalizeViewDir(positionWS);
    inputData.normalizedScreenSpaceUV = screenUV;

    #if defined(_MAIN_LIGHT_SHADOWS_SCREEN)
    float4 shadowCoord = float4(screenUV, 0.0, 1.0);
    #else
    float4 shadowCoord = TransformWorldToShadowCoord(positionWS);
    #endif

    // The positionWS overload applies URP's soft fade near the shadow distance; the shadowCoord-only one cuts shadows off in a hard line.
    Light mainLight = GetMainLight(shadowCoord, positionWS, half4(1, 1, 1, 1));
    float castShadow  = StitchBandedLightAmount(mainLight.shadowAttenuation, 0.5, 0.05);
    float formShading = StitchBandedLightAmount(saturate(dot(normalWS, mainLight.direction)), 0.025, 0.025);
    float shade = lerp(1.0, castShadow, shadowStrength * (1.0 - saturate(_StitchShadowSoftening)));
    shade = ignoreMainShadowMap > 0.5 ? 1.0 : shade;
    // Round 13A: beside a wall foot the wall field's own cast term replaces the shadow map (its hard wavy edge copies the rim).
    shade = lerp(shade, 1.0, saturate(mainShadowMapMute));
    float ndl  = lerp(1.0, formShading, ndotlInfluence);

    lighting = SampleSH(half3(0, 1, 0)) * ambientTint * lerp(float3(1, 1, 1), _TerrainAmbientColor.rgb, _TerrainAmbientColor.a);
    lighting *= StitchCloudAmbientMultiplier(positionWS);
    lighting += mainLight.color * StitchTintedSunlight(positionWS) * (shade * ndl * StitchCloudSunMultiplier(positionWS, mainLight.direction));
    // Round 11: the wall's uniform face shade scales ambient plus main light together (additional lights below stay unscaled).
    lighting *= ignoreMainShadowMap > 0.5 ? uniformMainLightShade : 1.0;

    #if defined(_ADDITIONAL_LIGHTS) || defined(_ADDITIONAL_LIGHTS_VERTEX)
        #if USE_CLUSTER_LIGHT_LOOP
        UNITY_LOOP for (uint dirIndex = 0; dirIndex < min(URP_FP_DIRECTIONAL_LIGHTS_COUNT, MAX_VISIBLE_LIGHTS); dirIndex++)
        {
            Light dirLight = GetAdditionalLight(dirIndex, positionWS, half4(1, 1, 1, 1));
            lighting += dirLight.color * dirLight.shadowAttenuation;
        }
        #endif
        uint pixelLightCount = GetAdditionalLightsCount();
        LIGHT_LOOP_BEGIN(pixelLightCount)
            Light l = GetAdditionalLight(lightIndex, positionWS, half4(1, 1, 1, 1));
            float atten = l.distanceAttenuation * l.shadowAttenuation * pointBoost;
            atten = atten / (1.0 + atten);                    // soft shoulder, no hotspot
            lighting += l.color * atten;
        LIGHT_LOOP_END
    #endif

    lighting *= 1.0 + _TerrainGroundExposureBoost;
    lighting += _TerrainLightningFlash.xxx;
#endif
}

void PaintedLighting_float(float3 positionWS, float3 normalWS, float2 screenUV,
                           float3 ambientTint, float shadowStrength, float ndotlInfluence,
                           float pointBoost, out float3 lighting)
{
    PaintedLightingCore(positionWS, normalWS, screenUV, ambientTint, shadowStrength, ndotlInfluence, pointBoost, 0.0, 1.0, 0.0, lighting);
}

void PaintedLightingWallFootMuted_float(float3 positionWS, float3 normalWS, float2 screenUV,
                                        float3 ambientTint, float shadowStrength, float ndotlInfluence,
                                        float pointBoost, float mainShadowMapMute, out float3 lighting)
{
    PaintedLightingCore(positionWS, normalWS, screenUV, ambientTint, shadowStrength, ndotlInfluence, pointBoost, 0.0, 1.0, mainShadowMapMute, lighting);
}

void PaintedLightingUnshadowedFace_float(float3 positionWS, float3 normalWS, float2 screenUV,
                                         float3 ambientTint, float ndotlInfluence,
                                         float pointBoost, float faceShade, out float3 lighting)
{
    PaintedLightingCore(positionWS, normalWS, screenUV, ambientTint, 0.0, ndotlInfluence, pointBoost, 1.0, faceShade, 0.0, lighting);
}

#endif // PAINTED_GROUND_CORE_INCLUDED
