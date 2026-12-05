#if UNITY_EDITOR
using UnityEngine.UIElements;

// The Look tab: swap ground, cliff, plant and weather art from inside the editor (Tasks/Plans/TerrainLook_System.md).
public sealed class TerrainLookPanel : TerrainToolPanel
{
    public override string DisplayName => "Look";

    public TerrainLookPanel()
    {
        VisualElement pane = TerrainUi.MakePane("Look", out VisualElement actions, out VisualElement body);
        body.Add(TerrainUi.MakeEmpty("Nothing to show yet", "The Look tab is being built.", null, null));
        Add(pane);
    }
}
#endif
