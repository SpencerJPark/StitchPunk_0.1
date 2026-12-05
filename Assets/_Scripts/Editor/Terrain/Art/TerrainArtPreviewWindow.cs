#if UNITY_EDITOR
using System;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

public sealed class TerrainArtPreviewWindow : EditorWindow
{
    private TerrainBakeSet shownSet;

    [MenuItem("Stitch Punk/Terrain/Dev/Art Slot Preview")]
    public static TerrainArtPreviewWindow Open()
    {
        TerrainArtPreviewWindow window = GetWindow<TerrainArtPreviewWindow>();
        window.titleContent = new GUIContent("Art Slot Preview");
        window.Show();
        return window;
    }

    public void Show(TerrainBakeSet set)
    {
        shownSet = set;
        Rebuild();
    }

    public void CreateGUI()
    {
        Rebuild();
    }

    private void Rebuild()
    {
        VisualElement root = rootVisualElement;
        root.Clear();
        TerrainUi.ApplyStyles(root);
        root.AddToClassList("terrain-window");

        VisualElement actions;
        VisualElement body;
        VisualElement pane = TerrainUi.MakePane("Bake set", out actions, out body);
        root.Add(pane);

        if (shownSet != null)
        {
            body.Add(new TerrainBakeSetRow(shownSet, null));
            return;
        }

        body.Add(TerrainUi.MakeEmpty("No bake set", "A bake set lists the source images of one baked texture.", null, null));

        foreach (TerrainArtSlotId slotId in Enum.GetValues(typeof(TerrainArtSlotId)))
        {
            Texture2D throwawayImage = null;
            TerrainArtSlotDefinition definition = TerrainArtSlots.Get(slotId);
            body.Add(new TerrainArtSlotField(definition, definition.displayName, () => throwawayImage, (Texture2D picked) => throwawayImage = picked));
        }
    }
}
#endif
