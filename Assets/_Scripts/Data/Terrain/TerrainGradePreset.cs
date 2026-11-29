using UnityEngine;

// Mood grade for a scene: shader globals, sun and URP colour adjustments. Value order rule: lit top > lower ground > face, face luminance 0.35 to 0.6 of its top.
[CreateAssetMenu(menuName = "Stitch Punk/Terrain/Grade Preset")]
public class TerrainGradePreset : ScriptableObject
{
    public Color ambientTint = Color.white;
    [Range(0f, 1f)] public float ambientBlend;

    public Color sunColour = Color.white;
    public float sunIntensity = 1f;
    public Vector3 sunEulerAngles = new Vector3(50f, -30f, 0f);

    [Range(0f, 1f)] public float cloudStrength;
    public float cloudScaleMetres = 22f;
    public float cloudSpeedMetresPerSecond = 1.5f;
    public Vector2 cloudWind = new Vector2(1f, 0.3f);
    [Tooltip("Cloud shadow cells stretched along the wind into long bands; 1 = round.")]
    [Min(1f)] public float cloudStretchAlongWind = 1f;
    [Tooltip("Share of the ambient light the cloud shadow also darkens, so back-lit faces show the bands too.")]
    [Range(0f, 1f)] public float cloudAmbientShare;

    public float postExposure;
    public float contrast;
    public Color colourFilter = Color.white;
    public float saturation;
    public float hueShift;

    public Color wallFaceColour = new Color(0.17f, 0.19f, 0.27f);
    [Tooltip("One uniform multiplier on the wall's main-light term (walls do not receive the sun's shadow map).")]
    [Range(0f, 1f)] public float wallFaceShade01 = 0.6f;
    public Color wallLipColour = new Color(0.30f, 0.33f, 0.42f);
    public Color wallFootColour = new Color(0.10f, 0.11f, 0.16f);

    [Tooltip("Optional face strip atlas for every movable-cliff wall in the scene; null = the wall material's own.")]
    public Texture2D wallFaceAtlas;
    [Tooltip("Metres of wall the face atlas spans top to bottom as one image anchored at the rim (16 m along); 0 = banded foot/body/lip strip.")]
    public float wallFaceAtlasMetresTall;
    [Tooltip("Multiplies face planes the atlas marks warm (atlas alpha below 1); white = off.")]
    public Color wallWarmPlaneTint = Color.white;
    [Tooltip("Walls lower than this and leaned past 30 degrees draw as a sloped dirt bank in wallLowBankColour (pale top edge, ink hatching); 0 = off.")]
    public float wallLowBankMaxHeightMetres;
    public Color wallLowBankColour = new Color(0.42f, 0.32f, 0.22f);
    [Tooltip("Low bank shape: x = visible band width variation 0-1 (dark ragged lower part), y = needle litter 0-1 instead of hatching, z = pale top edge strength 0-1.")]
    public Vector3 wallLowBankShape = new Vector3(0f, 0f, 1f);
    [Tooltip("Rock-skin walls this low or lower draw as one flat painted colour (wallPaintedStepColour), no face atlas and no ink; 0 = off.")]
    public float wallPaintedStepMaxHeightMetres;
    public Color wallPaintedStepColour = new Color(0.25f, 0.26f, 0.27f);
    [Tooltip("1 = no dashed ink line along any rim; 0 keeps the rim dashes.")]
    [Range(0f, 1f)] public float wallRimInkOff;
    // Scales the plateau-rim ink stroke the edge detect draws (1 = unchanged, 0 = none).
    [Range(0f, 1f)] public float wallRimInkStrength01 = 1f;

    public Color wallSnowColour = new Color(0.86f, 0.89f, 0.95f);
    [Tooltip("x = rim lip coverage 0-1, y = rim lip depth metres, z = body speck density 0-1, w = foot climb metres; all zero = no snow.")]
    public Vector4 wallSnowCover;
    [Tooltip("Scales the size of the face snow dabs; 0 or 1 = default.")]
    public float wallSnowDabSizeScale = 1f;
    [Tooltip("Rim cover hangs as drooping lobes instead of dabs (moss over a lip): x = strength 0-1 (0 = dabs), y = shortest droop m, z = longest droop m, w = lobe width m.")]
    public Vector4 wallSnowDroop;
}
