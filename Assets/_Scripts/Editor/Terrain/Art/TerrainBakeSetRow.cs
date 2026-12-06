#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using DotsAnimationToolkit.Editor;

public sealed class TerrainBakeSetRow : VisualElement
{
    private const int PackedChannelCount = 4;
    private const int StaleCheckIntervalMilliseconds = 2000;
    private static readonly string[] PackedChannelPrefixes = { "R  ", "G  ", "B  ", "A  " };

    private readonly TerrainBakeSet set;
    private readonly Action onBaked;
    private readonly Label kindBadge;
    private readonly Label stateBadge;
    private readonly VisualElement hintHost;
    private readonly VisualElement slotsContainer;
    private readonly List<TerrainArtSlotField> slotFields = new List<TerrainArtSlotField>();

    public TerrainBakeSetRow(TerrainBakeSet set, Action onBaked)
    {
        this.set = set;
        this.onBaked = onBaked;
        AddToClassList("terrain-bake-row");

        VisualElement header = new VisualElement();
        header.AddToClassList("terrain-bake-row__header");
        Label titleLabel = new Label(set.name);
        titleLabel.AddToClassList("terrain-bake-row__title");
        titleLabel.tooltip = set.name;
        header.Add(titleLabel);

        kindBadge = new Label(KindWords(set.kind));
        kindBadge.AddToClassList("terrain-badge");
        header.Add(kindBadge);

        stateBadge = new Label();
        stateBadge.AddToClassList("terrain-badge");
        header.Add(stateBadge);

        header.Add(TerrainUi.MakeSecondary("Bake", "Refresh", "Build the baked texture from the source images", BakeClicked));
        Add(header);

        hintHost = new VisualElement();
        Add(hintHost);

        slotsContainer = new VisualElement();
        slotsContainer.AddToClassList("terrain-bake-row__slots");
        Add(slotsContainer);

        RegisterCallback<AttachToPanelEvent>(OnAttached);
        Refresh();
    }

    public void Refresh()
    {
        RefreshStateBadge();
        RebuildSlots();
    }

    private void OnAttached(AttachToPanelEvent attachEvent)
    {
        schedule.Execute(RefreshStateBadge).Every(StaleCheckIntervalMilliseconds);
    }

    private static string KindWords(TerrainBakeSetKind kind)
    {
        switch (kind)
        {
            case TerrainBakeSetKind.TextureArray: return "Array";
            case TerrainBakeSetKind.Atlas: return "Atlas";
            default: return "Packed";
        }
    }

    private void RefreshStateBadge()
    {
        bool isStale = TerrainBakeSetBaker.IsStale(set);
        stateBadge.text = isStale ? "Stale" : "Baked";
        stateBadge.tooltip = isStale ? "A source image changed since the last bake." : "The baked texture matches its sources.";
        stateBadge.EnableInClassList("terrain-badge--warning", isStale);
        stateBadge.EnableInClassList("terrain-badge--clean", !isStale);
    }

    private void BakeClicked()
    {
        hintHost.Clear();
        string problem;
        bool succeeded = TerrainBakeSetBaker.Bake(set, out problem);
        if (!succeeded)
        {
            hintHost.Add(TerrainUi.MakeHint(problem));
            RefreshStateBadge();
            return;
        }

        onBaked?.Invoke();
        Refresh();
    }

    private void RebuildSlots()
    {
        slotsContainer.Clear();
        slotFields.Clear();
        bool isPacked = set.kind == TerrainBakeSetKind.PackedChannels;
        int shownCount = isPacked ? Math.Min(set.sources.Count, PackedChannelCount) : set.sources.Count;

        for (int sourceIndex = 0; sourceIndex < shownCount; sourceIndex++)
        {
            TerrainBakeSource source = set.sources[sourceIndex];
            string label = isPacked ? PackedChannelPrefixes[sourceIndex] + source.label : source.label;
            TerrainArtSlotDefinition slotDefinition = TerrainArtSlots.Get(source.ResolveSlot(set.sourceSlot));
            TerrainArtSlotField slotField = new TerrainArtSlotField(
                slotDefinition,
                label,
                () => source.image,
                (Texture2D picked) =>
                {
                    Undo.RecordObject(set, "Change bake source");
                    source.image = picked;
                    EditorUtility.SetDirty(set);
                });
            slotField.Changed += RefreshStateBadge;
            slotFields.Add(slotField);
            slotsContainer.Add(slotField);
        }

        if (isPacked)
        {
            return;
        }

        slotsContainer.Add(TerrainUi.MakeIconSquare(ToolkitIcons.Plus, "Add a source image", AddSource));
        if (set.sources.Count > 0)
        {
            slotsContainer.Add(TerrainUi.MakeIconSquare(ToolkitIcons.Trash, "Remove the last source image", RemoveLastSource));
        }
    }

    private void AddSource()
    {
        Undo.RecordObject(set, "Add bake source");
        TerrainBakeSource newSource = new TerrainBakeSource();
        newSource.label = "Source " + (set.sources.Count + 1);
        set.sources.Add(newSource);
        EditorUtility.SetDirty(set);
        Refresh();
    }

    private void RemoveLastSource()
    {
        if (set.sources.Count == 0)
        {
            return;
        }

        Undo.RecordObject(set, "Remove bake source");
        set.sources.RemoveAt(set.sources.Count - 1);
        EditorUtility.SetDirty(set);
        Refresh();
    }
}

[CustomEditor(typeof(TerrainBakeSet))]
public sealed class TerrainBakeSetInspector : Editor
{
    public override VisualElement CreateInspectorGUI()
    {
        VisualElement root = new VisualElement();
        TerrainUi.ApplyStyles(root);
        root.Add(new TerrainBakeSetRow((TerrainBakeSet)target, null));
        return root;
    }
}
#endif
