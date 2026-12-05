#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using DotsAnimationToolkit.Editor;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

// The "New biome" form: name, and whether the biome shares a palette or gets its own copy.
public sealed class TerrainLookNewBiomeDetail : VisualElement
{
    const string DefaultBiomeName = "New biome";

    readonly Action<TerrainBiome> onCreated;
    readonly List<TerrainPalette> palettes = new List<TerrainPalette>();
    readonly TextField nameField;
    readonly DropdownField paletteField;
    readonly Label statusLine;
    bool copyPalette;

    public TerrainLookNewBiomeDetail(Action<TerrainBiome> onCreated, Action onCancel)
    {
        this.onCreated = onCreated;
        AddToClassList("terrain-look-biome-new");

        VisualElement biomeBody;
        Add(TerrainUi.MakeCard("New biome", out biomeBody));

        nameField = new TextField();
        nameField.SetValueWithoutNotify(DefaultBiomeName);
        biomeBody.Add(ToolkitChrome.MakePropertyRow("Name", nameField, "The biome's name. A number is added to the asset name if it is taken."));

        VisualElement paletteModeControl = TerrainUi.MakeSegmented(new string[] { "Use a palette", "Copy a palette" }, 0,
            (int selectedIndex) => copyPalette = selectedIndex == 1);
        biomeBody.Add(ToolkitChrome.MakePropertyRow("Palette mode", paletteModeControl,
            "Use shares the palette with other biomes. Copy makes a new palette asset this biome owns."));

        List<string> paletteNames = new List<string>();
        foreach (string guid in AssetDatabase.FindAssets("t:TerrainPalette"))
        {
            TerrainPalette palette = AssetDatabase.LoadAssetAtPath<TerrainPalette>(AssetDatabase.GUIDToAssetPath(guid));
            if (palette == null) continue;
            palettes.Add(palette);
            paletteNames.Add(palette.name);
        }
        paletteField = new DropdownField(paletteNames, paletteNames.Count > 0 ? 0 : -1);
        biomeBody.Add(ToolkitChrome.MakePropertyRow("Palette", paletteField, "The palette the biome starts with."));

        statusLine = TerrainUiLists.MakeStatusLine(string.Empty);
        Add(statusLine);

        VisualElement buttonRow = new VisualElement();
        buttonRow.AddToClassList("terrain-look-newplant__buttons");
        buttonRow.Add(TerrainUi.MakeSecondary("Create biome", ToolkitIcons.Plus, "Create the biome asset.", CreateBiome));
        buttonRow.Add(TerrainUi.MakeGhost("Cancel", null, "Close without creating", onCancel));
        Add(buttonRow);
    }

    void CreateBiome()
    {
        string biomeName = nameField.value != null ? nameField.value.Trim() : string.Empty;
        if (biomeName.Length == 0)
        {
            TerrainUiLists.SetLineText(statusLine, "Give the biome a name first.", ToolkitStatusTone.Warning);
            return;
        }

        int paletteIndex = paletteField.index;
        TerrainPalette chosenPalette = paletteIndex >= 0 && paletteIndex < palettes.Count ? palettes[paletteIndex] : null;

        if (!AssetDatabase.IsValidFolder(TerrainBiomeAssets.BiomeFolder))
            AssetDatabase.CreateFolder("Assets/Terrain", "Biomes");

        if (copyPalette && chosenPalette != null)
        {
            string sourcePath = AssetDatabase.GetAssetPath(chosenPalette);
            string copyPath = AssetDatabase.GenerateUniqueAssetPath(TerrainBiomeAssets.PaletteFolder + "/" + biomeName + " Palette.asset");
            if (!AssetDatabase.CopyAsset(sourcePath, copyPath))
            {
                TerrainUiLists.SetLineText(statusLine, "Could not copy the palette.", ToolkitStatusTone.Error);
                return;
            }
            chosenPalette = AssetDatabase.LoadAssetAtPath<TerrainPalette>(copyPath);
        }

        TerrainBiome biome = ScriptableObject.CreateInstance<TerrainBiome>();
        biome.displayName = biomeName;
        biome.palette = chosenPalette;
        biome.noiseStacks.Add(TerrainBiomeNoiseStack.CreateDefault());
        AssetDatabase.CreateAsset(biome, AssetDatabase.GenerateUniqueAssetPath(TerrainBiomeAssets.BiomeFolder + "/" + biomeName + ".asset"));
        AssetDatabase.SaveAssets();
        onCreated(biome);
    }
}
#endif
