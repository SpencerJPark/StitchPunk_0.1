#if UNITY_EDITOR
using System;
using DotsAnimationToolkit.Editor;
using UnityEngine.UIElements;

// List pieces shared by the Terrain Editor panels (flat rows on a darker surface, section labels, one-line status rows).
public static class TerrainUiLists
{
    private const string SurfaceClassName = "terrain-list-surface";
    private const string RowNameClassName = "terrain-list-row__name";
    private const string RowMetaClassName = "terrain-list-row__meta";
    private const string SectionLabelClassName = "terrain-list-section";
    private const string StatusLineClassName = "terrain-status-line";
    private const string WrapLineClassName = "terrain-wrap-line";

    // The darker list body; put flat rows and section labels inside it.
    public static VisualElement MakeListSurface()
    {
        VisualElement surface = new VisualElement();
        surface.AddToClassList(SurfaceClassName);
        return surface;
    }

    // One flat 24 px row: name left (ellipsis + tooltip), muted meta right. Selected rows get the blue selection (R16).
    public static VisualElement MakeFlatRow(string nameText, string metaText, bool isSelected, Action<ClickEvent> onClick)
    {
        VisualElement row = new VisualElement();
        row.AddToClassList("terrain-list-row");
        row.EnableInClassList("terrain-list-row--selected", isSelected);

        Label nameLabel = new Label(nameText);
        nameLabel.AddToClassList(RowNameClassName);
        nameLabel.tooltip = string.IsNullOrEmpty(metaText) ? nameText : nameText + " - " + metaText;
        row.Add(nameLabel);

        if (!string.IsNullOrEmpty(metaText))
        {
            Label metaLabel = new Label(metaText);
            metaLabel.AddToClassList(RowMetaClassName);
            row.Add(metaLabel);
        }

        if (onClick != null)
        {
            row.RegisterCallback<ClickEvent>((ClickEvent clickEvent) => onClick(clickEvent));
        }
        return row;
    }

    public static Label MakeSectionLabel(string text)
    {
        Label label = new Label(text);
        label.AddToClassList(SectionLabelClassName);
        return label;
    }

    // One muted line (tone dot comes from the footer only); text ellipsises with a tooltip. Update it with SetLineText.
    public static Label MakeStatusLine(string text)
    {
        Label label = new Label(text);
        label.AddToClassList(StatusLineClassName);
        label.tooltip = text;
        return label;
    }

    // A muted line that wraps instead of clipping (legends, notes).
    public static Label MakeWrapLine(string text)
    {
        Label label = new Label(text);
        label.AddToClassList(WrapLineClassName);
        return label;
    }

    public static void SetLineText(Label line, string text, ToolkitStatusTone tone)
    {
        ToolkitChrome.SetStatus(line, text, tone);
        line.tooltip = text;
    }
}
#endif
