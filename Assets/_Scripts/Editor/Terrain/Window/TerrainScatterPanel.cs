#if UNITY_EDITOR
using System;
using DotsAnimationToolkit.Editor;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

public sealed class TerrainScatterPanel : TerrainToolPanel
{
    const string DefaultSetFolder = "Assets/Terrain/Profiles";
    const string DefaultSetPath = DefaultSetFolder + "/DefaultScatterSet.asset";
    const string ScatterChildName = "Scatter";

    static readonly TerrainBrushTool[] ModeTools = { TerrainBrushTool.ScatterPlace, TerrainBrushTool.ScatterPaint, TerrainBrushTool.ScatterErase };
    static readonly string[] ModeLabels = { "Place", "Paint", "Erase" };

    delegate TerrainScatterRuleData RuleEdit(TerrainScatterRuleData rule);

    readonly ObjectField setField = new ObjectField();
    readonly VisualElement emptyState = new VisualElement();
    readonly VisualElement mainGroup = new VisualElement();
    readonly VisualElement ruleListContainer = TerrainUiLists.MakeListSurface();
    readonly VisualElement detailGroup = new VisualElement();
    readonly VisualElement prefabListContainer = TerrainUiLists.MakeListSurface();
    readonly IntegerField seedField = new IntegerField();
    VisualElement modeSegmented;
    Action densityRefresh;
    Action spacingRefresh;
    Action blocksNavigationRefresh;
    IVisualElementScheduledItem refreshTimer;
    string lastStatus = string.Empty;

    public override string DisplayName => "Scatter";
    public override string StatusText => "Scatter: " + SelectedRuleLabel();

    public TerrainScatterPanel()
    {
        style.flexGrow = 1f;

        VisualElement actions;
        VisualElement body;
        VisualElement pane = TerrainUi.MakePane("Scatter", out actions, out body);
        Add(pane);

        actions.Add(TerrainUi.MakePrimary("Scatter Tile", null, "Generate props on the open tile from the selected set", ScatterActiveTile));

        VisualElement setCardBody;
        body.Add(TerrainUi.MakeCard("Scatter set", out setCardBody));
        setField.objectType = typeof(TerrainScatterSet);
        setField.allowSceneObjects = false;
        setField.AddToClassList("terrain-ellipsis-field");
        setField.RegisterValueChangedCallback(OnSetChanged);
        setCardBody.Add(ToolkitChrome.MakePropertyRow("Set", setField, "Rules place props by ground type and slope. Hand-placed props are locked against regeneration."));

        emptyState.Add(TerrainUi.MakeEmpty("No scatter set", "A scatter set holds the rules that decide which props go where. Create one to start.", "Create Scatter Set", CreateDefaultSet));
        body.Add(emptyState);

        VisualElement rulesCardBody;
        mainGroup.Add(TerrainUi.MakeCard("Rules", out rulesCardBody));
        rulesCardBody.Add(ruleListContainer);
        VisualElement ruleButtonRow = new VisualElement();
        ruleButtonRow.AddToClassList("terrain-scatter-button-row");
        ruleButtonRow.Add(TerrainUi.MakeSecondary("Add rule", ToolkitIcons.Plus, "Add a new rule to the set", AddRule));
        ruleButtonRow.Add(TerrainUi.MakeDestructive("Remove rule", ToolkitIcons.Trash, "Remove the selected rule", RemoveRule));
        rulesCardBody.Add(ruleButtonRow);

        VisualElement ruleCardBody;
        detailGroup.Add(TerrainUi.MakeCard("Selected rule", out ruleCardBody));
        ruleCardBody.Add(TerrainUi.MakeSliderRow("Density", 0f, 20f, ReadDensity, WriteDensity, "Props per 100 square metres", out densityRefresh));
        ruleCardBody.Add(TerrainUi.MakeSliderRow("Min spacing", 0.5f, 20f, ReadSpacing, WriteSpacing, "Minimum distance between props, in metres", out spacingRefresh));
        ruleCardBody.Add(TerrainUi.MakeToggleRow("Blocks navigation", ReadBlocksNavigation, WriteBlocksNavigation, "Props from this rule carve out of the navigation grid", out blocksNavigationRefresh));
        ruleCardBody.Add(TerrainUiLists.MakeSectionLabel("Prefabs"));
        ruleCardBody.Add(prefabListContainer);
        ruleCardBody.Add(TerrainUi.MakeHint("Add prefabs to the rule in the asset inspector."));
        mainGroup.Add(detailGroup);

        VisualElement brushCardBody;
        mainGroup.Add(TerrainUi.MakeCard("Brush", out brushCardBody));
        modeSegmented = TerrainUi.MakeSegmented(ModeLabels, ModeIndexOf(BrushState.activeTool), OnModeSelected);
        brushCardBody.Add(ToolkitChrome.MakePropertyRow("Mode", modeSegmented, "Place one prop, paint props, or erase them in the Scene view"));
        seedField.SetValueWithoutNotify(TerrainScatterBrush.seed);
        seedField.RegisterValueChangedCallback(changeEvent => TerrainScatterBrush.seed = changeEvent.newValue);
        brushCardBody.Add(ToolkitChrome.MakePropertyRow("Seed", seedField, "Random seed for generation and the brush"));

        VisualElement tileCardBody;
        mainGroup.Add(TerrainUi.MakeCard("Open tile", out tileCardBody));
        VisualElement tileButtonRow = new VisualElement();
        tileButtonRow.AddToClassList("terrain-scatter-button-row");
        tileButtonRow.Add(TerrainUi.MakeSecondary("Regenerate", null, "Regenerate unlocked props on the open tile", RegenerateActiveTile));
        tileButtonRow.Add(TerrainUi.MakeSecondary("Clear unlocked", null, "Remove every prop that is not locked", ClearActiveTileUnlocked));
        tileButtonRow.Add(TerrainUi.MakeSecondary("Lock all", null, "Lock every prop so regeneration keeps it", LockActiveTile));
        tileCardBody.Add(tileButtonRow);

        body.Add(mainGroup);
    }

    public override void OnShown()
    {
        BrushState.activeTool = TerrainBrushTool.ScatterPlace;
        if (refreshTimer == null) refreshTimer = schedule.Execute(Refresh).Every(250);
        else refreshTimer.Resume();
        Refresh();
    }

    public override void OnHidden()
    {
        if (refreshTimer != null) refreshTimer.Pause();
        TerrainBrushTool tool = BrushState.activeTool;
        if (tool == TerrainBrushTool.ScatterPlace || tool == TerrainBrushTool.ScatterPaint || tool == TerrainBrushTool.ScatterErase)
            BrushState.activeTool = TerrainBrushTool.None;
    }

    static int ModeIndexOf(TerrainBrushTool tool)
    {
        int modeIndex = Array.IndexOf(ModeTools, tool);
        return modeIndex < 0 ? 0 : modeIndex;
    }

    void OnModeSelected(int modeIndex)
    {
        BrushState.activeTool = ModeTools[modeIndex];
        Refresh();
    }

    bool TryGetSelectedRule(out TerrainScatterRuleData rule)
    {
        rule = default(TerrainScatterRuleData);
        TerrainScatterSet set = BrushState.activeScatterSet;
        if (set == null || set.rules == null || BrushState.scatterRuleIndex < 0 || BrushState.scatterRuleIndex >= set.rules.Count) return false;
        rule = set.rules[BrushState.scatterRuleIndex];
        return true;
    }

    float ReadDensity()
    {
        TerrainScatterRuleData rule;
        return TryGetSelectedRule(out rule) ? rule.densityPer100SquareMetres : 0f;
    }

    float ReadSpacing()
    {
        TerrainScatterRuleData rule;
        return TryGetSelectedRule(out rule) ? rule.minSpacingMetres : 0.5f;
    }

    bool ReadBlocksNavigation()
    {
        TerrainScatterRuleData rule;
        return TryGetSelectedRule(out rule) && rule.blocksNavigation;
    }

    void WriteDensity(float value)
    {
        EditSelectedRule("Set Scatter Density", rule =>
        {
            rule.densityPer100SquareMetres = value;
            return rule;
        });
    }

    void WriteSpacing(float value)
    {
        EditSelectedRule("Set Scatter Spacing", rule =>
        {
            rule.minSpacingMetres = value;
            return rule;
        });
    }

    void WriteBlocksNavigation(bool value)
    {
        EditSelectedRule("Set Scatter Navigation", rule =>
        {
            rule.blocksNavigation = value;
            return rule;
        });
    }

    string SelectedRuleLabel()
    {
        TerrainScatterSet set = BrushState.activeScatterSet;
        if (set == null || set.rules == null || BrushState.scatterRuleIndex < 0 || BrushState.scatterRuleIndex >= set.rules.Count) return "none";
        return set.rules[BrushState.scatterRuleIndex].label;
    }

    void Refresh()
    {
        if (BrushState.activeScatterSet == null) BrushState.activeScatterSet = FindFirstSet();
        TerrainScatterSet set = BrushState.activeScatterSet;
        setField.SetValueWithoutNotify(set);
        emptyState.style.display = set == null ? DisplayStyle.Flex : DisplayStyle.None;
        mainGroup.style.display = set != null ? DisplayStyle.Flex : DisplayStyle.None;

        ToolkitChrome.SetSegmentedSelection(modeSegmented, ModeIndexOf(BrushState.activeTool));

        if (set != null)
        {
            int ruleCount = set.rules != null ? set.rules.Count : 0;
            BrushState.scatterRuleIndex = Mathf.Clamp(BrushState.scatterRuleIndex, 0, Mathf.Max(0, ruleCount - 1));
            RebuildRuleList(set);
            RefreshDetail(set);
        }

        string status = StatusText;
        if (status != lastStatus)
        {
            lastStatus = status;
            RaiseStatusChanged();
        }
    }

    void RebuildRuleList(TerrainScatterSet set)
    {
        ruleListContainer.Clear();
        if (set.rules.Count == 0)
        {
            ruleListContainer.Add(TerrainUi.MakeHint("No rules yet. Add one below."));
            return;
        }
        for (int ruleIndex = 0; ruleIndex < set.rules.Count; ruleIndex++)
        {
            int capturedIndex = ruleIndex;
            TerrainScatterRuleData rule = set.rules[ruleIndex];
            int prefabCount = rule.prefabs != null ? rule.prefabs.Count : 0;
            string meta = prefabCount + (prefabCount == 1 ? " prefab" : " prefabs") + ", density " + rule.densityPer100SquareMetres.ToString("0.#");
            ruleListContainer.Add(TerrainUiLists.MakeFlatRow(rule.label, meta, ruleIndex == BrushState.scatterRuleIndex, clickEvent => SelectRule(capturedIndex)));
        }
    }

    void RefreshDetail(TerrainScatterSet set)
    {
        bool hasRule = BrushState.scatterRuleIndex >= 0 && BrushState.scatterRuleIndex < set.rules.Count;
        detailGroup.style.display = hasRule ? DisplayStyle.Flex : DisplayStyle.None;
        if (!hasRule) return;

        TerrainScatterRuleData rule = set.rules[BrushState.scatterRuleIndex];
        densityRefresh();
        spacingRefresh();
        blocksNavigationRefresh();

        prefabListContainer.Clear();
        if (rule.prefabs == null || rule.prefabs.Count == 0)
        {
            prefabListContainer.Add(TerrainUi.MakeHint("No prefabs in this rule."));
            return;
        }
        foreach (TerrainScatterPrefab entry in rule.prefabs)
        {
            string prefabName = entry.prefab != null ? entry.prefab.name : "none";
            prefabListContainer.Add(TerrainUiLists.MakeFlatRow(prefabName, "weight " + entry.weight.ToString("0.##"), false, null));
        }
    }

    void SelectRule(int ruleIndex)
    {
        BrushState.scatterRuleIndex = ruleIndex;
        Refresh();
    }

    static TerrainScatterSet FindFirstSet()
    {
        string[] guids = AssetDatabase.FindAssets("t:TerrainScatterSet");
        if (guids.Length == 0) return null;
        return AssetDatabase.LoadAssetAtPath<TerrainScatterSet>(AssetDatabase.GUIDToAssetPath(guids[0]));
    }

    void OnSetChanged(ChangeEvent<UnityEngine.Object> changeEvent)
    {
        BrushState.activeScatterSet = changeEvent.newValue as TerrainScatterSet;
        BrushState.scatterRuleIndex = 0;
        Refresh();
    }

    void CreateDefaultSet()
    {
        if (!AssetDatabase.IsValidFolder("Assets/Terrain")) AssetDatabase.CreateFolder("Assets", "Terrain");
        if (!AssetDatabase.IsValidFolder(DefaultSetFolder)) AssetDatabase.CreateFolder("Assets/Terrain", "Profiles");
        TerrainScatterSet created = ScriptableObject.CreateInstance<TerrainScatterSet>();
        created.rules.Add(TerrainScatterSet.CreateRule("New rule"));
        AssetDatabase.CreateAsset(created, DefaultSetPath);
        AssetDatabase.SaveAssets();
        BrushState.activeScatterSet = created;
        BrushState.scatterRuleIndex = 0;
        Refresh();
    }

    void AddRule()
    {
        TerrainScatterSet set = BrushState.activeScatterSet;
        if (set == null) return;
        Undo.RecordObject(set, "Add Scatter Rule");
        set.rules.Add(TerrainScatterSet.CreateRule("New rule"));
        EditorUtility.SetDirty(set);
        BrushState.scatterRuleIndex = set.rules.Count - 1;
        Refresh();
    }

    void RemoveRule()
    {
        TerrainScatterSet set = BrushState.activeScatterSet;
        if (set == null || BrushState.scatterRuleIndex < 0 || BrushState.scatterRuleIndex >= set.rules.Count) return;
        Undo.RecordObject(set, "Remove Scatter Rule");
        set.rules.RemoveAt(BrushState.scatterRuleIndex);
        EditorUtility.SetDirty(set);
        Refresh();
    }

    void EditSelectedRule(string undoName, RuleEdit edit)
    {
        TerrainScatterSet set = BrushState.activeScatterSet;
        if (set == null || BrushState.scatterRuleIndex < 0 || BrushState.scatterRuleIndex >= set.rules.Count) return;
        Undo.RecordObject(set, undoName);
        set.rules[BrushState.scatterRuleIndex] = edit(set.rules[BrushState.scatterRuleIndex]);
        EditorUtility.SetDirty(set);
    }

    void ScatterActiveTile()
    {
        TerrainTile tile;
        if (!TerrainTilesPanel.TryGetActiveTile(out tile) || BrushState.activeScatterSet == null) return;
        TerrainScatterGenerator.Generate(tile, BrushState.activeScatterSet, TerrainScatterBrush.seed, null);
    }

    void RegenerateActiveTile()
    {
        TerrainTile tile;
        if (!TerrainTilesPanel.TryGetActiveTile(out tile) || BrushState.activeScatterSet == null) return;
        TerrainScatterGenerator.Regenerate(tile, BrushState.activeScatterSet, TerrainScatterBrush.seed);
    }

    void ClearActiveTileUnlocked()
    {
        TerrainTile tile;
        if (!TerrainTilesPanel.TryGetActiveTile(out tile)) return;
        TerrainScatterGenerator.ClearUnlocked(tile.transform.Find(ScatterChildName));
    }

    void LockActiveTile()
    {
        TerrainTile tile;
        if (!TerrainTilesPanel.TryGetActiveTile(out tile)) return;
        TerrainScatterGenerator.LockAll(tile.transform.Find(ScatterChildName));
    }
}
#endif
