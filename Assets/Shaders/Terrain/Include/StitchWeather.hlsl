// StitchWeather.hlsl
// World-space wind for grass and foliage. Self-contained: needs only _Time and the globals below.
// Unset globals read as 0 = wind off. All positions are world-space XZ in metres.
//
// Wind maths ported from Dylearn's 3D Pixel Art Grass demo (Grass.gdshader): two scrolling samples
// of one noise with diverging directions and mismatched speed and scale, multiplied, biased and
// mapped to -1..1. Here the noise is procedural and the sampling is in world space.
//
// MIT License. Copyright (c) 2026 Dylearn.
// Permission is hereby granted, free of charge, to any person obtaining a copy of this software
// and associated documentation files, to deal in the software without restriction, including
// without limitation the rights to use, copy, modify, merge, publish, distribute, sublicense,
// and/or sell copies, subject to the above copyright notice and this permission notice being
// included in all copies or substantial portions of the software. The software is provided
// "as is", without warranty of any kind.

#ifndef STITCH_WEATHER_INCLUDED
#define STITCH_WEATHER_INCLUDED

// Globals, outside any CBUFFER; set by C# via Shader.SetGlobalVector.
// xy = wind direction on XZ (zero length -> (1,0)), z = strength 0..1, w = gustiness 0..1.
float4 _StitchWind;
// x = metres per noise cell (<=0 -> 12), y = scroll speed m/s (<=0 -> 3),
// z = wind frames per second (<=0 -> 3), w unused.
float4 _StitchWindNoise;
// x = ground wetness 0 dry .. 1 soaked (WeatherState.wetness01), yzw unused. Pushed by WeatherShaderBridge;
// Weather_System.md Phase 2 shaders read it, nothing does yet.
float4 _StitchWetness;
// Trample window: xy = window origin (min corner, world XZ), z = window size in metres,
// w = 1 when a field is bound, else 0.
float4 _StitchTrampleWindow;
// Trample field: rg = bend direction XZ, b = fast press, a = slow press.
Texture2D _StitchTrampleField;
SamplerState sampler_StitchTrampleField;
Texture2D _StitchTrampleHeldDirection;
SamplerState sampler_StitchTrampleHeldDirection;
// Far trample mask (larger window, same layout and same stamps as the close one).
float4 _StitchTrampleFarWindow;
Texture2D _StitchTrampleFarField;
SamplerState sampler_StitchTrampleFarField;
Texture2D _StitchTrampleFarHeldDirection;
SamplerState sampler_StitchTrampleFarHeldDirection;

static const float STITCH_TRAMPLE_CLOSE_EDGE_BAND = 0.1;

static const float STITCH_WIND_DIVERGE_RADIANS = 0.17453293; // 10 degrees, as the source demo
static const float STITCH_WIND_BIAS = 0.365;
static const float STITCH_WIND_STEADY_LEAN = 0.3;

float StitchHash21(float2 cell)
{
    float3 hashInput = frac(float3(cell.xyx) * 0.1031);
    hashInput += dot(hashInput, hashInput.yzx + 33.33);
    return frac((hashInput.x + hashInput.y) * hashInput.z);
}

// Smooth value noise, 0..1.
float StitchValueNoise(float2 position)
{
    float2 cell = floor(position);
    float2 local = frac(position);
    float2 smoothed = local * local * (3.0 - 2.0 * local);
    float bottomLeft = StitchHash21(cell);
    float bottomRight = StitchHash21(cell + float2(1.0, 0.0));
    float topLeft = StitchHash21(cell + float2(0.0, 1.0));
    float topRight = StitchHash21(cell + float2(1.0, 1.0));
    return lerp(lerp(bottomLeft, bottomRight, smoothed.x), lerp(topLeft, topRight, smoothed.x), smoothed.y);
}

float StitchSteppedTime(float timeSeconds, float framesPerSecond, float cardRandom01)
{
    float framesPerSecondResolved = framesPerSecond;
    if (framesPerSecondResolved <= 0.0)
        framesPerSecondResolved = _StitchWindNoise.z;
    if (framesPerSecondResolved <= 0.0)
        framesPerSecondResolved = 3.0;
    return floor(timeSeconds * framesPerSecondResolved + cardRandom01) / framesPerSecondResolved;
}

float2 StitchWindDirection()
{
    float2 rawDirection = _StitchWind.xy;
    float lengthSquared = dot(rawDirection, rawDirection);
    if (lengthSquared < 1e-8)
        return float2(1.0, 0.0);
    return rawDirection * rsqrt(lengthSquared);
}

float2 StitchRotateDirection(float2 direction, float radiansAngle)
{
    float sine = sin(radiansAngle);
    float cosine = cos(radiansAngle);
    return float2(direction.x * cosine - direction.y * sine, direction.x * sine + direction.y * cosine);
}

float StitchWindAt(float2 worldXZ, float steppedTime)
{
    float strength = saturate(_StitchWind.z);
    if (strength <= 0.0)
        return 0.0;

    float metresPerCell = _StitchWindNoise.x;
    if (metresPerCell <= 0.0)
        metresPerCell = 12.0;
    float scrollSpeed = _StitchWindNoise.y;
    if (scrollSpeed <= 0.0)
        scrollSpeed = 3.0;

    float2 windDirection = StitchWindDirection();
    float2 directionLeft = StitchRotateDirection(windDirection, STITCH_WIND_DIVERGE_RADIANS);
    float2 directionRight = StitchRotateDirection(windDirection, -STITCH_WIND_DIVERGE_RADIANS);

    // Noise is scrolled against the wind so the pattern travels downwind.
    float2 scrollLeft = directionLeft * (steppedTime * scrollSpeed);
    float2 scrollRight = directionRight * (steppedTime * scrollSpeed * 0.89 * 3.14159265 / 3.0);

    float noiseLeft = StitchValueNoise((worldXZ - scrollLeft) / metresPerCell);
    float noiseRight = StitchValueNoise((worldXZ - scrollRight) / (metresPerCell / 0.8) + float2(17.3, 5.1));

    float combined = saturate(noiseLeft * noiseRight + STITCH_WIND_BIAS);
    float gust = (combined - 0.5) * 2.0;

    float gustiness = saturate(_StitchWind.w);
    float shaped = lerp(STITCH_WIND_STEADY_LEAN, gust, gustiness);
    return clamp(shaped * strength, -1.0, 1.0);
}

// xy bend direction (world XZ, may be zero), z fast press, w slow press; all 0 = no press.
// Close mask wins inside its window and hands over to the far mask across its edge band; mip 0 so it is safe in the vertex stage.
float4 StitchTrampleAt(float2 worldXZ)
{
    float closeWeight = 0.0;
    float4 closeSample = float4(0.0, 0.0, 0.0, 0.0);
    if (_StitchTrampleWindow.w >= 0.5 && _StitchTrampleWindow.z > 0.0)
    {
        float2 closeUv = (worldXZ - _StitchTrampleWindow.xy) / _StitchTrampleWindow.z;
        if (closeUv.x >= 0.0 && closeUv.x <= 1.0 && closeUv.y >= 0.0 && closeUv.y <= 1.0)
        {
            float closeEdgeDistance01 = min(min(closeUv.x, 1.0 - closeUv.x), min(closeUv.y, 1.0 - closeUv.y));
            closeWeight = saturate(closeEdgeDistance01 / STITCH_TRAMPLE_CLOSE_EDGE_BAND);
            closeSample = _StitchTrampleField.SampleLevel(sampler_StitchTrampleField, closeUv, 0);
        }
    }

    float4 farSample = float4(0.0, 0.0, 0.0, 0.0);
    if (_StitchTrampleFarWindow.w >= 0.5 && _StitchTrampleFarWindow.z > 0.0)
    {
        float2 farUv = (worldXZ - _StitchTrampleFarWindow.xy) / _StitchTrampleFarWindow.z;
        if (farUv.x >= 0.0 && farUv.x <= 1.0 && farUv.y >= 0.0 && farUv.y <= 1.0)
        {
            float farEdgeDistance01 = min(min(farUv.x, 1.0 - farUv.x), min(farUv.y, 1.0 - farUv.y));
            farSample = _StitchTrampleFarField.SampleLevel(sampler_StitchTrampleFarField, farUv, 0);
            farSample.zw *= saturate(farEdgeDistance01 / 0.02);
        }
    }

    return lerp(farSample, closeSample, closeWeight);
}

// Fall direction (world XZ, may be zero) that a slow-recovery plant keeps while it lies, close mask blended into far; see the stamp shader's HeldDirection pass.
float2 StitchTrampleHeldDirectionAt(float2 worldXZ)
{
    float closeWeight = 0.0;
    float2 closeDirection = float2(0.0, 0.0);
    if (_StitchTrampleWindow.w >= 0.5 && _StitchTrampleWindow.z > 0.0)
    {
        float2 closeUv = (worldXZ - _StitchTrampleWindow.xy) / _StitchTrampleWindow.z;
        if (closeUv.x >= 0.0 && closeUv.x <= 1.0 && closeUv.y >= 0.0 && closeUv.y <= 1.0)
        {
            float closeEdgeDistance01 = min(min(closeUv.x, 1.0 - closeUv.x), min(closeUv.y, 1.0 - closeUv.y));
            closeWeight = saturate(closeEdgeDistance01 / STITCH_TRAMPLE_CLOSE_EDGE_BAND);
            closeDirection = _StitchTrampleHeldDirection.SampleLevel(sampler_StitchTrampleHeldDirection, closeUv, 0).xy;
        }
    }

    float2 farDirection = float2(0.0, 0.0);
    if (_StitchTrampleFarWindow.w >= 0.5 && _StitchTrampleFarWindow.z > 0.0)
    {
        float2 farUv = (worldXZ - _StitchTrampleFarWindow.xy) / _StitchTrampleFarWindow.z;
        if (farUv.x >= 0.0 && farUv.x <= 1.0 && farUv.y >= 0.0 && farUv.y <= 1.0)
            farDirection = _StitchTrampleFarHeldDirection.SampleLevel(sampler_StitchTrampleFarHeldDirection, farUv, 0).xy;
    }

    return lerp(farDirection, closeDirection, closeWeight);
}

#endif // STITCH_WEATHER_INCLUDED
