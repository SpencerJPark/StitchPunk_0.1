// StitchClouds.hlsl
// Cloud dapple only (globals + sun/ambient multipliers), split out of PaintedGroundCore.hlsl so units, the
// strategic proxy and the Cel includes can take cloud shadow without pulling the whole ground core in.
// Defines nothing but the three cloud globals and the Stitch*Cloud* functions. All globals 0 when unset = off.

#ifndef STITCH_CLOUDS_INCLUDED
#define STITCH_CLOUDS_INCLUDED

// Cloud dapple (MC-L7), global and outside any CBUFFER.
float4 _TerrainCloudDapple;  // x = strength 0..1, y = metres per noise cell, z = scroll speed m/s, w unused
float4 _TerrainCloudWind;    // xy = direction on XZ (zero = (1, 0)), z = stretch along the wind (<1 = 1), w = ambient share 0..1

float4 _TerrainCloudHeight;  // x = cloud plane height m (0 = no projection along the light), y = max shift m (0 = 60), zw unused

#ifndef SHADERGRAPH_PREVIEW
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

#endif // STITCH_CLOUDS_INCLUDED
