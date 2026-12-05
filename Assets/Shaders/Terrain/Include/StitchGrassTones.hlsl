// StitchGrassTones.hlsl
// One flat tone per world-space patch, shared by the grass cards and the ground tint under the carpet so the
// two cannot drift apart. Hard steps, no gradient. Kinds 0/1 (grass, wheat) are the ground's; plant ids 0..15 are the cards'.
// Globals are pushed by the C# grass renderer (Shader.SetGlobalVectorArray); unset reads 0 = overlay off.

#ifndef STITCH_GRASS_TONES_INCLUDED
#define STITCH_GRASS_TONES_INCLUDED

float4 _StitchGrassToneDark[2];
float4 _StitchGrassToneBase[2];
float4 _StitchGrassToneLight[2];
// x = patch size metres (<=0 -> 6), y = dark threshold 0..1 (noise below it is dark),
// z = light threshold 0..1 (noise above it is light), w = ground overlay strength 0..1 (0 = ground untouched).
float4 _StitchGrassTonePatch[2];
// Optional ground colour per plant kind (linear rgb); a = 1 uses it for the ground under that kind, a = 0 (unset) keeps the card tones.
float4 _StitchGrassGroundTone[2];
// Zooming out to the far view, pushed by the grass renderer; unset reads 0 = close view.
// x = how far the cards have thinned out (0 none, 1 down to each cover's kept share), y = metres the camera has pulled back, z unused, w = tone patches coarsened 0..1.
float4 _StitchGrassZoomOut;
// xyz = where the close-view camera would be while zooming out (the carpet's size and edge fade are measured from it), w = 1 while zooming, 0 otherwise.
float4 _StitchGrassCloseViewCamera;
// How many times bigger the tone patches are when fully zoomed out (<= 1 or unset -> 6).
float _StitchGrassToneFarPatchScale;

// Per-plant tables for the grass cards, indexed by plant id 0..15 (same layout as the legacy arrays: patch x = metres, y = dark threshold, z = light threshold).
#define STITCH_PLANT_CAPACITY 16
float4 _StitchPlantToneDark[STITCH_PLANT_CAPACITY];
float4 _StitchPlantToneBase[STITCH_PLANT_CAPACITY];
float4 _StitchPlantToneLight[STITCH_PLANT_CAPACITY];
float4 _StitchPlantTonePatch[STITCH_PLANT_CAPACITY];
float4 _StitchPlantAccentTone[STITCH_PLANT_CAPACITY];

// Band shape dials: X stretch (band width / depth), border wobble frequency (in patch units) and strength, noise contrast.
#define STITCH_GRASS_BAND_STRETCH_X 3.0
#define STITCH_GRASS_WARP_FREQUENCY 3.1
#define STITCH_GRASS_WARP_STRENGTH 0.6
#define STITCH_GRASS_VALUE_CONTRAST 2.6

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

// Low-frequency patch value 0..1, the same for every caller. patchSizeScale > 1 gives fewer, bigger patches (the far view).
float StitchGrassPatchValueFromPatchSize(float2 worldXZ, float patchSize, float patchSizeScale)
{
    if (patchSize <= 0.0)
        patchSize = 6.0;
    patchSize *= patchSizeScale;
    // Bands: patchSize is the depth along world Z; X is stretched so a patch is STITCH_GRASS_BAND_STRETCH_X times wider.
    float2 samplePosition = worldXZ / patchSize;
    samplePosition.x /= STITCH_GRASS_BAND_STRETCH_X;
    // Domain warp from a smaller octave wobbles the borders without blending tones.
    float2 warpPosition = samplePosition * STITCH_GRASS_WARP_FREQUENCY + float2(17.3, 5.9);
    float2 warpOffset = float2(StitchGrassToneNoise(warpPosition), StitchGrassToneNoise(warpPosition + 31.7)) - 0.5;
    float2 warpedPosition = samplePosition + warpOffset * STITCH_GRASS_WARP_STRENGTH;
    float rawValue = StitchGrassToneNoise(warpedPosition) * 0.75 + StitchGrassToneNoise(warpedPosition * 2.3 + 11.0) * 0.25;
    // Value noise clusters around 0.5; stretch it so thresholds near 1/3 and 2/3 give roughly equal thirds.
    return saturate((rawValue - 0.5) * STITCH_GRASS_VALUE_CONTRAST + 0.5);
}

float StitchGrassPatchValueScaled(float2 worldXZ, int plantKind, float patchSizeScale)
{
    return StitchGrassPatchValueFromPatchSize(worldXZ, _StitchGrassTonePatch[plantKind].x, patchSizeScale);
}

float StitchGrassPatchValue(float2 worldXZ, int plantKind)
{
    return StitchGrassPatchValueScaled(worldXZ, plantKind, 1.0);
}

float StitchGrassFarPatchScale()
{
    return _StitchGrassToneFarPatchScale > 1.0 ? _StitchGrassToneFarPatchScale : 6.0;
}

float3 StitchGrassToneFromPatchValue(float patchValue, int kind)
{
    float4 patch = _StitchGrassTonePatch[kind];
    float3 tone = _StitchGrassToneBase[kind].rgb;
    tone = patchValue < patch.y ? _StitchGrassToneDark[kind].rgb : tone;
    tone = patchValue > patch.z ? _StitchGrassToneLight[kind].rgb : tone;
    return tone;
}

float StitchGrassGroundBandScaleFromPatchValue(float patchValue, int kind)
{
    float4 patch = _StitchGrassTonePatch[kind];
    float bandScale = 1.0;
    bandScale = patchValue < patch.y ? 0.82 : bandScale;
    bandScale = patchValue > patch.z ? 1.12 : bandScale;
    return bandScale;
}

// Close up: the small patches. Zoomed out they cross-fade into the same tones in fewer, bigger patches, which reads calmer from far.
// The two patterns are fixed in the world and only their mix changes, so nothing slides while the camera moves.
float3 StitchGrassToneAt(float2 worldXZ, int plantKind)
{
    int kind = clamp(plantKind, 0, 1);
    float coarsen = saturate(_StitchGrassZoomOut.w);
    float3 closeTone = float3(0.0, 0.0, 0.0);
    float3 farTone = float3(0.0, 0.0, 0.0);
    if (coarsen < 1.0)
        closeTone = StitchGrassToneFromPatchValue(StitchGrassPatchValueScaled(worldXZ, kind, 1.0), kind);
    if (coarsen > 0.0)
        farTone = StitchGrassToneFromPatchValue(StitchGrassPatchValueScaled(worldXZ, kind, StitchGrassFarPatchScale()), kind);
    return lerp(closeTone, farTone, coarsen);
}

float3 StitchPlantToneFromPatchValue(float patchValue, int plantId)
{
    float4 patch = _StitchPlantTonePatch[plantId];
    float3 tone = _StitchPlantToneBase[plantId].rgb;
    tone = patchValue < patch.y ? _StitchPlantToneDark[plantId].rgb : tone;
    tone = patchValue > patch.z ? _StitchPlantToneLight[plantId].rgb : tone;
    return tone;
}

// Same close/far cross-fade as StitchGrassToneAt, read from the per-plant tables.
float3 StitchPlantToneAt(float2 worldXZ, int plantId)
{
    int clampedPlantId = clamp(plantId, 0, STITCH_PLANT_CAPACITY - 1);
    float patchSize = _StitchPlantTonePatch[clampedPlantId].x;
    float coarsen = saturate(_StitchGrassZoomOut.w);
    float3 closeTone = float3(0.0, 0.0, 0.0);
    float3 farTone = float3(0.0, 0.0, 0.0);
    if (coarsen < 1.0)
        closeTone = StitchPlantToneFromPatchValue(StitchGrassPatchValueFromPatchSize(worldXZ, patchSize, 1.0), clampedPlantId);
    if (coarsen > 0.0)
        farTone = StitchPlantToneFromPatchValue(StitchGrassPatchValueFromPatchSize(worldXZ, patchSize, StitchGrassFarPatchScale()), clampedPlantId);
    return lerp(closeTone, farTone, coarsen);
}

// Ground under a plant kind: the pushed ground colour (a >= 0.5) with the same bands as a gentle brightness step, else the card tones.
// As the cards thin out for the far view the ground takes the cards' own tones, so a wheat field stays a wheat field from far.
float3 StitchGrassGroundToneAt(float2 worldXZ, int plantKind)
{
    int kind = clamp(plantKind, 0, 1);
    float4 groundTone = _StitchGrassGroundTone[kind];
    if (groundTone.a < 0.5)
        return StitchGrassToneAt(worldXZ, kind);

    float cardsThinned = saturate(_StitchGrassZoomOut.x);
    if (cardsThinned >= 1.0)
        return StitchGrassToneAt(worldXZ, kind);

    float coarsen = saturate(_StitchGrassZoomOut.w);
    float closeBand = 1.0;
    float farBand = 1.0;
    if (coarsen < 1.0)
        closeBand = StitchGrassGroundBandScaleFromPatchValue(StitchGrassPatchValueScaled(worldXZ, kind, 1.0), kind);
    if (coarsen > 0.0)
        farBand = StitchGrassGroundBandScaleFromPatchValue(StitchGrassPatchValueScaled(worldXZ, kind, StitchGrassFarPatchScale()), kind);
    float3 bareGround = groundTone.rgb * lerp(closeBand, farBand, coarsen);
    if (cardsThinned <= 0.0)
        return bareGround;
    return lerp(bareGround, StitchGrassToneAt(worldXZ, kind), cardsThinned);
}

#endif // STITCH_GRASS_TONES_INCLUDED
