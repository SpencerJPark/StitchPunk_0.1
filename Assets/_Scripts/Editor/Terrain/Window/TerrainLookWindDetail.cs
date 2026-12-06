#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using DotsAnimationToolkit.Editor;
using Unity.Scenes;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

// Wind tab detail: pick a weather preset to preview it in the Scene view, tune its wind, and set it as the world's starting weather.
public sealed class TerrainLookWindDetail : VisualElement
{
    private const string EllipsisClassName = "terrain-look-ellipsis";

    private readonly List<Action> sliderRefreshActions = new List<Action>();
    private WeatherPresetSO selectedPreset;
    private SerializedObject selectedPresetObject;
    private VisualElement selectionHost;
    private VisualElement presetListHost;

    public TerrainLookWindDetail()
    {
        selectedPreset = TerrainLookWindPreview.PreviewedPreset;
        Rebuild();
    }

    public void Refresh()
    {
        if (selectedPresetObject != null && selectedPreset != null) selectedPresetObject.Update();
        foreach (Action refreshAction in sliderRefreshActions) refreshAction();
    }

    private void Rebuild()
    {
        Clear();
        sliderRefreshActions.Clear();
        selectedPresetObject = null;

        WeatherLibrarySO library = TerrainLookWeatherWorld.LoadLibrary();
        if (library == null || library.presets == null || library.presets.Length == 0)
        {
            Add(TerrainUi.MakeEmpty("No weather presets", "Presets live in _WeatherLibrary.asset under Assets/ScriptableObjects/Weather.", "Show folder", PingWeatherFolder));
            return;
        }

        VisualElement presetsCard = TerrainUi.MakeCard("Presets", out VisualElement presetsBody);
        presetListHost = TerrainUiLists.MakeListSurface();
        presetsBody.Add(presetListHost);
        Add(presetsCard);
        FillPresetList(library);

        selectionHost = new VisualElement();
        Add(selectionHost);
        FillSelection();
    }

    private void FillPresetList(WeatherLibrarySO library)
    {
        presetListHost.Clear();
        foreach (WeatherPresetSO preset in library.presets)
        {
            if (preset == null) continue;
            WeatherPresetSO capturedPreset = preset;
            string metaText = "wind " + preset.windStrength.ToString("F2") + " / gust " + preset.gustiness.ToString("F2");
            presetListHost.Add(TerrainUiLists.MakeFlatRow(TerrainLookPlantLogic.FriendlyWeatherName(preset.name), metaText, preset == selectedPreset, (ClickEvent clickEvent) =>
            {
                selectedPreset = capturedPreset;
                TerrainLookWindPreview.PreviewPreset(capturedPreset);
                FillPresetList(library);
                FillSelection();
            }));
        }
    }

    private void FillSelection()
    {
        selectionHost.Clear();
        sliderRefreshActions.Clear();
        selectedPresetObject = null;

        if (selectedPreset == null)
        {
            selectionHost.Add(TerrainUi.MakeHint("Pick a preset to preview it in the Scene view."));
            return;
        }

        selectedPresetObject = new SerializedObject(selectedPreset);

        VisualElement windCard = TerrainUi.MakeCard("Wind", out VisualElement windBody);
        windBody.Add(MakePresetSlider("Direction (degrees)", 0f, 360f, "windDirectionDegrees", "Which way the wind blows, in degrees on the ground plane."));
        windBody.Add(MakePresetSlider("Strength", 0f, 1f, "windStrength", "How hard the wind bends the plants."));
        windBody.Add(MakePresetSlider("Gust size", 0f, 1f, "gustiness", "How strongly the wind comes in gusts."));
        selectionHost.Add(windCard);

        selectionHost.Add(MakeWorldCard());

        selectionHost.Add(TerrainUi.MakeGhost("Stop preview", null, "Return the Scene view to the world's own wind", TerrainLookWindPreview.StopPreview));
    }

    private VisualElement MakePresetSlider(string label, float minimum, float maximum, string propertyName, string tooltip)
    {
        SerializedObject presetObject = selectedPresetObject;
        VisualElement row = TerrainUi.MakeSliderRow(
            label,
            minimum,
            maximum,
            () =>
            {
                presetObject.Update();
                return presetObject.FindProperty(propertyName).floatValue;
            },
            (float newValue) =>
            {
                presetObject.Update();
                presetObject.FindProperty(propertyName).floatValue = newValue;
                presetObject.ApplyModifiedProperties();
            },
            tooltip,
            out Action refresh);
        sliderRefreshActions.Add(refresh);
        return row;
    }

    private VisualElement MakeWorldCard()
    {
        VisualElement worldCard = TerrainUi.MakeCard("World", out VisualElement worldBody);

        SubScene gameplaySubScene;
        WeatherAuthoring authoring;
        TerrainLookWeatherWorldState state = TerrainLookWeatherWorld.Inspect(out gameplaySubScene, out authoring);

        Label statusLine = TerrainUiLists.MakeStatusLine(string.Empty);
        statusLine.AddToClassList(EllipsisClassName);

        string useTooltip = "Make this preset the world's starting weather.";
        Button useButton = TerrainUi.MakeSecondary("Use in this world", null, useTooltip, () =>
        {
            string message;
            TerrainLookWeatherWorld.TryUsePresetInWorld(selectedPreset, out message);
            statusLine.tooltip = message;
            TerrainUiLists.SetLineText(statusLine, message, ToolkitStatusTone.Neutral);
        });
        worldBody.Add(useButton);

        if (state != TerrainLookWeatherWorldState.Ready)
        {
            useButton.SetEnabled(false);
            if (state == TerrainLookWeatherWorldState.SubSceneClosed)
            {
                useButton.tooltip = "Open the world's subscene first.";
                worldBody.Add(TerrainUi.MakeHint("The world's weather lives in the closed subscene " + gameplaySubScene.name + "."));
                worldBody.Add(TerrainUi.MakeSecondary("Open subscene", null, "Open the subscene for editing", () =>
                {
                    TerrainLookWeatherWorld.OpenGameplaySubScene();
                    Rebuild();
                }));
            }
            else if (state == TerrainLookWeatherWorldState.NoAuthoring)
            {
                useButton.tooltip = "The gameplay subscene has no weather object.";
                worldBody.Add(TerrainUi.MakeHint("The gameplay subscene " + gameplaySubScene.name + " has no WeatherAuthoring object, so there is nowhere to store the starting weather."));
            }
            else
            {
                useButton.tooltip = "This scene has no gameplay subscene.";
                worldBody.Add(TerrainUi.MakeHint("This scene has no gameplay subscene (a SubScene named <World>_Sub) to hold the weather."));
            }
        }

        worldBody.Add(statusLine);
        return worldCard;
    }

    private static void PingWeatherFolder()
    {
        WeatherLibrarySO library = TerrainLookWeatherWorld.LoadLibrary();
        if (library != null)
        {
            Selection.activeObject = library;
            EditorGUIUtility.PingObject(library);
            return;
        }
        UnityEngine.Object folder = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>("Assets/ScriptableObjects/Weather");
        if (folder != null) EditorGUIUtility.PingObject(folder);
    }
}
#endif
