using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;
using UnityEngine;
using UnityEngine.InputSystem;

// Owns squad switching (N switches, double-tap N jumps the camera, Ctrl+N assigns) and the radial's quick commands (CampLoop Phase 3).
public class SquadCommandManager : MonoBehaviour, IUpdateObserver
{
    public static SquadCommandManager Instance { get; private set; }


    private EntityManager entityManager;
    private EntityQuery playerQuery;
    private EntityQuery squadMinionQuery;
    private EntityQuery selectedMinionQuery;
    private int lastSquadTapNumber;
    private double lastSquadTapTime = double.NegativeInfinity;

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

    private void HandleNumberKey(int squadNumber)
    {
        int unlocked = UnlockedSquadCount;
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
        for (int selectedIndex = 0; selectedIndex < selected.Length; selectedIndex++)
        {
            if (!entityManager.HasComponent<SquadMember>(selected[selectedIndex])) continue;
            entityManager.SetComponentData(selected[selectedIndex], new SquadMember { squadIndex = squadIndex });
        }
        selected.Dispose();

        SetActiveSquad(playerEntity, squadIndex);
    }

    public void IssueQuickCommand(QuickCommandType command)
    {
        if (command == QuickCommandType.None) return;
        if (!TryGetPlayer(out Entity playerEntity)) return;

        int activeSquad = ActiveSquadIndex;
        if (activeSquad == 0)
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
        float3 commandedPositionSum = float3.zero;
        Entity firstCommandedMinion = Entity.Null;
        for (int minionIndex = 0; minionIndex < minions.Length; minionIndex++)
        {
            if (members[minionIndex].squadIndex != activeSquad) continue;
            float3 memberPosition = transforms[minionIndex].Position;
            if (!SquadRules.HearsCommand(commanderMounted, commanderPosition, memberPosition, onFootRadius)) continue;

            ApplyCommand(minions[minionIndex], command, memberPosition, targetEntity, commandedCount);
            if (commandedCount == 0) firstCommandedMinion = minions[minionIndex];
            commandedPositionSum += memberPosition;
            commandedCount++;
        }

        minions.Dispose();
        members.Dispose();
        transforms.Dispose();

        if (commandedCount == 0)
        {
            CommandFeedback.Post("No one in squad " + activeSquad + " is in range");
            return;
        }
        UpdateSquadOrderPoint(playerEntity, command, activeSquad, commandedPositionSum / commandedCount);
        Debug.Log("[Squad] " + command + " -> " + commandedCount + " members of squad " + activeSquad);

        if (command == QuickCommandType.AttackTarget && targetEntity != Entity.Null)
            CommandFeedback.MarkOrderedAttackTarget(targetEntity, Time.realtimeSinceStartup);
        PlayOrderAcknowledge(firstCommandedMinion != Entity.Null ? firstCommandedMinion : playerEntity);
    }

    // Raised units walk to their squad's order point (OS-D17): Hold plants it, every other order clears it.
    private void UpdateSquadOrderPoint(Entity playerEntity, QuickCommandType command, int squadIndex, float3 commandedCentroid)
    {
        if (!entityManager.HasComponent<PlayerMinionGroupsData>(playerEntity)) return;
        PlayerMinionGroupsData groups = entityManager.GetComponentData<PlayerMinionGroupsData>(playerEntity);
        if (command == QuickCommandType.Hold) SquadRules.SetSquadOrderPoint(ref groups, squadIndex, commandedCentroid);
        else if (command == QuickCommandType.Follow || command == QuickCommandType.Return
            || command == QuickCommandType.AttackTarget || command == QuickCommandType.Gather)
            SquadRules.ClearSquadOrderPoint(ref groups, squadIndex);
        else return;
        entityManager.SetComponentData(playerEntity, groups);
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
                EndGather(entityManager, member);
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
                if (!StartGather(entityManager, member, gatherPlayer, targetEntity)) return;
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
        if (entityManager.GetComponentData<ResourceNode>(target).remaining <= 0)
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
            return entityManager.GetComponentData<ResourceNode>(target).remaining > 0;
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

    public static void EndGather(EntityManager entityManager, Entity minion)
    {
        if (!entityManager.HasComponent<MinionGatherOrder>(minion)) return;
        MinionGatherOrder gatherOrder = entityManager.GetComponentData<MinionGatherOrder>(minion);
        gatherOrder.phase = GatherPhase.None;
        gatherOrder.carriedAmount = 0;
        entityManager.SetComponentData(minion, gatherOrder);
    }

    public static bool PlayerHasDeployedWorkstation(EntityManager entityManager, Entity playerEntity)
    {
        if (!entityManager.HasComponent<PlayerWorkstationLink>(playerEntity)) return false;
        Entity workstation = entityManager.GetComponentData<PlayerWorkstationLink>(playerEntity).workstation;
        return workstation != Entity.Null && entityManager.Exists(workstation);
    }

    // Callers check PlayerHasDeployedWorkstation first so the warning logs once, not per minion.
    public static bool StartGather(EntityManager entityManager, Entity minion, Entity playerEntity, Entity target)
    {
        if (!entityManager.HasComponent<MinionGatherOrder>(minion)) return false;
        if (!entityManager.HasComponent<PlayerWorkstationLink>(playerEntity)) return false;
        Entity station = entityManager.GetComponentData<PlayerWorkstationLink>(playerEntity).workstation;
        if (station == Entity.Null) return false;

        ResourceType resourceType = entityManager.HasComponent<ResourceNode>(target)
            ? entityManager.GetComponentData<ResourceNode>(target).resourceType
            : ResourceType.Corpse;

        entityManager.SetComponentData(minion, new MinionGatherOrder
        {
            phase = GatherPhase.ToNode,
            node = target,
            resourceType = resourceType,
            station = station,
            harvestTimer = 0f,
            carriedAmount = 0,
            lastIssuedDestination = new float3(float.MaxValue),
            lastIssuedTime = -1000,
        });
        if (entityManager.HasComponent<MinionStandingOrder>(minion))
        {
            MinionStandingOrder standingOrder = entityManager.GetComponentData<MinionStandingOrder>(minion);
            standingOrder.type = StandingOrderType.None;
            entityManager.SetComponentData(minion, standingOrder);
        }
        if (entityManager.HasComponent<PlayerUnitBrain>(minion))
            entityManager.SetComponentEnabled<PlayerUnitBrain>(minion, true);
        return true;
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

        EntityQuery nodeQuery = new EntityQueryBuilder(Allocator.Temp)
            .WithAll<ResourceNode, LocalTransform>().Build(entityManager);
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
