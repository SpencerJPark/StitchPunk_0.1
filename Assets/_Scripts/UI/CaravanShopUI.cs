using Unity.Collections;
using Unity.Entities;
using UnityEngine;
using UnityEngine.UIElements;

// Placeholder panel for a parked travelling caravan (TravellingCaravans_System.md), built in code so a Rive artboard can
// replace it. Up while CaravanShopOpen is enabled on a wagon. Opened from the wagon: a trader's goods and the two thefts.
// Opened by talking to one of the crew (InPersonTrade_System.md): a conversation, with a trader's goods one answer away.
// Every trade, theft and goodbye is a CaravanShopRequest; CaravanShopSystem does the work.
public class CaravanShopUI : MonoBehaviour
{
    private static readonly Color PanelColor = new Color(0.93f, 0.87f, 0.74f, 0.97f);
    private static readonly Color InkColor = new Color(0.24f, 0.14f, 0.08f);
    private static readonly Color MutedInkColor = new Color(0.45f, 0.35f, 0.28f);
    private static readonly Color TheftInkColor = new Color(0.55f, 0.12f, 0.1f);

    [SerializeField] private UIDocument panelDocument;

    private VisualElement panelRoot;
    private Label titleLabel;
    private Label purseLabel;
    private Label speechLabel;
    private VisualElement goodsList;
    private VisualElement answerList;
    private VisualElement theftSection;
    private Button leaveButton;

    private EntityQuery openWagonQuery;
    private EntityQuery playerQuery;
    private EntityQuery worldClockQuery;
    private World queryWorld;

    private Entity shownWagon;
    private bool isShown;
    private uint lastRenderedSignature;
    private bool isConversation;
    private bool isShowingGoods;
    private string spokenLine;
    private string lastPressedButtonName;

    private void OnEnable()
    {
        if (panelDocument == null) return;
        BuildPanel(panelDocument.rootVisualElement);
        isShown = false;
        lastRenderedSignature = 0u;
    }

    private void OnDisable()
    {
        if (isShown && PlayerInputManager.Instance != null) PlayerInputManager.Instance.CloseModalUi();
        isShown = false;
        if (panelRoot != null) panelRoot.RemoveFromHierarchy();
        panelRoot = null;
    }

    private void LateUpdate()
    {
        if (panelRoot == null) return;
        World world = World.DefaultGameObjectInjectionWorld;
        if (world == null || !world.IsCreated) return;

        if (queryWorld != world)
        {
            queryWorld = world;
            openWagonQuery = world.EntityManager.CreateEntityQuery(
                ComponentType.ReadOnly<TravellingCaravan>(), ComponentType.ReadOnly<CaravanShopOpen>(), ComponentType.ReadOnly<CaravanCargo>());
            playerQuery = world.EntityManager.CreateEntityQuery(ComponentType.ReadOnly<Player>());
            worldClockQuery = world.EntityManager.CreateEntityQuery(ComponentType.ReadOnly<WorldClock>());
        }

        EntityManager entityManager = world.EntityManager;
        Entity openWagon = Entity.Null;
        if (!openWagonQuery.IsEmpty)
        {
            NativeArray<Entity> openWagons = openWagonQuery.ToEntityArray(Allocator.Temp);
            openWagon = openWagons[0];
            openWagons.Dispose();
        }

        bool shouldShow = openWagon != Entity.Null && !playerQuery.IsEmpty;
        if (shouldShow != isShown)
        {
            isShown = shouldShow;
            lastRenderedSignature = 0u;
            // On foot there is no pointer: borrow the pause menu's mode, as the trade letter does.
            if (PlayerInputManager.Instance != null)
            {
                if (shouldShow) PlayerInputManager.Instance.OpenModalUi();
                else PlayerInputManager.Instance.CloseModalUi();
            }
        }
        bool justOpened = isShown && shownWagon != openWagon;
        shownWagon = openWagon;
        if (justOpened) StartOnTheFirstPage(entityManager);

        bool pauseMenuIsOpen = GameMenuManager.Instance != null && GameMenuManager.Instance.IsOpen;
        panelRoot.style.display = isShown && !pauseMenuIsOpen ? DisplayStyle.Flex : DisplayStyle.None;
        if (!isShown || pauseMenuIsOpen) return;

        if (PlayerInputManager.Instance != null && PlayerInputManager.Instance.CloseLetterPressedThisFrame())
        {
            LeaveOrGoBackToTheAnswers();
            return;
        }

        Refresh(entityManager);
    }

    private void StartOnTheFirstPage(EntityManager entityManager)
    {
        isConversation = entityManager.GetComponentData<CaravanShopOpen>(shownWagon).speaker != Entity.Null;
        isShowingGoods = !isConversation;
        lastPressedButtonName = null;
        lastRenderedSignature = 0u;
        TravellingCaravan wagon = entityManager.GetComponentData<TravellingCaravan>(shownWagon);
        spokenLine = worldClockQuery.TryGetSingleton(out WorldClock worldClock)
            ? CaravanTalkLines.Greeting(wagon.crewKind, worldClock.timeOfDay01)
            : "";
        // A conversation sits low, so the person being talked to stays in view above it.
        panelRoot.style.justifyContent = isConversation ? Justify.FlexEnd : Justify.Center;
    }

    private void ShowAnswers()
    {
        isShowingGoods = false;
        lastPressedButtonName = null;
        lastRenderedSignature = 0u;
    }

    private void ShowGoods()
    {
        isShowingGoods = true;
        lastPressedButtonName = null;
        lastRenderedSignature = 0u;
        spokenLine = CaravanTalkLines.AskedForGoods(HasGoodsToSell(queryWorld.EntityManager));
    }

    private void AskWhenTheyLeave()
    {
        lastRenderedSignature = 0u;
        if (!worldClockQuery.TryGetSingleton(out WorldClock worldClock)) return;
        TravellingCaravan wagon = queryWorld.EntityManager.GetComponentData<TravellingCaravan>(shownWagon);
        spokenLine = CaravanTalkLines.Leaving(wagon.stayUntilWorldSeconds - worldClock.totalWorldSeconds, worldClock.secondsPerDay);
    }

    private bool HasGoodsToSell(EntityManager entityManager)
    {
        DynamicBuffer<CaravanCargo> cargo = entityManager.GetBuffer<CaravanCargo>(shownWagon, true);
        for (int rowIndex = 0; rowIndex < cargo.Length; rowIndex++)
        {
            if (cargo[rowIndex].resourceType != ResourceType.Currency && cargo[rowIndex].amount > 0 && cargo[rowIndex].priceToBuyOne > 0) return true;
        }
        return false;
    }

    private void BuildPanel(VisualElement documentRoot)
    {
        panelRoot = new VisualElement { name = "caravan-shop-root" };
        panelRoot.style.position = Position.Absolute;
        panelRoot.style.left = panelRoot.style.right = panelRoot.style.top = panelRoot.style.bottom = 0f;
        panelRoot.style.alignItems = Align.Center;
        panelRoot.style.paddingBottom = 48f;
        panelRoot.style.display = DisplayStyle.None;

        VisualElement sheet = new VisualElement();
        sheet.style.width = 520f;
        sheet.style.backgroundColor = PanelColor;
        sheet.style.paddingLeft = sheet.style.paddingRight = 18f;
        sheet.style.paddingTop = sheet.style.paddingBottom = 14f;
        panelRoot.Add(sheet);

        titleLabel = MakeLabel("", 22, FontStyle.Bold, InkColor);
        purseLabel = MakeLabel("", 14, FontStyle.Normal, MutedInkColor);
        purseLabel.style.marginBottom = 8f;
        speechLabel = MakeLabel("", 18, FontStyle.Normal, InkColor);
        speechLabel.style.marginTop = 4f;
        speechLabel.style.marginBottom = 10f;
        goodsList = new VisualElement();
        answerList = new VisualElement();
        theftSection = new VisualElement();
        sheet.Add(titleLabel);
        sheet.Add(speechLabel);
        sheet.Add(purseLabel);
        sheet.Add(goodsList);
        sheet.Add(answerList);
        sheet.Add(theftSection);

        VisualElement theftRow = new VisualElement();
        theftRow.style.flexDirection = FlexDirection.Row;
        theftRow.style.marginTop = 10f;
        Button stealCargoButton = MakeButton("Steal the cargo", 40f, () => Request(CaravanShopRequestKind.StealCargo, ResourceType.None, 0));
        Button stealWagonButton = MakeButton("Steal the wagon", 40f, () => Request(CaravanShopRequestKind.StealWagon, ResourceType.None, 0));
        stealCargoButton.style.color = TheftInkColor;
        stealWagonButton.style.color = TheftInkColor;
        theftRow.Add(stealCargoButton);
        theftRow.Add(stealWagonButton);
        theftSection.Add(theftRow);
        theftSection.Add(MakeLabel("The crew will not take either kindly.", 12, FontStyle.Italic, MutedInkColor));

        leaveButton = MakeButton("Leave", 40f, LeaveOrGoBackToTheAnswers);
        leaveButton.style.marginTop = 10f;
        sheet.Add(leaveButton);

        documentRoot.Add(panelRoot);
    }

    private void LeaveOrGoBackToTheAnswers()
    {
        if (isConversation && isShowingGoods) ShowAnswers();
        else Request(CaravanShopRequestKind.Close, ResourceType.None, 0);
    }

    private void Refresh(EntityManager entityManager)
    {
        if (!entityManager.Exists(shownWagon)) return;
        TravellingCaravan wagon = entityManager.GetComponentData<TravellingCaravan>(shownWagon);
        DynamicBuffer<CaravanCargo> cargo = entityManager.GetBuffer<CaravanCargo>(shownWagon, true);
        Entity playerEntity = playerQuery.GetSingletonEntity();
        Entity ledgerHolder = ResourceLedger.HolderOf(entityManager, playerEntity);
        DynamicBuffer<ResourceStack> playerStock = entityManager.GetBuffer<ResourceStack>(ledgerHolder, true);

        uint signature = 17u + (uint)shownWagon.Index * 131u + (uint)wagon.phase * 7u;
        for (int rowIndex = 0; rowIndex < cargo.Length; rowIndex++)
            signature = signature * 31u + (uint)cargo[rowIndex].amount + (uint)cargo[rowIndex].resourceType * 1009u;
        for (int rowIndex = 0; rowIndex < playerStock.Length; rowIndex++)
            signature = signature * 31u + (uint)playerStock[rowIndex].amount;
        if (signature == lastRenderedSignature) return;
        lastRenderedSignature = signature;

        bool tradesNow = wagon.crewKind == CaravanCrewKind.Trader && wagon.phase == TravellingCaravanPhase.Parked;
        titleLabel.text = isConversation ? CaravanTalkLines.SpeakerName(wagon.crewKind)
            : wagon.crewKind == CaravanCrewKind.Trader ? "Trader's caravan"
            : wagon.crewKind == CaravanCrewKind.Bandit ? "Bandit wagon"
            : "Travellers' caravan";

        SetShown(speechLabel, isConversation);
        SetShown(purseLabel, isShowingGoods);
        SetShown(goodsList, isShowingGoods);
        SetShown(answerList, !isShowingGoods);
        SetShown(theftSection, !isConversation);
        speechLabel.text = spokenLine;
        leaveButton.text = !isConversation ? "Leave" : isShowingGoods ? "Back" : "Goodbye";

        goodsList.Clear();
        answerList.Clear();
        if (!isShowingGoods)
        {
            if (tradesNow) answerList.Add(MakeAnswerButton("Let's trade.", ShowGoods));
            answerList.Add(MakeAnswerButton("When are you moving on?", AskWhenTheyLeave));
            FocusAfterRebuild(answerList);
            return;
        }

        int playerCurrency = ResourceLedger.Get(in playerStock, ResourceType.Currency);
        int crewPurse = 0;
        for (int rowIndex = 0; rowIndex < cargo.Length; rowIndex++)
        {
            if (cargo[rowIndex].resourceType == ResourceType.Currency) crewPurse = cargo[rowIndex].amount;
        }
        for (int rowIndex = 0; rowIndex < cargo.Length; rowIndex++)
        {
            CaravanCargo row = cargo[rowIndex];
            if (row.resourceType == ResourceType.Currency) continue;
            bool hasRoomForOne = PlayerCargo.RoomFor(entityManager, ledgerHolder, row.resourceType) > 0;
            goodsList.Add(BuildGoodsRow(row, ResourceLedger.Get(in playerStock, row.resourceType), hasRoomForOne, playerCurrency, crewPurse, tradesNow));
        }
        if (goodsList.childCount == 0)
            goodsList.Add(MakeLabel("Nothing aboard but the crew's purse.", 14, FontStyle.Italic, MutedInkColor));

        purseLabel.text = tradesNow
            ? "You have " + playerCurrency + " Currency · the trader has " + crewPurse
            : "They are not here to trade. Their purse holds " + crewPurse + " Currency.";

        FocusAfterRebuild(goodsList);
    }

    // Keyboard and gamepad navigation need something focused: the button just pressed, so selling ten is ten presses in
    // one place, or the first usable one.
    private void FocusAfterRebuild(VisualElement rebuiltList)
    {
        Button buttonToFocus = string.IsNullOrEmpty(lastPressedButtonName) ? null : rebuiltList.Q<Button>(lastPressedButtonName);
        if (buttonToFocus == null || !buttonToFocus.enabledSelf)
            buttonToFocus = rebuiltList.Query<Button>().Where(button => button.enabledSelf).First();
        (buttonToFocus != null ? buttonToFocus : leaveButton).Focus();
    }

    private Button MakeAnswerButton(string text, System.Action handler)
    {
        Button answerButton = MakeButton(text, 38f, () =>
        {
            lastPressedButtonName = text;
            handler();
        });
        answerButton.name = text;
        answerButton.style.unityTextAlign = TextAnchor.MiddleLeft;
        return answerButton;
    }

    private static void SetShown(VisualElement element, bool isShownNow)
    {
        element.style.display = isShownNow ? DisplayStyle.Flex : DisplayStyle.None;
    }

    private VisualElement BuildGoodsRow(CaravanCargo row, int playerHas, bool hasRoomForOne, int playerCurrency, int crewPurse, bool tradesNow)
    {
        VisualElement goodsRow = new VisualElement();
        goodsRow.style.flexDirection = FlexDirection.Row;
        goodsRow.style.alignItems = Align.Center;
        goodsRow.style.marginBottom = 4f;

        Label nameLabel = MakeLabel(row.resourceType + "  ×" + row.amount + "   (you: " + playerHas + ")", 15, FontStyle.Normal, InkColor);
        nameLabel.style.flexGrow = 1f;
        goodsRow.Add(nameLabel);
        if (!tradesNow) return goodsRow;

        ResourceType resourceType = row.resourceType;
        if (row.priceToBuyOne > 0)
        {
            bool canAfford = playerCurrency >= row.priceToBuyOne;
            string buyText = row.amount <= 0 ? "Sold out" : !hasRoomForOne ? "No room" : !canAfford ? "You need " + row.priceToBuyOne : "Buy · " + row.priceToBuyOne;
            Button buyButton = MakeGoodsButton(buyText, CaravanShopRequestKind.Buy, resourceType);
            buyButton.SetEnabled(row.amount > 0 && hasRoomForOne && canAfford);
            goodsRow.Add(buyButton);
        }
        if (row.pricePaidForOne > 0)
        {
            bool crewCanPay = crewPurse >= row.pricePaidForOne;
            Button sellButton = MakeGoodsButton(crewCanPay ? "Sell · " + row.pricePaidForOne : "They can't pay", CaravanShopRequestKind.Sell, resourceType);
            sellButton.SetEnabled(playerHas > 0 && crewCanPay);
            goodsRow.Add(sellButton);
        }
        return goodsRow;
    }

    private void Request(CaravanShopRequestKind kind, ResourceType resourceType, int quantity)
    {
        if (queryWorld == null || !queryWorld.IsCreated) return;
        EntityManager entityManager = queryWorld.EntityManager;
        if (!entityManager.Exists(shownWagon) || !entityManager.HasBuffer<CaravanShopRequest>(shownWagon)) return;
        entityManager.GetBuffer<CaravanShopRequest>(shownWagon).Add(new CaravanShopRequest { kind = kind, resourceType = resourceType, quantity = quantity });
    }

    private Button MakeGoodsButton(string text, CaravanShopRequestKind kind, ResourceType resourceType)
    {
        string buttonName = kind + " " + resourceType;
        Button button = MakeButton(text, 34f, () =>
        {
            lastPressedButtonName = buttonName;
            Request(kind, resourceType, 1);
        });
        button.name = buttonName;
        // Goods rows line up in columns whatever the length of the name beside them.
        button.style.flexGrow = 0f;
        button.style.width = 130f;
        return button;
    }

    private static Button MakeButton(string text, float height, System.Action handler)
    {
        Button button = new Button { text = text };
        button.style.minHeight = height;
        button.style.minWidth = 110f;
        button.style.fontSize = 15f;
        button.style.flexGrow = 1f;
        button.clicked += handler;
        return button;
    }

    private static Label MakeLabel(string text, int fontSize, FontStyle fontStyle, Color color)
    {
        Label label = new Label(text);
        label.style.fontSize = fontSize;
        label.style.unityFontStyleAndWeight = fontStyle;
        label.style.color = color;
        label.style.whiteSpace = WhiteSpace.Normal;
        return label;
    }
}
