#ifndef STITCH_DOLLHOUSE_INCLUDED
#define STITCH_DOLLHOUSE_INCLUDED

// Published by C# while the coat menu is open. Radius 0 is the never-set default and means off.
float4 _DollhouseViewerPosition;
float4 _DollhousePlayerPosition;
float _DollhouseRadius;
float _DollhouseGrassShown01;

// 1 when the point is inside the dollhouse corridor, else 0. Radius 0 = off.
// Measured on the ground plane: a card root sits on the ground while the viewer is 2 m up, so a true capsule misses tall plants near the camera.
float StitchDollhouseInsideCorridor(float3 pointWS)
{
    if (_DollhouseRadius <= 0.0)
    {
        return 0.0;
    }
    float2 segmentStart = _DollhouseViewerPosition.xz;
    float2 segment = _DollhousePlayerPosition.xz - segmentStart;
    float segmentLengthSquared = max(dot(segment, segment), 1e-6);
    float along01 = saturate(dot(pointWS.xz - segmentStart, segment) / segmentLengthSquared);
    float2 offsetFromClosest = pointWS.xz - (segmentStart + segment * along01);
    return dot(offsetFromClosest, offsetFromClosest) <= _DollhouseRadius * _DollhouseRadius ? 1.0 : 0.0;
}

// 4x4 Bayer screen-door as a graph-friendly alpha: 1 when shown01 >= 1, else shown01 - threshold (<= 0 means the pixel is clipped).
float StitchDollhouseDitherAlpha(float shown01, float2 pixelPositionSS)
{
    if (shown01 >= 1.0)
    {
        return 1.0;
    }
    static const float bayer4x4[16] =
    {
        0.0, 8.0, 2.0, 10.0,
        12.0, 4.0, 14.0, 6.0,
        3.0, 11.0, 1.0, 9.0,
        15.0, 7.0, 13.0, 5.0
    };
    uint2 pixel = (uint2)floor(pixelPositionSS) & 3u;
    float threshold = (bayer4x4[pixel.y * 4u + pixel.x] + 0.5) / 16.0;
    return shown01 - threshold;
}

// Clips the pixel when shown01 is at or below the pattern threshold. shown01 >= 1 never clips, shown01 <= 0 always clips.
void StitchDollhouseDitherClip(float shown01, float2 pixelPositionSS)
{
    if (shown01 >= 1.0)
    {
        return;
    }
    clip(StitchDollhouseDitherAlpha(shown01, pixelPositionSS));
}

// Per-card fade amount = lerp(1, _DollhouseGrassShown01, inside).
float StitchDollhouseCardShown01(float3 cardRootWS)
{
    return lerp(1.0, _DollhouseGrassShown01, StitchDollhouseInsideCorridor(cardRootWS));
}

#endif
