#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using DotsAnimationToolkit.Editor;
using UnityEngine;
using UnityEngine.UIElements;

// The "New plant" form: name, behaviour, sprites. Creation itself lives in TerrainLookPlantFactory.
public sealed class TerrainLookNewPlantDetail : VisualElement
{
    const string DefaultPlantName = "New plant";

    readonly GroundPlantSet plantSet;
    readonly Action<GrassCoverSettings> onCreated;
    readonly List<Sprite> sprites = new List<Sprite>();
    readonly TextField nameField;
    readonly Label statusLine;
    readonly Button createButton;
    GrassPlantKind plantKind = GrassPlantKind.Grass;

    public TerrainLookNewPlantDetail(GroundPlantSet plantSet, Action<GrassCoverSettings> onCreated, Action onCancel)
    {
        this.plantSet = plantSet;
        this.onCreated = onCreated;
        AddToClassList("terrain-look-newplant");

        VisualElement plantBody;
        Add(TerrainUi.MakeCard("New plant", out plantBody));

        nameField = new TextField();
        nameField.SetValueWithoutNotify(DefaultPlantName);
        nameField.RegisterCallback<BlurEvent>((BlurEvent blurEvent) => ShowUniqueName());
        plantBody.Add(ToolkitChrome.MakePropertyRow("Name", nameField, "The plant's asset name. A number is added if the name is taken."));

        VisualElement behaviourControl = TerrainUi.MakeSegmented(new string[] { "Grass-like", "Wheat-like" }, 0,
            (int selectedIndex) => plantKind = selectedIndex == 1 ? GrassPlantKind.Wheat : GrassPlantKind.Grass);
        plantBody.Add(ToolkitChrome.MakePropertyRow("Behaviour", behaviourControl,
            "Wheat lies flat when walked on and reads rows and ripeness. Grass-like plants only bend and shrink."));

        VisualElement spritesBody;
        Add(TerrainUi.MakeCard("Sprites", out spritesBody));
        TerrainLookSpriteStrip strip = new TerrainLookSpriteStrip(
            "Drop sprites here from the Project window",
            () => new List<Sprite>(sprites),
            (List<Sprite> newSprites) => { sprites.Clear(); sprites.AddRange(newSprites); });
        spritesBody.Add(strip);
        spritesBody.Add(TerrainUi.MakeHint("The plant set holds " + GroundPlantSet.MaxPlantCount + " plants at most."));

        statusLine = TerrainUiLists.MakeStatusLine(string.Empty);
        Add(statusLine);

        VisualElement buttonRow = new VisualElement();
        buttonRow.AddToClassList("terrain-look-newplant__buttons");
        createButton = TerrainUi.MakeSecondary("Create plant", ToolkitIcons.Plus,
            "Add this plant to the plant set and rebuild the atlas.", CreatePlant);
        buttonRow.Add(createButton);
        buttonRow.Add(TerrainUi.MakeGhost("Cancel", null, "Close without creating", onCancel));
        Add(buttonRow);

        int plantCount = plantSet != null && plantSet.covers != null ? plantSet.covers.Length : 0;
        if (!TerrainLookPlantLogic.CanAddPlant(plantCount))
        {
            createButton.SetEnabled(false);
            createButton.tooltip = TerrainLookPlantLogic.AddPlantDisabledReason(plantCount);
        }
    }

    List<string> ExistingPlantNames()
    {
        List<string> names = new List<string>();
        if (plantSet == null || plantSet.covers == null) return names;
        foreach (GrassCoverSettings cover in plantSet.covers)
            if (cover != null) names.Add(cover.name);
        return names;
    }

    void ShowUniqueName()
    {
        string unique = TerrainLookPlantLogic.MakeUniquePlantName(nameField.value, ExistingPlantNames());
        if (unique != nameField.value) nameField.SetValueWithoutNotify(unique);
    }

    void CreatePlant()
    {
        if (sprites.Count == 0)
        {
            TerrainUiLists.SetLineText(statusLine, "Add at least one sprite first.", ToolkitStatusTone.Warning);
            return;
        }

        GrassCoverSettings created;
        string problem;
        if (!TerrainLookPlantFactory.TryCreatePlant(plantSet, nameField.value, plantKind, sprites, out created, out problem))
        {
            TerrainUiLists.SetLineText(statusLine, problem, ToolkitStatusTone.Warning);
            return;
        }
        if (!string.IsNullOrEmpty(problem)) TerrainUiLists.SetLineText(statusLine, problem, ToolkitStatusTone.Warning);
        onCreated?.Invoke(created);
    }
}
#endif
