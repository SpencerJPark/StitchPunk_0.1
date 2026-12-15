using UnityEngine;
using UnityEngine.InputSystem;
using Unity.Entities;
using Unity.Mathematics;

// The game's own pointer: it replaces the OS cursor in every gameplay mode and sits exactly where the OS cursor would
// be, at the same speed. A gamepad stick (ControlUnits) steers it instead until the mouse moves again. Menus (Menu /
// MapUI maps) hand back the OS cursor, because a UI Toolkit panel can draw over this overlay canvas.
// It is tinted the active squad's colour (OS-D25).
public class UnitSelectionCursorUI : MonoBehaviour, IUpdateObserver
{
    // Above every other overlay canvas in the HUD.
    private const int CURSOR_CANVAS_SORTING_ORDER = 32000;

    [Header("References")]
    [SerializeField] private RectTransform cursorImageRectTransform;
    [SerializeField] private Canvas uiCanvas;

    [Header("Gamepad")]
    [Tooltip("Full stick tilt moves the cursor this many screen heights per second.")]
    [SerializeField] private float gamepadScreenHeightsPerSecond = 0.9f;

    public bool IsActive { get; private set; }

    // Screen-space position in pixels, bottom-left origin.
    public Vector2 ScreenPosition => cursorScreenPosition;

    private Vector2 cursorScreenPosition;
    private readonly System.Collections.Generic.List<Canvas> canvasesAbovePointer = new System.Collections.Generic.List<Canvas>();

    private EntityManager entityManager;
    private EntityQuery playerQuery;
    private Entity playerEntity;
    private bool hasPlayer;

    private CanvasRenderer cursorImageCanvasRenderer;
    private int lastTintedSquadIndex = -1;

    private void Awake()
    {
        if (cursorImageRectTransform == null)
            Debug.LogError("UnitSelectionCursorUI: cursorImageRectTransform is not assigned.");

        if (uiCanvas == null)
            uiCanvas = GetComponentInParent<Canvas>();

        if (uiCanvas.renderMode != RenderMode.ScreenSpaceOverlay)
            Debug.LogWarning("UnitSelectionCursorUI: For HUD-style cursor, Canvas should be Screen Space - Overlay.");

        if (cursorImageRectTransform != null)
        {
            Canvas cursorCanvas = cursorImageRectTransform.GetComponent<Canvas>();
            if (cursorCanvas == null) cursorCanvas = cursorImageRectTransform.gameObject.AddComponent<Canvas>();
            cursorCanvas.overrideSorting = true;
            cursorCanvas.sortingOrder = CURSOR_CANVAS_SORTING_ORDER;
            cursorImageCanvasRenderer = cursorImageRectTransform.GetComponent<CanvasRenderer>();
        }

        entityManager = World.DefaultGameObjectInjectionWorld.EntityManager;
        playerQuery = entityManager.CreateEntityQuery(
            ComponentType.ReadOnly<Player>(),
            ComponentType.ReadOnly<PlayerActionMap>());

        SetVisible(false);
        Cursor.visible = true;
        hasPlayer = false;
    }

    private void OnEnable()  => UpdateManager.RegisterObserver(this);

    private void OnDisable()
    {
        UpdateManager.UnregisterObserver(this);
        Cursor.visible = true;
    }

    public void ObservedUpdate()
    {
        if (!EnsurePlayerEntity())
        {
            if (IsActive) Deactivate();
            return;
        }

        ActionMaps activeActionMap = entityManager.GetComponentData<PlayerActionMap>(playerEntity).activeActionMap;
        bool shouldBeActive = activeActionMap == ActionMaps.Player
            || activeActionMap == ActionMaps.Vehicle
            || activeActionMap == ActionMaps.ControlUnits;

        if (shouldBeActive && !IsActive)
            Activate();
        else if (!shouldBeActive && IsActive)
            Deactivate();

        if (!IsActive) return;

        // Re-asserted every frame: closing a menu or the game-over screen turns the OS cursor back on.
        // Never hide the OS cursor unless the game pointer can really draw (a scene saved with its HUD canvas off).
        Cursor.visible = !GamePointerCanDraw();
        UpdatePosition(activeActionMap);
        ApplyPositionToUI();
    }

    // After every Update and observer, so a squad switch made this frame tints the cursor the same frame.
    private void LateUpdate()
    {
        if (!IsActive || !hasPlayer || !entityManager.Exists(playerEntity)
            || !entityManager.HasComponent<PlayerMinionGroupsData>(playerEntity)) return;

        int squadIndex = entityManager.GetComponentData<PlayerMinionGroupsData>(playerEntity).assignmentGroupIndex;
        if (squadIndex == lastTintedSquadIndex) return;

        ApplyActiveSquadCursorLook(squadIndex);
        lastTintedSquadIndex = squadIndex;
    }

    private void ApplyActiveSquadCursorLook(int squadIndex)
    {
        // A per-squad cursor shape (sprite per squad, for colour-blind players, OS-D25) would be swapped here too; colour only for now.
        if (cursorImageCanvasRenderer == null) return;

        float4 squadColour = ConstGameData.Squads.GetSquadColour(squadIndex);
        cursorImageCanvasRenderer.SetColor(new Color(squadColour.x, squadColour.y, squadColour.z, squadColour.w));
    }

    private bool EnsurePlayerEntity()
    {
        if (hasPlayer)
        {
            // Loading a save replaces the player entity; re-resolve when the cached handle died.
            if (entityManager.Exists(playerEntity) && entityManager.HasComponent<Player>(playerEntity)) return true;
            hasPlayer = false;
        }

        if (playerQuery.IsEmpty) return false;

        playerEntity = playerQuery.GetSingletonEntity();
        hasPlayer = true;
        return true;
    }

    private void Activate()
    {
        IsActive = true;
        lastTintedSquadIndex = -1;
        SetVisible(true);
        cursorScreenPosition = Mouse.current != null
            ? Mouse.current.position.ReadValue()
            : new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
        Cursor.visible = !GamePointerCanDraw();
    }

    private bool GamePointerCanDraw()
    {
        if (cursorImageRectTransform == null || !cursorImageRectTransform.gameObject.activeInHierarchy) return false;

        // A nested canvas draws nothing while any canvas above it is disabled.
        cursorImageRectTransform.GetComponentsInParent(true, canvasesAbovePointer);
        foreach (Canvas canvas in canvasesAbovePointer)
            if (!canvas.enabled) return false;
        return true;
    }

    public void Deactivate()
    {
        IsActive = false;
        SetVisible(false);
        Cursor.visible = true;
    }

    private void SetVisible(bool visible)
    {
        if (cursorImageRectTransform != null)
            cursorImageRectTransform.gameObject.SetActive(visible);
    }

    private void UpdatePosition(ActionMaps activeActionMap)
    {
        // The mouse always wins the frame it moves, so the pointer never drifts from where the OS would put it.
        bool mouseMovedThisFrame = Mouse.current != null && Mouse.current.delta.ReadValue().sqrMagnitude > 0f;
        if (mouseMovedThisFrame)
        {
            cursorScreenPosition = Mouse.current.position.ReadValue();
            return;
        }

        // CursorMovement carries the stick only in ControlUnits; its mouse binding is a delta and is ignored here.
        bool stickSteers = activeActionMap == ActionMaps.ControlUnits
            && entityManager.IsComponentEnabled<CursorPlayerInput>(playerEntity)
            && Gamepad.current != null
            && Gamepad.current.rightStick.ReadValue().sqrMagnitude > 0f;
        if (!stickSteers) return;

        float2 stickInput = entityManager.GetComponentData<CursorPlayerInput>(playerEntity).cursorInput;
        float pixelsPerSecond = gamepadScreenHeightsPerSecond * Screen.height;
        cursorScreenPosition += new Vector2(stickInput.x, stickInput.y) * pixelsPerSecond * Time.unscaledDeltaTime;
        cursorScreenPosition.x = Mathf.Clamp(cursorScreenPosition.x, 0f, Screen.width);
        cursorScreenPosition.y = Mathf.Clamp(cursorScreenPosition.y, 0f, Screen.height);
    }

    private void ApplyPositionToUI()
    {
        if (hasPlayer)
            entityManager.SetComponentData(playerEntity, new CursorScreenPosition
            {
                Value = new float2(cursorScreenPosition.x, cursorScreenPosition.y)
            });

        // On a Screen Space - Overlay canvas a world position is a screen pixel, whatever the parent rects' anchors.
        if (cursorImageRectTransform != null)
            cursorImageRectTransform.position = new Vector3(cursorScreenPosition.x, cursorScreenPosition.y, 0f);
    }
}
