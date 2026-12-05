#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

// Palette dropdown plus Duplicate and New. Raises PaletteChosen only for what the user did, never for a programmatic default.
public sealed class TerrainLookPalettePicker : VisualElement
{
    const string NewPaletteFolder = "Assets/Terrain/Palettes";
    const string NewPaletteBaseName = "TerrainPalette";

    readonly DropdownField dropdown;
    readonly Button duplicateButton;
    readonly List<TerrainPalette> palettes = new List<TerrainPalette>();

    public event Action<TerrainPalette> PaletteChosen;

    public TerrainPalette Selected { get; private set; }
    public int PaletteCount { get { return palettes.Count; } }

    public TerrainLookPalettePicker()
    {
        AddToClassList("terrain-look-picker");

        dropdown = new DropdownField();
        dropdown.AddToClassList("terrain-look-picker__dropdown");
        dropdown.tooltip = "The palette this tab edits. With a tile open, choosing one also gives that tile the palette.";
        dropdown.RegisterValueChangedCallback((ChangeEvent<string> changeEvent) => ChooseByIndex(dropdown.index));
        Add(dropdown);

        duplicateButton = TerrainUi.MakeSecondary("Duplicate", null, "Copy this palette to a new asset beside it.", DuplicateSelected);
        Add(duplicateButton);
        Add(TerrainUi.MakeGhost("New", null, "Create an empty palette in " + NewPaletteFolder + ".", CreateNewPalette));

        Reload();
    }

    public void Reload()
    {
        palettes.Clear();
        List<string> names = new List<string>();
        foreach (string guid in AssetDatabase.FindAssets("t:TerrainPalette"))
        {
            TerrainPalette palette = AssetDatabase.LoadAssetAtPath<TerrainPalette>(AssetDatabase.GUIDToAssetPath(guid));
            if (palette == null) continue;
            palettes.Add(palette);
            names.Add(palette.name);
        }
        dropdown.choices = names;
        if (Selected != null && !palettes.Contains(Selected)) Selected = null;
        if (Selected == null && palettes.Count > 0) Selected = palettes[0];
        ShowSelected();
    }

    public void SetSelected(TerrainPalette palette)
    {
        if (palette != null && !palettes.Contains(palette)) Reload();
        Selected = palette != null && palettes.Contains(palette) ? palette : Selected;
        ShowSelected();
    }

    void ShowSelected()
    {
        int index = Selected != null ? palettes.IndexOf(Selected) : -1;
        dropdown.SetEnabled(palettes.Count > 0);
        duplicateButton.SetEnabled(Selected != null);
        if (index >= 0) dropdown.SetValueWithoutNotify(palettes[index].name);
        else dropdown.SetValueWithoutNotify(string.Empty);
    }

    void ChooseByIndex(int index)
    {
        if (index < 0 || index >= palettes.Count) return;
        Selected = palettes[index];
        PaletteChosen?.Invoke(Selected);
    }

    void DuplicateSelected()
    {
        if (Selected == null) return;
        string sourcePath = AssetDatabase.GetAssetPath(Selected);
        string copyPath = AssetDatabase.GenerateUniqueAssetPath(
            Path.Combine(Path.GetDirectoryName(sourcePath), Selected.name + " Copy.asset").Replace('\\', '/'));
        if (!AssetDatabase.CopyAsset(sourcePath, copyPath)) return;
        ChooseCreated(copyPath);
    }

    public void CreateNewPalette()
    {
        EnsureFolder(NewPaletteFolder);
        string path = AssetDatabase.GenerateUniqueAssetPath(NewPaletteFolder + "/" + NewPaletteBaseName + ".asset");
        AssetDatabase.CreateAsset(ScriptableObject.CreateInstance<TerrainPalette>(), path);
        AssetDatabase.SaveAssets();
        ChooseCreated(path);
    }

    void ChooseCreated(string assetPath)
    {
        TerrainPalette created = AssetDatabase.LoadAssetAtPath<TerrainPalette>(assetPath);
        Selected = created;
        Reload();
        PaletteChosen?.Invoke(created);
    }

    static void EnsureFolder(string folderPath)
    {
        string[] parts = folderPath.Split('/');
        string current = parts[0];
        for (int partIndex = 1; partIndex < parts.Length; partIndex++)
        {
            string next = current + "/" + parts[partIndex];
            if (!AssetDatabase.IsValidFolder(next)) AssetDatabase.CreateFolder(current, parts[partIndex]);
            current = next;
        }
    }
}
#endif
