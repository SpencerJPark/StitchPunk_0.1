using System.Collections.Generic;
using System.Text;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.UIElements;

// Blueprint bar of buildings while build mode is open (OS-D36): the raise bar's sibling, raised by holding Space or by moving
// the cursor low on the screen. Self-spawns after scene load and borrows the scene's shared PanelSettings, like RaiseBarPresenter.
public class BuildBarPresenter : MonoBehaviour
{
    private const float SortingOrder = 45f;
    private const string StyleSheetResourceName = "BuildBar";
    private static readonly Color CardHoverColor = new Color(0.2f, 0.42f, 0.68f, 1f);

    private sealed class BuildingCard
    {
        public Button button;
        public Label needLabel;
    }

    private UIDocument barDocument;
    private VisualElement barRoot;
    private ScrollView cardScroll;
    private Button leftArrow;
    private Button rightArrow;
    private VirtualCursorPanel cursorPanel;
    private bool isCursorPanelRegistered;

    private World cachedWorld;
    private EntityQuery playerQuery;
    private EntityQuery libraryQuery;

    private bool isBarRaised;
    private BuildBarPickState pickState;
    private BlobAssetReference<BuildingLibraryBlob> builtLibrary;
    private int builtCardCount = -1;
    private int shownSelectedIndex = -1;
    private int shownAffordabilitySignature = int.MinValue;
    private readonly List<BuildingCard> cards = new List<BuildingCard>();
    private readonly StringBuilder needBuilder = new StringBuilder(48);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        if (FindFirstObjectByType<BuildBarPresenter>() != null)
            return;

        GameObject presenterObject = new GameObject("BuildBarPresenter");
        presenterObject.AddComponent<BuildBarPresenter>();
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
        bool isBuildModeOpen = TryGetBuildMode(out EntityManager entityManager, out Entity playerEntity,
            out BlobAssetReference<BuildingLibraryBlob> library);
        if (!EnsurePanel())
            return;

        barRoot.style.display = isBuildModeOpen ? DisplayStyle.Flex : DisplayStyle.None;
        if (!isBuildModeOpen)
        {
            pickState = BuildBarPickState.NotLowered;
            SetRaised(false);
            return;
        }

        EnsureCardsBuilt(library);

        float cursorHeightPixels = entityManager.HasComponent<CursorScreenPosition>(playerEntity)
            ? entityManager.GetComponentData<CursorScreenPosition>(playerEntity).Value.y
            : Screen.height;
        bool isCursorInRaiseZone = BuildBarRules.IsCursorInRaiseZone(cursorHeightPixels, Screen.height);
        pickState = BuildBarRules.NextPickState(pickState, isCursorInRaiseZone, cursorHeightPixels <= RaisedBarHeightPixels());
        SetRaised(BuildBarRules.IsRaised(BuildBarInputState.IsKeyHeld, isCursorInRaiseZone, pickState));
        if (!isBarRaised)
            return;

        cursorPanel.UpdateHover(entityManager, playerEntity);
        ShowSelection(entityManager.GetComponentData<PlayerBuildMode>(playerEntity).selectedDefinitionIndex);
        ShowAffordability(entityManager, playerEntity, library);
    }

    private bool TryGetBuildMode(out EntityManager entityManager, out Entity playerEntity, out BlobAssetReference<BuildingLibraryBlob> library)
    {
        entityManager = default;
        playerEntity = Entity.Null;
        library = default;

        World world = World.DefaultGameObjectInjectionWorld;
        if (world == null || !world.IsCreated)
            return false;
        entityManager = world.EntityManager;
        if (world != cachedWorld)
        {
            cachedWorld = world;
            // Player only: a singleton lookup on a query holding the enableable PlayerBuildMode throws every frame.
            playerQuery = entityManager.CreateEntityQuery(ComponentType.ReadOnly<Player>());
            libraryQuery = entityManager.CreateEntityQuery(ComponentType.ReadOnly<BuildingLibrary>());
        }

        if (!playerQuery.TryGetSingletonEntity<Player>(out playerEntity)
            || !entityManager.HasComponent<PlayerBuildMode>(playerEntity)
            || !entityManager.IsComponentEnabled<PlayerBuildMode>(playerEntity)
            || !libraryQuery.TryGetSingleton(out BuildingLibrary buildingLibrary)
            || !buildingLibrary.library.IsCreated)
            return false;

        library = buildingLibrary.library;
        return true;
    }

    private float RaisedBarHeightPixels()
    {
        float panelHeight = barDocument.rootVisualElement.resolvedStyle.height;
        float barHeight = barRoot.resolvedStyle.height;
        return panelHeight >= 1f && barHeight >= 1f ? Screen.height * barHeight / panelHeight : 0f;
    }

    private void SetRaised(bool raised)
    {
        if (raised == isBarRaised)
            return;
        isBarRaised = raised;
        barRoot.style.translate = raised ? new Translate(0, 0) : new Translate(0, Length.Percent(110));
    }

    private void EnsureCardsBuilt(BlobAssetReference<BuildingLibraryBlob> library)
    {
        float viewportWidth = cardScroll.contentViewport.resolvedStyle.width;
        int cardsThatFitWidth = viewportWidth >= 1f ? Mathf.FloorToInt(viewportWidth / ConstGameData.BuildBar.CARD_WIDTH_PIXELS) : 0;
        int cardCount = RaiseBarRules.BoothCount(library.Value.definitions.Length, ConstGameData.BuildBar.MINIMUM_CARD_COUNT, cardsThatFitWidth);
        if (library == builtLibrary && cardCount == builtCardCount)
            return;

        builtLibrary = library;
        builtCardCount = cardCount;
        shownSelectedIndex = -1;
        shownAffordabilitySignature = int.MinValue;
        cursorPanel.ClearTrackedButtons();
        cardScroll.Clear();
        cards.Clear();

        for (int cardIndex = 0; cardIndex < cardCount; cardIndex++)
        {
            if (cardIndex >= library.Value.definitions.Length)
            {
                cardScroll.Add(CreateEmptyCard());
                continue;
            }
            BuildingCard card = CreateCard(ref library.Value.definitions[cardIndex]);
            int capturedIndex = cardIndex;
            cursorPanel.Track(card.button, () => PickBuilding(capturedIndex));
            cards.Add(card);
            cardScroll.Add(card.button);
        }

        cursorPanel.MapForVirtualCursor(leftArrow, ScrollLeft);
        cursorPanel.MapForVirtualCursor(rightArrow, ScrollRight);
    }

    private static BuildingCard CreateCard(ref BuildingDefinitionBlob definition)
    {
        BuildingCard card = new BuildingCard { button = new Button { text = string.Empty } };
        card.button.AddToClassList("build-card");
        SizeCard(card.button);
        card.button.Add(CreateFootprintPlan(definition.footprintCells));
        card.button.Add(CreateLabel(definition.displayName.ToString(), "build-card__name"));
        for (int costIndex = 0; costIndex < definition.cost.Length; costIndex++)
        {
            card.button.Add(CreateLabel(
                definition.cost[costIndex].amount + " " + ResourceNodeFeedbackRules.ResourceUnitName(definition.cost[costIndex].resourceType),
                "build-card__cost"));
        }
        card.needLabel = CreateLabel(string.Empty, "build-card__need");
        card.needLabel.style.display = DisplayStyle.None;
        card.button.Add(card.needLabel);
        return card;
    }

    private static VisualElement CreateFootprintPlan(int2 footprintCells)
    {
        VisualElement plan = new VisualElement { pickingMode = PickingMode.Ignore };
        plan.AddToClassList("build-card__plan");
        for (int rowIndex = 0; rowIndex < footprintCells.y; rowIndex++)
        {
            VisualElement planRow = new VisualElement { pickingMode = PickingMode.Ignore };
            planRow.AddToClassList("build-card__plan-row");
            for (int columnIndex = 0; columnIndex < footprintCells.x; columnIndex++)
            {
                VisualElement cell = new VisualElement { pickingMode = PickingMode.Ignore };
                cell.AddToClassList("build-card__cell");
                cell.style.width = ConstGameData.BuildBar.FOOTPRINT_CELL_PIXELS;
                cell.style.height = ConstGameData.BuildBar.FOOTPRINT_CELL_PIXELS;
                planRow.Add(cell);
            }
            plan.Add(planRow);
        }
        return plan;
    }

    private static VisualElement CreateEmptyCard()
    {
        VisualElement emptyCard = new VisualElement { pickingMode = PickingMode.Ignore };
        emptyCard.AddToClassList("build-card");
        emptyCard.AddToClassList("build-card--empty");
        SizeCard(emptyCard);
        emptyCard.Add(CreateLabel("?", "build-card__name"));
        return emptyCard;
    }

    private static void SizeCard(VisualElement card)
    {
        card.style.width = ConstGameData.BuildBar.CARD_WIDTH_PIXELS;
        card.style.height = ConstGameData.BuildBar.CARD_HEIGHT_PIXELS;
        card.style.flexShrink = 0f;
    }

    private static Label CreateLabel(string text, string styleClass)
    {
        Label label = new Label(text) { pickingMode = PickingMode.Ignore };
        label.AddToClassList(styleClass);
        return label;
    }

    private void PickBuilding(int definitionIndex)
    {
        if (!isBarRaised || !TryGetBuildMode(out EntityManager entityManager, out Entity playerEntity, out _))
            return;

        pickState = BuildBarPickState.LoweredUntilCursorLeavesTheBar;
        int selectedIndex = entityManager.GetComponentData<PlayerBuildMode>(playerEntity).selectedDefinitionIndex;
        if (definitionIndex == selectedIndex)
            return;
        entityManager.SetComponentData(playerEntity, new OnBuildCycleInput { direction = definitionIndex - selectedIndex });
        entityManager.SetComponentEnabled<OnBuildCycleInput>(playerEntity, true);
    }

    private void ShowSelection(int selectedIndex)
    {
        if (selectedIndex == shownSelectedIndex || selectedIndex < 0 || selectedIndex >= cards.Count)
            return;
        shownSelectedIndex = selectedIndex;
        for (int cardIndex = 0; cardIndex < cards.Count; cardIndex++)
            cards[cardIndex].button.EnableInClassList("build-card--selected", cardIndex == selectedIndex);
        cardScroll.ScrollTo(cards[selectedIndex].button);
    }

    private void ShowAffordability(EntityManager entityManager, Entity playerEntity, BlobAssetReference<BuildingLibraryBlob> library)
    {
        Entity holder = ResourceLedger.HolderOf(entityManager, playerEntity);
        if (holder == Entity.Null || !entityManager.HasBuffer<ResourceStack>(holder))
            return;
        DynamicBuffer<ResourceStack> stack = entityManager.GetBuffer<ResourceStack>(holder, true);

        // The ledger rarely changes: skip building the strings until a shortfall does.
        int signature = 17;
        for (int cardIndex = 0; cardIndex < cards.Count; cardIndex++)
        {
            ref BuildingDefinitionBlob definition = ref library.Value.definitions[cardIndex];
            for (int costIndex = 0; costIndex < definition.cost.Length; costIndex++)
                signature = signature * 31 + math.max(0, definition.cost[costIndex].amount - ResourceLedger.Get(in stack, definition.cost[costIndex].resourceType));
        }
        if (signature == shownAffordabilitySignature)
            return;
        shownAffordabilitySignature = signature;

        for (int cardIndex = 0; cardIndex < cards.Count; cardIndex++)
        {
            ref BuildingDefinitionBlob definition = ref library.Value.definitions[cardIndex];
            needBuilder.Clear();
            for (int costIndex = 0; costIndex < definition.cost.Length; costIndex++)
            {
                int missing = definition.cost[costIndex].amount - ResourceLedger.Get(in stack, definition.cost[costIndex].resourceType);
                if (missing <= 0)
                    continue;
                needBuilder.Append(needBuilder.Length == 0 ? "Need " : ", ").Append(missing).Append(' ')
                    .Append(ResourceNodeFeedbackRules.ResourceUnitName(definition.cost[costIndex].resourceType));
            }
            bool isAffordable = needBuilder.Length == 0;
            cards[cardIndex].button.EnableInClassList("build-card--unaffordable", !isAffordable);
            cards[cardIndex].needLabel.text = needBuilder.ToString();
            cards[cardIndex].needLabel.style.display = isAffordable ? DisplayStyle.None : DisplayStyle.Flex;
        }
    }

    private void ScrollLeft() => ScrollByCards(-1);

    private void ScrollRight() => ScrollByCards(1);

    private void ScrollByCards(int cardStep)
    {
        Vector2 offset = cardScroll.scrollOffset;
        offset.x = Mathf.Max(0f, offset.x + cardStep * ConstGameData.BuildBar.CARD_WIDTH_PIXELS);
        cardScroll.scrollOffset = offset;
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
        // Unregister forgets the buttons, so the cards must be rebuilt if this is enabled again.
        builtCardCount = -1;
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
        else
            Debug.LogWarning("BuildBarPresenter: Resources/BuildBar.uss not found; the build bar will be unstyled.");

        // Pickable, unlike the raise bar: a click in the gap between two cards must not place a building behind the bar.
        barRoot = new VisualElement { pickingMode = PickingMode.Position };
        barRoot.AddToClassList("build-bar");
        barRoot.style.position = Position.Absolute;
        barRoot.style.left = 0f;
        barRoot.style.right = 0f;
        barRoot.style.bottom = 0f;
        barRoot.style.display = DisplayStyle.None;
        barRoot.style.translate = new Translate(0, Length.Percent(110));
        barRoot.style.transitionProperty = new List<StylePropertyName> { new StylePropertyName("translate") };
        barRoot.style.transitionDuration = new List<TimeValue> { new TimeValue(ConstGameData.BuildBar.SLIDE_SECONDS, TimeUnit.Second) };

        VisualElement row = new VisualElement { pickingMode = PickingMode.Ignore };
        row.AddToClassList("build-bar__row");
        leftArrow = CreateArrow("<", ScrollLeft);
        rightArrow = CreateArrow(">", ScrollRight);
        cardScroll = new ScrollView(ScrollViewMode.Horizontal);
        cardScroll.AddToClassList("build-bar__scroll");
        cardScroll.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
        cardScroll.verticalScrollerVisibility = ScrollerVisibility.Hidden;
        row.Add(leftArrow);
        row.Add(cardScroll);
        row.Add(rightArrow);
        barRoot.Add(row);
        root.Add(barRoot);

        cursorPanel = new VirtualCursorPanel(barRoot, () => isBarRaised, CardHoverColor);
        RegisterCursorPanel();
        return true;
    }

    private static Button CreateArrow(string text, System.Action scrollAction)
    {
        Button arrow = new Button { text = text };
        arrow.AddToClassList("build-bar__arrow");
        arrow.clicked += scrollAction;
        return arrow;
    }
}
