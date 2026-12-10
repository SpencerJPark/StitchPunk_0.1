using UnityEngine;
using UnityEngine.Serialization;

public enum GrassPlantKind
{
    Grass = 0,
    Wheat = 1
}

public enum GrassGroundToneMode
{
    PlantKindDefault = 0,
    CardTones = 1,
    OwnTone = 2
}

public enum GrassPressedMode
{
    PlantKindDefault = 0,
    Shrink = 1,
    LieFlat = 2
}

public enum GrassPressChannel
{
    FastB = 0,
    SlowA = 1
}

[CreateAssetMenu(menuName = "Stitch Punk/Terrain/Grass Cover Settings", fileName = "GrassCoverSettings")]
public class GrassCoverSettings : ScriptableObject
{
    [Tooltip("Card shapes and accent slices the carpet draws from.")]
    public GrassCardShapeSet shapeSet;
    [Tooltip("Set by the Ground Plant Set builder. When this set holds this cover, the carpet draws from the set's one atlas instead of the shape set's own array.")]
    public GroundPlantSet plantSet;
    [Min(0f), Tooltip("Card density; 0 grows nothing.")]
    public float cardsPerSquareMetre = 6f;
    [Min(0.01f), Tooltip("Width of one grass card in metres.")]
    public float cardWidthMetres = 0.7f;
    [Min(0.01f), Tooltip("Height of one grass card in metres.")]
    public float cardHeightMetres = 0.55f;
    [Range(0f, 1f), Tooltip("Chance a card uses an accent slice (flower, weed) instead of a plain shape slice.")]
    public float accentChance = 1f / 60f;
    [Tooltip("Which plant this cover draws; wheat reads rows and ripeness differently from grass.")]
    public GrassPlantKind plantKind = GrassPlantKind.Grass;

    [Header("Colour")]
    [Tooltip("Tone of the dark patches. The same tones also tint the ground under the carpet.")]
    public Color toneDark = new Color(0.16f, 0.36f, 0.17f, 1f);
    [Tooltip("Tone outside the dark and light patches. The same tones also tint the ground under the carpet.")]
    public Color toneBase = new Color(0.27f, 0.50f, 0.22f, 1f);
    [Tooltip("Tone of the light patches. The same tones also tint the ground under the carpet.")]
    public Color toneLight = new Color(0.45f, 0.66f, 0.28f, 1f);
    [Min(0.1f), Tooltip("Size of one colour patch in metres.")]
    public float patchSizeMetres = 2.2f;
    [Range(0f, 1f), Tooltip("Patch noise below this picks the dark tone.")]
    public float darkThreshold = 0.38f;
    [Range(0f, 1f), Tooltip("Patch noise above this picks the light tone; between the thresholds picks the base tone.")]
    public float lightThreshold = 0.62f;
    [Tooltip("Colour of accent cards (flowers, weeds). Needs the renderer to push it; until then accents use toneLight x _AccentBrightness.")]
    public Color accentTone = new Color(0.62f, 0.78f, 0.30f, 1f);

    [Header("Response")]
    [Range(0f, 90f), Tooltip("Largest bend a card takes from wind or a press, in degrees.")]
    public float maxBendDegrees = 60f;
    [Min(0f), Tooltip("How hard the grass resists bending; higher bends less.")]
    public float stiffness = 1f;
    [Min(0f), Tooltip("Frame rate of the stepped wind sway.")]
    public float windFramesPerSecond = 3f;
    [Tooltip("Which press channel flattens this grass when something walks through it.")]
    public GrassPressChannel pressChannel = GrassPressChannel.FastB;
    [Range(0f, 1f), Tooltip("Colour multiplier of a fully pressed card; below 1 a trampled lane reads darker than the standing grass.")]
    public float pressShade = 0.82f;
    [Min(0f), Tooltip("Seconds a pressed patch takes to stand back up.")]
    public float recoverySeconds = 1.5f;
    [Range(0f, 1f), Tooltip("Fraction of card height kept when fully pressed; 0 means use the plant-kind default.")]
    public float pressedHeightKeep = 0f;
    [Range(0f, 0.95f), Tooltip("Stored press below which the card stays flat before rising; 0 means use the plant-kind default.")]
    public float pressKnee = 0f;
    [Tooltip("Plant-kind default: wheat lies flat along the push direction, grass leans and darkens. Shrink keeps the card shrinking away (wheat cutting); Lie Flat forces lying flat.")]
    public GrassPressedMode pressedMode = GrassPressedMode.PlantKindDefault;
    [Min(0f), Tooltip("Random angular spread of lying-flat cards around the push direction, in degrees; 0 means use the default of 18.")]
    public float pressLieSpreadDegrees = 0f;

    [Header("Far view")]
    [FormerlySerializedAs("farViewKeepShare")]
    [Range(0f, 1f), Tooltip("Share of the cards still standing when fully zoomed out; the ones left grow so the covered ground stays the same. 0 means use the default (wheat keeps a quarter, anything else about an eighth).")]
    public float farViewPresence = 0f;
    [Range(0f, 3f), Tooltip("Card width multiplier reached at full zoom-out, on top of the growth that holds the cover. 0 means unchanged.")]
    public float farViewWidthScale = 0f;
    [Range(0f, 3f), Tooltip("Card height multiplier reached at full zoom-out, on top of the growth that holds the cover. 0 means unchanged.")]
    public float farViewHeightScale = 0f;

    [Header("Outline")]
    [Min(0f), Tooltip("Width of the outline drawn around each card, in metres on the standing card. 0 = no outline. Rebuild the ground plant set after the first cover in it gets a width.")]
    public float outlineWidthMetres = 0f;

    [Header("Ground")]
    [Tooltip("Plant-kind default: wheat grows on its own soil tone, grass keeps the card tones. Card Tones and Own Tone force either.")]
    public GrassGroundToneMode groundToneMode = GrassGroundToneMode.PlantKindDefault;
    [Tooltip("Ground colour under this cover when Ground Tone Mode is Own Tone (a plant-kind default of wheat uses soil brown).")]
    public Color groundTone = new Color(0.42f, 0.29f, 0.17f, 1f);

    static readonly Color DefaultSoilBrown = new Color(0.42f, 0.29f, 0.17f, 1f);

    public float EffectivePressedHeightKeep => pressedHeightKeep > 0f ? pressedHeightKeep : (plantKind == GrassPlantKind.Wheat ? 0.15f : 0.35f);
    public float EffectiveFarViewPresence => farViewPresence > 0f ? farViewPresence : (plantKind == GrassPlantKind.Wheat ? 0.25f : 0.12f);
    public float EffectiveFarViewWidthScale => farViewWidthScale > 0f ? farViewWidthScale : 1f;
    public float EffectiveFarViewHeightScale => farViewHeightScale > 0f ? farViewHeightScale : 1f;
    public float EffectivePressKnee => pressKnee > 0f ? pressKnee : (plantKind == GrassPlantKind.Wheat ? 0.3f : 0.6f);
    public float EffectivePressShade => plantKind == GrassPlantKind.Wheat ? Mathf.Min(pressShade, 0.7f) : pressShade;

    public bool EffectivePressLieFlat => pressedMode == GrassPressedMode.LieFlat
        || (pressedMode == GrassPressedMode.PlantKindDefault && plantKind == GrassPlantKind.Wheat);
    public float EffectivePressLieSpreadDegrees => pressLieSpreadDegrees > 0f ? pressLieSpreadDegrees : 18f;

    public bool EffectiveUseGroundTone => groundToneMode == GrassGroundToneMode.OwnTone
        || (groundToneMode == GrassGroundToneMode.PlantKindDefault && plantKind == GrassPlantKind.Wheat);
    public Color EffectiveGroundTone => groundToneMode == GrassGroundToneMode.OwnTone ? groundTone : DefaultSoilBrown;

    public bool CanGrow => cardsPerSquareMetre > 0f && shapeSet != null && shapeSet.ShapeSliceCount > 0;
}
