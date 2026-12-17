using UnityEngine;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;

public class PlayerInputManager : MonoBehaviour, IUpdateObserver
{
    public static PlayerInputManager Instance { get; private set; }

    #region Fields
    [SerializeField] private PlayerInput playerInput;
    [Tooltip("Off = E toggles Control Units anywhere (debug). On = mount a workstation to command units (CampLoop_System.md CL-A4); E leaves the seat once it has been released after mounting.")]
    [SerializeField] private bool requireWorkstationForUnitControl = true;

    private EntityManager entityManager;
    private EntityQuery playerQuery;
    private Entity playerEntity;
    private bool playerEntityResolved;

    private ActionMaps targetActionMap;
    private bool hasPendingMapSwitch;

    private bool lastKnownMountedState;
    private InputAction deployWorkstationAction;

    // E mounts the seat (Player/Interact) and leaves it (ControlUnits/SwitchControls): ignore E until it has been released once after mounting.
    private bool seatLeaveKeyArmed;
    private InputAction seatLeaveAction;
    private InputAction seatBuildAction;
    private InputAction buildBarAction;
    // Lever-booth raise bar: hold Space; Shift = multi-raise modifier; Ctrl lets the wheel zoom instead of notching.
    private InputAction raiseBarAction;
    private InputAction raiseBarMultiRaiseModifierAction;
    private InputAction raiseBarZoomOverrideModifierAction;

    // The Vehicle map's actions are polled, like DeployWorkstation, so driving needs no scene event wiring.
    private bool lastKnownDrivingState;
    private InputAction vehicleSteerAction;
    private InputAction exitVehicleAction;

    // Build map actions are polled the same way: PlayerBuildMode (ECS) decides when it is open, this follows.
    private bool lastKnownBuildModeState;
    private InputAction buildPlaceAction;
    private InputAction buildRotateAction;
    private InputAction buildCycleAction;
    private InputAction buildExitAction;
    private InputAction buildKeepPlacingAction;
    private InputAction buildDropGhostAction;
    private InputAction buildTakeDownAction;

    // Trade letter open (Player map) and close (UI map) are polled by TradeLetterUI / TradeOrdersHudUI as rebindable actions.
    private InputAction openLetterAction;
    private InputAction closeLetterAction;

    private bool menuOpen;
    private bool titleScreenOwnsInput;
    private ActionMaps mapBeforeMenu;

    // A panel that needs the real pointer (the trade letter) borrows the pause menu's mode: UI map, free cursor, world frozen.
    // Esc stays the pause-menu toggle: the menu opens over the panel and closing it returns to the panel.
    private bool modalUiOpen;
    private ActionMaps mapBeforeModalUi;
    private float timeScaleBeforeModalUi = 1f;
    private bool cursorVisibleBeforeModalUi;
    private CursorLockMode cursorLockBeforeModalUi;

    // The coat borrows the modal pair's map and cursor hand-over but never writes Time.timeScale; CoatMenuController owns it.
    private bool coatMenuOpen;
    private ActionMaps mapBeforeCoatMenu;
    private bool cursorVisibleBeforeCoatMenu;
    private CursorLockMode cursorLockBeforeCoatMenu;
    private InputAction openCoatOnFootAction;
    private InputAction openCoatInControlUnitsAction;
    private InputAction closeCoatAction;

    // Polled (like DeployWorkstation) so opening the menu needs no PlayerInput event wiring in the scene.
    private InputAction[] toggleMenuActions;

    // Combat and command-layer actions are polled too (PlayerCombat_System.md §3.6): they have no scene event wiring.
    private InputAction attackAction;
    private InputAction fireAction;
    private InputAction scopeAction;
    private InputAction parryAction;
    private InputAction reloadAction;
    private InputAction bandageAction;
    private InputAction interactAction;
    private InputAction sneakAction;
    private InputAction commandLayerAction;
    private InputAction orderAttackAction;
    private InputAction orderRegroupAction;
    private InputAction orderHoldAction;
    private InputAction squadPreviousAction;
    private InputAction squadNextAction;
    private InputAction[] squadPickActions;

    private bool attackHoldActive;
    private float attackHeldSeconds;
    private bool fireHoldActive;
    private float fireHeldSeconds;
    private bool bandageHoldActive;
    private float bandageHeldSeconds;
    private bool interactHoldActive;
    private float interactHeldSeconds;
    private bool commandLayerWasHeld;

    private const string PLAYER_ACTION_MAP_NAME = "Player";
    private const string CONTROL_UNITS_ACTION_MAP_NAME = "ControlUnits";
    private const string UI_ACTION_MAP_NAME = "UI";
    private const string VEHICLE_ACTION_MAP_NAME = "Vehicle";
    private const string BUILD_ACTION_MAP_NAME = "Build";
    #endregion

    #region Initialization
    private void Awake()
    {
        Instance = this;

        if (playerInput == null)
            playerInput = GetComponent<PlayerInput>();

        if (playerInput == null)
            Debug.LogError("PlayerInputManager: No PlayerInput component found on this GameObject.");

        InputRebinding.Register(playerInput.actions);
        deployWorkstationAction = playerInput.actions.FindAction("DeployWorkstation");
        toggleMenuActions = new InputAction[]
        {
            playerInput.actions.FindAction(PLAYER_ACTION_MAP_NAME + "/ToggleMenu"),
            playerInput.actions.FindAction(CONTROL_UNITS_ACTION_MAP_NAME + "/ToggleMenu"),
            playerInput.actions.FindAction(VEHICLE_ACTION_MAP_NAME + "/ToggleMenu"),
            playerInput.actions.FindAction(UI_ACTION_MAP_NAME + "/Cancel"),
        };
        ConfigureUiInputModule();
        vehicleSteerAction = playerInput.actions.FindAction(VEHICLE_ACTION_MAP_NAME + "/Steer");
        exitVehicleAction = playerInput.actions.FindAction(VEHICLE_ACTION_MAP_NAME + "/ExitVehicle");
        buildPlaceAction = playerInput.actions.FindAction(BUILD_ACTION_MAP_NAME + "/Place");
        buildRotateAction = playerInput.actions.FindAction(BUILD_ACTION_MAP_NAME + "/Rotate");
        buildCycleAction = playerInput.actions.FindAction(BUILD_ACTION_MAP_NAME + "/Cycle");
        buildExitAction = playerInput.actions.FindAction(BUILD_ACTION_MAP_NAME + "/Exit");
        buildKeepPlacingAction = playerInput.actions.FindAction(BUILD_ACTION_MAP_NAME + "/KeepPlacingModifier");
        buildDropGhostAction = playerInput.actions.FindAction(BUILD_ACTION_MAP_NAME + "/DropGhost");
        buildTakeDownAction = playerInput.actions.FindAction(BUILD_ACTION_MAP_NAME + "/TakeDown");
        buildBarAction = playerInput.actions.FindAction(BUILD_ACTION_MAP_NAME + "/BuildBar");
        seatLeaveAction = playerInput.actions.FindAction(CONTROL_UNITS_ACTION_MAP_NAME + "/SwitchControls");
        seatBuildAction = playerInput.actions.FindAction(CONTROL_UNITS_ACTION_MAP_NAME + "/Build");
        raiseBarAction = playerInput.actions.FindAction(CONTROL_UNITS_ACTION_MAP_NAME + "/RaiseBar");
        raiseBarMultiRaiseModifierAction = playerInput.actions.FindAction(CONTROL_UNITS_ACTION_MAP_NAME + "/HoldModifier");
        raiseBarZoomOverrideModifierAction = playerInput.actions.FindAction(CONTROL_UNITS_ACTION_MAP_NAME + "/AssignSquadModifier");
        openLetterAction = playerInput.actions.FindAction(PLAYER_ACTION_MAP_NAME + "/OpenLetter");
        closeLetterAction = playerInput.actions.FindAction(UI_ACTION_MAP_NAME + "/CloseLetter");
        openCoatOnFootAction = playerInput.actions.FindAction(PLAYER_ACTION_MAP_NAME + "/OpenCoat");
        openCoatInControlUnitsAction = playerInput.actions.FindAction(CONTROL_UNITS_ACTION_MAP_NAME + "/OpenCoat");
        closeCoatAction = playerInput.actions.FindAction(UI_ACTION_MAP_NAME + "/CloseCoat");
        CachePlayerCombatActions();
        playerInput.actions.Disable();
        playerInput.SwitchCurrentActionMap(PLAYER_ACTION_MAP_NAME);

        entityManager = World.DefaultGameObjectInjectionWorld.EntityManager;
        playerQuery = entityManager.CreateEntityQuery(ComponentType.ReadOnly<Player>());

        hasPendingMapSwitch = false;
        playerEntityResolved = false;
        menuOpen = false;
    }

    private void CachePlayerCombatActions()
    {
        attackAction = FindPlayerMapAction("Attack");
        fireAction = FindPlayerMapAction("Fire");
        scopeAction = FindPlayerMapAction("Scope");
        parryAction = FindPlayerMapAction("Parry");
        reloadAction = FindPlayerMapAction("Reload");
        bandageAction = FindPlayerMapAction("Bandage");
        interactAction = FindPlayerMapAction("Interact");
        sneakAction = FindPlayerMapAction("Sneak");
        commandLayerAction = FindPlayerMapAction("CommandLayer");
        orderAttackAction = FindPlayerMapAction("OrderAttack");
        orderRegroupAction = FindPlayerMapAction("OrderRegroup");
        orderHoldAction = FindPlayerMapAction("OrderHold");
        squadPreviousAction = FindPlayerMapAction("SquadPrevious");
        squadNextAction = FindPlayerMapAction("SquadNext");
        squadPickActions = new InputAction[]
        {
            FindPlayerMapAction("SquadPick1"),
            FindPlayerMapAction("SquadPick2"),
            FindPlayerMapAction("SquadPick3"),
            FindPlayerMapAction("SquadPick4"),
        };
    }

    private InputAction FindPlayerMapAction(string actionName)
        => playerInput.actions.FindAction(PLAYER_ACTION_MAP_NAME + "/" + actionName);

    private void OnEnable()  => UpdateManager.RegisterObserver(this);
    private void OnDisable() => UpdateManager.UnregisterObserver(this);

    private void OnDestroy()
    {
        if (Instance == this)
            Instance = null;

        // Never leave the game frozen if this is torn down while a modal panel is up.
        if (modalUiOpen)
            Time.timeScale = timeScaleBeforeModalUi;
    }
    #endregion

    // An EventSystem without an input module turns UI Toolkit's fallback input off; this module is fed by the UI map so UI input flows only while it is current.
    private void ConfigureUiInputModule()
    {
        EventSystem eventSystem = FindFirstObjectByType<EventSystem>();
        if (eventSystem == null) return;

        InputSystemUIInputModule uiModule = eventSystem.GetComponent<InputSystemUIInputModule>();
        if (uiModule == null)
            uiModule = eventSystem.gameObject.AddComponent<InputSystemUIInputModule>();

        uiModule.actionsAsset = playerInput.actions;
        uiModule.point = UiActionReference("Point");
        uiModule.leftClick = UiActionReference("Click");
        uiModule.rightClick = UiActionReference("RightClick");
        uiModule.middleClick = UiActionReference("MiddleClick");
        uiModule.scrollWheel = UiActionReference("ScrollWheel");
        uiModule.move = UiActionReference("Navigate");
        uiModule.submit = UiActionReference("Submit");
        uiModule.cancel = UiActionReference("Cancel");
        uiModule.trackedDevicePosition = UiActionReference("TrackedDevicePosition");
        uiModule.trackedDeviceOrientation = UiActionReference("TrackedDeviceOrientation");
    }

    private InputActionReference UiActionReference(string actionName)
    {
        InputAction action = playerInput.actions.FindAction(UI_ACTION_MAP_NAME + "/" + actionName);
        return action != null ? InputActionReference.Create(action) : null;
    }

    private bool TryResolvePlayerEntity()
    {
        // Loading a save replaces the player entity; re-resolve when the cached handle died.
        if (playerEntityResolved && entityManager.Exists(playerEntity) && entityManager.HasComponent<Player>(playerEntity)) return true;
        playerEntityResolved = false;
        if (playerQuery.IsEmpty) return false;
        playerEntity = playerQuery.GetSingletonEntity();
        playerEntityResolved = true;
        return true;
    }

    public void ObservedUpdate()
    {
        if (hasPendingMapSwitch && TryResolvePlayerEntity())
        {
            ApplyActionMapSwitch(targetActionMap);
            hasPendingMapSwitch = false;
        }

        if (TryResolvePlayerEntity())
        {
            WatchWorkstationMount();
            WatchCaravanDriving();
            WatchBuildMode();
            PollDeployWorkstationKey();
            PollVehicleControls();
            UpdateSeatLeaveKeyArmed();
            PollBuildControls();
            PollSeatBuildKey();
            PollCombatAndCommandLayer();
        }

        PollRaiseBarHold();
        UpdatePlayerAimPoint();
        PollToggleMenuKeys();
    }

    private void PollToggleMenuKeys()
    {
        for (int actionIndex = 0; actionIndex < toggleMenuActions.Length; actionIndex++)
        {
            InputAction toggleAction = toggleMenuActions[actionIndex];
            if (toggleAction != null && toggleAction.WasPressedThisFrame())
            {
                ToggleMenu();
                return;
            }
        }
    }

    private void WatchWorkstationMount()
    {
        if (!requireWorkstationForUnitControl) return;
        if (!entityManager.HasComponent<WorkstationMounted>(playerEntity)) return;

        bool mounted = entityManager.IsComponentEnabled<WorkstationMounted>(playerEntity);
        if (mounted == lastKnownMountedState) return;
        lastKnownMountedState = mounted;
        if (mounted) seatLeaveKeyArmed = false;

        RouteActionMapChange(mounted ? ActionMaps.ControlUnits : MapForWhatThePlayerIsDoing());
    }

    // Mirrors WatchWorkstationMount: ECS decides when the player is driving (board, park, wreck), this follows.
    private void WatchCaravanDriving()
    {
        if (!entityManager.HasComponent<DrivingCaravan>(playerEntity)) return;

        bool driving = entityManager.IsComponentEnabled<DrivingCaravan>(playerEntity);
        if (driving == lastKnownDrivingState) return;
        lastKnownDrivingState = driving;

        RouteActionMapChange(driving ? ActionMaps.Vehicle : MapForWhatThePlayerIsDoing());
    }

    // Mirrors WatchCaravanDriving: ECS opens and closes camp build mode, this follows.
    private void WatchBuildMode()
    {
        if (!entityManager.HasComponent<PlayerBuildMode>(playerEntity)) return;

        bool buildOpen = entityManager.IsComponentEnabled<PlayerBuildMode>(playerEntity);
        if (buildOpen == lastKnownBuildModeState) return;
        lastKnownBuildModeState = buildOpen;

        // Build mode opened from the seat leaves the player mounted, so closing it returns to the seat.
        RouteActionMapChange(buildOpen ? ActionMaps.Build : MapForWhatThePlayerIsDoing());
    }

    // A load can end one state and start another in the same frame, so leaving a state must not assume the player is on foot.
    private ActionMaps MapForWhatThePlayerIsDoing()
    {
        if (IsPlayerStateOn<PlayerBuildMode>()) return ActionMaps.Build;
        if (IsPlayerStateOn<DrivingCaravan>()) return ActionMaps.Vehicle;
        return requireWorkstationForUnitControl && IsPlayerStateOn<WorkstationMounted>() ? ActionMaps.ControlUnits : ActionMaps.Player;
    }

    private bool IsPlayerStateOn<TState>() where TState : unmanaged, IComponentData, IEnableableComponent
    {
        return entityManager.HasComponent<TState>(playerEntity) && entityManager.IsComponentEnabled<TState>(playerEntity);
    }

    private void RouteActionMapChange(ActionMaps newMap)
    {
        if (modalUiOpen)
            mapBeforeModalUi = newMap;
        else if (menuOpen)
            mapBeforeMenu = newMap;
        else
            ApplyActionMapSwitch(newMap);
    }

    private void PollVehicleControls()
    {
        if (!entityManager.HasComponent<CaravanDriveInput>(playerEntity)) return;
        if (entityManager.GetComponentData<PlayerActionMap>(playerEntity).activeActionMap != ActionMaps.Vehicle) return;

        Vector2 steer = vehicleSteerAction != null ? vehicleSteerAction.ReadValue<Vector2>() : Vector2.zero;
        entityManager.SetComponentData(playerEntity, new CaravanDriveInput { steer = new float2(steer.x, steer.y) });

        if (exitVehicleAction != null && exitVehicleAction.WasPressedThisFrame()
            && entityManager.HasComponent<OnExitVehicleInput>(playerEntity))
            entityManager.SetComponentEnabled<OnExitVehicleInput>(playerEntity, true);
    }

    private void PollBuildControls()
    {
        BuildBarInputState.SetKeyHeld(false);
        if (!entityManager.HasComponent<BuildCursorInput>(playerEntity) || !entityManager.HasComponent<CursorScreenPosition>(playerEntity)) return;
        if (entityManager.GetComponentData<PlayerActionMap>(playerEntity).activeActionMap != ActionMaps.Build) return;

        BuildBarInputState.SetKeyHeld(buildBarAction != null && buildBarAction.IsPressed());
        // The drawn pencil's own position, so the ghost always sits under its tip.
        float2 pencilTipPosition = entityManager.GetComponentData<CursorScreenPosition>(playerEntity).Value;
        Vector2 buildPointerPosition = new Vector2(pencilTipPosition.x, pencilTipPosition.y);
        bool pointerIsOverUi = VirtualCursorUiRouter.IsScreenPositionOverUi(buildPointerPosition);

        if (Camera.main != null)
        {
            Ray cursorRay = Camera.main.ScreenPointToRay(new Vector3(buildPointerPosition.x, buildPointerPosition.y, 0f));
            entityManager.SetComponentData(playerEntity, new BuildCursorInput
            {
                rayOrigin = cursorRay.origin,
                rayDirection = cursorRay.direction,
                takeDownHeld = buildTakeDownAction != null && buildTakeDownAction.IsPressed(),
                hasRay = !pointerIsOverUi
            });
        }

        if (pointerIsOverUi)
        {
            if (buildPlaceAction != null && buildPlaceAction.WasPressedThisFrame())
                VirtualCursorUiRouter.TryClickAtScreenPosition(buildPointerPosition);
        }
        else if (buildPlaceAction != null && buildPlaceAction.WasPressedThisFrame()
            && entityManager.HasComponent<OnBuildPlaceInput>(playerEntity))
        {
            bool keepPlacing = buildKeepPlacingAction != null && buildKeepPlacingAction.IsPressed();
            entityManager.SetComponentData(playerEntity, new OnBuildPlaceInput { keepPlacing = keepPlacing });
            entityManager.SetComponentEnabled<OnBuildPlaceInput>(playerEntity, true);
        }

        if (buildRotateAction != null && buildRotateAction.WasPressedThisFrame()
            && entityManager.HasComponent<OnBuildRotateInput>(playerEntity))
            entityManager.SetComponentEnabled<OnBuildRotateInput>(playerEntity, true);

        // DropGhost closes build mode like Exit until the Phase 2 bar exists.
        bool exitPressed = buildExitAction != null && buildExitAction.WasPressedThisFrame();
        bool dropGhostPressed = buildDropGhostAction != null && buildDropGhostAction.WasPressedThisFrame();
        if ((exitPressed || dropGhostPressed) && entityManager.HasComponent<OnBuildExitInput>(playerEntity))
            entityManager.SetComponentEnabled<OnBuildExitInput>(playerEntity, true);

        if (buildCycleAction != null && entityManager.HasComponent<OnBuildCycleInput>(playerEntity))
        {
            float scroll = buildCycleAction.ReadValue<float>();
            if (scroll != 0f && (buildCycleAction.WasPerformedThisFrame() || math.abs(scroll) > 0.01f))
            {
                entityManager.SetComponentData(playerEntity, new OnBuildCycleInput { direction = scroll > 0f ? -1 : 1 });
                entityManager.SetComponentEnabled<OnBuildCycleInput>(playerEntity, true);
            }
        }
    }

    // B from the seat asks for build mode; BuildModeControlSystem decides whether it opens (and toasts if not).
    private void PollSeatBuildKey()
    {
        if (seatBuildAction == null || !seatBuildAction.WasPerformedThisFrame()) return;
        if (!entityManager.HasComponent<PlayerActionMap>(playerEntity)) return;
        if (entityManager.GetComponentData<PlayerActionMap>(playerEntity).activeActionMap != ActionMaps.ControlUnits) return;
        if (!entityManager.HasComponent<OnBuildModeEntryRequest>(playerEntity)) return;

        entityManager.SetComponentEnabled<OnBuildModeEntryRequest>(playerEntity, true);
    }

    // Publishes the raise-bar hold state each frame; reads lowered whenever the player is not seated in a lever booth.
    private void PollRaiseBarHold()
    {
        bool held = false;
        bool multiRaise = false;
        if (raiseBarAction != null && raiseBarAction.IsPressed()
            && lastKnownMountedState && !menuOpen && !modalUiOpen && !coatMenuOpen
            && TryResolvePlayerEntity()
            && entityManager.HasComponent<PlayerActionMap>(playerEntity)
            && entityManager.GetComponentData<PlayerActionMap>(playerEntity).activeActionMap == ActionMaps.ControlUnits)
        {
            held = true;
            multiRaise = raiseBarMultiRaiseModifierAction != null && raiseBarMultiRaiseModifierAction.IsPressed();
        }

        RaiseBarInputState.SetHeld(held, multiRaise);
    }

    private void UpdateSeatLeaveKeyArmed()
    {
        if (!lastKnownMountedState) return;
        seatLeaveKeyArmed = PlayerSeatRules.IsLeaveKeyArmed(seatLeaveKeyArmed, IsSeatLeaveKeyPhysicallyHeld());
    }

    // Reads the device controls: an action enabled while its key is already down does not report that key as pressed.
    private bool IsSeatLeaveKeyPhysicallyHeld()
    {
        if (seatLeaveAction == null) return false;
        foreach (InputControl boundControl in seatLeaveAction.controls)
            if (boundControl.IsPressed()) return true;
        return false;
    }

    // Polled because the scene's PlayerInput uses Unity Events and a new action would need scene wiring.
    // WasPerformedThisFrame, not WasPressed: Pressed ignores interactions, so a Select tap (Coat) would also deploy.
    private void PollDeployWorkstationKey()
    {
        if (deployWorkstationAction == null || !deployWorkstationAction.WasPerformedThisFrame()) return;
        if (!entityManager.HasComponent<PlayerActionMap>(playerEntity)) return;
        if (entityManager.GetComponentData<PlayerActionMap>(playerEntity).activeActionMap != ActionMaps.Player) return;
        if (!entityManager.HasComponent<OnDeployWorkstationInput>(playerEntity)) return;

        entityManager.SetComponentEnabled<OnDeployWorkstationInput>(playerEntity, true);
    }

    // PlayerAimSystem decides the aim mode (gun / held rock); this only reports where the mouse cursor meets the ground.
    private void UpdatePlayerAimPoint()
    {
        if (!TryResolvePlayerEntity()) return;
        if (!entityManager.HasComponent<PlayerAimPoint>(playerEntity)) return;

        bool cursorAimAvailable = IsPlayerMapActive()
            && playerInput != null
            && playerInput.currentControlScheme == "Keyboard&Mouse"
            && MouseWorldPosition.Instance != null;

        PlayerAimPoint aimPoint = entityManager.GetComponentData<PlayerAimPoint>(playerEntity);
        aimPoint.hasCursorPoint = cursorAimAvailable;
        if (cursorAimAvailable)
        {
            Vector3 mouseGroundPoint = MouseWorldPosition.Instance.GetPosition();
            aimPoint.worldPoint = new float3(mouseGroundPoint.x, mouseGroundPoint.y, mouseGroundPoint.z);
        }
        entityManager.SetComponentData(playerEntity, aimPoint);
    }

    private bool IsPlayerMapActive()
    {
        return entityManager.HasComponent<PlayerActionMap>(playerEntity)
            && entityManager.GetComponentData<PlayerActionMap>(playerEntity).activeActionMap == ActionMaps.Player;
    }

    #region Combat and Command Layer Polling

    private bool IsCommandLayerHeld()
    {
        return commandLayerAction != null && commandLayerAction.IsPressed()
            && TryResolvePlayerEntity() && IsPlayerMapActive();
    }

    private void PollCombatAndCommandLayer()
    {
        ExpireLastFrameCombatPresses();

        // ApplyActionMapSwitch already cleared every combat input when the Player map was left.
        if (!IsPlayerMapActive()) return;

        bool commandLayerHeld = IsCommandLayerHeld();
        if (commandLayerHeld && !commandLayerWasHeld)
            CancelHeldCombatInputsWithoutRelease();
        commandLayerWasHeld = commandLayerHeld;
        SetPlayerComponentEnabledIfPresent<CommandLayerPlayerInput>(commandLayerHeld);

        if (commandLayerHeld)
        {
            PollOrderActions(allowGamepadPresses: true);
            PollSquadSelectActions();
            return;
        }

        // Outside the layer the gamepad face buttons are sword / interact / parry, so only keyboard Z/X/C give orders.
        PollOrderActions(allowGamepadPresses: false);
        PollAttackHold();
        PollFire();
        SetPlayerComponentEnabledIfPresent<ScopePlayerInput>(scopeAction != null && scopeAction.IsPressed());
        if (parryAction != null && parryAction.WasPressedThisFrame())
            SetPlayerComponentEnabledIfPresent<OnParryPlayerInput>(true);
        if (reloadAction != null && reloadAction.WasPressedThisFrame())
            SetPlayerComponentEnabledIfPresent<OnReloadPlayerInput>(true);
        PollBandageHold();
        PollInteractHold();
    }

    // Returns true on the release frame; a hold only starts on a press seen here, so a button still down when the layer closes stays inert.
    private static bool AdvanceHoldTimer(InputAction action, ref bool holdActive, ref float heldSeconds)
    {
        if (action == null) return false;

        if (action.WasPressedThisFrame())
        {
            holdActive = true;
            heldSeconds = 0f;
        }
        else if (holdActive && action.IsPressed())
            heldSeconds += Time.deltaTime;

        if (!holdActive || action.IsPressed()) return false;
        holdActive = false;
        return true;
    }

    private void PollAttackHold()
    {
        bool released = AdvanceHoldTimer(attackAction, ref attackHoldActive, ref attackHeldSeconds);
        if (attackHoldActive)
            RaisePlayerComponentIfPresent(new AttackHeldPlayerInput { heldSeconds = attackHeldSeconds });
        else if (released)
        {
            SetPlayerComponentEnabledIfPresent<AttackHeldPlayerInput>(false);
            RaisePlayerComponentIfPresent(new OnAttackReleasedPlayerInput { heldSeconds = attackHeldSeconds });
        }
    }

    private void PollFire()
    {
        if (fireAction != null && fireAction.WasPressedThisFrame())
            SetPlayerComponentEnabledIfPresent<OnFirePressedPlayerInput>(true);

        bool released = AdvanceHoldTimer(fireAction, ref fireHoldActive, ref fireHeldSeconds);
        if (fireHoldActive)
            RaisePlayerComponentIfPresent(new FireHeldPlayerInput { heldSeconds = fireHeldSeconds });
        else if (released)
        {
            SetPlayerComponentEnabledIfPresent<FireHeldPlayerInput>(false);
            RaisePlayerComponentIfPresent(new OnFireReleasedPlayerInput { heldSeconds = fireHeldSeconds });
        }
    }

    // Phase, not IsPressed: IsPressed ignores interactions, so a D-pad-down tap (an item slot) would start a bandage.
    // Both the gamepad Hold(0.3) and the plain H binding stay Performed until release; gamepad heldSeconds counts from the 0.3 s mark.
    private void PollBandageHold()
    {
        bool bandageHeld = bandageAction != null && bandageAction.phase == InputActionPhase.Performed;
        if (bandageHeld)
        {
            bandageHeldSeconds = bandageHoldActive ? bandageHeldSeconds + Time.deltaTime : 0f;
            bandageHoldActive = true;
            RaisePlayerComponentIfPresent(new BandageHeldPlayerInput { heldSeconds = bandageHeldSeconds });
        }
        else if (bandageHoldActive)
        {
            bandageHoldActive = false;
            bandageHeldSeconds = 0f;
            SetPlayerComponentEnabledIfPresent<BandageHeldPlayerInput>(false);
        }
    }

    // Phase, not IsPressed: keyboard E has no interaction so it stays Performed while held; gamepad Y is Tap, which only
    // reaches Performed on release (back to Waiting the same event), so a Y tap never raises the hold.
    private void PollInteractHold()
    {
        bool interactHeld = interactAction != null && interactAction.phase == InputActionPhase.Performed;
        if (interactHeld)
        {
            interactHeldSeconds = interactHoldActive ? interactHeldSeconds + Time.deltaTime : 0f;
            interactHoldActive = true;
            RaisePlayerComponentIfPresent(new InteractHeldPlayerInput
            {
                heldSeconds = interactHeldSeconds,
                putAwayHeld = sneakAction != null && sneakAction.IsPressed(),
            });
        }
        else if (interactHoldActive)
        {
            interactHoldActive = false;
            interactHeldSeconds = 0f;
            SetPlayerComponentEnabledIfPresent<InteractHeldPlayerInput>(false);
        }
    }

    private void PollOrderActions(bool allowGamepadPresses)
    {
        RaiseOrderIfPressed(orderAttackAction, QuickCommandType.AttackTarget, allowGamepadPresses);
        RaiseOrderIfPressed(orderRegroupAction, QuickCommandType.Follow, allowGamepadPresses);
        RaiseOrderIfPressed(orderHoldAction, QuickCommandType.Hold, allowGamepadPresses);
    }

    private void RaiseOrderIfPressed(InputAction orderAction, QuickCommandType command, bool allowGamepadPresses)
    {
        if (orderAction == null || !orderAction.WasPressedThisFrame()) return;
        if (!allowGamepadPresses && orderAction.activeControl?.device is Gamepad) return;
        RaisePlayerComponentIfPresent(new OnOrderPlayerInput { command = command });
    }

    private void PollSquadSelectActions()
    {
        if (squadPreviousAction != null && squadPreviousAction.WasPressedThisFrame())
            RaisePlayerComponentIfPresent(new OnSquadSelectPlayerInput { squadIndex = 0, cycleDelta = -1 });
        if (squadNextAction != null && squadNextAction.WasPressedThisFrame())
            RaisePlayerComponentIfPresent(new OnSquadSelectPlayerInput { squadIndex = 0, cycleDelta = 1 });

        for (int pickIndex = 0; pickIndex < squadPickActions.Length; pickIndex++)
        {
            InputAction squadPickAction = squadPickActions[pickIndex];
            if (squadPickAction != null && squadPickAction.WasPressedThisFrame())
                RaisePlayerComponentIfPresent(new OnSquadSelectPlayerInput { squadIndex = pickIndex + 1, cycleDelta = 0 });
        }
    }

    // Opening the command layer mid-swing drops the hold without a release event, so the X that opened an order never fires an attack.
    private void CancelHeldCombatInputsWithoutRelease()
    {
        attackHoldActive = false;
        attackHeldSeconds = 0f;
        fireHoldActive = false;
        fireHeldSeconds = 0f;
        bandageHoldActive = false;
        bandageHeldSeconds = 0f;
        interactHoldActive = false;
        interactHeldSeconds = 0f;
        SetPlayerComponentEnabledIfPresent<AttackHeldPlayerInput>(false);
        SetPlayerComponentEnabledIfPresent<FireHeldPlayerInput>(false);
        SetPlayerComponentEnabledIfPresent<BandageHeldPlayerInput>(false);
        SetPlayerComponentEnabledIfPresent<InteractHeldPlayerInput>(false);
        SetPlayerComponentEnabledIfPresent<ScopePlayerInput>(false);
    }

    // MonoBehaviour Update runs before the ECS simulation each frame, so last frame's press has had its one chance to be
    // consumed; an unconsumed one (Fire with nothing to fire) would otherwise fire the next gun or rock the moment it appears.
    // Orders and squad select are left alone: SquadCommandManager, a MonoBehaviour, consumes those itself.
    private void ExpireLastFrameCombatPresses()
    {
        SetPlayerComponentEnabledIfPresent<OnFirePressedPlayerInput>(false);
        SetPlayerComponentEnabledIfPresent<OnFireReleasedPlayerInput>(false);
        SetPlayerComponentEnabledIfPresent<OnAttackReleasedPlayerInput>(false);
        SetPlayerComponentEnabledIfPresent<OnParryPlayerInput>(false);
        SetPlayerComponentEnabledIfPresent<OnReloadPlayerInput>(false);
    }

    private void ClearCombatAndCommandLayerInputs()
    {
        CancelHeldCombatInputsWithoutRelease();
        commandLayerWasHeld = false;
        SetPlayerComponentEnabledIfPresent<CommandLayerPlayerInput>(false);
        SetPlayerComponentEnabledIfPresent<OnAttackReleasedPlayerInput>(false);
        SetPlayerComponentEnabledIfPresent<OnFireReleasedPlayerInput>(false);
        SetPlayerComponentEnabledIfPresent<OnFirePressedPlayerInput>(false);
        SetPlayerComponentEnabledIfPresent<OnParryPlayerInput>(false);
        SetPlayerComponentEnabledIfPresent<OnReloadPlayerInput>(false);
        SetPlayerComponentEnabledIfPresent<OnOrderPlayerInput>(false);
        SetPlayerComponentEnabledIfPresent<OnSquadSelectPlayerInput>(false);
    }

    // A player baked before PlayerCombat_System.md landed lacks these components until a rebake; skip rather than throw.
    private void SetPlayerComponentEnabledIfPresent<TComponent>(bool enabled)
        where TComponent : unmanaged, IComponentData, IEnableableComponent
    {
        if (!entityManager.HasComponent<TComponent>(playerEntity)) return;
        entityManager.SetComponentEnabled<TComponent>(playerEntity, enabled);
    }

    // Only for components with fields: SetComponentData rejects zero-sized tags, which go through SetPlayerComponentEnabledIfPresent.
    private void RaisePlayerComponentIfPresent<TComponent>(TComponent value)
        where TComponent : unmanaged, IComponentData, IEnableableComponent
    {
        if (!entityManager.HasComponent<TComponent>(playerEntity)) return;
        entityManager.SetComponentData(playerEntity, value);
        entityManager.SetComponentEnabled<TComponent>(playerEntity, true);
    }

    #endregion

    private void ApplyActionMapSwitch(ActionMaps newMap)
    {
        // Clear continuous inputs on mode change
        entityManager.SetComponentEnabled<MovePlayerInput>(playerEntity, false);
        entityManager.SetComponentEnabled<LookPlayerInput>(playerEntity, false);
        entityManager.SetComponentEnabled<CursorPlayerInput>(playerEntity, false);
        entityManager.SetComponentEnabled<ZoomPlayerInput>(playerEntity, false);
        entityManager.SetComponentEnabled<OnCycleGroupInput>(playerEntity, false);
        entityManager.SetComponentEnabled<OnQuickCommandInput>(playerEntity, false);
        entityManager.SetComponentEnabled<OnSelectPlayerInput>(playerEntity, false);
        entityManager.SetComponentEnabled<OnCommandPlayerInput>(playerEntity, false);
        entityManager.SetComponentEnabled<OnSnapCameraBackInput>(playerEntity, false);
        ClearCombatAndCommandLayerInputs();
        if (newMap != ActionMaps.Build && entityManager.HasComponent<BuildCursorInput>(playerEntity))
            entityManager.SetComponentData(playerEntity, new BuildCursorInput());

        PlayerActionMap actionMap = entityManager.GetComponentData<PlayerActionMap>(playerEntity);
        actionMap.activeActionMap = newMap;
        entityManager.SetComponentData(playerEntity, actionMap);

        if (newMap == ActionMaps.Player)
        {
            playerInput?.SwitchCurrentActionMap(PLAYER_ACTION_MAP_NAME);
            CameraManager.Instance.SwitchCamera(CinemachineCameraType.Player);
        }
        else if (newMap == ActionMaps.ControlUnits)
        {
            playerInput?.SwitchCurrentActionMap(CONTROL_UNITS_ACTION_MAP_NAME);
            CameraManager.Instance.SwitchCamera(CinemachineCameraType.ControlUnits);
        }
        else if (newMap == ActionMaps.Vehicle)
        {
            playerInput?.SwitchCurrentActionMap(VEHICLE_ACTION_MAP_NAME);
            // The game keeps one fixed camera angle (Design_Decisions: static rotation 3rd person); a scene
            // without a vehicle vcam just keeps following the seated player with the player camera.
            CameraManager.Instance.SwitchCamera(CameraManager.Instance.HasCamera(CinemachineCameraType.Vehicle)
                ? CinemachineCameraType.Vehicle
                : CinemachineCameraType.Player);
        }
        else if (newMap == ActionMaps.Build)
        {
            // Camera stays on the player; BuildModeHudPresenter pulls the zoom up.
            playerInput?.SwitchCurrentActionMap(BUILD_ACTION_MAP_NAME);
        }
        else if (newMap == ActionMaps.Menu)
        {
            // Switch to the UI map: disables gameplay input while the menu is up. Camera unchanged.
            playerInput?.SwitchCurrentActionMap(UI_ACTION_MAP_NAME);
        }
    }

    #region Menu

    // Bound (via PlayerInput Unity Events) to BOTH the gameplay "ToggleMenu" action and the
    // "UI/Cancel" action, so the same key opens (from gameplay) and closes (from the menu).
    public void OnToggleMenu(InputAction.CallbackContext context)
    {
        if (!context.performed) return;
        ToggleMenu();
    }

    private void ToggleMenu()
    {
        // Escape cancels a rebind and is also this action's key; that press must not close the menu under the player.
        if (InputRebinding.IsRebinding || Time.frameCount - InputRebinding.LastRebindEndFrame <= 1) return;
        // UI/Cancel is bound here too; on the title it means Back, never "open the pause menu".
        if (titleScreenOwnsInput) return;

        if (menuOpen)
            CloseMenu();
        else
            OpenMenu();
    }

    private void OpenMenu()
    {
        // A scene without a pause menu would stay frozen: closing a panel under it leaves unpausing to the menu.
        if (menuOpen || GameMenuManager.Instance == null || !TryResolvePlayerEntity()) return;

        PlayerActionMap actionMap = entityManager.GetComponentData<PlayerActionMap>(playerEntity);
        mapBeforeMenu = actionMap.activeActionMap;

        menuOpen = true;
        ApplyActionMapSwitch(ActionMaps.Menu);
        GameMenuManager.Instance?.Show();
    }

    // Public so the menu's Close button can call it through PlayerInputManager.Instance.
    public void CloseMenu()
    {
        if (!menuOpen || !TryResolvePlayerEntity()) return;

        menuOpen = false;
        ApplyActionMapSwitch(mapBeforeMenu);
        GameMenuManager.Instance?.Hide();

        // Hide() unpauses; a panel that was open underneath is still waiting to be read.
        if (modalUiOpen)
            Time.timeScale = 0f;
    }

    public bool IsModalUiOpen => modalUiOpen;

    public bool IsCoatMenuOpen => coatMenuOpen;

    public bool IsPauseMenuOpen => menuOpen;

    // Performed, not pressed: gamepad Select is Tap (Coat) and Hold (Deploy), and WasPressedThisFrame ignores interactions.
    public bool OpenCoatPressedThisFrame()
    {
        return (openCoatOnFootAction != null && openCoatOnFootAction.WasPerformedThisFrame())
            || (openCoatInControlUnitsAction != null && openCoatInControlUnitsAction.WasPerformedThisFrame());
    }

    public bool CloseCoatPressedThisFrame() => closeCoatAction != null && closeCoatAction.WasPressedThisFrame();

    public bool OpenCoatMenu()
    {
        if (coatMenuOpen || modalUiOpen || menuOpen || titleScreenOwnsInput || !TryResolvePlayerEntity()) return false;

        PlayerActionMap actionMap = entityManager.GetComponentData<PlayerActionMap>(playerEntity);
        mapBeforeCoatMenu = actionMap.activeActionMap;

        coatMenuOpen = true;
        cursorVisibleBeforeCoatMenu = Cursor.visible;
        cursorLockBeforeCoatMenu = Cursor.lockState;
        Cursor.visible = true;
        Cursor.lockState = CursorLockMode.None;
        ApplyActionMapSwitch(ActionMaps.Menu);
        return true;
    }

    public void CloseCoatMenu()
    {
        if (!coatMenuOpen) return;

        coatMenuOpen = false;

        // The pause menu is up over the coat: it restores the map itself when it closes.
        if (menuOpen)
        {
            mapBeforeMenu = mapBeforeCoatMenu;
            return;
        }

        ApplyActionMapSwitch(mapBeforeCoatMenu);
        Cursor.visible = cursorVisibleBeforeCoatMenu;
        Cursor.lockState = cursorLockBeforeCoatMenu;
    }

    // The UI input module only reads the UI map, so the title gets no key, pad or mouse input while the gameplay map is current.
    public void BeginTitleScreenInput()
    {
        titleScreenOwnsInput = true;
        playerInput?.SwitchCurrentActionMap(UI_ACTION_MAP_NAME);
    }

    public void EndTitleScreenInput()
    {
        if (!titleScreenOwnsInput) return;
        titleScreenOwnsInput = false;

        // A loaded save may have the player mounted or driving; restore whatever map its entity carries.
        if (TryResolvePlayerEntity())
            ApplyActionMapSwitch(entityManager.GetComponentData<PlayerActionMap>(playerEntity).activeActionMap);
        else
            playerInput?.SwitchCurrentActionMap(PLAYER_ACTION_MAP_NAME);
    }

    public bool OpenLetterPressedThisFrame() => openLetterAction != null && openLetterAction.WasPressedThisFrame();

    public bool CloseLetterPressedThisFrame() => closeLetterAction != null && closeLetterAction.WasPressedThisFrame();

    public void OpenModalUi()
    {
        if (modalUiOpen || menuOpen || coatMenuOpen || !TryResolvePlayerEntity()) return;

        PlayerActionMap actionMap = entityManager.GetComponentData<PlayerActionMap>(playerEntity);
        mapBeforeModalUi = actionMap.activeActionMap;

        modalUiOpen = true;
        timeScaleBeforeModalUi = Time.timeScale;
        cursorVisibleBeforeModalUi = Cursor.visible;
        cursorLockBeforeModalUi = Cursor.lockState;
        Time.timeScale = 0f;
        Cursor.visible = true;
        Cursor.lockState = CursorLockMode.None;
        ApplyActionMapSwitch(ActionMaps.Menu);
    }

    public void CloseModalUi()
    {
        if (!modalUiOpen) return;

        modalUiOpen = false;

        // The pause menu is up over the panel: it restores the map and time itself when it closes.
        if (menuOpen)
        {
            mapBeforeMenu = mapBeforeModalUi;
            return;
        }

        ApplyActionMapSwitch(mapBeforeModalUi);
        Time.timeScale = timeScaleBeforeModalUi;
        Cursor.visible = cursorVisibleBeforeModalUi;
        Cursor.lockState = cursorLockBeforeModalUi;
    }

    #endregion

    #region PlayerControl

    private void EnablePlayerComponentWhenPerformed<TComponent>(InputAction.CallbackContext context)
        where TComponent : unmanaged, IComponentData, IEnableableComponent
    {
        if (!context.performed || !TryResolvePlayerEntity()) return;
        entityManager.SetComponentEnabled<TComponent>(playerEntity, true);
    }

    private static float2 ReadVector2OrZero(InputAction.CallbackContext context)
    {
        if (!(context.performed || context.canceled)) return float2.zero;
        Vector2 rawValue = context.ReadValue<Vector2>();
        return new float2(rawValue.x, rawValue.y);
    }

    public void OnMove(InputAction.CallbackContext context)
    {
        if (!TryResolvePlayerEntity()) return;

        float2 value = ReadVector2OrZero(context);
        entityManager.SetComponentData(playerEntity, new MovePlayerInput { moveInput = value });
        entityManager.SetComponentEnabled<MovePlayerInput>(playerEntity, math.lengthsq(value) > 0f);
    }

    // Right stick only: the Look action also binds <Pointer>/delta, and the mouse aims through PlayerAimPoint instead.
    public void OnLook(InputAction.CallbackContext context)
    {
        if (!(context.control?.device is Gamepad)) return;
        if (!TryResolvePlayerEntity()) return;

        float2 value = ReadVector2OrZero(context);
        entityManager.SetComponentData(playerEntity, new LookPlayerInput { lookInput = value });
        entityManager.SetComponentEnabled<LookPlayerInput>(playerEntity, math.lengthsq(value) > 0f);
    }

    // While the command layer is held, the face buttons, D-pad and number keys give orders, not combat or item input.
    public void OnAttack(InputAction.CallbackContext context)
    {
        if (IsCommandLayerHeld()) return;
        EnablePlayerComponentWhenPerformed<OnAttackPlayerInput>(context);
    }

    // Performed, not started: gamepad Y carries Tap (Interact) and Hold (Drop), and started fires on every press.
    public void OnInteract(InputAction.CallbackContext context)
    {
        if (IsCommandLayerHeld()) return;
        EnablePlayerComponentWhenPerformed<OnInteractPlayerInput>(context);
    }

    public void OnRoll(InputAction.CallbackContext context)
    {
        if (IsCommandLayerHeld()) return;
        if (!context.performed || !TryResolvePlayerEntity()) return;
        if (!entityManager.HasComponent<PlayerRollSettings>(playerEntity)) return;
        float inputBufferWindow = entityManager.GetComponentData<PlayerRollSettings>(playerEntity).inputBufferWindow;
        entityManager.SetComponentData(playerEntity, new OnRollPlayerInput { bufferRemaining = inputBufferWindow });
        entityManager.SetComponentEnabled<OnRollPlayerInput>(playerEntity, true);
    }

    public void OnSneak(InputAction.CallbackContext context)
        => EnablePlayerComponentWhenPerformed<OnSneakPlayerInput>(context);

    // Performed, not started: the gamepad Y binding is Hold, so started would drop on every tap meant for Interact.
    public void OnDrop(InputAction.CallbackContext context)
    {
        if (IsCommandLayerHeld()) return;
        EnablePlayerComponentWhenPerformed<OnDropPlayerInput>(context);
    }

    public void OnSwitchControls(InputAction.CallbackContext context)
    {
        if (!context.performed || !TryResolvePlayerEntity()) return;

        PlayerActionMap actionMap = entityManager.GetComponentData<PlayerActionMap>(playerEntity);

        if (requireWorkstationForUnitControl)
        {
            if (actionMap.activeActionMap == ActionMaps.Player)
            {
                if (entityManager.HasComponent<OnCycleGroupInput>(playerEntity))
                {
                    entityManager.SetComponentData(playerEntity, new OnCycleGroupInput { delta = 1 });
                    entityManager.SetComponentEnabled<OnCycleGroupInput>(playerEntity, true);
                }
            }
            else if (actionMap.activeActionMap == ActionMaps.ControlUnits
                && PlayerSeatRules.ShouldLeaveSeat(seatLeaveKeyArmed, true)
                && entityManager.HasComponent<WorkstationDismountRequest>(playerEntity))
                entityManager.SetComponentEnabled<WorkstationDismountRequest>(playerEntity, true);
            return;
        }

        targetActionMap = actionMap.activeActionMap == ActionMaps.Player
            ? ActionMaps.ControlUnits
            : ActionMaps.Player;

        hasPendingMapSwitch = true;
    }

    public void OnItemSlot1(InputAction.CallbackContext context) => EnableEquipmentSlot(context, 1);

    public void OnItemSlot2(InputAction.CallbackContext context) => EnableEquipmentSlot(context, 2);

    public void OnItemSlot3(InputAction.CallbackContext context) => EnableEquipmentSlot(context, 3);

    public void OnItemSlot4(InputAction.CallbackContext context) => EnableEquipmentSlot(context, 4);

    // The layer guard also covers Q+1..4: the plain 1..4 binding fires alongside the SquadPick composite.
    private void EnableEquipmentSlot(InputAction.CallbackContext context, int slotIndex)
    {
        if (IsCommandLayerHeld()) return;
        if (!context.performed || !TryResolvePlayerEntity()) return;

        entityManager.SetComponentData(playerEntity, new OnEquipmentSlotPlayerInput { slot = slotIndex });
        entityManager.SetComponentEnabled<OnEquipmentSlotPlayerInput>(playerEntity, true);
    }

    #endregion

    #region UnitControl

    public void OnCursorMovement(InputAction.CallbackContext context)
    {
        if (!TryResolvePlayerEntity()) return;

        float2 value = ReadVector2OrZero(context);
        entityManager.SetComponentData(playerEntity, new CursorPlayerInput { cursorInput = value });
        entityManager.SetComponentEnabled<CursorPlayerInput>(playerEntity, math.lengthsq(value) > 0f);
    }

    public void OnZoom(InputAction.CallbackContext context)
    {
        if (!TryResolvePlayerEntity()) return;

        float value = 0f;
        if (context.performed || context.canceled)
            value = context.ReadValue<float>();

        bool zoomOverrideHeld = raiseBarZoomOverrideModifierAction != null && raiseBarZoomOverrideModifierAction.IsPressed();
        if (RaiseBarInputState.IsBarHeld && !zoomOverrideHeld)
        {
            // Wheel notches the raised bar; the camera must not zoom.
            if (context.performed)
                RaiseBarInputState.AddScrollNotch(value);
            entityManager.SetComponentData(playerEntity, new ZoomPlayerInput { zoomInput = 0f });
            entityManager.SetComponentEnabled<ZoomPlayerInput>(playerEntity, false);
            return;
        }

        entityManager.SetComponentData(playerEntity, new ZoomPlayerInput { zoomInput = value });
        entityManager.SetComponentEnabled<ZoomPlayerInput>(playerEntity, value != 0f);
    }

    public void OnSelect(InputAction.CallbackContext context)
    {
        if (!TryResolvePlayerEntity()) return;
        if (context.started)
        {
            entityManager.SetComponentData(playerEntity, new OnSelectPlayerInput { isReleased = false });
            entityManager.SetComponentEnabled<OnSelectPlayerInput>(playerEntity, true);
        }
        else if (context.canceled)
        {
            entityManager.SetComponentData(playerEntity, new OnSelectPlayerInput { isReleased = true });
            entityManager.SetComponentEnabled<OnSelectPlayerInput>(playerEntity, true);
        }
    }
    
    public void OnCommand(InputAction.CallbackContext context)
        => EnablePlayerComponentWhenPerformed<OnCommandPlayerInput>(context);

    public void OnSnapCameraBack(InputAction.CallbackContext context)
        => EnablePlayerComponentWhenPerformed<OnSnapCameraBackInput>(context);

    public void OnCycleGroupUp(InputAction.CallbackContext context)
    {
        if (!context.performed || !TryResolvePlayerEntity()) return;
        entityManager.SetComponentData(playerEntity, new OnCycleGroupInput { delta = 1 });
        entityManager.SetComponentEnabled<OnCycleGroupInput>(playerEntity, true);
    }

    public void OnCycleGroupDown(InputAction.CallbackContext context)
    {
        if (!context.performed || !TryResolvePlayerEntity()) return;
        entityManager.SetComponentData(playerEntity, new OnCycleGroupInput { delta = -1 });
        entityManager.SetComponentEnabled<OnCycleGroupInput>(playerEntity, true);
    }

    public void OnQuickCommand1(InputAction.CallbackContext context) => EnableQuickCommand(context, 1);

    public void OnQuickCommand2(InputAction.CallbackContext context) => EnableQuickCommand(context, 2);

    public void OnQuickCommand3(InputAction.CallbackContext context) => EnableQuickCommand(context, 3);

    public void OnQuickCommand4(InputAction.CallbackContext context) => EnableQuickCommand(context, 4);

    private void EnableQuickCommand(InputAction.CallbackContext context, int commandIndex)
    {
        if (!context.performed || !TryResolvePlayerEntity()) return;
        entityManager.SetComponentData(playerEntity, new OnQuickCommandInput { commandIndex = commandIndex });
        entityManager.SetComponentEnabled<OnQuickCommandInput>(playerEntity, true);
    }

    #endregion
}
