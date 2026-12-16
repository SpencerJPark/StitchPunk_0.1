// The squad radial's commands (CampLoop Phase 3; Gather added in Phase 4). Append only.
public enum QuickCommandType : byte { None, Follow, Hold, AttackTarget, Return, Gather }

// What a number key does, given the selection and modifiers (SquadRules.ResolveNumberKey).
public enum SquadKeyAction : byte { None, AssignSelectionToSquad, SwitchToSquad }

// A minion's persistent order, re-applied every frame until another order replaces it (CampLoop CL-D21).
public enum StandingOrderType : byte { None, FollowCommander, HoldPosition }

// Where a gathering minion is in its harvest -> carry -> deposit loop (CampLoop Phase 4).
// TendingSmelter (at or walking to it) and SmelterStorageTrip are an assigned smelter worker's (OS-D33, MinionSmelterWorkSystem).
// LoadingAtStore and CarryingToCaravan are a zombie loading the caravan from a store (OS-D37, MinionCaravanLoadSystem).
// TendingGenerator and GeneratorStorageTrip are the zombie feeding a wood generator (CampPower_System.md, MinionGeneratorWorkSystem).
// MindingShop is a zombie left in charge of the player's shop (Shops_System.md, MinionShopWorkSystem).
public enum GatherPhase : byte { None, ToNode, Harvesting, ToStation, TendingSmelter, SmelterStorageTrip, LoadingAtStore, CarryingToCaravan, MindingShop, TendingGenerator, GeneratorStorageTrip }
