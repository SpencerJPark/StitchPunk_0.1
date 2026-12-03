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
// Stub for trampling: xy window origin, z window size, w unused.
float4 _StitchTrampleWindow;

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

// Neutral stub: xy bend direction, z fast press, w slow press. P4 (trampling) fills it from
// the window described by _StitchTrampleWindow.
float4 StitchTrampleAt(float2 worldXZ)
{
    return float4(0.0, 0.0, 0.0, 0.0);
}

#endif // STITCH_WEATHER_INCLUDED
