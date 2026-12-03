// StitchGrassTones.hlsl
// One flat tone per world-space patch, shared by the grass cards and the ground tint under the carpet so the
// two cannot drift apart. Hard steps, no gradient. Plant kind: 0 = grass, 1 = wheat.
// Globals are pushed by the C# grass renderer (Shader.SetGlobalVectorArray); unset reads 0 = overlay off.

#ifndef STITCH_GRASS_TONES_INCLUDED
#define STITCH_GRASS_TONES_INCLUDED

float4 _StitchGrassToneDark[2];
float4 _StitchGrassToneBase[2];
float4 _StitchGrassToneLight[2];
// x = patch size metres (<=0 -> 6), y = dark threshold 0..1 (noise below it is dark),
// z = light threshold 0..1 (noise above it is light), w = ground overlay strength 0..1 (0 = ground untouched).
float4 _StitchGrassTonePatch[2];

float StitchGrassToneHash(float2 cell)
{
    return frac(sin(dot(cell, float2(127.1, 311.7))) * 43758.5453);
}

float StitchGrassToneNoise(float2 position)
{
    float2 cell = floor(position);
    float2 local = frac(position);
    float2 smoothLocal = local * local * (3.0 - 2.0 * local);
    float bottom = lerp(StitchGrassToneHash(cell), StitchGrassToneHash(cell + float2(1.0, 0.0)), smoothLocal.x);
    float top = lerp(StitchGrassToneHash(cell + float2(0.0, 1.0)), StitchGrassToneHash(cell + float2(1.0, 1.0)), smoothLocal.x);
    return lerp(bottom, top, smoothLocal.y);
}

// Low-frequency patch value 0..1, the same for every caller.
float StitchGrassPatchValue(float2 worldXZ, int plantKind)
{
    float patchSize = _StitchGrassTonePatch[plantKind].x;
    if (patchSize <= 0.0)
        patchSize = 6.0;
    float2 samplePosition = worldXZ / patchSize;
    return StitchGrassToneNoise(samplePosition) * 0.7 + StitchGrassToneNoise(samplePosition * 2.3 + 11.0) * 0.3;
}

float3 StitchGrassToneAt(float2 worldXZ, int plantKind)
{
    int kind = clamp(plantKind, 0, 1);
    float patchValue = StitchGrassPatchValue(worldXZ, kind);
    float4 patch = _StitchGrassTonePatch[kind];
    float3 tone = _StitchGrassToneBase[kind].rgb;
    tone = patchValue < patch.y ? _StitchGrassToneDark[kind].rgb : tone;
    tone = patchValue > patch.z ? _StitchGrassToneLight[kind].rgb : tone;
    return tone;
}

#endif // STITCH_GRASS_TONES_INCLUDED
