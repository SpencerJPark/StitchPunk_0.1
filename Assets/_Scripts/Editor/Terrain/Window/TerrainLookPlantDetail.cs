#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using DotsAnimationToolkit.Editor;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

// Edit one plant: sprites, size, tones, motion, far view. Cover fields go through a SerializedObject so Undo works.
public sealed class TerrainLookPlantDetail : VisualElement
{
    readonly GroundPlantSet plantSet;
    readonly GrassCoverSettings cover;
    readonly Action onChanged;
    readonly SerializedObject serializedCover;
    readonly List<Action> refreshers = new List<Action>();
    readonly List<TerrainLookSpriteStrip> spriteStrips = new List<TerrainLookSpriteStrip>();

    public TerrainLookPlantDetail(GroundPlantSet plantSet, GrassCoverSettings cover, Action onChanged)
    {
        this.plantSet = plantSet;
        this.cover = cover;
        this.onChanged = onChanged;
        serializedCover = new SerializedObject(cover);

        BuildSpritesCard();
        BuildSizeCard();
        BuildTonesCard();
        BuildMotionCard();
        BuildFarViewCard();
    }

    public void Refresh()
    {
        serializedCover.Update();
        for (int refresherIndex = 0; refresherIndex < refreshers.Count; refresherIndex++) refreshers[refresherIndex]();
        for (int stripIndex = 0; stripIndex < spriteStrips.Count; stripIndex++) spriteStrips[stripIndex].Refresh();
    }

    void BuildSpritesCard()
    {
        Add(TerrainUi.MakeCard("Sprites", out VisualElement body));
        if (cover.shapeSet == null)
        {
            body.Add(TerrainUi.MakeHint("This plant has no shape set, so it has no sprites to edit."));
            return;
        }
        body.Add(TerrainUiLists.MakeSectionLabel("Plant shapes"));
        body.Add(MakeSpriteStrip("Drop plant sprites here.", true));
        body.Add(TerrainUiLists.MakeSectionLabel("Accents (flowers, weeds)"));
        body.Add(MakeSpriteStrip("Drop flower or weed sprites here.", false));
    }

    TerrainLookSpriteStrip MakeSpriteStrip(string emptyText, bool isShapeList)
    {
        GrassCardShapeSet shapeSet = cover.shapeSet;
        TerrainLookSpriteStrip strip = new TerrainLookSpriteStrip(
            emptyText,
            () =>
            {
                Sprite[] current = isShapeList ? shapeSet.shapeSprites : shapeSet.accentSprites;
                return current == null ? new List<Sprite>() : new List<Sprite>(current);
            },
            (List<Sprite> edited) =>
            {
                Undo.RecordObject(shapeSet, "Edit plant sprites");
                if (isShapeList) shapeSet.shapeSprites = edited.ToArray();
                else shapeSet.accentSprites = edited.ToArray();
                EditorUtility.SetDirty(shapeSet);
                TerrainLookApplier.RequestAtlasRebuild(plantSet);
                onChanged?.Invoke();
            });
        spriteStrips.Add(strip);
        return strip;
    }

    void BuildSizeCard()
    {
        Add(TerrainUi.MakeCard("Size and density", out VisualElement body));
        AddSlider(body, "Plants per square metre", "cardsPerSquareMetre", 0f, 40f, "How many plants grow in each square metre. 0 grows nothing.");
        AddSlider(body, "Width (m)", "cardWidthMetres", 0.05f, 3f, "Width of one plant in metres.");
        AddSlider(body, "Height (m)", "cardHeightMetres", 0.05f, 3f, "Height of one plant in metres.");
        AddSlider(body, "Accent chance", "accentChance", 0f, 1f, "Chance a plant is an accent (flower or weed) instead of a plain shape.");
    }

    void BuildTonesCard()
    {
        Add(TerrainUi.MakeCard("Tones", out VisualElement body));
        AddColor(body, "Dark patches", "toneDark", "Colour of the dark patches. The ground under the plants takes the same tones.");
        AddColor(body, "Base", "toneBase", "Colour outside the dark and light patches.");
        AddColor(body, "Light patches", "toneLight", "Colour of the light patches.");
        AddColor(body, "Accent", "accentTone", "Colour of accent plants (flowers, weeds).");
        AddSlider(body, "Patch size (m)", "patchSizeMetres", 0.5f, 10f, "Size of one colour patch in metres.");
    }

    void BuildMotionCard()
    {
        Add(ToolkitChrome.MakeCard(null, "Motion", out VisualElement body, out VisualElement headerActions));
        headerActions.Add(TerrainUi.MakeSecondary("Blow", ToolkitIcons.Play,
            "Run a gust across the Scene view for 3 seconds so you can judge the motion without playing",
            TerrainLookWindPreview.StartGust));
        AddSlider(body, "Bend (degrees)", "maxBendDegrees", 0f, 90f, "Largest bend a plant takes from wind or a footstep, in degrees.");
        AddSlider(body, "Stiffness", "stiffness", 0f, 5f, "How hard the plant resists bending; higher bends less.");
        AddSlider(body, "Wind frame rate (per s)", "windFramesPerSecond", 0f, 30f, "How many steps per second the sway moves in.");

        body.Add(TerrainUiLists.MakeSectionLabel("When walked on"));
        AddEnumPopup(body, "Walked on", "pressedMode", "How the plant reacts when something walks through it. Default follows the plant kind.");
        AddSlider(body, "Stands back up (s)", "recoverySeconds", 0f, 10f, "Seconds a trampled patch takes to stand back up.");
        AddSlider(body, "Trampled shade", "pressShade", 0f, 1f, "How dark a fully trampled plant gets; 1 stays the same colour.");
    }

    void BuildFarViewCard()
    {
        SerializedProperty farViewProperty = serializedCover.FindProperty("farViewPresence") ?? serializedCover.FindProperty("farViewKeepShare");
        if (farViewProperty == null) return;
        Add(TerrainUi.MakeCard("Far view", out VisualElement body));
        AddSlider(body, "Far view presence", farViewProperty.name, 0f, 1f,
            "Share of the plants still standing when fully zoomed out. 0 uses the plant-kind default.");
        AddSlider(body, "Far view width", "farViewWidthScale", 0f, 3f, "Width multiplier reached when fully zoomed out. 0 leaves the width alone.");
        AddSlider(body, "Far view height", "farViewHeightScale", 0f, 3f, "Height multiplier reached when fully zoomed out. 0 leaves the height alone.");
    }

    void AddSlider(VisualElement body, string label, string propertyName, float minimum, float maximum, string tooltip)
    {
        SerializedProperty property = serializedCover.FindProperty(propertyName);
        if (property == null) return;
        VisualElement row = TerrainUi.MakeSliderRow(label, minimum, maximum,
            () => property.floatValue,
            (float value) =>
            {
                property.floatValue = value;
                serializedCover.ApplyModifiedProperties();
                onChanged?.Invoke();
            },
            tooltip, out Action refresh);
        refreshers.Add(refresh);
        body.Add(row);
    }

    void AddColor(VisualElement body, string label, string propertyName, string tooltip)
    {
        SerializedProperty property = serializedCover.FindProperty(propertyName);
        if (property == null) return;
        ColorField field = new ColorField();
        field.SetValueWithoutNotify(property.colorValue);
        field.RegisterValueChangedCallback((ChangeEvent<Color> changeEvent) =>
        {
            property.colorValue = changeEvent.newValue;
            serializedCover.ApplyModifiedProperties();
            onChanged?.Invoke();
        });
        refreshers.Add(() => field.SetValueWithoutNotify(property.colorValue));
        body.Add(ToolkitChrome.MakePropertyRow(label, field, tooltip));
    }

    static string FriendlyPressedModeName(string enumName)
    {
        if (enumName == nameof(GrassPressedMode.PlantKindDefault)) return "As this plant kind does";
        if (enumName == nameof(GrassPressedMode.Shrink)) return "Squashes down";
        if (enumName == nameof(GrassPressedMode.LieFlat)) return "Bends over flat";
        return enumName;
    }

    void AddEnumPopup(VisualElement body, string label, string propertyName, string tooltip)
    {
        SerializedProperty property = serializedCover.FindProperty(propertyName);
        if (property == null) return;
        List<string> names = new List<string>(Enum.GetNames(typeof(GrassPressedMode)));
        PopupField<string> popup = new PopupField<string>(names, Mathf.Clamp(property.enumValueIndex, 0, names.Count - 1));
        popup.formatListItemCallback = FriendlyPressedModeName;
        popup.formatSelectedValueCallback = FriendlyPressedModeName;
        popup.RegisterValueChangedCallback((ChangeEvent<string> changeEvent) =>
        {
            property.enumValueIndex = names.IndexOf(changeEvent.newValue);
            serializedCover.ApplyModifiedProperties();
            onChanged?.Invoke();
        });
        refreshers.Add(() => popup.SetValueWithoutNotify(names[Mathf.Clamp(property.enumValueIndex, 0, names.Count - 1)]));
        body.Add(ToolkitChrome.MakePropertyRow(label, popup, tooltip));
    }
}
#endif
