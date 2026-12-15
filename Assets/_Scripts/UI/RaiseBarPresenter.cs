using System.Collections.Generic;
using Unity.Entities;
using UnityEngine;
using UnityEngine.UIElements;

// Lever-booth raise bar (OS-D23): booths along the bottom while the player holds the bar key at a summon workstation.
// Self-spawns after scene load and borrows the scene's shared PanelSettings, like BuildModeHudPresenter.
public class RaiseBarPresenter : MonoBehaviour
{
    private const float SortingOrder = 45f;
    private const string StyleSheetResourceName = "RaiseBar";

    private sealed class BoothView
    {
        public Button button;
        public VisualElement lever;
        public Label needLabel;
        public UnitType unitType;
        public bool costKnown;
        public SummonCostBlob cost;
        public bool affordable = true;
        public string shortfallText = string.Empty;
    }

    private UIDocument barDocument;
    private VisualElement barRoot;
    private ScrollView boothScroll;
    private Button leftArrow;
    private Button rightArrow;
    private VirtualCursorPanel cursorPanel;
    private bool isCursorPanelRegistered;
    private bool warnedMissingStyleSheet;

    private World cachedWorld;
    private EntityQuery playerQuery;
    private EntityQuery unitLibraryQuery;

    private bool isMounted;
    private bool isBarRaised;
    private int appliedRaisedState = -1;
    private int appliedVisibleState = -1;

    private Entity builtWorkstation = Entity.Null;
    private int builtBoothCount = -1;
    private readonly List<UnitType> builtOptions = new List<UnitType>();
    private readonly List<UnitType> currentOptions = new List<UnitType>();
    private readonly List<BoothView> boothViews = new List<BoothView>();
    private readonly List<VisualElement> boothElements = new List<VisualElement>();

    private int highlightIndex;
    private Vector2 savedScrollOffset;
    private bool hasHeldSnapshot;
    private int lastCorpses;
    private int lastScrap;
    private int lastElectricity;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        if (FindFirstObjectByType<RaiseBarPresenter>() != null)
            return;

        GameObject presenterObject = new GameObject("RaiseBarPresenter");
        presenterObject.AddComponent<RaiseBarPresenter>();
        DontDestroyOnLoad(presenterObject);
    }

    private void OnEnable()
    {
        RegisterCursorPanel();
    }

    private void OnDisable()
    {
        UnregisterCursorPanel();
    }

    private void OnDestroy()
    {
        UnregisterCursorPanel();
        if (barDocument != null)
            Destroy(barDocument);
    }

    private void Update()
    {
        Entity playerEntity = Entity.Null;
        Entity workstation = Entity.Null;
        EntityManager entityManager = default;
        bool hasWorld = false;

        World world = World.DefaultGameObjectInjectionWorld;
        if (world != null && world.IsCreated)
        {
            if (world != cachedWorld)
            {
                cachedWorld = world;
                // Player only: a singleton lookup on a query holding an enableable component throws every frame.
                playerQuery = world.EntityManager.CreateEntityQuery(ComponentType.ReadOnly<Player>());
                unitLibraryQuery = world.EntityManager.CreateEntityQuery(ComponentType.ReadOnly<UnitDataLibrary>());
            }
            entityManager = world.EntityManager;
            hasWorld = true;
            TryGetMountedSummonWorkstation(entityManager, out playerEntity, out workstation);
        }

        isMounted = workstation != Entity.Null;
        isBarRaised = isMounted && RaiseBarInputState.IsBarHeld;

        if (!EnsurePanel())
            return;

        ApplyVisibility();
        if (!isMounted || !hasWorld)
        {
            hasHeldSnapshot = false;
            return;
        }

        ReadOptions(entityManager, workstation);
        EnsureRowBuilt(entityManager, workstation);
        ApplyRaisedState();
        if (!isBarRaised)
            return;

        cursorPanel.UpdateHover(entityManager, playerEntity);
        ConsumeWheel();
        RefreshAffordability(entityManager, playerEntity);
    }

    private bool TryGetMountedSummonWorkstation(EntityManager entityManager, out Entity playerEntity, out Entity workstation)
    {
        playerEntity = Entity.Null;
        workstation = Entity.Null;
        if (playerQuery.IsEmptyIgnoreFilter)
            return false;

        Entity candidatePlayer = playerQuery.GetSingletonEntity();
        playerEntity = candidatePlayer;
        if (!entityManager.HasComponent<WorkstationMounted>(candidatePlayer) || !entityManager.IsComponentEnabled<WorkstationMounted>(candidatePlayer))
            return false;

        Entity mountedWorkstation = entityManager.GetComponentData<WorkstationMounted>(candidatePlayer).workstation;
        if (!entityManager.Exists(mountedWorkstation) || !entityManager.HasBuffer<WorkstationSummonOption>(mountedWorkstation))
            return false;

        workstation = mountedWorkstation;
        return true;
    }

    private void ReadOptions(EntityManager entityManager, Entity workstation)
    {
        currentOptions.Clear();
        DynamicBuffer<WorkstationSummonOption> options = entityManager.GetBuffer<WorkstationSummonOption>(workstation, true);
        for (int optionIndex = 0; optionIndex < options.Length; optionIndex++)
            currentOptions.Add(options[optionIndex].unitType);
    }

    private void ApplyVisibility()
    {
        int visibleState = isMounted ? 1 : 0;
        if (visibleState == appliedVisibleState)
            return;
        appliedVisibleState = visibleState;
        barRoot.style.display = isMounted ? DisplayStyle.Flex : DisplayStyle.None;
    }

    private void ApplyRaisedState()
    {
        int raisedState = isBarRaised ? 1 : 0;
        if (raisedState == appliedRaisedState)
            return;
        appliedRaisedState = raisedState;
        barRoot.style.translate = isBarRaised ? new Translate(0, 0) : new Translate(0, Length.Percent(110));
    }

    private void EnsureRowBuilt(EntityManager entityManager, Entity workstation)
    {
        int boothCount = RaiseBarRules.BoothCount(currentOptions.Count, ConstGameData.RaiseBar.MINIMUM_BOOTH_COUNT, CountBoothsThatFitWidth());
        if (workstation == builtWorkstation && boothCount == builtBoothCount && OptionsMatchBuilt())
            return;

        builtWorkstation = workstation;
        builtBoothCount = boothCount;
        builtOptions.Clear();
        builtOptions.AddRange(currentOptions);
        RebuildRow(entityManager, boothCount);
    }

    private bool OptionsMatchBuilt()
    {
        if (builtOptions.Count != currentOptions.Count)
            return false;
        for (int optionIndex = 0; optionIndex < builtOptions.Count; optionIndex++)
        {
            if (builtOptions[optionIndex] != currentOptions[optionIndex])
                return false;
        }
        return true;
    }

    private int CountBoothsThatFitWidth()
    {
        float viewportWidth = boothScroll.contentViewport.resolvedStyle.width;
        if (!(viewportWidth >= 1f))
            return 0;
        return Mathf.FloorToInt(viewportWidth / ConstGameData.RaiseBar.BOOTH_WIDTH_PIXELS);
    }

    private void RebuildRow(EntityManager entityManager, int boothCount)
    {
        if (boothScroll.scrollOffset.x > 0f || boothScroll.scrollOffset.y > 0f)
            savedScrollOffset = boothScroll.scrollOffset;

        cursorPanel.ClearTrackedButtons();
        boothScroll.Clear();
        boothViews.Clear();
        boothElements.Clear();
        hasHeldSnapshot = false;

        bool hasLibrary = !unitLibraryQuery.IsEmptyIgnoreFilter;
        BlobAssetReference<UnitLibraryBlob> library = hasLibrary ? unitLibraryQuery.GetSingleton<UnitDataLibrary>().library : default;

        highlightIndex = RaiseBarRules.StepHighlight(highlightIndex, 0, currentOptions.Count);
        for (int boothIndex = 0; boothIndex < boothCount; boothIndex++)
        {
            VisualElement boothElement;
            if (boothIndex < currentOptions.Count)
            {
                BoothView view = BuildFilledBooth(currentOptions[boothIndex], hasLibrary, library);
                int capturedIndex = boothIndex;
                cursorPanel.Track(view.button, () => ClickBooth(capturedIndex));
                boothViews.Add(view);
                boothElement = view.button;
            }
            else
            {
                boothElement = BuildEmptyBooth();
            }
            boothElements.Add(boothElement);
            boothScroll.Add(boothElement);
        }

        cursorPanel.Track(leftArrow, () => MoveHighlight(-1));
        cursorPanel.Track(rightArrow, () => MoveHighlight(1));
        ApplyHighlightClasses();

        Vector2 offsetToRestore = savedScrollOffset;
        boothScroll.schedule.Execute(() => boothScroll.scrollOffset = offsetToRestore);
    }

    private BoothView BuildFilledBooth(UnitType unitType, bool hasLibrary, BlobAssetReference<UnitLibraryBlob> library)
    {
        BoothView view = new BoothView();
        view.unitType = unitType;
        if (hasLibrary)
        {
            int unitIndex = library.Value.FindByUnitType(unitType);
            if (unitIndex >= 0)
            {
                view.cost = library.Value.units[unitIndex].summonCost;
                view.costKnown = true;
            }
        }

        Button button = new Button();
        button.text = string.Empty;
        button.AddToClassList("booth");
        SizeBooth(button);
        view.button = button;

        VisualElement lever = new VisualElement();
        lever.AddToClassList("booth__lever");
        lever.pickingMode = PickingMode.Ignore;
        lever.style.transformOrigin = new TransformOrigin(Length.Percent(50), Length.Percent(100));
        lever.style.transitionProperty = new List<StylePropertyName> { new StylePropertyName("rotate") };
        lever.style.transitionDuration = new List<TimeValue> { new TimeValue(ConstGameData.RaiseBar.LEVER_PULL_SECONDS * 0.5f, TimeUnit.Second) };
        VisualElement knob = new VisualElement();
        knob.AddToClassList("booth__lever-knob");
        knob.pickingMode = PickingMode.Ignore;
        lever.Add(knob);
        view.lever = lever;
        button.Add(lever);

        Label nameLabel = new Label(RaiseBarRules.BoothDisplayName(unitType));
        nameLabel.AddToClassList("booth__name");
        nameLabel.pickingMode = PickingMode.Ignore;
        button.Add(nameLabel);

        VisualElement window = new VisualElement();
        window.AddToClassList("booth__window");
        window.pickingMode = PickingMode.Ignore;
        Color silhouetteColor = Color.HSVToRGB(RaiseBarRules.SilhouetteHue01(unitType), 0.35f, 0.55f);
        VisualElement head = new VisualElement();
        head.AddToClassList("booth__head");
        head.pickingMode = PickingMode.Ignore;
        head.style.backgroundColor = silhouetteColor;
        VisualElement body = new VisualElement();
        body.AddToClassList("booth__body");
        body.pickingMode = PickingMode.Ignore;
        body.style.backgroundColor = silhouetteColor;
        window.Add(head);
        window.Add(body);
        button.Add(window);

        if (view.costKnown)
        {
            AddCostRow(button, view.cost.corpses, "corpse", "corpses", "booth__chip--corpse");
            AddCostRow(button, view.cost.scrapMetal, "scrap", "scrap", "booth__chip--scrap");
            AddCostRow(button, view.cost.electricity, "electricity", "electricity", "booth__chip--electricity");
        }
        else
        {
            Label unknownLabel = new Label("?");
            unknownLabel.AddToClassList("booth__cost-text");
            unknownLabel.pickingMode = PickingMode.Ignore;
            button.Add(unknownLabel);
            view.affordable = false;
            button.AddToClassList("booth--unaffordable");
        }

        Label needLabel = new Label();
        needLabel.AddToClassList("booth__need");
        needLabel.pickingMode = PickingMode.Ignore;
        needLabel.style.display = DisplayStyle.None;
        view.needLabel = needLabel;
        button.Add(needLabel);
        return view;
    }

    private static void AddCostRow(VisualElement booth, int amount, string singularName, string pluralName, string chipClass)
    {
        if (amount <= 0)
            return;

        VisualElement row = new VisualElement();
        row.AddToClassList("booth__cost-row");
        row.pickingMode = PickingMode.Ignore;
        VisualElement chip = new VisualElement();
        chip.AddToClassList("booth__chip");
        chip.AddToClassList(chipClass);
        chip.pickingMode = PickingMode.Ignore;
        Label costLabel = new Label(amount + " " + (amount == 1 ? singularName : pluralName));
        costLabel.AddToClassList("booth__cost-text");
        costLabel.pickingMode = PickingMode.Ignore;
        row.Add(chip);
        row.Add(costLabel);
        booth.Add(row);
    }

    private VisualElement BuildEmptyBooth()
    {
        VisualElement emptyBooth = new VisualElement();
        emptyBooth.AddToClassList("booth");
        emptyBooth.AddToClassList("booth--empty");
        emptyBooth.pickingMode = PickingMode.Ignore;
        SizeBooth(emptyBooth);
        Label questionLabel = new Label("?");
        questionLabel.AddToClassList("booth__name");
        questionLabel.pickingMode = PickingMode.Ignore;
        emptyBooth.Add(questionLabel);
        return emptyBooth;
    }

    private static void SizeBooth(VisualElement booth)
    {
        booth.style.width = ConstGameData.RaiseBar.BOOTH_WIDTH_PIXELS;
        booth.style.height = ConstGameData.RaiseBar.BOOTH_HEIGHT_PIXELS;
        booth.style.flexShrink = 0f;
    }

    private void ConsumeWheel()
    {
        int notches = RaiseBarInputState.ConsumeScrollNotches();
        if (notches != 0 && currentOptions.Count > 0)
            MoveHighlight(-notches);
    }

    private void MoveHighlight(int step)
    {
        if (currentOptions.Count == 0 || boothElements.Count == 0)
            return;

        int requestedIndex = highlightIndex + step;
        highlightIndex = RaiseBarRules.StepHighlight(highlightIndex, step, currentOptions.Count);
        ApplyHighlightClasses();
        boothScroll.ScrollTo(boothElements[highlightIndex]);

        // Past either end the highlight stays put but the row slides one booth so the empty booths come into view.
        float nudge = 0f;
        if (requestedIndex > currentOptions.Count - 1)
            nudge = ConstGameData.RaiseBar.BOOTH_WIDTH_PIXELS;
        else if (requestedIndex < 0)
            nudge = -ConstGameData.RaiseBar.BOOTH_WIDTH_PIXELS;
        if (nudge != 0f)
        {
            Vector2 offset = boothScroll.scrollOffset;
            offset.x = Mathf.Max(0f, offset.x + nudge);
            boothScroll.scrollOffset = offset;
        }
        savedScrollOffset = boothScroll.scrollOffset;
    }

    private void ApplyHighlightClasses()
    {
        for (int boothIndex = 0; boothIndex < boothViews.Count; boothIndex++)
            boothViews[boothIndex].button.EnableInClassList("booth--highlighted", boothIndex == highlightIndex);
    }

    private void ClickBooth(int boothIndex)
    {
        if (!isBarRaised || boothIndex < 0 || boothIndex >= boothViews.Count)
            return;

        highlightIndex = boothIndex;
        ApplyHighlightClasses();
        boothScroll.ScrollTo(boothElements[boothIndex]);
        savedScrollOffset = boothScroll.scrollOffset;

        BoothView view = boothViews[boothIndex];
        if (!view.costKnown || cachedWorld == null || !cachedWorld.IsCreated || builtWorkstation == Entity.Null)
            return;

        EntityManager entityManager = cachedWorld.EntityManager;
        if (!TryReadHeld(entityManager, out int corpses, out int scrap, out int electricity))
            return;

        int requestedCount = RaiseBarInputState.IsMultiRaiseModifierHeld ? ConstGameData.RaiseBar.MULTI_RAISE_COUNT : 1;
        int count = RaiseBarRules.AffordableRaiseCount(requestedCount, in view.cost, corpses, scrap, electricity);
        if (count <= 0)
            return;
        if (!entityManager.Exists(builtWorkstation) || !entityManager.HasBuffer<WorkstationSummonRequest>(builtWorkstation))
            return;

        DynamicBuffer<WorkstationSummonRequest> requests = entityManager.GetBuffer<WorkstationSummonRequest>(builtWorkstation);
        for (int raiseIndex = 0; raiseIndex < count; raiseIndex++)
            requests.Add(new WorkstationSummonRequest { unitType = view.unitType });

        PlayLeverPull(view.lever);
        PlayBoothShake(view.button);
    }

    private bool TryReadHeld(EntityManager entityManager, out int corpses, out int scrap, out int electricity)
    {
        corpses = 0;
        scrap = 0;
        electricity = 0;
        if (playerQuery.IsEmptyIgnoreFilter)
            return false;

        Entity holder = ResourceLedger.HolderOf(entityManager, playerQuery.GetSingletonEntity());
        if (holder == Entity.Null || !entityManager.HasBuffer<ResourceStack>(holder))
            return true;

        DynamicBuffer<ResourceStack> stack = entityManager.GetBuffer<ResourceStack>(holder, true);
        corpses = ResourceLedger.Get(in stack, ResourceType.Corpse);
        scrap = ResourceLedger.Get(in stack, ResourceType.ScrapMetal);
        electricity = ResourceLedger.Get(in stack, ResourceType.Electricity);
        return true;
    }

    private void RefreshAffordability(EntityManager entityManager, Entity playerEntity)
    {
        if (!TryReadHeld(entityManager, out int corpses, out int scrap, out int electricity))
            return;
        // The ledger rarely changes: skip the per-booth pass (and its string building) until it does.
        if (hasHeldSnapshot && corpses == lastCorpses && scrap == lastScrap && electricity == lastElectricity)
            return;

        hasHeldSnapshot = true;
        lastCorpses = corpses;
        lastScrap = scrap;
        lastElectricity = electricity;

        for (int boothIndex = 0; boothIndex < boothViews.Count; boothIndex++)
        {
            BoothView view = boothViews[boothIndex];
            if (!view.costKnown)
                continue;

            bool affordable = RaiseBarRules.AffordableRaiseCount(1, in view.cost, corpses, scrap, electricity) > 0;
            string shortfallText = affordable ? string.Empty : RaiseBarRules.ShortfallText(in view.cost, corpses, scrap, electricity);
            if (affordable != view.affordable)
            {
                view.affordable = affordable;
                view.button.EnableInClassList("booth--unaffordable", !affordable);
            }
            if (shortfallText != view.shortfallText)
            {
                view.shortfallText = shortfallText;
                view.needLabel.text = shortfallText;
                view.needLabel.style.display = shortfallText.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            }
        }
    }

    private static void PlayLeverPull(VisualElement lever)
    {
        long halfMilliseconds = (long)(ConstGameData.RaiseBar.LEVER_PULL_SECONDS * 500f);
        lever.style.rotate = new Rotate(new Angle(ConstGameData.RaiseBar.LEVER_PULL_DEGREES, AngleUnit.Degree));
        lever.schedule.Execute(() => lever.style.rotate = new Rotate(new Angle(0f, AngleUnit.Degree))).StartingIn(halfMilliseconds);
    }

    private static void PlayBoothShake(VisualElement booth)
    {
        float shake = ConstGameData.RaiseBar.BOOTH_SHAKE_PIXELS;
        float[] offsets = { shake, -shake, shake * 0.5f, 0f };
        for (int stepIndex = 0; stepIndex < offsets.Length; stepIndex++)
        {
            float offset = offsets[stepIndex];
            booth.schedule.Execute(() => booth.style.translate = new Translate(offset, 0)).StartingIn(40L * (stepIndex + 1));
        }
    }

    private void RegisterCursorPanel()
    {
        if (cursorPanel == null || isCursorPanelRegistered)
            return;
        cursorPanel.Register();
        isCursorPanelRegistered = true;
    }

    private void UnregisterCursorPanel()
    {
        if (cursorPanel == null || !isCursorPanelRegistered)
            return;
        cursorPanel.Unregister();
        isCursorPanelRegistered = false;
    }

    private bool EnsurePanel()
    {
        if (barRoot != null)
            return true;

        PanelSettings sharedPanelSettings = null;
        foreach (UIDocument candidateDocument in FindObjectsByType<UIDocument>(FindObjectsInactive.Include))
        {
            if (candidateDocument != barDocument && candidateDocument.panelSettings != null)
            {
                sharedPanelSettings = candidateDocument.panelSettings;
                break;
            }
        }
        if (sharedPanelSettings == null)
            return false;

        if (barDocument == null)
        {
            barDocument = gameObject.AddComponent<UIDocument>();
            barDocument.panelSettings = sharedPanelSettings;
            barDocument.sortingOrder = SortingOrder;
        }

        VisualElement root = barDocument.rootVisualElement;
        if (root == null)
            return false;

        StyleSheet sheet = Resources.Load<StyleSheet>(StyleSheetResourceName);
        if (sheet != null)
            root.styleSheets.Add(sheet);
        else if (!warnedMissingStyleSheet)
        {
            warnedMissingStyleSheet = true;
            Debug.LogWarning("RaiseBarPresenter: Resources/RaiseBar.uss not found; the raise bar will be unstyled.");
        }

        barRoot = new VisualElement();
        barRoot.AddToClassList("raise-bar");
        barRoot.pickingMode = PickingMode.Ignore;
        barRoot.style.position = Position.Absolute;
        barRoot.style.left = 0f;
        barRoot.style.right = 0f;
        barRoot.style.bottom = 0f;
        barRoot.style.display = DisplayStyle.None;
        barRoot.style.translate = new Translate(0, Length.Percent(110));
        barRoot.style.transitionProperty = new List<StylePropertyName> { new StylePropertyName("translate") };
        barRoot.style.transitionDuration = new List<TimeValue> { new TimeValue(ConstGameData.RaiseBar.SLIDE_SECONDS, TimeUnit.Second) };

        VisualElement row = new VisualElement();
        row.AddToClassList("raise-bar__row");
        row.pickingMode = PickingMode.Ignore;

        leftArrow = new Button();
        leftArrow.text = "<";
        leftArrow.AddToClassList("raise-bar__arrow");
        boothScroll = new ScrollView(ScrollViewMode.Horizontal);
        boothScroll.AddToClassList("raise-bar__scroll");
        boothScroll.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
        boothScroll.verticalScrollerVisibility = ScrollerVisibility.Hidden;
        boothScroll.pickingMode = PickingMode.Ignore;
        rightArrow = new Button();
        rightArrow.text = ">";
        rightArrow.AddToClassList("raise-bar__arrow");

        row.Add(leftArrow);
        row.Add(boothScroll);
        row.Add(rightArrow);
        barRoot.Add(row);
        root.Add(barRoot);

        cursorPanel = new VirtualCursorPanel(barRoot, () => isBarRaised);
        RegisterCursorPanel();
        return true;
    }
}
