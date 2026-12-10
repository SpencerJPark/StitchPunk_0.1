// StitchCachedShadow.hlsl
// The sun shadow of everything that cannot move, drawn once into rings of ground around the camera focus by
// CachedSunShadowCache.cs. Include after URP's Lighting.hlsl (it uses URP's sampler_LinearClampCompare).
// Unset globals read 0 rings, so a scene without the cache is unchanged.

#ifndef STITCH_CACHED_SHADOW_INCLUDED
#define STITCH_CACHED_SHADOW_INCLUDED

#define STITCH_CACHED_SHADOW_MAX_RINGS 4

// One plain depth texture a ring: a comparison sample of a texture array does not compile on Shader Graph's lower shader targets.
TEXTURE2D_SHADOW(_StitchCachedShadowRing0);
TEXTURE2D_SHADOW(_StitchCachedShadowRing1);
TEXTURE2D_SHADOW(_StitchCachedShadowRing2);
TEXTURE2D_SHADOW(_StitchCachedShadowRing3);
float4x4 _StitchCachedShadowWorldToRing[STITCH_CACHED_SHADOW_MAX_RINGS];  // world position -> (u, v, depth as stored)
float4 _StitchCachedShadowRingsDrawn;  // one component a ring: 1 = drawn, 0 = nothing to sample
float4 _StitchCachedShadowParams;      // x = ring count, y = edge fade as a fraction of the half width, z = strength, w = ring tint on

float StitchCachedShadowRingLitAmount(int ringIndex, float3 ringCoord)
{
    if (ringIndex == 0)
        return SAMPLE_TEXTURE2D_SHADOW(_StitchCachedShadowRing0, sampler_LinearClampCompare, ringCoord);
    if (ringIndex == 1)
        return SAMPLE_TEXTURE2D_SHADOW(_StitchCachedShadowRing1, sampler_LinearClampCompare, ringCoord);
    if (ringIndex == 2)
        return SAMPLE_TEXTURE2D_SHADOW(_StitchCachedShadowRing2, sampler_LinearClampCompare, ringCoord);
    return SAMPLE_TEXTURE2D_SHADOW(_StitchCachedShadowRing3, sampler_LinearClampCompare, ringCoord);
}

// x = 1 lit, 0 in a cached shadow; y = index of the ring that answered (-1 none), for the debug tint.
// Takes the smallest drawn ring that holds the point and fades across its last edge into the next one out.
float2 StitchCachedSunShadowAndRing(float3 positionWS)
{
    int ringCount = (int)_StitchCachedShadowParams.x;
    float litAmount = 0.0;
    float weightLeft = 1.0;
    float answeringRing = -1.0;
    for (int ringIndex = 0; ringIndex < STITCH_CACHED_SHADOW_MAX_RINGS; ringIndex++)
    {
        if (ringIndex >= ringCount || weightLeft < 0.001 || _StitchCachedShadowRingsDrawn[ringIndex] < 0.5)
            continue;
        float3 ringCoord = mul(_StitchCachedShadowWorldToRing[ringIndex], float4(positionWS, 1.0)).xyz;
        float2 fromCentre = abs(ringCoord.xy * 2.0 - 1.0);
        float towardEdge = max(fromCentre.x, fromCentre.y);
        if (towardEdge >= 1.0 || ringCoord.z <= 0.0 || ringCoord.z >= 1.0)
            continue;
        float ringWeight = weightLeft * saturate((1.0 - towardEdge) / max(_StitchCachedShadowParams.y, 0.001));
        float ringLit = StitchCachedShadowRingLitAmount(ringIndex, ringCoord);
        litAmount += ringLit * ringWeight;
        weightLeft -= ringWeight;
        answeringRing = answeringRing < 0.0 ? ringIndex : answeringRing;
    }
    litAmount += weightLeft;
    return float2(lerp(1.0, litAmount, _StitchCachedShadowParams.z), answeringRing);
}

float StitchCachedSunShadowAmount(float3 positionWS)
{
    if (_StitchCachedShadowParams.x < 0.5)
        return 1.0;
    return StitchCachedSunShadowAndRing(positionWS).x;
}

float3 StitchCachedShadowRingTint(float3 positionWS)
{
    if (_StitchCachedShadowParams.x < 0.5 || _StitchCachedShadowParams.w < 0.5)
        return float3(1.0, 1.0, 1.0);
    float answeringRing = StitchCachedSunShadowAndRing(positionWS).y;
    if (answeringRing < -0.5) return float3(1.0, 1.0, 1.0);
    if (answeringRing < 0.5) return float3(1.0, 0.6, 0.6);
    if (answeringRing < 1.5) return float3(0.6, 1.0, 0.6);
    if (answeringRing < 2.5) return float3(0.6, 0.6, 1.0);
    return float3(1.0, 1.0, 0.5);
}

#endif
