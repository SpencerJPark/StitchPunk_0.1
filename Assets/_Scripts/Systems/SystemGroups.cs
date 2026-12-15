using DotsAnimationToolkit;
using DotsMovementToolkit;
using Unity.Entities;
using Unity.Physics.Systems;

// ============================================================================================
// SystemGroups.cs — the single manifest for every StitchPunk ComponentSystemGroup.
// Rules (enforced by SystemPlacementConformanceTests in Assets/_Scripts/Tests/):
//   1. Every group is declared in THIS file — never inline next to a system.
//   2. A system file lives in the folder named after the group it updates in.
//   3. Top-level feature groups derive from GameSceneSystemGroup so the GameSceneTag gate
//      lives in ONE place — child systems only declare their own DATA requirements
//      (RequireForUpdate<SomeLibrary> etc.).
// ============================================================================================

// Base for every top-level gameplay feature group: the whole feature updates only when a
// GameSceneTag entity exists (baked via the GameSceneTag prefab in the active subscene).
// When the requirement is unmet the group skips ALL child systems — this is the single
// plug-point for scene gating, and later for per-feature toggle singletons.
// While a SimulationHold singleton exists (frozen behind the title menu) the group is skipped unless it opts in.
public abstract partial class GameSceneSystemGroup : ComponentSystemGroup
{
    protected virtual bool RunsDuringSimulationHold => false;

    // CreateEntityQuery, not GetEntityQuery/SystemAPI: those register the query on the group and change when it runs.
    private EntityQuery simulationHoldQuery;

    protected override void OnCreate()
    {
        base.OnCreate();
        RequireForUpdate<GameSceneTag>();
        simulationHoldQuery = EntityManager.CreateEntityQuery(ComponentType.ReadOnly<SimulationHold>());
    }

    protected override void OnUpdate()
    {
        if (!RunsDuringSimulationHold && !simulationHoldQuery.IsEmptyIgnoreFilter)
        {
            return;
        }
        base.OnUpdate();
    }
}

// --------------------------------------------------------------------------------------------
// World services — NOT scene-gated. Charter: frame-setup infrastructure only — registries,
// spatial hashes, event buses (DamageBusSystem), floating origin. Runs OrderFirst so every
// feature can rely on its singletons being reset/current. Features may READ its singletons;
// it never reads feature state. Anything that is gameplay logic does not belong here.
// --------------------------------------------------------------------------------------------
[UpdateInGroup(typeof(SimulationSystemGroup), OrderFirst = true)]
[UpdateBefore(typeof(PlayerSystemGroup))]
public partial class GameManagerSystemGroup : ComponentSystemGroup { }

// --------------------------------------------------------------------------------------------
// SimulationSystemGroup pipeline:
// GameManager → WorldTime → Weather → Terrain → Player → Cutscene → UtilityAI → MinionActionSelection → ActionSelection → StateMachine → CrowdLife → TravellingCaravan → Item
//   → Movement → Buildings → Trade → PlayerResource → Combat → Health → Design → Animation
// (Adjacent edges below are asserted by SystemGroupOrderTests — keep them explicit.)
// --------------------------------------------------------------------------------------------

// The world clock (Trade_System.md TR-A2): other features (Schedules, shop hours, night spawns) read WorldClock, so
// time is not part of Trade. Derives from GameSceneSystemGroup, so menus and non-game scenes never advance it.
[UpdateInGroup(typeof(SimulationSystemGroup))]
[UpdateAfter(typeof(GameManagerSystemGroup))]
[UpdateBefore(typeof(PlayerSystemGroup))]
public partial class WorldTimeSystemGroup : GameSceneSystemGroup { }

// Weather seam (GrassWeather_System.md GW-D8): blends WeatherChangeRequest signals into the WeatherState singleton that
// WeatherShaderBridge pushes to shader globals. Runs right after the clock, before anything that might read the state.
[UpdateInGroup(typeof(SimulationSystemGroup))]
[UpdateAfter(typeof(WorldTimeSystemGroup))]
[UpdateBefore(typeof(TerrainSystemGroup))]
public partial class WeatherSystemGroup : GameSceneSystemGroup { }

// Tile streaming and the abstract (off-screen) unit tier. Early so a unit that materialises this frame is already active for
// AI and movement, and so tile loads are decided from the focus position before anything moves it.
[UpdateInGroup(typeof(SimulationSystemGroup))]
[UpdateAfter(typeof(WorldTimeSystemGroup))]
[UpdateBefore(typeof(PlayerSystemGroup))]
public partial class TerrainSystemGroup : GameSceneSystemGroup { }

[UpdateInGroup(typeof(SimulationSystemGroup))]
[UpdateAfter(typeof(TerrainSystemGroup))]
[UpdateBefore(typeof(UtilityAISystemGroup))]
public partial class PlayerSystemGroup : GameSceneSystemGroup { }

        [UpdateInGroup(typeof(PlayerSystemGroup), OrderFirst = true)]
        public partial class PlayerInputSystemGroup : ComponentSystemGroup { }

        // Deploy / mount / pack-up of the camp workstation. Reads Target (written in PlayerInput) and
        // must consume E before Narrative/Dialogue/ItemEquip see it (CampLoop_System.md CL-A2).
        [UpdateInGroup(typeof(PlayerSystemGroup))]
        [UpdateAfter(typeof(PlayerInputSystemGroup))]
        [UpdateBefore(typeof(NarrativeSystemGroup))]
        public partial class WorkstationInputSystemGroup : ComponentSystemGroup { }

        // Trade's E-press consumers (the drop-off hand-over). PlayerPickupJob clears OnInteractPlayerInput unconditionally inside
        // ItemEquipSystemGroup, so anything that reads E must run before Item (Gotchas.md).
        [UpdateInGroup(typeof(PlayerSystemGroup))]
        [UpdateAfter(typeof(WorkstationInputSystemGroup))]
        [UpdateBefore(typeof(NarrativeSystemGroup))]
        public partial class TradeInputSystemGroup : ComponentSystemGroup { }

        // On-foot harvest / smelter tending: E-press readers must run before ItemSystemGroup because PlayerPickupJob clears the press there (Gotchas.md).
        [UpdateInGroup(typeof(PlayerSystemGroup))]
        [UpdateAfter(typeof(TradeInputSystemGroup))]
        [UpdateBefore(typeof(NarrativeSystemGroup))]
        public partial class GatherInputSystemGroup : ComponentSystemGroup { }

        [UpdateInGroup(typeof(PlayerSystemGroup))]
        [UpdateAfter(typeof(PlayerInputSystemGroup))]
        [UpdateBefore(typeof(DialogueSystemGroup))]
        public partial class NarrativeSystemGroup : ComponentSystemGroup { }

        [UpdateInGroup(typeof(PlayerSystemGroup))]
        [UpdateAfter(typeof(NarrativeSystemGroup))]
        [UpdateBefore(typeof(PlayerEquipmentSystemGroup))]
        public partial class DialogueSystemGroup : ComponentSystemGroup { }

        [UpdateInGroup(typeof(PlayerSystemGroup), OrderLast = true)]
        public partial class PlayerEquipmentSystemGroup : ComponentSystemGroup { }

// Sits between Player and UtilityAI: a cutscene that starts this frame must gate AI selection
// this same frame, and a request spawned by NarrativeEventManager (a MonoBehaviour Update, i.e.
// before SimulationSystemGroup) is consumed the same frame it is created.
[UpdateInGroup(typeof(SimulationSystemGroup))]
[UpdateAfter(typeof(PlayerSystemGroup))]
[UpdateBefore(typeof(UtilityAISystemGroup))]
public partial class CutsceneSystemGroup : GameSceneSystemGroup { }

[UpdateInGroup(typeof(SimulationSystemGroup))]
[UpdateBefore(typeof(StateMachineSystemGroup))]
public partial class UtilityAISystemGroup : GameSceneSystemGroup { }

        [UpdateInGroup(typeof(UtilityAISystemGroup))]
        [UpdateBefore(typeof(UtilityAwarenessSystemGroup))]
        public partial class UtilityMotivationSystemGroup : ComponentSystemGroup { }

        [UpdateInGroup(typeof(UtilityAISystemGroup))]
        public partial class UtilityAwarenessSystemGroup : ComponentSystemGroup { }

[UpdateInGroup(typeof(SimulationSystemGroup))]
[UpdateAfter(typeof(UtilityAISystemGroup))]
[UpdateBefore(typeof(ActionSelectionSystemGroup))]
public partial class MinionActionSelectionSystemGroup : GameSceneSystemGroup { }

// Decide: scores the options UtilityAI + MinionActionSelection offered, commits one winner per unit,
// then arbitrates exclusive targets. StateMachine only executes what was decided here.
[UpdateInGroup(typeof(SimulationSystemGroup))]
[UpdateAfter(typeof(MinionActionSelectionSystemGroup))]
[UpdateBefore(typeof(StateMachineSystemGroup))]
public partial class ActionSelectionSystemGroup : GameSceneSystemGroup { }

[UpdateInGroup(typeof(SimulationSystemGroup))]
[UpdateBefore(typeof(ItemSystemGroup))]
public partial class StateMachineSystemGroup : GameSceneSystemGroup { }

        [UpdateInGroup(typeof(StateMachineSystemGroup))]
        public partial class ActionExecutionSystemGroup : ComponentSystemGroup { }

// Living Humans flavour (conversation beats, intoxication, emote timers). After decisions/execution so it reacts to this frame's StateMachine; before items/movement.
[UpdateInGroup(typeof(SimulationSystemGroup))]
[UpdateAfter(typeof(StateMachineSystemGroup))]
[UpdateBefore(typeof(TravellingCaravanSystemGroup))]
public partial class CrowdLifeSystemGroup : GameSceneSystemGroup { }

// NPC-driven caravans (TravellingCaravans_System.md): itinerary, road following, yielding and threat response. After the
// brains so a crew's fight or flight is known; before Movement, which reads the steer these systems write.
[UpdateInGroup(typeof(SimulationSystemGroup))]
[UpdateAfter(typeof(CrowdLifeSystemGroup))]
[UpdateBefore(typeof(ItemSystemGroup))]
public partial class TravellingCaravanSystemGroup : GameSceneSystemGroup { }

[UpdateInGroup(typeof(SimulationSystemGroup))]
[UpdateBefore(typeof(MovementSystemGroup))]
public partial class ItemSystemGroup : GameSceneSystemGroup { }

        [UpdateInGroup(typeof(ItemSystemGroup), OrderFirst = true)]
        public partial class ItemEquipSystemGroup : ComponentSystemGroup { }

        [UpdateInGroup(typeof(ItemSystemGroup))]
        [UpdateAfter(typeof(ItemEquipSystemGroup))]
        public partial class ThrownItemSystemGroup : ComponentSystemGroup { }

// MovementSystemGroup itself (and its four sub-groups) now lives in the DOTS Movement
// Toolkit package (DotsMovementToolkit.MovementSystemGroup) — see the `using` above. A
// package group can't derive from this file's GameSceneSystemGroup or carry attributes
// declared from game code, so the game-relative edges below live on ITEM/BUILDINGS instead.
[UpdateInGroup(typeof(SimulationSystemGroup))]
[UpdateAfter(typeof(MovementSystemGroup))]
[UpdateBefore(typeof(TradeSystemGroup))]
public partial class BuildingsSystemGroup : GameSceneSystemGroup { }

// Weekly orders by carrier pigeon (Trade_System.md). After Buildings so units the workstation finished this frame
// count for a hand-over; before PlayerResource so a payout reaches the HUD the same frame.
[UpdateInGroup(typeof(SimulationSystemGroup))]
[UpdateAfter(typeof(BuildingsSystemGroup))]
[UpdateBefore(typeof(PlayerResourceSystemGroup))]
public partial class TradeSystemGroup : GameSceneSystemGroup { }

// Applies the player's ResourceChangeRequest deltas. After Buildings so producers/spenders queued
// this frame (workstation, reviver) land this frame; before Combat so later groups read settled stock.
[UpdateInGroup(typeof(SimulationSystemGroup))]
[UpdateAfter(typeof(TradeSystemGroup))]
[UpdateBefore(typeof(CombatSystemGroup))]
public partial class PlayerResourceSystemGroup : GameSceneSystemGroup { }

[UpdateInGroup(typeof(SimulationSystemGroup))]
[UpdateBefore(typeof(HealthSystemGroup))]
public partial class CombatSystemGroup : GameSceneSystemGroup { }

        [UpdateInGroup(typeof(CombatSystemGroup))]
        [UpdateBefore(typeof(CombatReactionSystemGroup))]
        public partial class CombatExecutionSystemGroup : ComponentSystemGroup { }

        [UpdateInGroup(typeof(CombatSystemGroup))]
        [UpdateAfter(typeof(CombatExecutionSystemGroup))]
        public partial class CombatReactionSystemGroup : ComponentSystemGroup { }

[UpdateInGroup(typeof(SimulationSystemGroup))]
[UpdateBefore(typeof(AnimationSystemGroup))]
public partial class HealthSystemGroup : GameSceneSystemGroup { }

// Runs after health/revive (so a conversion can re-skin) and before animation (so the image-index
// push in AnimationExecutionSystemGroup picks up the change the same frame). Home of DesignChangeSystem.
[UpdateInGroup(typeof(SimulationSystemGroup))]
[UpdateAfter(typeof(HealthSystemGroup))]
[UpdateBefore(typeof(AnimationSystemGroup))]
public partial class DesignSystemGroup : GameSceneSystemGroup { }

// AnimationToolkitSystemGroup lives in the DOTS Animation Toolkit package (no ordering edges of
// its own — see DotsAnimationToolkit.AnimationToolkitSystemGroup's remarks). The game orders
// against it here so commands this group issues this frame apply this frame.
[UpdateInGroup(typeof(SimulationSystemGroup))]
[UpdateBefore(typeof(AnimationToolkitSystemGroup))]
public partial class AnimationSystemGroup : GameSceneSystemGroup { }

        // OrderFirst was load-bearing against AnimationExecutionSystemGroup (OrderLast), which is
        // gone with the legacy read-side systems — kept as documentation that this group is meant
        // to run before whatever else ends up in AnimationSystemGroup.
        [UpdateInGroup(typeof(AnimationSystemGroup), OrderFirst = true)]
        public partial class AnimationAssignmentSystemGroup : ComponentSystemGroup { }

// --------------------------------------------------------------------------------------------
// LateSimulationSystemGroup pipeline: Spawn → SpawnInit → Sound → Despawn → Save
// Ragdoll is no longer a game-side LateSimulation group — the toolkit's AnimationToolkitRagdollSystemGroup
// runs earlier, inside SimulationSystemGroup's AnimationToolkitPresentationSystemGroup (see
// AnimationToolkitSystemGroups.cs), ordered after BillboardResolveSystem and before SocketResolveSystem.
// --------------------------------------------------------------------------------------------

[UpdateInGroup(typeof(LateSimulationSystemGroup))]
[UpdateBefore(typeof(SpawnInitSystemGroup))]
public partial class SpawnSystemGroup : GameSceneSystemGroup { }

[UpdateInGroup(typeof(LateSimulationSystemGroup))]
[UpdateBefore(typeof(DespawnSystemGroup))]
public partial class SpawnInitSystemGroup : GameSceneSystemGroup { }

// Gathers/culls requested sounds late (after all gameplay + spawn-init has emitted them) and writes
// the ResolvedVoices + WorldMood + MusicState singletons the AudioManager reads each LateUpdate.
[UpdateInGroup(typeof(LateSimulationSystemGroup))]
[UpdateAfter(typeof(SpawnInitSystemGroup))]
[UpdateBefore(typeof(DespawnSystemGroup))]
public partial class SoundSystemGroup : GameSceneSystemGroup { }

[UpdateInGroup(typeof(LateSimulationSystemGroup))]
public partial class DespawnSystemGroup : GameSceneSystemGroup { }

// Tile scene load/unload, inside the fixed step right before physics rebuilds. Unloading releases the tile's collider blob, and the
// physics world is only rebuilt on a fixed step, so unloading anywhere else leaves a stale world that ray casts (UnitGravityJob) read freed blobs from.
[UpdateInGroup(typeof(FixedStepSimulationSystemGroup))]
[UpdateBefore(typeof(PhysicsSystemGroup))]
public partial class TerrainStreamingSystemGroup : GameSceneSystemGroup
{
    // Streaming keeps loading the world behind the title menu.
    protected override bool RunsDuringSimulationHold => true;
}

// Runs last in LateSimulationSystemGroup — all spawns, despawns, and game logic are settled.
[UpdateInGroup(typeof(LateSimulationSystemGroup), OrderLast = true)]
public partial class SaveSystemGroup : GameSceneSystemGroup
{
    // The save group must commit a preloaded moment during the hold.
    protected override bool RunsDuringSimulationHold => true;
}
