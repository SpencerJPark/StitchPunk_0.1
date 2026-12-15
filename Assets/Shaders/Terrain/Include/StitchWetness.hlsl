// StitchWetness.hlsl
// Wet ground look (Weather_System.md Phase 2): darkens and slightly desaturates an albedo by the ground wetness.
// Split out of StitchWeather.hlsl so Painted/Ground can take it without the wind and trample globals.
// Unset global reads 0 = dry, no change.

#ifndef STITCH_WETNESS_INCLUDED
#define STITCH_WETNESS_INCLUDED

// Global, outside any CBUFFER; pushed by WeatherShaderBridge.
// x = wetness 0 dry .. 1 soaked (WeatherState.wetness01), y = ground darkening at full wetness,
// z = road darkening at full wetness, w = desaturation at full wetness.
float4 _StitchWetness;

// Apply before lighting. roadAmount01 = 1 on a road (its own SDF), 0 on open ground, grass and tufts.
float3 StitchWetAlbedo(float3 albedo, float roadAmount01)
{
    float wetness01 = saturate(_StitchWetness.x);
    if (wetness01 <= 0.0)
        return albedo;
    float darkening = saturate(lerp(_StitchWetness.y, _StitchWetness.z, saturate(roadAmount01)) * wetness01);
    float luminance = dot(albedo, float3(0.2126, 0.7152, 0.0722));
    float3 desaturated = lerp(albedo, luminance.xxx, saturate(_StitchWetness.w * wetness01));
    return desaturated * (1.0 - darkening);
}

#endif // STITCH_WETNESS_INCLUDED
