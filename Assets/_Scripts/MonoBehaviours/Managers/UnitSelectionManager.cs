using System.Collections.Generic;
using DotsMovementToolkit;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Physics;
using Unity.Transforms;
using UnityEngine;
using UnityEngine.InputSystem;

// StitchPunk.UI references this assembly, so the menu registers itself here instead of being referenced directly.
public static class VirtualCursorUiRouter
{
    private static readonly System.Collections.Generic.List<System.Func<Vector2, bool>> overUiHandlers =
        new System.Collections.Generic.List<System.Func<Vector2, bool>>();
    private static readonly System.Collections.Generic.List<System.Func<Vector2, bool>> clickHandlers =
        new System.Collections.Generic.List<System.Func<Vector2, bool>>();

    // Set by QuickCommandRadialUI: while the radial is held, clicks pick a wedge, not units.
    public static bool isRadialOpen;

    // Several panels can be live at once (workstation menu, trade letter, HUD buttons); each registers its own pair.
    public static void Register(System.Func<Vector2, bool> isScreenPositionOverUi, System.Func<Vector2, bool> tryClickAtScreenPosition)
    {
        overUiHandlers.Add(isScreenPositionOverUi);
        clickHandlers.Add(tryClickAtScreenPosition);
    }

    public static void Unregister(System.Func<Vector2, bool> isScreenPositionOverUi, System.Func<Vector2, bool> tryClickAtScreenPosition)
    {
        overUiHandlers.Remove(isScreenPositionOverUi);
        clickHandlers.Remove(tryClickAtScreenPosition);
    }

    public static bool IsScreenPositionOverUi(Vector2 screenPosition)
    {
        for (int handlerIndex = 0; handlerIndex < overUiHandlers.Count; handlerIndex++)
        {
            if (overUiHandlers[handlerIndex](screenPosition))
                return true;
        }
        return false;
    }

    public static bool TryClickAtScreenPosition(Vector2 screenPosition)
    {
        for (int handlerIndex = 0; handlerIndex < clickHandlers.Count; handlerIndex++)
        {
            if (clickHandlers[handlerIndex](screenPosition))
                return true;
        }
        return false;
    }
}

public class UnitSelectionManager : RegulatorSingleton<UnitSelectionManager>, IUpdateObserver
{
    private EntityManager entityManager;
    private EntityQuery playerQuery;
    private EntityQuery physicsQuery;
    private EntityQuery selectedMinionsQuery;
    private Entity playerEntity;
    private bool playerEntityResolved;

    public bool IsSelecting { get; private set; }

    private Vector2 selectionStartScreenPosition;
    private bool selectionStartedOverUi;
    private InputAction cycleFormationAction;

    #region Unity Lifecycle

    protected override void Awake()
    {
        base.Awake();
        entityManager = World.DefaultGameObjectInjectionWorld.EntityManager;
        playerQuery   = entityManager.CreateEntityQuery(ComponentType.ReadOnly<Player>());
        physicsQuery  = entityManager.CreateEntityQuery(typeof(PhysicsWorldSingleton));
        EntityQueryBuilder selectedMinionsBuilder = new EntityQueryBuilder(Allocator.Temp).WithAll<Selected, Minion>();
        selectedMinionsQuery = selectedMinionsBuilder.Build(entityManager);
        selectedMinionsBuilder.Dispose();
    }

    private void OnEnable()  => UpdateManager.RegisterObserver(this);
    private void OnDisable() => UpdateManager.UnregisterObserver(this);

    #endregion

    #region Update

    public void ObservedUpdate()
    {
        if (!TryResolvePlayerEntity()) return;

        if (entityManager.IsComponentEnabled<OnSelectPlayerInput>(playerEntity))
        {
            OnSelectPlayerInput selectInput = entityManager.GetComponentData<OnSelectPlayerInput>(playerEntity);
            entityManager.SetComponentEnabled<OnSelectPlayerInput>(playerEntity, false);

            // The virtual cursor is not the OS pointer, so UI Toolkit never sees it; route clicks over the menu
            // ourselves. Select is the left button (CL-D19), so it is the one that presses menu buttons.
            if (!selectInput.isReleased && (VirtualCursorUiRouter.isRadialOpen
                || VirtualCursorUiRouter.TryClickAtScreenPosition(GetCursorScreenPosition())))
            {
                selectionStartedOverUi = true;
            }
            else if (!selectInput.isReleased)
            {
                selectionStartedOverUi = false;
                selectionStartScreenPosition = GetCursorScreenPosition();
                IsSelecting = true;
                DeselectAll();
            }
            else
            {
                if (!selectionStartedOverUi)
                    HandleSelectionComplete();
                selectionStartedOverUi = false;
                IsSelecting = false;
            }
        }

        if (IsSelecting)
        {
            Rect rect = GetSelectionAreaRect();
            entityManager.SetComponentData(playerEntity, new SelectionBoxData
            {
                PositionX = rect.x,
                PositionY = rect.y,
                Width     = rect.width,
                Height    = rect.height,
            });
            entityManager.SetComponentEnabled<SelectionBoxData>(playerEntity, true);
        }
        else
        {
            entityManager.SetComponentEnabled<SelectionBoxData>(playerEntity, false);
        }

        if (entityManager.IsComponentEnabled<OnCommandPlayerInput>(playerEntity))
        {
            // A right click over the menu is swallowed (no minion order) but presses nothing.
            bool clickConsumedByUi = VirtualCursorUiRouter.isRadialOpen
                || VirtualCursorUiRouter.IsScreenPositionOverUi(GetCursorScreenPosition());
            if (!clickConsumedByUi)
                HandleCommand();
            entityManager.SetComponentEnabled<OnCommandPlayerInput>(playerEntity, false);
        }

        InputAction cycleFormationInput = ResolveCycleFormationAction();
        if (cycleFormationInput != null && cycleFormationInput.WasPressedThisFrame())
            CycleFormationForSelectedHordes();
    }

    // Polled rather than wired as a PlayerInput event so the scenes' PlayerInput needs no edit.
    private InputAction ResolveCycleFormationAction()
    {
        if (cycleFormationAction != null) return cycleFormationAction;
        if (PlayerInput.all.Count == 0) return null;
        cycleFormationAction = PlayerInput.all[0].actions.FindAction("ControlUnits/CycleFormation");
        return cycleFormationAction;
    }

    // Unresolved action (asset not updated, no PlayerInput yet) reads as not held.
    private bool IsControlUnitsActionHeld(string actionName)
    {
        if (PlayerInput.all.Count == 0) return false;
        InputAction action = PlayerInput.all[0].actions.FindAction("ControlUnits/" + actionName);
        return action != null && action.IsPressed();
    }

    #endregion

    #region Selection

    private void HandleSelectionComplete()
    {
        Vector2 endPos = GetCursorScreenPosition();
        Rect rect = BuildSelectionRect(selectionStartScreenPosition, endPos);

        if (rect.width + rect.height > 40f)
            SelectInRect(rect);
        else
            SelectAtCursor();
    }

    private void SelectAtCursor()
    {
        if (physicsQuery.IsEmpty) return;
        PhysicsWorldSingleton physics = physicsQuery.GetSingleton<PhysicsWorldSingleton>();
        UnityEngine.Ray ray = Camera.main.ScreenPointToRay(GetCursorScreenPosition());

        RaycastInput rayInput = new RaycastInput
        {
            Start  = ray.origin,
            End    = ray.GetPoint(200f),
            Filter = new CollisionFilter
            {
                BelongsTo    = ~0u,
                CollidesWith = 1u << ConstGameData.UNITS_LAYER,
                GroupIndex   = 0,
            }
        };

        if (!physics.CollisionWorld.CastRay(rayInput, out Unity.Physics.RaycastHit hit)) return;
        if (!entityManager.HasComponent<Minion>(hit.Entity))        return;
        if (!entityManager.IsComponentEnabled<Minion>(hit.Entity))  return;
        if (!entityManager.HasComponent<Selected>(hit.Entity))      return;

        SetSelected(hit.Entity, true);
    }

    private void SelectInRect(Rect rect)
    {
        EntityQuery query = new EntityQueryBuilder(Allocator.Temp)
            .WithAll<Minion, LocalTransform>()
            .WithPresent<Selected>()
            .Build(entityManager);

        NativeArray<Entity>         entities   = query.ToEntityArray(Allocator.Temp);
        NativeArray<LocalTransform> transforms = query.ToComponentDataArray<LocalTransform>(Allocator.Temp);

        for (int entityIndex = 0; entityIndex < entities.Length; entityIndex++)
        {
            Vector2 screenPos = Camera.main.WorldToScreenPoint(transforms[entityIndex].Position);
            if (rect.Contains(screenPos))
                SetSelected(entities[entityIndex], true);
        }

        entities.Dispose();
        transforms.Dispose();
    }

    private void DeselectAll()
    {
        EntityQuery query = new EntityQueryBuilder(Allocator.Temp)
            .WithAll<Selected>()
            .Build(entityManager);

        NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp);

        for (int entityIndex = 0; entityIndex < entities.Length; entityIndex++)
            entityManager.SetComponentEnabled<Selected>(entities[entityIndex], false);

        entities.Dispose();
    }

    private void SetSelected(Entity entity, bool selected)
    {
        entityManager.SetComponentEnabled<Selected>(entity, selected);
    }

    public Rect GetSelectionAreaRect()
    {
        return BuildSelectionRect(selectionStartScreenPosition, GetCursorScreenPosition());
    }

    #endregion

    #region Group Control

    private void CycleFormationForSelectedHordes()
    {
        EntityQuery selectedQuery = new EntityQueryBuilder(Allocator.Temp)
            .WithAll<Selected, Minion, HordeMembership>()
            .Build(entityManager);

        NativeArray<HordeMembership> memberships = selectedQuery.ToComponentDataArray<HordeMembership>(Allocator.Temp);
        NativeHashSet<Entity> visited = new NativeHashSet<Entity>(4, Allocator.Temp);

        for (int membershipIndex = 0; membershipIndex < memberships.Length; membershipIndex++)
        {
            Entity hordeEntity = memberships[membershipIndex].hordeEntity;
            if (hordeEntity == Entity.Null || !visited.Add(hordeEntity)) continue;
            if (!entityManager.HasComponent<Horde>(hordeEntity)) continue;

            Horde horde = entityManager.GetComponentData<Horde>(hordeEntity);
            horde.formationType = (FormationType)(((byte)horde.formationType + 1) % 4);
            horde.needsPathUpdate = true;
            entityManager.SetComponentData(hordeEntity, horde);
        }

        memberships.Dispose();
        visited.Dispose();
    }

    #endregion

    #region Command

    private void HandleCommand()
    {
        // Commands are stamped on each selected minion and consumed one-shot by MinionActionSelectionSystem.
        if (selectedMinionsQuery.IsEmpty) return;

        NativeArray<Entity> minions = selectedMinionsQuery.ToEntityArray(Allocator.Temp);
        try
        {
            DispatchCommand(minions);
        }
        finally
        {
            minions.Dispose();
        }
    }

    private void DispatchCommand(NativeArray<Entity> minions)
    {
        if (IsControlUnitsActionHeld("FollowModifier"))
        {
            ForgetOrderMarks(minions);
            IssueFollowCommand(minions);
            return;
        }

        if (IsControlUnitsActionHeld("StopModifier"))
        {
            ForgetOrderMarks(minions);
            IssueStopCommand(minions);
            return;
        }

        if (IsControlUnitsActionHeld("ReturnModifier"))
        {
            ForgetOrderMarks(minions);
            IssueReturnCommand(minions);
            return;
        }

        if (physicsQuery.IsEmpty) return;

        if (TryIssueCommandOnRaycastTarget(minions)) return;

        Vector3 worldPos = CursorToWorldPosition(GetCursorScreenPosition());

        if (IsControlUnitsActionHeld("HoldModifier"))
        {
            IssueHoldPositionCommand(minions, worldPos);
            MarkOrder(minions, Entity.Null, worldPos, "Hold");
            return;
        }

        IssueMoveCommand(minions, worldPos);
        MarkOrder(minions, Entity.Null, worldPos, "Move");
    }

    // Squads share one colour (OS-D25); a mixed or squadless group is marked neutral.
    private void MarkOrder(NativeArray<Entity> minions, Entity target, Vector3 worldPos, string action)
    {
        List<Entity> orderedUnits = new List<Entity>(minions.Length);
        int sharedSquadIndex = -1;
        for (int minionIndex = 0; minionIndex < minions.Length; minionIndex++)
        {
            orderedUnits.Add(minions[minionIndex]);
            int squadIndex = entityManager.HasComponent<SquadMember>(minions[minionIndex])
                ? entityManager.GetComponentData<SquadMember>(minions[minionIndex]).squadIndex : 0;
            sharedSquadIndex = sharedSquadIndex == -1 || sharedSquadIndex == squadIndex ? squadIndex : 0;
        }
        float4 squadColour = ConstGameData.Squads.GetSquadColour(math.max(sharedSquadIndex, 0));
        OrderMarks.Add(orderedUnits, target, worldPos, action, new Color(squadColour.x, squadColour.y, squadColour.z, 0.95f), Time.realtimeSinceStartup);
    }

    private static void ForgetOrderMarks(NativeArray<Entity> minions)
    {
        List<Entity> units = new List<Entity>(minions.Length);
        for (int minionIndex = 0; minionIndex < minions.Length; minionIndex++) units.Add(minions[minionIndex]);
        OrderMarks.Forget(units);
    }

    // F key → follow player regardless of cursor position.
    private void IssueFollowCommand(NativeArray<Entity> minions)
    {
        // Slot 0 stays the player's own spot, so followers start at slot 1.
        int followOrdinal = 0;
        for (int minionIndex = 0; minionIndex < minions.Length; minionIndex++)
        {
            if (!MinionOrderWriter.TryGiveFollowOrder(entityManager, minions[minionIndex], followOrdinal + 1)) continue;
            followOrdinal++;
            if (entityManager.HasComponent<PlayerUnitBrain>(minions[minionIndex]))
                entityManager.SetComponentEnabled<PlayerUnitBrain>(minions[minionIndex], true);
        }
    }

    // X key → stop: cancel the current behavior and idle.
    private void IssueStopCommand(NativeArray<Entity> minions)
    {
        for (int minionIndex = 0; minionIndex < minions.Length; minionIndex++)
        {
            if (!entityManager.HasComponent<OnMinionStopCommand>(minions[minionIndex])) continue;
            entityManager.SetComponentEnabled<OnMinionStopCommand>(minions[minionIndex], true);
            entityManager.SetComponentEnabled<PlayerUnitBrain>(minions[minionIndex], true);
        }
    }

    // R key → return: one-shot move to the player's current position.
    private void IssueReturnCommand(NativeArray<Entity> minions)
    {
        for (int minionIndex = 0; minionIndex < minions.Length; minionIndex++)
        {
            if (!MinionOrderWriter.TryGiveReturnOrder(entityManager, minions[minionIndex])) continue;
            entityManager.SetComponentEnabled<PlayerUnitBrain>(minions[minionIndex], true);
        }
    }

    private static string CountedZombies(int count, string verbForOne, string verbForMany)
    {
        return count + (count == 1 ? " zombie " + verbForOne : " zombies " + verbForMany);
    }

    // Returns true when the cursor hit a gather, attack or interact target and the command was issued.
    private bool TryIssueCommandOnRaycastTarget(NativeArray<Entity> minions)
    {
        PhysicsWorldSingleton physics = physicsQuery.GetSingleton<PhysicsWorldSingleton>();
        UnityEngine.Ray ray = Camera.main.ScreenPointToRay(GetCursorScreenPosition());

        RaycastInput rayInput = new RaycastInput
        {
            Start  = ray.origin,
            End    = ray.GetPoint(200f),
            Filter = new CollisionFilter
            {
                BelongsTo    = ~0u,
                CollidesWith = 1u << ConstGameData.UNITS_LAYER,
                GroupIndex   = 0,
            }
        };

        if (!physics.CollisionWorld.CastRay(rayInput, out Unity.Physics.RaycastHit hit)) return false;

        Entity target = hit.Entity;

        if (entityManager.HasComponent<CampStore>(target))
        {
            string loadingBlocker = PlayerCargo.WhyBlocked(entityManager, playerEntity, target, false);
            GatherOrderWriter.StoreOrderResult storeOrder =
                GatherOrderWriter.OrderToStore(entityManager, minions, playerEntity, target, loadingBlocker == null);
            string storedName = ResourceNodeFeedbackRules.ResourceUnitName(entityManager.GetComponentData<CampStore>(target).resourceType);
            if (storeOrder.deliveringCount > 0)
                CommandFeedback.Post(CountedZombies(storeOrder.deliveringCount, "delivers", "deliver") + " here. Right-click again to load the caravan");
            if (storeOrder.loadingCount > 0)
            {
                CommandFeedback.Post(CountedZombies(storeOrder.loadingCount, "loads ", "load ") + storedName + " into the caravan");
                MarkOrder(minions, target, hit.Position, "Load");
            }
            if (storeOrder.deliveringCount == 0 && storeOrder.loadingCount == 0)
                CommandFeedback.Post(loadingBlocker ?? "These units cannot load the caravan");
            return true;
        }

        if (entityManager.HasComponent<GeneratorFuel>(target))
        {
            if (!SquadCommandManager.PlayerHasDeployedWorkstation(entityManager, playerEntity))
                CommandFeedback.Post("Park the caravan first: the wood comes from its camp");
            else if (GatherOrderWriter.AssignGeneratorWorker(entityManager, minions, playerEntity, target))
                CommandFeedback.Post("Zombie assigned to the generator");
            else
                CommandFeedback.Post("These units cannot feed a generator");
            return true;
        }

        // A locked or empty node swallows the click so it does not fall through to attack/interact.
        if (SquadCommandManager.TryGetGatherRefusal(entityManager, target, out string gatherRefusal))
        {
            CommandFeedback.Post(gatherRefusal);
            return true;
        }

        // Resource nodes and hostile corpses start a gather job, checked before attack/interact.
        if (SquadCommandManager.IsGatherTarget(entityManager, target))
        {
            if (!SquadCommandManager.PlayerHasDeployedWorkstation(entityManager, playerEntity))
            {
                CommandFeedback.Post("Deploy your workstation first — gatherers need somewhere to deliver.");
            }
            else if (entityManager.HasComponent<Smelter>(target))
            {
                bool workerAssigned = GatherOrderWriter.AssignSmelterWorker(entityManager, minions, playerEntity, target);
                CommandFeedback.Post(workerAssigned ? "Zombie assigned to the smelter" : "These units cannot run a smelter");
            }
            else
            {
                int acceptedCount = 0;
                for (int minionIndex = 0; minionIndex < minions.Length; minionIndex++)
                {
                    if (GatherOrderWriter.StartGather(entityManager, minions[minionIndex], playerEntity, target))
                        acceptedCount++;
                }
                if (acceptedCount == 0) CommandFeedback.Post("These units cannot gather");
                else MarkOrder(minions, target, hit.Position, "Gather");
            }
            return true;
        }
        bool   isHostile = entityManager.HasComponent<Dead>(target)
                        && !entityManager.IsComponentEnabled<Dead>(target)
                        && !entityManager.HasComponent<PlayerImmune>(target)
                        && (!entityManager.HasComponent<Minion>(target)
                            || !entityManager.IsComponentEnabled<Minion>(target));
        // A structure has no Dead (CL-A16), so the rival station needs its own check (CampLoop Phase 7).
        isHostile = isHostile || IsStandingHostileStructure(entityManager, target);

        if (isHostile)
        {
            IssueAttackCommand(minions, target);
            MarkOrder(minions, target, hit.Position, "Attack");
            return true;
        }

        // Right-click interactable entity (non-hostile, non-minion) → interact command.
        if (entityManager.HasComponent<Interaction>(target))
        {
            IssueInteractCommand(minions, target);
            return true;
        }

        return false;
    }

    public static bool IsStandingHostileStructure(EntityManager entityManager, Entity target)
    {
        if (!entityManager.HasComponent<StructureHitRadius>(target) || !entityManager.HasComponent<Health>(target))
            return false;
        if (entityManager.GetComponentData<Health>(target).healthAmount <= 0)
            return false;
        return !entityManager.HasComponent<Faction>(target)
            || entityManager.GetComponentData<Faction>(target).factionType != FactionType.Player;
    }

    // Right-click hostile → attack command (minion retains control even if hit).
    private void IssueAttackCommand(NativeArray<Entity> minions, Entity target)
    {
        for (int minionIndex = 0; minionIndex < minions.Length; minionIndex++)
        {
            if (!MinionOrderWriter.TryGiveAttackOrder(entityManager, minions[minionIndex], target)) continue;
            entityManager.SetComponentEnabled<PlayerUnitBrain>(minions[minionIndex], true);
        }
    }

    private void IssueInteractCommand(NativeArray<Entity> minions, Entity target)
    {
        for (int minionIndex = 0; minionIndex < minions.Length; minionIndex++)
        {
            if (!entityManager.HasComponent<OnMinionInteractCommand>(minions[minionIndex])) continue;
            entityManager.SetComponentData(minions[minionIndex], new OnMinionInteractCommand { targetEntity = target });
            entityManager.SetComponentEnabled<OnMinionInteractCommand>(minions[minionIndex], true);
            entityManager.SetComponentEnabled<PlayerUnitBrain>(minions[minionIndex], true);
        }
    }

    // Shift + right-click on ground → defend position.
    private void IssueHoldPositionCommand(NativeArray<Entity> minions, Vector3 worldPos)
    {
        // Each unit holds its own slot around the click so a group holds a spread, not one point.
        int holdOrdinal = 0;
        for (int minionIndex = 0; minionIndex < minions.Length; minionIndex++)
        {
            if (!entityManager.HasComponent<MinionStandingOrder>(minions[minionIndex])) continue;
            float3 holdAnchor = (float3)worldPos + FormationSlots.RoundedSlotOffset(holdOrdinal, ConstGameData.Minions.FORMATION_DEFAULT_SPACING_METRES);
            holdOrdinal++;
            GatherOrderWriter.EndGather(entityManager, minions[minionIndex]);
            entityManager.SetComponentData(minions[minionIndex], new MinionStandingOrder
            {
                type = StandingOrderType.HoldPosition,
                anchorPosition = holdAnchor,
                engageRadius = 5f,
                lastIssuedDestination = new float3(float.MaxValue),
                lastIssuedTime = -1000,
            });
            if (entityManager.HasComponent<PlayerUnitBrain>(minions[minionIndex]))
                entityManager.SetComponentEnabled<PlayerUnitBrain>(minions[minionIndex], true);
        }
    }

    // Default: move to ground position under the cursor.
    // Each unit gets its own formation slot; whoever arrives first takes the front, so late
    // arrivals never walk through units already standing.
    private void IssueMoveCommand(NativeArray<Entity> minions, Vector3 worldPos)
    {
        NativeList<Entity> movableMinions = new NativeList<Entity>(minions.Length, Allocator.Temp);
        for (int minionIndex = 0; minionIndex < minions.Length; minionIndex++)
        {
            if (!entityManager.HasComponent<OnMinionMoveCommand>(minions[minionIndex])) continue;
            movableMinions.Add(minions[minionIndex]);
        }

        NativeArray<float3> unitPositions = new NativeArray<float3>(movableMinions.Length, Allocator.Temp);
        NativeArray<float> unitSpeeds = new NativeArray<float>(movableMinions.Length, Allocator.Temp);
        NativeArray<float3> slotDestinations = new NativeArray<float3>(movableMinions.Length, Allocator.Temp);
        for (int movableIndex = 0; movableIndex < movableMinions.Length; movableIndex++)
        {
            Entity movableMinion = movableMinions[movableIndex];
            unitPositions[movableIndex] = entityManager.GetComponentData<LocalTransform>(movableMinion).Position;
            unitSpeeds[movableIndex] = entityManager.HasComponent<Movement>(movableMinion)
                ? entityManager.GetComponentData<Movement>(movableMinion).moveSpeed
                : 1f;
        }

        FormationSlots.AssignFrontToBackSlots(unitPositions, unitSpeeds, (float3)worldPos, ConstGameData.Minions.FORMATION_DEFAULT_SPACING_METRES, ref slotDestinations);

        for (int movableIndex = 0; movableIndex < movableMinions.Length; movableIndex++)
        {
            Entity movableMinion = movableMinions[movableIndex];
            entityManager.SetComponentData(movableMinion, new OnMinionMoveCommand { destination = slotDestinations[movableIndex] });
            entityManager.SetComponentEnabled<OnMinionMoveCommand>(movableMinion, true);
            entityManager.SetComponentEnabled<PlayerUnitBrain>(movableMinion, true);
        }
        unitPositions.Dispose();
        unitSpeeds.Dispose();
        slotDestinations.Dispose();

        ShowHordeDestinationMarkers(movableMinions, (float3)worldPos);
        movableMinions.Dispose();
    }

    // OrderMarkerSystem only hides markers; the order issuer is what shows and places them.
    private void ShowHordeDestinationMarkers(NativeList<Entity> commandedMinions, float3 destination)
    {
        const float shownMarkerScale = 1f;
        EntityQuery hordeMarkerQuery = entityManager.CreateEntityQuery(
            ComponentType.ReadOnly<Horde>(), ComponentType.ReadOnly<HordeOrderMarker>());
        NativeArray<Horde> hordes = hordeMarkerQuery.ToComponentDataArray<Horde>(Allocator.Temp);
        NativeArray<HordeOrderMarker> hordeMarkers = hordeMarkerQuery.ToComponentDataArray<HordeOrderMarker>(Allocator.Temp);

        for (int hordeIndex = 0; hordeIndex < hordes.Length; hordeIndex++)
        {
            bool hordeWasCommanded = false;
            for (int minionIndex = 0; minionIndex < commandedMinions.Length; minionIndex++)
            {
                Entity commandedMinion = commandedMinions[minionIndex];
                if (!entityManager.HasComponent<HordeMembership>(commandedMinion)) continue;
                if (entityManager.GetComponentData<HordeMembership>(commandedMinion).hordeId != hordes[hordeIndex].hordeId) continue;
                hordeWasCommanded = true;
                break;
            }
            if (!hordeWasCommanded) continue;

            Entity markerEntity = hordeMarkers[hordeIndex].markerEntity;
            if (markerEntity == Entity.Null || !entityManager.HasComponent<LocalTransform>(markerEntity)) continue;
            LocalTransform markerTransform = entityManager.GetComponentData<LocalTransform>(markerEntity);
            markerTransform.Position = destination;
            markerTransform.Scale = shownMarkerScale;
            entityManager.SetComponentData(markerEntity, markerTransform);
        }

        hordes.Dispose();
        hordeMarkers.Dispose();
        hordeMarkerQuery.Dispose();
    }

    #endregion

    #region Helpers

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

    private Vector2 GetCursorScreenPosition()
    {
        float2 pos = entityManager.GetComponentData<CursorScreenPosition>(playerEntity).Value;
        return new Vector2(pos.x, pos.y);
    }

    private static Rect BuildSelectionRect(Vector2 start, Vector2 end)
    {
        return new Rect(
            Mathf.Min(start.x, end.x),
            Mathf.Min(start.y, end.y),
            Mathf.Abs(end.x - start.x),
            Mathf.Abs(end.y - start.y));
    }

    private static Vector3 CursorToWorldPosition(Vector2 screenPos)
    {
        if (Camera.main == null) return Vector3.zero;
        UnityEngine.Ray ray = Camera.main.ScreenPointToRay(screenPos);
        UnityEngine.Plane groundPlane = new UnityEngine.Plane(Vector3.up, Vector3.zero);
        if (groundPlane.Raycast(ray, out float distance))
            return ray.GetPoint(distance);
        return Vector3.zero;
    }

    #endregion
}
