using Unity.Collections;
using Unity.Entities;
using UnityEngine;
using UnityEngine.UIElements;

// Placeholder panel for a parked travelling caravan (TravellingCaravans_System.md), built in code so a Rive artboard can
// replace it. Up while CaravanShopOpen is enabled on a wagon: a trader's goods to buy and sell, and for any crew the
// two thefts. Every press is a CaravanShopRequest; CaravanShopSystem does the work.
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
    private VisualElement goodsList;
    private Button leaveButton;

    private EntityQuery openWagonQuery;
    private EntityQuery playerQuery;
    private World queryWorld;

    private Entity shownWagon;
    private bool isShown;
    private uint lastRenderedSignature;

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
        shownWagon = openWagon;

        bool pauseMenuIsOpen = GameMenuManager.Instance != null && GameMenuManager.Instance.IsOpen;
        panelRoot.style.display = isShown && !pauseMenuIsOpen ? DisplayStyle.Flex : DisplayStyle.None;
        if (!isShown || pauseMenuIsOpen) return;

        if (PlayerInputManager.Instance != null && PlayerInputManager.Instance.CloseLetterPressedThisFrame())
        {
            Request(CaravanShopRequestKind.Close, ResourceType.None, 0);
            return;
        }

        Refresh(entityManager);
    }

    private void BuildPanel(VisualElement documentRoot)
    {
        panelRoot = new VisualElement { name = "caravan-shop-root" };
        panelRoot.style.position = Position.Absolute;
        panelRoot.style.left = panelRoot.style.right = panelRoot.style.top = panelRoot.style.bottom = 0f;
        panelRoot.style.alignItems = Align.Center;
        panelRoot.style.justifyContent = Justify.Center;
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
        goodsList = new VisualElement();
        sheet.Add(titleLabel);
        sheet.Add(purseLabel);
        sheet.Add(goodsList);

        VisualElement theftRow = new VisualElement();
        theftRow.style.flexDirection = FlexDirection.Row;
        theftRow.style.marginTop = 10f;
        Button stealCargoButton = MakeButton("Steal the cargo", 40f, () => Request(CaravanShopRequestKind.StealCargo, ResourceType.None, 0));
        Button stealWagonButton = MakeButton("Steal the wagon", 40f, () => Request(CaravanShopRequestKind.StealWagon, ResourceType.None, 0));
        stealCargoButton.style.color = TheftInkColor;
        stealWagonButton.style.color = TheftInkColor;
        theftRow.Add(stealCargoButton);
        theftRow.Add(stealWagonButton);
        sheet.Add(theftRow);
        sheet.Add(MakeLabel("The crew will not take either kindly.", 12, FontStyle.Italic, MutedInkColor));

        leaveButton = MakeButton("Leave", 40f, () => Request(CaravanShopRequestKind.Close, ResourceType.None, 0));
        leaveButton.style.marginTop = 10f;
        sheet.Add(leaveButton);

        documentRoot.Add(panelRoot);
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
        titleLabel.text = wagon.crewKind == CaravanCrewKind.Trader ? "Trader's caravan"
            : wagon.crewKind == CaravanCrewKind.Bandit ? "Bandit wagon"
            : "Travellers' caravan";

        int crewPurse = 0;
        goodsList.Clear();
        for (int rowIndex = 0; rowIndex < cargo.Length; rowIndex++)
        {
            CaravanCargo row = cargo[rowIndex];
            if (row.resourceType == ResourceType.Currency)
            {
                crewPurse = row.amount;
                continue;
            }
            bool hasRoomForOne = PlayerCargo.RoomFor(entityManager, ledgerHolder, row.resourceType) > 0;
            goodsList.Add(BuildGoodsRow(row, ResourceLedger.Get(in playerStock, row.resourceType), hasRoomForOne, tradesNow));
        }
        if (goodsList.childCount == 0)
            goodsList.Add(MakeLabel("Nothing aboard but the crew's purse.", 14, FontStyle.Italic, MutedInkColor));

        int playerCurrency = ResourceLedger.Get(in playerStock, ResourceType.Currency);
        purseLabel.text = tradesNow
            ? "You have " + playerCurrency + " Currency · the trader has " + crewPurse
            : "They are not here to trade. Their purse holds " + crewPurse + " Currency.";

        // Keyboard and gamepad navigation need something focused to start from.
        Button firstGoodsButton = goodsList.Q<Button>();
        (firstGoodsButton != null ? firstGoodsButton : leaveButton).Focus();
    }

    private VisualElement BuildGoodsRow(CaravanCargo row, int playerHas, bool hasRoomForOne, bool tradesNow)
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
            Button buyButton = MakeButton(hasRoomForOne ? "Buy · " + row.priceToBuyOne : "No room", 34f, () => Request(CaravanShopRequestKind.Buy, resourceType, 1));
            SetFixedWidth(buyButton);
            buyButton.SetEnabled(row.amount > 0 && hasRoomForOne);
            goodsRow.Add(buyButton);
        }
        if (row.pricePaidForOne > 0)
        {
            Button sellButton = MakeButton("Sell · " + row.pricePaidForOne, 34f, () => Request(CaravanShopRequestKind.Sell, resourceType, 1));
            SetFixedWidth(sellButton);
            sellButton.SetEnabled(playerHas > 0);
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

    // Goods rows line up in columns whatever the length of the name beside them.
    private static void SetFixedWidth(Button button)
    {
        button.style.flexGrow = 0f;
        button.style.width = 130f;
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
