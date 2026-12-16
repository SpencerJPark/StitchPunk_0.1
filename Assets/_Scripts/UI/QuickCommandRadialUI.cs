using Unity.Entities;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

// Hold-to-open five-way radial for squad quick commands. Built in code on the scene's shared PanelSettings.
public class QuickCommandRadialUI : MonoBehaviour
{
    public static bool IsOpen { get; private set; }
    public static bool IsOpenOnFoot { get; private set; }

    [SerializeField] private UIDocument radialDocument;


    private static readonly Color CreamLabelColor = new Color(0.96f, 0.92f, 0.8f, 1f);
    // The hovered wedge takes the active squad's colour (OS-D28): text lifted toward white so it reads on the dark disc.
    private const float HOVERED_LABEL_WHITE_MIX = 0.45f;
    private const float HOVERED_WEDGE_BACKGROUND_ALPHA = 0.45f;

    // Wedge order: clockwise from the top, evenly spaced.
    private static readonly QuickCommandType[] WedgeCommands =
    {
        QuickCommandType.Follow, QuickCommandType.AttackTarget, QuickCommandType.Gather,
        QuickCommandType.Return, QuickCommandType.Hold
    };
    private static readonly string[] WedgeNames = { "Follow", "Attack target", "Gather", "Return", "Hold" };

    private static Vector2 WedgeDirection(int wedgeIndex)
    {
        float angleRadians = wedgeIndex * (2f * Mathf.PI / WedgeCommands.Length);
        return new Vector2(Mathf.Sin(angleRadians), Mathf.Cos(angleRadians));
    }

    private InputAction onFootHoldAction;
    private InputAction mountedHoldAction;
    private InputAction lookAction;
    private bool lookDisabledByRadial;

    private EntityQuery playerQuery;
    private bool playerQueryCreated;

    private VisualElement circleElement;
    private Label targetLabel;
    private readonly Label[] wedgeLabels = new Label[WedgeCommands.Length];
    private InputAction activeHoldAction;
    private Vector2 selectionVector;
    private QuickCommandType hoveredCommand;
    private QuickCommandType flashedCommand;
    private float flashEndTime;

    private void Update()
    {
        InputAction holdAction = ResolveHoldActionForCurrentMap();
        bool commandLayerHeld = holdAction != null && holdAction == onFootHoldAction && IsCommandLayerComponentEnabled();

        if (IsOpen)
        {
            if (holdAction == null || holdAction != activeHoldAction)
            {
                Close();
                return;
            }
            AccumulateSelection();
            CaptureIssuedOrderFlash();
            if (!commandLayerHeld && (holdAction.WasReleasedThisFrame() || !holdAction.IsPressed()))
            {
                QuickCommandType command = hoveredCommand;
                Close();
                if (command != QuickCommandType.None && SquadCommandManager.Instance != null)
                    SquadCommandManager.Instance.IssueQuickCommand(command);
                return;
            }
            RefreshHoverVisuals();
            return;
        }

        if (holdAction != null && (holdAction.WasPressedThisFrame() || commandLayerHeld))
            Open(holdAction);
    }

    private bool IsCommandLayerComponentEnabled()
    {
        if (!TryReadPlayerEntity(out Entity playerEntity, out EntityManager entityManager)) return false;
        if (!entityManager.HasComponent<CommandLayerPlayerInput>(playerEntity)) return false;
        return entityManager.IsComponentEnabled<CommandLayerPlayerInput>(playerEntity);
    }

    // Reads the order raised this frame without consuming it; SquadCommandManager still owns it.
    private void CaptureIssuedOrderFlash()
    {
        if (!TryReadPlayerEntity(out Entity playerEntity, out EntityManager entityManager)) return;
        if (!entityManager.HasComponent<OnOrderPlayerInput>(playerEntity)) return;
        if (!entityManager.IsComponentEnabled<OnOrderPlayerInput>(playerEntity)) return;
        flashedCommand = entityManager.GetComponentData<OnOrderPlayerInput>(playerEntity).command;
        flashEndTime = Time.unscaledTime + ConstGameData.Hud.RADIAL_ORDER_FLASH_SECONDS;
    }

    private void OnDisable()
    {
        Close();
    }

    private bool TryReadPlayerEntity(out Entity playerEntity, out EntityManager entityManager)
    {
        playerEntity = Entity.Null;
        entityManager = default;
        World world = World.DefaultGameObjectInjectionWorld;
        if (world == null || !world.IsCreated) return false;
        entityManager = world.EntityManager;
        if (!playerQueryCreated)
        {
            playerQuery = entityManager.CreateEntityQuery(
                ComponentType.ReadOnly<Player>(), ComponentType.ReadOnly<PlayerActionMap>());
            playerQueryCreated = true;
        }
        if (playerQuery.IsEmpty) return false;
        playerEntity = playerQuery.GetSingletonEntity();
        return true;
    }

    private InputAction ResolveHoldActionForCurrentMap()
    {
        if (!TryReadPlayerEntity(out Entity playerEntity, out EntityManager entityManager)) return null;
        if (PlayerInput.all.Count == 0) return null;
        ActionMaps activeMap = entityManager.GetComponentData<PlayerActionMap>(playerEntity).activeActionMap;
        InputActionAsset actions = PlayerInput.all[0].actions;
        if (activeMap == ActionMaps.Player)
        {
            if (onFootHoldAction == null) onFootHoldAction = actions.FindAction("Player/CommandLayer");
            return onFootHoldAction;
        }
        if (activeMap == ActionMaps.ControlUnits)
        {
            if (mountedHoldAction == null) mountedHoldAction = actions.FindAction("ControlUnits/QuickCommandRadial");
            return mountedHoldAction;
        }
        return null;
    }

    private void Open(InputAction holdAction)
    {
        if (radialDocument == null || radialDocument.rootVisualElement == null) return;
        bool onFoot = holdAction == onFootHoldAction;
        BuildElementsIfNeeded();

        Vector2 screenCentre = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
        if (!onFoot) screenCentre = ReadCursorScreenPosition(screenCentre);
        Vector2 panelCentre = RuntimePanelUtils.ScreenToPanel(
            radialDocument.rootVisualElement.panel, new Vector2(screenCentre.x, Screen.height - screenCentre.y));
        circleElement.style.left = panelCentre.x - ConstGameData.Hud.RADIAL_CIRCLE_DIAMETER_PIXELS * 0.5f;
        circleElement.style.top = panelCentre.y - ConstGameData.Hud.RADIAL_CIRCLE_DIAMETER_PIXELS * 0.5f;
        circleElement.style.display = DisplayStyle.Flex;

        activeHoldAction = holdAction;
        selectionVector = Vector2.zero;
        hoveredCommand = QuickCommandType.None;
        flashedCommand = QuickCommandType.None;
        flashEndTime = 0f;
        IsOpen = true;
        VirtualCursorUiRouter.isRadialOpen = true;
        IsOpenOnFoot = onFoot;

        if (onFoot) SetLookActionEnabled(false);
        RefreshHoverVisuals();
    }

    private void Close()
    {
        if (circleElement != null) circleElement.style.display = DisplayStyle.None;
        IsOpen = false;
        IsOpenOnFoot = false;
        VirtualCursorUiRouter.isRadialOpen = false;
        activeHoldAction = null;
        hoveredCommand = QuickCommandType.None;
        SetLookActionEnabled(true);
    }

    private Vector2 ReadCursorScreenPosition(Vector2 fallback)
    {
        if (!TryReadPlayerEntity(out Entity playerEntity, out EntityManager entityManager)) return fallback;
        if (!entityManager.HasComponent<CursorScreenPosition>(playerEntity)) return fallback;
        Unity.Mathematics.float2 cursor = entityManager.GetComponentData<CursorScreenPosition>(playerEntity).Value;
        return new Vector2(cursor.x, cursor.y);
    }

    // Never leaves Look disabled: only re-enables what this radial disabled.
    private void SetLookActionEnabled(bool lookEnabled)
    {
        if (lookEnabled)
        {
            // If the map changed while open, its own Enable() restores Look; enabling here would
            // leak Look input into the Menu/ControlUnits map.
            if (lookDisabledByRadial && lookAction != null && lookAction.actionMap != null && lookAction.actionMap.enabled)
                lookAction.Enable();
            lookDisabledByRadial = false;
            return;
        }
        if (lookAction == null && PlayerInput.all.Count > 0)
            lookAction = PlayerInput.all[0].actions.FindAction("Player/Look");
        if (lookAction == null) return;
        lookAction.Disable();
        lookDisabledByRadial = true;
    }

    private void AccumulateSelection()
    {
        if (Mouse.current != null) selectionVector += Mouse.current.delta.ReadValue();
        if (selectionVector.magnitude > ConstGameData.Hud.RADIAL_SELECTION_MAX_LENGTH_PIXELS)
            selectionVector = selectionVector.normalized * ConstGameData.Hud.RADIAL_SELECTION_MAX_LENGTH_PIXELS;

        Vector2 stick = Gamepad.current != null ? Gamepad.current.rightStick.ReadValue() : Vector2.zero;
        if (stick.magnitude > ConstGameData.Hud.RADIAL_STICK_DEADZONE) selectionVector = stick.normalized * ConstGameData.Hud.RADIAL_SELECTION_MAX_LENGTH_PIXELS;

        hoveredCommand = QuickCommandType.None;
        if (selectionVector.magnitude < ConstGameData.Hud.RADIAL_SELECTION_DEADZONE_PIXELS) return;
        int bestWedge = 0;
        float bestDot = float.MinValue;
        Vector2 direction = selectionVector.normalized;
        for (int wedgeIndex = 0; wedgeIndex < WedgeCommands.Length; wedgeIndex++)
        {
            float dot = Vector2.Dot(direction, WedgeDirection(wedgeIndex));
            if (dot <= bestDot) continue;
            bestDot = dot;
            bestWedge = wedgeIndex;
        }
        hoveredCommand = WedgeCommands[bestWedge];
    }

    private void RefreshHoverVisuals()
    {
        Color activeSquadColour = ActiveSquadColour();
        Color hoveredLabelColour = Color.Lerp(activeSquadColour, Color.white, HOVERED_LABEL_WHITE_MIX);
        Color hoveredWedgeBackground = new Color(activeSquadColour.r, activeSquadColour.g, activeSquadColour.b, HOVERED_WEDGE_BACKGROUND_ALPHA);
        targetLabel.text = CommandTargetText();
        targetLabel.style.color = hoveredLabelColour;
        for (int wedgeIndex = 0; wedgeIndex < wedgeLabels.Length; wedgeIndex++)
        {
            bool isFlashing = Time.unscaledTime < flashEndTime && WedgeCommands[wedgeIndex] == flashedCommand;
            bool isHovered = isFlashing || WedgeCommands[wedgeIndex] == hoveredCommand;
            wedgeLabels[wedgeIndex].style.color = isHovered ? hoveredLabelColour : CreamLabelColor;
            wedgeLabels[wedgeIndex].style.backgroundColor = isHovered ? hoveredWedgeBackground : new Color(0f, 0f, 0f, 0f);
        }
    }

    private static string CommandTargetText()
    {
        if (SquadCommandManager.Instance == null) return "";
        if (SquadCommandManager.Instance.CommandsPointedZombieOnly) return "This zombie";
        int activeSquadIndex = SquadCommandManager.Instance.ActiveSquadIndex;
        return activeSquadIndex == 0 ? "No squad" : "Squad " + activeSquadIndex;
    }

    // Neutral while the wheel commands one zombie without a squad (OS-D34).
    public static Color ActiveSquadColour()
    {
        bool commandsSquad = SquadCommandManager.Instance != null && !SquadCommandManager.Instance.CommandsPointedZombieOnly;
        int activeSquadIndex = commandsSquad ? SquadCommandManager.Instance.ActiveSquadIndex : 0;
        Unity.Mathematics.float4 squadColour = ConstGameData.Squads.GetSquadColour(activeSquadIndex);
        return new Color(squadColour.x, squadColour.y, squadColour.z, squadColour.w);
    }

    private void BuildElementsIfNeeded()
    {
        if (circleElement != null && circleElement.parent != null) return;

        circleElement = new VisualElement { name = "QuickCommandRadial", pickingMode = PickingMode.Ignore };
        circleElement.style.position = Position.Absolute;
        circleElement.style.width = ConstGameData.Hud.RADIAL_CIRCLE_DIAMETER_PIXELS;
        circleElement.style.height = ConstGameData.Hud.RADIAL_CIRCLE_DIAMETER_PIXELS;
        circleElement.style.backgroundColor = new Color(0.05f, 0.06f, 0.08f, 0.72f);
        circleElement.style.borderTopLeftRadius = ConstGameData.Hud.RADIAL_CIRCLE_DIAMETER_PIXELS * 0.5f;
        circleElement.style.borderTopRightRadius = ConstGameData.Hud.RADIAL_CIRCLE_DIAMETER_PIXELS * 0.5f;
        circleElement.style.borderBottomLeftRadius = ConstGameData.Hud.RADIAL_CIRCLE_DIAMETER_PIXELS * 0.5f;
        circleElement.style.borderBottomRightRadius = ConstGameData.Hud.RADIAL_CIRCLE_DIAMETER_PIXELS * 0.5f;
        circleElement.style.display = DisplayStyle.None;

        float halfCircle = ConstGameData.Hud.RADIAL_CIRCLE_DIAMETER_PIXELS * 0.5f;
        for (int wedgeIndex = 0; wedgeIndex < WedgeNames.Length; wedgeIndex++)
        {
            Label label = new Label(WedgeNames[wedgeIndex]) { pickingMode = PickingMode.Ignore };
            label.style.position = Position.Absolute;
            label.style.width = ConstGameData.Hud.RADIAL_LABEL_WIDTH_PIXELS;
            label.style.height = ConstGameData.Hud.RADIAL_LABEL_HEIGHT_PIXELS;
            label.style.unityTextAlign = TextAnchor.MiddleCenter;
            label.style.fontSize = 15;
            label.style.unityFontStyleAndWeight = FontStyle.Bold;
            label.style.borderTopLeftRadius = 6;
            label.style.borderTopRightRadius = 6;
            label.style.borderBottomLeftRadius = 6;
            label.style.borderBottomRightRadius = 6;
            label.style.left = halfCircle + WedgeDirection(wedgeIndex).x * ConstGameData.Hud.RADIAL_LABEL_OFFSET_PIXELS - ConstGameData.Hud.RADIAL_LABEL_WIDTH_PIXELS * 0.5f;
            label.style.top = halfCircle - WedgeDirection(wedgeIndex).y * ConstGameData.Hud.RADIAL_LABEL_OFFSET_PIXELS - ConstGameData.Hud.RADIAL_LABEL_HEIGHT_PIXELS * 0.5f;
            wedgeLabels[wedgeIndex] = label;
            circleElement.Add(label);
        }

        // Who the order goes to, in the middle of the wheel.
        targetLabel = new Label { pickingMode = PickingMode.Ignore };
        targetLabel.style.position = Position.Absolute;
        targetLabel.style.left = halfCircle - ConstGameData.Hud.RADIAL_LABEL_WIDTH_PIXELS * 0.5f;
        targetLabel.style.top = halfCircle - ConstGameData.Hud.RADIAL_LABEL_HEIGHT_PIXELS * 0.5f;
        targetLabel.style.width = ConstGameData.Hud.RADIAL_LABEL_WIDTH_PIXELS;
        targetLabel.style.height = ConstGameData.Hud.RADIAL_LABEL_HEIGHT_PIXELS;
        targetLabel.style.unityTextAlign = TextAnchor.MiddleCenter;
        targetLabel.style.fontSize = 13;
        circleElement.Add(targetLabel);
        radialDocument.rootVisualElement.Add(circleElement);
    }
}
