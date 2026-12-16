using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;
using UnityEngine;
using UnityEngine.InputSystem;

// Owns squad switching (N switches, double-tap N jumps the camera), squad membership (seat: Ctrl+N / Ctrl+0 on the selection;
// on foot: Q+N / Q+0 on the zombie pointed at) and the radial's quick commands (CampLoop Phase 3, OpenWorldSlice OS-D34).
public class SquadCommandManager : MonoBehaviour, IUpdateObserver
{
    public static SquadCommandManager Instance { get; private set; }


    private EntityManager entityManager;
    private EntityQuery playerQuery;
    private EntityQuery squadMinionQuery;
    private EntityQuery selectedMinionQuery;
    private int lastSquadTapNumber;
    private double lastSquadTapTime = double.NegativeInfinity;
    private InputAction onFootSquadRemoveAction;
    private InputAction seatSquadRemoveAction;
    private Entity pointedMinion;

    #region Unity Lifecycle

    private void Awake()
    {
        Instance = this;
        entityManager = World.DefaultGameObjectInjectionWorld.EntityManager;
        playerQuery = entityManager.CreateEntityQuery(ComponentType.ReadOnly<Player>());
        squadMinionQuery = new EntityQueryBuilder(Allocator.Temp)
            .WithAll<Minion, SquadMember, LocalTransform>()
            .WithPresent<Selected>()
            .Build(entityManager);
        selectedMinionQuery = new EntityQueryBuilder(Allocator.Temp)
            .WithAll<Selected, Minion>()
            .Build(entityManager);
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    private void OnEnable()  => UpdateManager.RegisterObserver(this);
    private void OnDisable() => UpdateManager.UnregisterObserver(this);

    #endregion

    #region Player State

    private bool TryGetPlayer(out Entity playerEntity)
    {
        playerEntity = Entity.Null;
        if (playerQuery.IsEmpty) return false;
        playerEntity = playerQuery.GetSingletonEntity();
        return true;
    }

    public int ActiveSquadIndex
    {
        get
        {
            if (!TryGetPlayer(out Entity playerEntity)) return 0;
            if (!entityManager.HasComponent<PlayerMinionGroupsData>(playerEntity)) return 0;
            return entityManager.GetComponentData<PlayerMinionGroupsData>(playerEntity).assignmentGroupIndex;
        }
    }

    public int UnlockedSquadCount
    {
        get
        {
            if (!TryGetPlayer(out Entity playerEntity)) return 0;
            if (!entityManager.HasComponent<PlayerMinionGroupsData>(playerEntity)) return 0;
            return entityManager.GetComponentData<PlayerMinionGroupsData>(playerEntity).unlockedGroupCount;
        }
    }

    public bool IsCommanderMounted
    {
        get
        {
            if (!TryGetPlayer(out Entity playerEntity)) return false;
            return entityManager.HasComponent<WorkstationMounted>(playerEntity)
                && entityManager.IsComponentEnabled<WorkstationMounted>(playerEntity);
        }
    }

    public float OnFootCommandRadius
    {
        get
        {
            if (!TryGetPlayer(out Entity playerEntity)) return ConstGameData.Minions.SQUAD_DEFAULT_ON_FOOT_COMMAND_RADIUS_METRES;
            if (!entityManager.HasComponent<PlayerSquadSettings>(playerEntity)) return ConstGameData.Minions.SQUAD_DEFAULT_ON_FOOT_COMMAND_RADIUS_METRES;
            return entityManager.GetComponentData<PlayerSquadSettings>(playerEntity).onFootCommandRadius;
        }
    }

    // True while the player, on foot, points at a zombie beside them that is in no squad: the wheel then commands just that one.
    public bool CommandsPointedZombieOnly =>
        pointedMinion != Entity.Null && !IsCommanderMounted && SquadOf(pointedMinion) == 0;

    // 0 = no squad, gone or not a minion any more.
    private int SquadOf(Entity minion)
    {
        if (!entityManager.Exists(minion) || !entityManager.HasComponent<SquadMember>(minion)) return 0;
        return entityManager.GetComponentData<SquadMember>(minion).squadIndex;
    }

    public Vector3 CommanderPosition
    {
        get
        {
            if (!TryGetPlayer(out Entity playerEntity)) return Vector3.zero;
            return entityManager.GetComponentData<LocalTransform>(playerEntity).Position;
        }
    }

    private void SetActiveSquad(Entity playerEntity, int squadIndex)
    {
        PlayerMinionGroupsData groupData = entityManager.GetComponentData<PlayerMinionGroupsData>(playerEntity);
        groupData.assignmentGroupIndex = squadIndex;
        entityManager.SetComponentData(playerEntity, groupData);
    }

    #endregion

    #region Input

    public void ObservedUpdate()
    {
        if (!TryGetPlayer(out Entity playerEntity)) return;

        RefreshPointedMinion(playerEntity);
        HandleSquadRemoveKeys();

        if (entityManager.IsComponentEnabled<OnQuickCommandInput>(playerEntity))
        {
            int squadNumber = entityManager.GetComponentData<OnQuickCommandInput>(playerEntity).commandIndex;
            entityManager.SetComponentEnabled<OnQuickCommandInput>(playerEntity, false);
            HandleNumberKey(squadNumber);
        }

        if (entityManager.IsComponentEnabled<OnCycleGroupInput>(playerEntity))
        {
            int delta = entityManager.GetComponentData<OnCycleGroupInput>(playerEntity).delta;
            entityManager.SetComponentEnabled<OnCycleGroupInput>(playerEntity, false);
            HandleCycle(delta);
        }

        if (entityManager.HasComponent<OnOrderPlayerInput>(playerEntity)
            && entityManager.IsComponentEnabled<OnOrderPlayerInput>(playerEntity))
        {
            QuickCommandType orderedCommand = entityManager.GetComponentData<OnOrderPlayerInput>(playerEntity).command;
            entityManager.SetComponentEnabled<OnOrderPlayerInput>(playerEntity, false);
            IssueQuickCommand(orderedCommand);
        }

        if (entityManager.HasComponent<OnSquadSelectPlayerInput>(playerEntity)
            && entityManager.IsComponentEnabled<OnSquadSelectPlayerInput>(playerEntity))
        {
            OnSquadSelectPlayerInput squadSelect = entityManager.GetComponentData<OnSquadSelectPlayerInput>(playerEntity);
            entityManager.SetComponentEnabled<OnSquadSelectPlayerInput>(playerEntity, false);
            if (squadSelect.squadIndex > 0) HandleNumberKey(squadSelect.squadIndex);
            else HandleCycle(squadSelect.cycleDelta);
        }
    }

    // Frozen while the wheel is open: the mouse is picking a wedge then, not pointing at a zombie.
    private void RefreshPointedMinion(Entity playerEntity)
    {
        if (VirtualCursorUiRouter.isRadialOpen)
        {
            bool stillCommandable = pointedMinion != Entity.Null && entityManager.Exists(pointedMinion)
                && entityManager.HasComponent<Minion>(pointedMinion) && entityManager.IsComponentEnabled<Minion>(pointedMinion);
            if (!stillCommandable) pointedMinion = Entity.Null;
            return;
        }
        pointedMinion = IsCommanderMounted ? Entity.Null : FindPointedMinion(playerEntity);
    }

    // Mouse: the zombie drawn under the cursor. Gamepad: the one nearest the aim direction.
    private Entity FindPointedMinion(Entity playerEntity)
    {
        bool aimsWithCursor = entityManager.HasComponent<PlayerAimPoint>(playerEntity)
            && entityManager.GetComponentData<PlayerAimPoint>(playerEntity).hasCursorPoint;
        Camera mainCamera = Camera.main;
        if (aimsWithCursor && (mainCamera == null || Mouse.current == null)) return Entity.Null;
        Vector2 cursorPosition = aimsWithCursor ? Mouse.current.position.ReadValue() : Vector2.zero;
        float3 aimDirection = entityManager.HasComponent<AimDirection>(playerEntity)
            ? entityManager.GetComponentData<AimDirection>(playerEntity).direction
            : float3.zero;
        float3 playerPosition = CommanderPosition;

        NativeArray<Entity> minions = squadMinionQuery.ToEntityArray(Allocator.Temp);
        NativeArray<LocalTransform> transforms = squadMinionQuery.ToComponentDataArray<LocalTransform>(Allocator.Temp);
        Entity bestMinion = Entity.Null;
        float bestScore = float.MaxValue;
        for (int minionIndex = 0; minionIndex < minions.Length; minionIndex++)
        {
            float3 feetPosition = transforms[minionIndex].Position;
            if (math.distance(feetPosition.xz, playerPosition.xz) > ConstGameData.Minions.POINTED_ZOMBIE_REACH_METRES) continue;

            float score;
            if (aimsWithCursor)
            {
                Vector3 feetOnScreen = mainCamera.WorldToScreenPoint(feetPosition);
                Vector3 headOnScreen = mainCamera.WorldToScreenPoint((Vector3)feetPosition + Vector3.up * ConstGameData.Minions.POINTED_ZOMBIE_HEIGHT_METRES);
                score = SquadRules.CursorDistanceFromBody(
                    cursorPosition, new float2(feetOnScreen.x, feetOnScreen.y), new float2(headOnScreen.x, headOnScreen.y));
                if (score > ConstGameData.Minions.POINTED_ZOMBIE_CURSOR_BODY_HEIGHTS) continue;
            }
            else
            {
                score = PlayerCombatRules.ScoreAssistTarget(playerPosition, aimDirection, feetPosition,
                    ConstGameData.Minions.POINTED_ZOMBIE_REACH_METRES, ConstGameData.Minions.POINTED_ZOMBIE_AIM_HALF_ANGLE_DEGREES);
            }
            if (score >= bestScore) continue;
            bestScore = score;
            bestMinion = minions[minionIndex];
        }
        minions.Dispose();
        transforms.Dispose();
        return bestMinion;
    }

    // Seat: Ctrl+0 takes the selection out of its squads. On foot: Q+0 takes out the zombie pointed at.
    // Polled like AssignSquadModifier; an action whose map is off never reports a press.
    private void HandleSquadRemoveKeys()
    {
        if (PlayerInput.all.Count == 0) return;
        InputActionAsset actions = PlayerInput.all[0].actions;
        if (seatSquadRemoveAction == null) seatSquadRemoveAction = actions.FindAction("ControlUnits/SquadRemove");
        if (onFootSquadRemoveAction == null) onFootSquadRemoveAction = actions.FindAction("Player/SquadRemove");

        if (seatSquadRemoveAction != null && seatSquadRemoveAction.WasPressedThisFrame())
        {
            RemoveSelectionFromSquads();
            return;
        }
        if (onFootSquadRemoveAction == null || !onFootSquadRemoveAction.WasPressedThisFrame()) return;
        int leftSquad = pointedMinion != Entity.Null ? SquadOf(pointedMinion) : 0;
        if (leftSquad == 0)
        {
            CommandFeedback.Post("Point at a squad member beside you to take it out of its squad");
            return;
        }
        entityManager.SetComponentData(pointedMinion, new SquadMember { squadIndex = 0 });
        CommandFeedback.Post("1 zombie left squad " + leftSquad);
    }

    private void HandleNumberKey(int squadNumber)
    {
        int unlocked = UnlockedSquadCount;
        if (CommandsPointedZombieOnly && squadNumber >= 1 && squadNumber <= unlocked && TryGetPlayer(out Entity playerEntity))
        {
            entityManager.SetComponentData(pointedMinion, new SquadMember { squadIndex = squadNumber });
            SetActiveSquad(playerEntity, squadNumber);
            CommandFeedback.Post("1 zombie joined squad " + squadNumber);
            return;
        }
        // Unresolved action (asset not updated, no PlayerInput yet) reads as not held.
        InputAction assignSquadModifier = PlayerInput.all.Count == 0
            ? null
            : PlayerInput.all[0].actions.FindAction("ControlUnits/AssignSquadModifier");
        bool controlHeld = assignSquadModifier != null && assignSquadModifier.IsPressed();
        bool hasSelection = !selectedMinionQuery.IsEmpty;

        SquadKeyAction action = SquadRules.ResolveNumberKey(squadNumber, unlocked, hasSelection, controlHeld);
        double tapTime = Time.unscaledTimeAsDouble;
        bool isDoubleTap = SquadRules.IsDoubleTap(lastSquadTapNumber, lastSquadTapTime, squadNumber, tapTime,
            ConstGameData.Seat.SQUAD_DOUBLE_TAP_WINDOW_SECONDS);
        if (action == SquadKeyAction.SwitchToSquad)
        {
            SwitchToSquad(squadNumber);
            if (isDoubleTap && IsCommanderMounted) JumpCameraToSquad(squadNumber);
        }
        else if (action == SquadKeyAction.AssignSelectionToSquad) AssignSelectionToSquad(squadNumber);
        else CommandFeedback.Post("Squad " + squadNumber + " is locked");

        lastSquadTapNumber = squadNumber;
        lastSquadTapTime = tapTime;
    }

    private void JumpCameraToSquad(int squadNumber)
    {
        NativeArray<SquadMember> members = squadMinionQuery.ToComponentDataArray<SquadMember>(Allocator.Temp);
        NativeArray<LocalTransform> transforms = squadMinionQuery.ToComponentDataArray<LocalTransform>(Allocator.Temp);
        float3 positionSum = float3.zero;
        int memberCount = 0;
        for (int minionIndex = 0; minionIndex < members.Length; minionIndex++)
        {
            if (members[minionIndex].squadIndex != squadNumber) continue;
            positionSum += transforms[minionIndex].Position;
            memberCount++;
        }
        members.Dispose();
        transforms.Dispose();

        if (memberCount == 0)
        {
            CommandFeedback.Post("Squad " + squadNumber + " has no one to look at");
            return;
        }
        if (CameraTargetController.Instance != null)
            CameraTargetController.Instance.JumpTo(positionSum / memberCount);
    }

    private void HandleCycle(int delta)
    {
        int unlocked = UnlockedSquadCount;
        int active = ActiveSquadIndex;
        if (delta > 0)
        {
            SwitchToSquad(SquadRules.NextSquadIndex(active, unlocked));
        }
        else if (delta < 0 && unlocked >= 1)
        {
            int previous = active <= 1 || active > unlocked ? unlocked : active - 1;
            SwitchToSquad(previous);
        }
    }

    #endregion

    #region Squad Actions

    public void SwitchToSquad(int squadIndex)
    {
        // Squad 0 means "unassigned"; switching to it would select every loose minion.
        if (squadIndex < 1) return;
        if (!TryGetPlayer(out Entity playerEntity)) return;
        SetActiveSquad(playerEntity, squadIndex);

        NativeArray<Entity> minions = squadMinionQuery.ToEntityArray(Allocator.Temp);
        NativeArray<SquadMember> members = squadMinionQuery.ToComponentDataArray<SquadMember>(Allocator.Temp);
        for (int minionIndex = 0; minionIndex < minions.Length; minionIndex++)
        {
            if (!entityManager.HasComponent<Selected>(minions[minionIndex])) continue;
            entityManager.SetComponentEnabled<Selected>(minions[minionIndex], false);
        }
        for (int minionIndex = 0; minionIndex < minions.Length; minionIndex++)
        {
            if (members[minionIndex].squadIndex != squadIndex) continue;
            if (!entityManager.HasComponent<Selected>(minions[minionIndex])) continue;
            entityManager.SetComponentEnabled<Selected>(minions[minionIndex], true);
        }
        minions.Dispose();
        members.Dispose();
    }

    public void AssignSelectionToSquad(int squadIndex)
    {
        if (!TryGetPlayer(out Entity playerEntity)) return;

        NativeArray<Entity> selected = selectedMinionQuery.ToEntityArray(Allocator.Temp);
        int assignedCount = SetSquadOf(selected, squadIndex);
        selected.Dispose();

        SetActiveSquad(playerEntity, squadIndex);
        CommandFeedback.Post(ZombieCountText(assignedCount) + " joined squad " + squadIndex);
    }

    private void RemoveSelectionFromSquads()
    {
        NativeArray<Entity> selected = selectedMinionQuery.ToEntityArray(Allocator.Temp);
        int removedCount = SetSquadOf(selected, 0);
        selected.Dispose();
        CommandFeedback.Post(removedCount == 0 ? "No squad members selected" : ZombieCountText(removedCount) + " left their squad");
    }

    // Returns how many actually changed squad. Their current orders keep running.
    private int SetSquadOf(NativeArray<Entity> minions, int squadIndex)
    {
        int changedCount = 0;
        for (int minionIndex = 0; minionIndex < minions.Length; minionIndex++)
        {
            if (!entityManager.HasComponent<SquadMember>(minions[minionIndex])) continue;
            if (entityManager.GetComponentData<SquadMember>(minions[minionIndex]).squadIndex == squadIndex) continue;
            entityManager.SetComponentData(minions[minionIndex], new SquadMember { squadIndex = squadIndex });
            changedCount++;
        }
        return changedCount;
    }

    private static string ZombieCountText(int count) => count == 1 ? "1 zombie" : count + " zombies";

    public void IssueQuickCommand(QuickCommandType command)
    {
        if (command == QuickCommandType.None) return;
        if (!TryGetPlayer(out Entity playerEntity)) return;

        int activeSquad = ActiveSquadIndex;
        Entity onlyCommandedMinion = CommandsPointedZombieOnly ? pointedMinion : Entity.Null;
        if (activeSquad == 0 && onlyCommandedMinion == Entity.Null)
        {
            CommandFeedback.Post("No active squad to command");
            return;
        }

        Entity targetEntity = Entity.Null;
        if (command == QuickCommandType.AttackTarget && !IsCommanderMounted)
        {
            targetEntity = FindAimedAttackTarget(playerEntity);
            if (targetEntity == Entity.Null)
            {
                CommandFeedback.Post("No target in range");
                return;
            }
        }
        else if (command == QuickCommandType.AttackTarget)
        {
            bool hasTarget = entityManager.HasComponent<CombatTarget>(playerEntity)
                && entityManager.IsComponentEnabled<CombatTarget>(playerEntity);
            if (hasTarget)
            {
                targetEntity = entityManager.GetComponentData<CombatTarget>(playerEntity).entity;
                if (!entityManager.Exists(targetEntity)) targetEntity = Entity.Null;
            }
            if (targetEntity == Entity.Null)
            {
                CommandFeedback.Post("No target in range");
                return;
            }
        }

        if (command == QuickCommandType.Gather)
        {
            targetEntity = FindNearestGatherTarget(playerEntity);
            if (targetEntity == Entity.Null)
            {
                CommandFeedback.Post("No resource within reach");
                return;
            }
            if (!PlayerHasDeployedWorkstation(entityManager, playerEntity))
            {
                CommandFeedback.Post("Deploy your workstation first \u2014 gatherers need somewhere to deliver");
                return;
            }
        }

        bool commanderMounted = IsCommanderMounted;
        float3 commanderPosition = CommanderPosition;
        float onFootRadius = OnFootCommandRadius;

        NativeArray<Entity> minions = squadMinionQuery.ToEntityArray(Allocator.Temp);
        NativeArray<SquadMember> members = squadMinionQuery.ToComponentDataArray<SquadMember>(Allocator.Temp);
        NativeArray<LocalTransform> transforms = squadMinionQuery.ToComponentDataArray<LocalTransform>(Allocator.Temp);

        int commandedCount = 0;
        int squadSize = 0;
        Entity firstCommandedMinion = Entity.Null;
        for (int minionIndex = 0; minionIndex < minions.Length; minionIndex++)
        {
            if (onlyCommandedMinion != Entity.Null)
            {
                if (minions[minionIndex] != onlyCommandedMinion) continue;
            }
            else if (members[minionIndex].squadIndex != activeSquad) continue;
            squadSize++;
            float3 memberPosition = transforms[minionIndex].Position;
            if (!SquadRules.HearsCommand(commanderMounted, commanderPosition, memberPosition, onFootRadius)) continue;

            ApplyCommand(minions[minionIndex], command, memberPosition, targetEntity, commandedCount);
            if (commandedCount == 0) firstCommandedMinion = minions[minionIndex];
            commandedCount++;
        }

        minions.Dispose();
        members.Dispose();
        transforms.Dispose();

        if (commandedCount == 0)
        {
            CommandFeedback.Post(squadSize == 0
                ? "Squad " + activeSquad + " is empty"
                : "No one in squad " + activeSquad + " is in range");
            return;
        }
        Debug.Log("[Squad] " + command + " -> " + (onlyCommandedMinion != Entity.Null
            ? "one zombie without a squad"
            : commandedCount + " members of squad " + activeSquad));

        if (command == QuickCommandType.AttackTarget && targetEntity != Entity.Null)
            CommandFeedback.MarkOrderedAttackTarget(targetEntity, Time.realtimeSinceStartup);
        PlayOrderAcknowledge(firstCommandedMinion != Entity.Null ? firstCommandedMinion : playerEntity);
    }

    private void PlayOrderAcknowledge(Entity source)
    {
        Entity soundEntity = entityManager.CreateEntity();
        entityManager.AddComponentData(soundEntity, new PlaySound
        {
            type = SoundType.OrderAcknowledge,
            source = source,
            followSource = true,
            volumeMul = 1f,
            pitchMul = 1f,
        });
    }

    // Best hostile along the aim (cursor point when present, else AimDirection), same filter as PlayerGunFireSystem's assist.
    private Entity FindAimedAttackTarget(Entity playerEntity)
    {
        float orderRange = ConstGameData.Minions.SQUAD_DEFAULT_ON_FOOT_COMMAND_RADIUS_METRES;
        if (entityManager.HasComponent<PlayerCombatSettings>(playerEntity))
        {
            float configuredRange = entityManager.GetComponentData<PlayerCombatSettings>(playerEntity).onFootOrderRange;
            if (configuredRange > 0f) orderRange = configuredRange;
        }

        float3 playerPosition = entityManager.GetComponentData<LocalTransform>(playerEntity).Position;
        float3 aimDirection = float3.zero;
        if (entityManager.HasComponent<AimDirection>(playerEntity))
            aimDirection = entityManager.GetComponentData<AimDirection>(playerEntity).direction;
        if (entityManager.HasComponent<PlayerAimPoint>(playerEntity))
        {
            PlayerAimPoint aimPoint = entityManager.GetComponentData<PlayerAimPoint>(playerEntity);
            if (aimPoint.hasCursorPoint) aimDirection = aimPoint.worldPoint - playerPosition;
        }
        aimDirection.y = 0f;
        aimDirection = math.normalizesafe(aimDirection);

        bool playerHasFaction = entityManager.HasComponent<Faction>(playerEntity);
        FactionType playerFactionType = playerHasFaction ? entityManager.GetComponentData<Faction>(playerEntity).factionType : default;

        EntityQuery candidateQuery = new EntityQueryBuilder(Allocator.Temp)
            .WithAll<Health, LocalTransform>()
            .WithNone<Player, PlayerImmune, Dead>()
            .WithNone<Minion, Workstation, Caravan>()
            .Build(entityManager);
        NativeArray<Entity> candidateEntities = candidateQuery.ToEntityArray(Allocator.Temp);
        NativeArray<LocalTransform> candidateTransforms = candidateQuery.ToComponentDataArray<LocalTransform>(Allocator.Temp);

        Entity bestTarget = Entity.Null;
        float bestScore = float.MaxValue;
        for (int candidateIndex = 0; candidateIndex < candidateEntities.Length; candidateIndex++)
        {
            Entity candidateEntity = candidateEntities[candidateIndex];
            if (playerHasFaction && entityManager.HasComponent<Faction>(candidateEntity)
                && entityManager.GetComponentData<Faction>(candidateEntity).factionType == playerFactionType) continue;

            float score = PlayerCombatRules.ScoreAssistTarget(playerPosition, aimDirection,
                candidateTransforms[candidateIndex].Position, orderRange, ConstGameData.Minions.SQUAD_ORDER_TARGET_HALF_ANGLE_DEGREES);
            if (score < bestScore)
            {
                bestScore = score;
                bestTarget = candidateEntity;
            }
        }
        candidateEntities.Dispose();
        candidateTransforms.Dispose();
        candidateQuery.Dispose();
        return bestTarget;
    }

    private void ApplyCommand(Entity member, QuickCommandType command, float3 memberPosition, Entity targetEntity, int memberOrdinal)
    {
        switch (command)
        {
            case QuickCommandType.Follow:
                if (!MinionOrderWriter.TryGiveFollowOrder(entityManager, member, memberOrdinal + 1)) return;
                break;
            case QuickCommandType.Hold:
                if (!entityManager.HasComponent<MinionStandingOrder>(member)) return;
                GatherOrderWriter.EndGather(entityManager, member);
                entityManager.SetComponentData(member, new MinionStandingOrder
                {
                    type = StandingOrderType.HoldPosition,
                    anchorPosition = memberPosition,
                    engageRadius = ConstGameData.Minions.SQUAD_HOLD_DEFEND_RADIUS_METRES,
                    lastIssuedDestination = memberPosition,
                    lastIssuedTime = -1000,
                });
                break;
            case QuickCommandType.AttackTarget:
                if (!MinionOrderWriter.TryGiveAttackOrder(entityManager, member, targetEntity)) return;
                break;
            case QuickCommandType.Return:
                if (!MinionOrderWriter.TryGiveReturnOrder(entityManager, member)) return;
                break;
            case QuickCommandType.Gather:
                if (!TryGetPlayer(out Entity gatherPlayer)) return;
                if (!GatherOrderWriter.StartGather(entityManager, member, gatherPlayer, targetEntity)) return;
                break;
            default:
                return;
        }

        if (entityManager.HasComponent<PlayerUnitBrain>(member))
            entityManager.SetComponentEnabled<PlayerUnitBrain>(member, true);
    }

    #endregion

    #region Gather

    // Why a right-click on a resource node was refused; false when the node is gatherable or not a node.
    public static bool TryGetGatherRefusal(EntityManager entityManager, Entity target, out string refusal)
    {
        refusal = null;
        if (!entityManager.Exists(target) || !entityManager.HasComponent<ResourceNode>(target)) return false;
        if (entityManager.HasComponent<CampLootLocked>(target))
        {
            refusal = "Locked until the camp is cleared";
            return true;
        }
        // An empty smelter still takes a worker.
        if (!entityManager.HasComponent<Smelter>(target) && entityManager.GetComponentData<ResourceNode>(target).remaining <= 0)
        {
            refusal = "Nothing left to gather here";
            return true;
        }
        return false;
    }

    public static bool IsGatherTarget(EntityManager entityManager, Entity target)
    {
        if (!entityManager.Exists(target)) return false;
        if (entityManager.HasComponent<ResourceNode>(target))
        {
            // Bandit loot stays sealed until its camp is cleared (CampLoop Phase 5).
            if (entityManager.HasComponent<CampLootLocked>(target)) return false;
            return entityManager.HasComponent<Smelter>(target) || entityManager.GetComponentData<ResourceNode>(target).remaining > 0;
        }
        return IsHostileCorpse(entityManager, target);
    }

    private static bool IsHostileCorpse(EntityManager entityManager, Entity target)
    {
        if (!entityManager.HasComponent<Dead>(target) || !entityManager.IsComponentEnabled<Dead>(target)) return false;
        if (!entityManager.HasComponent<UnitData>(target) || !entityManager.HasComponent<Faction>(target)) return false;
        // Already being hauled away (or pooled): matches the gather system's IsHaulableCorpse.
        if (entityManager.HasComponent<Despawn>(target) && entityManager.IsComponentEnabled<Despawn>(target)) return false;
        return entityManager.GetComponentData<Faction>(target).factionType != FactionType.Player;
    }

    public static bool PlayerHasDeployedWorkstation(EntityManager entityManager, Entity playerEntity)
    {
        if (!entityManager.HasComponent<PlayerWorkstationLink>(playerEntity)) return false;
        Entity workstation = entityManager.GetComponentData<PlayerWorkstationLink>(playerEntity).workstation;
        return workstation != Entity.Null && entityManager.Exists(workstation);
    }

    private Entity FindNearestGatherTarget(Entity playerEntity)
    {
        float3 referencePoint = CommanderPosition;
        if (IsCommanderMounted && Camera.main != null
            && entityManager.HasComponent<CursorScreenPosition>(playerEntity))
        {
            float2 cursor = entityManager.GetComponentData<CursorScreenPosition>(playerEntity).Value;
            UnityEngine.Ray cursorRay = Camera.main.ScreenPointToRay(new Vector3(cursor.x, cursor.y, 0f));
            UnityEngine.Plane commanderPlane = new UnityEngine.Plane(Vector3.up, new Vector3(0f, referencePoint.y, 0f));
            if (commanderPlane.Raycast(cursorRay, out float planeDistance))
                referencePoint = cursorRay.GetPoint(planeDistance);
        }

        Entity nearest = Entity.Null;
        float nearestDistanceSquared = ConstGameData.Minions.SQUAD_GATHER_SEARCH_RADIUS_METRES * ConstGameData.Minions.SQUAD_GATHER_SEARCH_RADIUS_METRES;

        // Smelters take one assigned worker by right-click, never a whole squad's gather command.
        EntityQuery nodeQuery = new EntityQueryBuilder(Allocator.Temp)
            .WithAll<ResourceNode, LocalTransform>().WithNone<Smelter>().Build(entityManager);
        NativeArray<Entity> nodes = nodeQuery.ToEntityArray(Allocator.Temp);
        for (int nodeIndex = 0; nodeIndex < nodes.Length; nodeIndex++)
        {
            if (!IsGatherTarget(entityManager, nodes[nodeIndex])) continue;
            float distanceSquared = math.distancesq(referencePoint, entityManager.GetComponentData<LocalTransform>(nodes[nodeIndex]).Position);
            if (distanceSquared > nearestDistanceSquared) continue;
            nearestDistanceSquared = distanceSquared;
            nearest = nodes[nodeIndex];
        }
        nodes.Dispose();

        EntityQuery corpseQuery = new EntityQueryBuilder(Allocator.Temp)
            .WithAll<Dead, UnitData, Faction, LocalTransform>().Build(entityManager);
        NativeArray<Entity> corpses = corpseQuery.ToEntityArray(Allocator.Temp);
        for (int corpseIndex = 0; corpseIndex < corpses.Length; corpseIndex++)
        {
            if (!IsGatherTarget(entityManager, corpses[corpseIndex])) continue;
            float distanceSquared = math.distancesq(referencePoint, entityManager.GetComponentData<LocalTransform>(corpses[corpseIndex]).Position);
            if (distanceSquared > nearestDistanceSquared) continue;
            nearestDistanceSquared = distanceSquared;
            nearest = corpses[corpseIndex];
        }
        corpses.Dispose();
        return nearest;
    }

    #endregion
}
