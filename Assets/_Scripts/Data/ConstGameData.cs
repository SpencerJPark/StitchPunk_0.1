// The game's main tuning file: every hard-coded feel, look, balance and budget number lives here, grouped by feature.
// Numbers are const so Burst inlines them; colours are static readonly (C# has no const Color). Change a value and recompile.
// Per-save designer values (animationFrameRate, etc.) live in GameSettings / GameDataAuthoring instead.
public static class ConstGameData
{
    // Physics layers
    public const int DEFAULT_LAYER           = 0;
    public const int GROUND_LAYER            = 3;
    public const int UNITS_LAYER             = 6;
    public const int STRUCTURES_LAYER        = 7;
    public const int WALLS_LAYER             = 8;
    public const int PATHFINDING_HEAVY_LAYER = 9;
    public const int OBJECTS_LAYER           = 10;
    public const int OUTLINE_LAYER           = 11;
    public const int INTERACTABLE_LAYER      = 12;

    // AI
    public const int SCORING_CURVE_RESOLUTION = 32;

    // Pathfinding costs
    public const byte WALL_COST    = byte.MaxValue;
    public const byte HEAVY_COST   = 50;
    public const byte DEFAULT_COST = 1;
    public const byte STAIR_COST   = 2;

    public static class Display
    {
        // Frame rate lock used until the player picks one in Settings > Video. -1 = uncapped. Unity ignores it while VSync is on.
        public const int TARGET_FRAME_RATE = -1;
    }

    public static class Outlines
    {
        // Screen-space edge outline on world geometry (RobertsCrossRenderFeature).
        public const float WORLD_EDGE_OUTLINE_THICKNESS  = 1f;
        public const float WORLD_EDGE_OUTLINE_MULTIPLIER = 1f;
        public const float WORLD_EDGE_DEPTH_THRESHOLD    = 0.1f;
        public const float WORLD_EDGE_NORMAL_THRESHOLD   = 0.3f;
        public static readonly UnityEngine.Color WORLD_EDGE_OUTLINE_COLOUR = new UnityEngine.Color(0f, 0f, 0f, 1f);

        // Silhouette outline around units on the outline layer (SilhouetteOutlineFeature).
        public const float SILHOUETTE_OUTLINE_THICKNESS = 10f;
        public const float SILHOUETTE_EDGE_THRESHOLD    = 0.732f;
        // Fraction of the thickness drawn as the hard inner line; the rest fades out as a glow.
        public const float SILHOUETTE_INNER_LINE_WIDTH  = 0.1f;
        public const float SILHOUETTE_OUTER_GLOW_OPACITY = 0.446f;
        public static readonly UnityEngine.Color SILHOUETTE_OUTLINE_COLOUR = new UnityEngine.Color(1f, 1f, 1f, 1f);

        // Per-unit sprite outline baked by OutlineAuthoring.
        public const float UNIT_SPRITE_OUTLINE_WIDTH = 2f;
        public static readonly UnityEngine.Color UNIT_SPRITE_OUTLINE_COLOUR = new UnityEngine.Color(1f, 1f, 1f, 1f);

        // Upper clamp on a ground plant's outline. The distance atlas holds 4 texels of spread; past that the outline runs off the end of the field.
        public const float GROUND_PLANT_WIDEST_OUTLINE_IN_ATLAS_TEXELS = 3.5f;
    }

    public static class Shadows
    {
        // CachedSunShadowCache
        public const float INNERMOST_RING_WIDTH_METRES = 64f;
        public const float LOWEST_CASTER_HEIGHT_METRES = -60f;
        public const float HIGHEST_CASTER_HEIGHT_METRES = 260f;
        public const float RING_EDGE_FADE_FRACTION = 0.1f;
        public const float SUN_ANGLE_TOLERANCE_DEGREES = 0.25f;
        // Inner rings sit inside the resident tiles and draw the real ground and walls; outer rings draw the stand-in's hills.
        public const int RINGS_THAT_DRAW_REAL_GROUND = 2;
        // A tile streams in over several frames; one redraw after it settles covers the burst.
        public const int FRAMES_STILL_CASTERS_MUST_SETTLE = 8;
        public const int LONGEST_WAIT_FOR_SETTLING_FRAMES = 40;
        public const int FRAMES_BETWEEN_SUN_SEARCHES = 30;

        // ZoomedShadowRange
        // The zoomed camera looks across the ground; the top of the screen is about this many focus-distances away.
        public const float SHADOW_REACH_PER_FOCUS_DISTANCE = 2.4f;
        // Fraction of the focus distance that is still air above the nearest visible ground.
        public const float EMPTY_AIR_FRACTION_OF_FOCUS_DISTANCE = 0.5f;
        public const float TWO_CASCADES_FROM_DISTANCE_MULTIPLE = 2f;
        public const float ONE_CASCADE_FROM_DISTANCE_MULTIPLE = 5f;

        // CachedShadowRingMath
        public const float RING_WIDTH_GROWTH_PER_RING = 4f;
        // A receiver standing above the ground plane sits further out in light space than the ground under it.
        public const float VIEW_EXTENT_MARGIN = 1.15f;
        public const float LARGEST_RECENTRE_FRACTION_OF_WIDTH = 0.25f;
        public const float SMALLEST_RECENTRE_FRACTION_OF_WIDTH = 1f / 32f;
        public const float LOWEST_SUN_DESCENT_PER_METRE = 0.05f;
        public const float DEPTH_BIAS_TEXELS = 1.5f;
        public const float NORMAL_BIAS_TEXELS = 1.5f;
    }

    public static class Grass
    {
        // GrassCarpetRenderer
        public const float INPUT_CHECK_INTERVAL_SECONDS = 0.5f;
        // The ring grows several times over while the camera pulls back; at the normal rate it took five seconds to fill.
        public const int MAX_JOBS_STARTED_PER_FRAME_WHILE_ZOOMING_OUT = 10;
        public const int MAX_JOBS_STARTED_PER_FRAME = 2;
        public const float ZOOM_OUT_RETURN_TIMEOUT_SECONDS = 3f;
        public const float ZOOM_OUT_RETURNED_DISTANCE_TOLERANCE = 1.15f;
        // Wheat cards snap onto rows, so a card can sit a little outside its chunk's square.
        public const float CHUNK_TILE_DEPENDENCY_MARGIN_METRES = 2f;

        // GrassTrampleFieldRenderer
        public const float FAR_VIEW_FOCUS_RAY_MAX_DISTANCE_METRES = 2000f;
        public const float FOCUS_RAY_MAX_DISTANCE_METRES = 120f;
        public const float MAX_STEP_DELTA_SECONDS = 0.5f;

        // GroundPlantScale
        public const float GROUND_PLANT_MAX_SIZE_MULTIPLIER = 16f;
        public const float GROUND_PLANT_MIN_ZOOM_SHARE = 0.001f;
        public const float GROUND_PLANT_MINIMUM_REFERENCE_DISTANCE_METRES = 40f;

        // GrassTrampleLayers
        public const float CLOSE_WINDOW_SIZE_METRES = 64f;
        public const float FAR_WINDOW_SIZE_METRES = 256f;
        // Share of the close window, measured in from each edge, over which the sample cross-fades from the close mask to the far one.
        public const float CLOSE_EDGE_BAND_SHARE = 0.1f;

        // GrassTrampleWindow
        public const float DEFAULT_WINDOW_SIZE_METRES = 128f;

        // GrassTrampleStampAuthoring
        public const float TRAMPLE_STAMP_DEFAULT_RADIUS_METRES = 0.6f;
    }

    public static class Weather
    {
        // WorldAtmosphereDriver
        public const float WEATHER_EASE_PER_SECOND = 0.4f;
        public const float RAIN_BOX_METRES_AT_GROUND = 70f;
        public const float RAIN_BOX_METRES_ZOOMED_OUT = 900f;
        public const float RAIN_FALL_METRES_PER_SECOND = 45f;
        public const float RAIN_LIFETIME_SECONDS = 0.7f;
        public const float RAIN_MAXIMUM_PER_SECOND = 9000f;
        public const float RAIN_PARTICLES_PER_SECOND_AT_FULL_RAIN = 6500f;
        public const float RAIN_WIND_METRES_PER_SECOND = 12f;
        // Camera height at which lightning strikes land at lightningStrikeRadiusMetres; strikes scale with height from here.
        public const float LIGHTNING_BOLT_REFERENCE_CAMERA_HEIGHT_METRES = 80f;

        // LightningStrikeMath
        // Sideways kink as a fraction of the segment being split; the same at every level, so the channel is jagged at every zoom.
        public const float LIGHTNING_CHANNEL_ROUGHNESS = 0.35f;
        // Kinks, lean and forks go mostly along the camera's sideways axis: an offset toward or away from the camera is invisible on screen.
        public const float LIGHTNING_DEPTH_OFFSET_FRACTION = 0.25f;
        public const float LIGHTNING_SIDEWAYS_LEAN_FRACTION = 0.3f;
        public const float LIGHTNING_MAX_LEAN_FRACTION_OF_CLOUD_HEIGHT = 0.25f;
        // Forks start low on the main channel so a camera framing the strike point sees them (owner look note 2026-12-15).
        public const float LIGHTNING_FORK_ROOTS_WITHIN_LOWEST_FRACTION = 0.4f;
        public const float LIGHTNING_FIRST_FORK_ROOT_WITHIN_LOWEST_FRACTION = 0.25f;
        public const float LIGHTNING_FORK_MIN_LENGTH_FRACTION_OF_CLOUD_HEIGHT = 0.04f;
        public const float LIGHTNING_FORK_MAX_LENGTH_FRACTION_OF_CLOUD_HEIGHT = 0.14f;
        public const float LIGHTNING_FORK_MIN_DOWN_ANGLE_DEGREES = 25f;
        public const float LIGHTNING_FORK_MAX_DOWN_ANGLE_DEGREES = 60f;

        // LightningBoltRenderer
        public const float LIGHTNING_MAIN_CHANNEL_CLOUD_WIDTH_FACTOR = 0.7f;
        public const float LIGHTNING_MAIN_CHANNEL_GROUND_WIDTH_FACTOR = 1f;
        public const float LIGHTNING_FORK_ROOT_WIDTH_FACTOR = 0.6f;
        public const float LIGHTNING_FORK_TIP_WIDTH_FACTOR = 0.25f;

        // WeatherWetnessSystem
        public const float WET_GROUND_DEFAULT_SECONDS_TO_SOAK_IN_FULL_RAIN = 90f;
        public const float WET_GROUND_DEFAULT_SECONDS_TO_DRY_OUT = 300f;
    }

    public static class Performance
    {
        // JobWorkerRule
        public const int JOB_FEWEST_WORKERS = 2;
        public const int JOB_MOST_WORKERS = 8;
    }

    public static class CameraView
    {
        // CoatMenuController
        public const float COAT_MENU_MAXIMUM_STRATEGIC_MIX_FOR_OPENING_01 = 0.05f;

        // StrategicLodDriver
        // The target already follows the eased zoom, so this only rounds off kinks; a real-time lock (cutscene) eases in more gently.
        public const float WORLD_TIME_FOLLOW_SMOOTHING_PER_SECOND = 6f;
        public const float WORLD_TIME_LOCKED_SMOOTHING_PER_SECOND = 3f;
        public const float MOST_FIXED_STEPS_PER_FRAME = 2f;

        // StrategicRigDriver
        public const float TILT_SHIFT_BAND_HALF_HEIGHT = 0.18f;
        public const float TILT_SHIFT_FALLOFF = 0.40f;
        public const float TILT_SHIFT_MAX_PIXELS = 12f;

        // CameraVisibilitySystem
        // Hysteresis: visible inside radius + ENABLE, invisible only outside radius + DISABLE (stops edge flicker).
        public const float CAMERA_VISIBILITY_ENABLE_PADDING_METRES = 5f;
        public const float CAMERA_VISIBILITY_DISABLE_PADDING_METRES = 10f;
        // How far outside the view's side planes a unit still counts as on screen (its body, its shadow, one stale frame).
        // Measured square to the plane: the close view's top and bottom planes lie shallow to the ground, so 7 m here was
        // 15 m of ground and kept 990 of 1,000 units "on screen".
        public const float METRES_OUTSIDE_THE_VIEW_TO_BECOME_VISIBLE = 2f;
        public const float METRES_OUTSIDE_THE_VIEW_TO_STAY_VISIBLE = 3f;
        // A wagon is 7 m long and drawn up to 2x, so it needs more slack than a unit.
        public const float METRES_OUTSIDE_THE_VIEW_FOR_A_VEHICLE_TO_BECOME_VISIBLE = 6f;
        public const float METRES_OUTSIDE_THE_VIEW_FOR_A_VEHICLE_TO_STAY_VISIBLE = 8f;

        // FarViewRealGroundGateSystem
        // A tile streaming in changes the shared component count several frames running; one scan covers the burst.
        public const int FAR_VIEW_FRAMES_BETWEEN_SCANS = 15;
        // A material that never loads (a deleted asset) must not keep the scan running forever.
        public const int FAR_VIEW_RETRY_SCANS_AFTER_COUNT_CHANGE = 40;

        // FarViewSmallThingCullSystem
        public const float FAR_VIEW_SMALLEST_DRAWN_SIZE_PIXELS = 2f;

        // CoatMenuMath
        public const int COAT_MENU_CURRENCY_AT_WHICH_PURSE_IS_FULL = 500;

        // DollhouseViewMath
        public const float DOLLHOUSE_FADE_SECONDS = 0.25f;

        // UnitBodyLodRules
        // At the close zoom the screen shows about 20 m around the player, so the first band is everything on screen.
        public const float UNIT_BODY_LOD_LEVEL_1_FROM_METRES = 25f;
        public const float UNIT_BODY_LOD_LEVEL_2_FROM_METRES = 50f;
        public const float UNIT_BODY_LOD_LEVEL_3_FROM_METRES = 90f;
        // StrategicRigDriver's mix: 0 is the close view, 1 is fully zoomed out.
        public const float UNIT_BODY_LOD_LEVEL_1_FROM_STRATEGIC_MIX = 0.15f;
        public const float UNIT_BODY_LOD_LEVEL_2_FROM_STRATEGIC_MIX = 0.45f;
        public const float UNIT_BODY_LOD_LEVEL_3_FROM_STRATEGIC_MIX = 0.8f;
    }

    public static class World
    {
        // RaidWaveSystem
        public const float RAIDER_SPREAD_RADIANS = 0.15f;
        // One more raider every this many raids, up to the limit (OpenWorldSlice Phase 4)
        public const int RAIDS_PER_EXTRA_RAIDER = 2;
        public const int MOST_RAIDERS_PER_WAVE = 12;

        // RivalStationPayoffSystem (OpenWorldSlice OS-D19): scrap from the wreck itself, on top of the rival's unspent budget
        public const int RIVAL_WRECK_SCRAP = 24;
        public const int RIVAL_LOOT_SCRAP_PER_PILE = 6;
        public const float RIVAL_LOOT_RING_METRES = 4.5f; // outside the ruin, so every pile can be reached

        // RivalSummonSystem
        public const float RIVAL_ZOMBIE_SPACING_METRES = 1.2f; // a row across the spawn point so they do not stack

        // CorpseCellSystem
        public const float CORPSE_CELL_SIZE_METRES = 2f;

        // FloatingWorldOriginSystem
        public const double FLOATING_ORIGIN_CHECK_INTERVAL_SECONDS = 10.0;
        public const float FLOATING_ORIGIN_MAX_DISTANCE_METRES = 500f; // world units

        // InteractionSpatialHashSystem
        public const float INTERACTION_HASH_CELL_SIZE_METRES = 20f;

        // TerrainFloorSafetySystem
        public const float FLOOR_SAFETY_SINK_TOLERANCE_METRES = 0.5f;

        // TerrainStreamingSystem
        public const float STREAMING_LOAD_AHEAD_SECONDS = 4f;
        public const float STREAMING_MAX_LOAD_AHEAD_METRES = 150f;
        public const float STREAMING_TELEPORT_METRES = 50f;

        // AbstractArrivalSystem
        public const double ABSTRACT_ARRIVAL_SCAN_INTERVAL_SECONDS = 1.0;

        // AbstractTransitionSystem and SimulationTierAssignmentSystem
        public const uint UNIT_CHECK_FRAME_INTERVAL = 10;

        // AbstractTransitionSystem
        public const float ABSTRACT_GROUND_PROBE_HEIGHT_METRES = 50f;
        public const float ABSTRACT_GROUND_PROBE_DEPTH_METRES = 300f;
        public const float ABSTRACT_FALLBACK_SPEED_METRES_PER_SECOND = 1f;
        public const float ABSTRACT_ARRIVAL_STOPPING_DISTANCE_METRES = 0.5f;

        // HarvestedNodeRestoreSystem
        public const double HARVESTED_NODE_RESTORE_CHECK_INTERVAL_SECONDS = 1.0;

        // SimulationTierAssignmentSystem
        public const float TIER_PROMOTION_HOLD_SECONDS = 10f;

        // TerrainSpawnSystem
        public const int MAX_MARKER_UNITS_PER_TILE = 64;

        // DoorStateMachine
        public const float DOOR_EASE_OVERSHOOT = 2.2f;

        // RoadGraphQuery
        public const float ROAD_MAX_SNAP_DISTANCE_METRES = 30f;
    }

    public static class Player
    {
        // PlayerRollVisualSystem
        public const float ROLL_WIND_UP_FRACTION = 0.08f;
        public const float ROLL_WIND_UP_SQUASH = 0.2f;
        public const float ROLL_MID_STRETCH = 0.12f;
        public const float ROLL_LANDING_SQUASH = 0.15f;

        // PlayerMeleeArcHitSystem
        public const float MELEE_DEFAULT_ARC_HALF_ANGLE_DEGREES = 70f;

        // PlayerDamageRulesSystem
        public const float MELEE_SOURCE_POSITION_TOLERANCE_SQUARED = 0.75f * 0.75f;

        // PlayerDeathSystem
        public const float FALLBACK_DEATH_TO_GAME_OVER_SECONDS = 1.5f;

        // PlayerGunFireSystem
        public const float FALLBACK_PLAYER_PROJECTILE_RANGE_METRES = 20f;
        public const float GUN_FALLBACK_ASSIST_HALF_ANGLE_DEGREES = 12f;
        public const float FALLBACK_MUZZLE_HEIGHT_METRES = 1f;
        public const float FALLBACK_MUZZLE_FORWARD_OFFSET_METRES = 0.5f;
        public const float GUN_TRAUMA_PISTOL = 0.1f;
        public const float GUN_TRAUMA_RIFLE = 0.15f;
        public const float GUN_TRAUMA_BLUNDERBUSS = 0.3f;
        public const float GUN_TRAUMA_POWER_SHOT = 0.35f;

        // PlayerBodyBlockSystem
        // Roughly a unit capsule's mid-height, so the overlap sphere meets the capsule, not the floor.
        public const float BODY_BLOCK_OVERLAP_HEIGHT_METRES = 0.9f;

        // MovementCommands.RunApproach
        // How far outside the player's body block an attacker stops. A punch lands at 1.2 m and the block ends at 1.0 m.
        public const float APPROACH_STOPS_OUTSIDE_BODY_BLOCK_METRES = 0.1f;

        // PlayerLungeMoveSystem
        // Far enough that UnitMoverSystem never "arrives" mid-lunge; the per-frame speed caps the step.
        public const float LUNGE_TARGET_LOOKAHEAD_METRES = 50f;

        // PlayerRollMoveSystem
        // Far enough that UnitMoverSystem never "arrives" mid-roll; the per-frame speed caps the step.
        public const float ROLL_TARGET_LOOKAHEAD_METRES = 50f;

        // PlayerBandageSystem
        public const int FOOD_HEALS_HALF_HEARTS = 1;
        public const float BANDAGE_CHANNEL_MOVE_SPEED_MULTIPLIER = 0.4f;

        // PlayerAimSystem
        public const float AIM_MINIMUM_INPUT_LENGTH_SQUARED = 0.01f;
        public const float AIM_MINIMUM_CURSOR_DISTANCE_SQUARED = 0.01f;

        // PlayerAttackSystem
        public const float CHARGE_MOVE_SPEED_MULTIPLIER = 0.5f;
        // A target nearer than this fraction of the attack range shortens the lunge so it stops this fraction short of it.
        public const float LUNGE_SHORTEN_WITHIN_FRACTION_OF_RANGE = 0.6f;
        public const float LUNGE_KEEP_GAP_FRACTION_OF_RANGE = 0.3f;
        public const float COMBO_STEP_ONE_ANIMATION_SPEED = 1.15f;
        public const float COMBO_STEP_TWO_ANIMATION_SPEED = 1.25f;
        public const float COMBO_STEP_THREE_ANIMATION_SPEED = 1.0f;
        public const float HEAVY_ANIMATION_SPEED = 0.8f;

        // PlayerCombatTargetingSystem
        public const float TARGETING_FALLBACK_ASSIST_RANGE_METRES = 5f;
        public const float TARGETING_FALLBACK_ASSIST_HALF_ANGLE_DEGREES = 60f;

        // PlayerTargetingSystem
        public const float PLAYER_TARGETING_RANGE_METRES = 5f;
        // A body or sack this close is picked over anything else, even when leaning on the caravan
        public const float BODY_TARGETED_FIRST_WITHIN_METRES = 1.5f;

        // WorkstationPlacementSystem
        public const float WORKSTATION_PLACEMENT_DISTANCE_IN_FRONT_OF_PLAYER_METRES = 3f;
        public const float WORKSTATION_PLACEMENT_RAY_HALF_HEIGHT_METRES = 5f;
        public const float WORKSTATION_MINIMUM_SURFACE_NORMAL_Y = 0.8f;
        public const float WORKSTATION_MINIMUM_DISTANCE_TO_OTHER_WORKSTATION_METRES = 6f;
    }

    public static class Combat
    {
        // Muzzle speed used when a gun's item data has no projectile speed (AI and player guns alike).
        public const float FALLBACK_PROJECTILE_SPEED = 25f;

        // DamageEventSystem: how much of a raider's hit the player's caravan takes. Four raiders need about 90 s for its 200 health; at 1 it was 10 s.
        public const float RAID_DAMAGE_SHARE_TO_WORKSTATION = 0.08f;

        // FakeRagdollPoseSystem
        public const float FAKE_RAGDOLL_FLAIL_RADIANS_PER_SECOND = 11f;
        public const float FAKE_RAGDOLL_LYING_FLAIL_STRENGTH = 0.35f;
        public const float FAKE_RAGDOLL_LYING_FLAIL_FADE_SECONDS = 0.5f;

        // WindUpPresentationSystem
        public const float WIND_UP_FLASH_MAX = 0.55f;
        public const float WIND_UP_SCALE_MAX = 1.10f;
        public const float HURT_BLINK_HERTZ = 10f;
        public const float HURT_BLINK_ALPHA = 0.55f;

        // AttackRequestSystem
        // Lunge tolerance: absorbs repath jitter after the action system confirmed range; a fled target still whiffs.
        public const float ATTACK_HIT_RANGE_MULTIPLIER = 1.5f;

        // DamageEventSystem
        public const float DAMAGE_REACTION_TIME_SECONDS = 0.3f;
        public const float THREAT_TTL_SECONDS = 4f;
        public const float BRAWL_HEALTH_FLOOR_FRACTION = 0.35f;

        // HouseholdWitnessSystem
        public const float GRUDGE_HOSTILITY_CHECK_INTERVAL_SECONDS = 1f;

        // DeathTierSelectionSystem
        public const int DEFAULT_MAX_LIVE_RAGDOLLS = 32;

        // FakeRagdollDeathSystem
        public const float CORPSE_LIE_SECONDS = 1.5f;

        // AiShootSystem
        public const float PROJECTILE_LIFETIME_RANGE_MULTIPLIER = 1.5f;

        // ThrownItemHitSystem
        public const float THROWN_ITEM_HIT_RADIUS_METRES = 0.2f;

        // FakeRagdollMotionSystem
        public const float FAKE_RAGDOLL_FALL_GRAVITY_METRES_PER_SECOND_SQUARED = 14f;
        // Airborne topple rate; a short fling still lands flat because Lying finishes the turn.
        public const float FAKE_RAGDOLL_AIRBORNE_TOPPLE_DEGREES_PER_SECOND = 420f;
        public const float FAKE_RAGDOLL_LYING_SETTLE_DEGREES_PER_SECOND = 360f;
        public const float FAKE_RAGDOLL_STAND_UP_SECONDS = 0.45f;
        // A flight that never lands (thrown off a ledge, no ground under it) still ends.
        public const float FAKE_RAGDOLL_MAXIMUM_FLIGHT_SECONDS = 3f;
        // Toolkit ragdolls have no arc to land: give the solver this long before the lie timer starts.
        public const float FAKE_RAGDOLL_TOOLKIT_FLIGHT_SECONDS = 1.2f;

        // HitPushSystem
        public const float HIT_PUSH_DEFAULT_SECONDS = 0.12f;

        // AfterimageFadeSystem
        public const float AFTERIMAGE_END_SCALE_FRACTION = 0.85f;

        // ProjectileHitUtils
        public const float PROJECTILE_UNIT_HIT_RADIUS_METRES = 0.4f;
        public const float PROJECTILE_CLEAR_ORIGIN_DISTANCE_METRES = 1.2f;
    }

    public static class AI
    {
        // AllyAlertSystem
        public const float ALLY_ALERT_COOLDOWN_SECONDS = 5f;
        public const float ALLY_ALERT_DURATION_SECONDS = 6f;

        // FleeAwarenessSystem
        public const float FLEE_CRITICAL_HEALTH_RATIO = 0.3f; // break-off considered below this ratio
        public const float FLEE_BREAK_OFF_THRESHOLD = 0.35f; // (1 − health) × (1 − bravery) must exceed
        public const float FLEE_LOW_HEALTH_RATIO = 0.6f; // flee is never offered above this ratio (legacy low bracket)

        // GuardPostAwarenessSystem
        public const float GUARD_POST_REENGAGE_LEASH_FRACTION = 0.8f;
        public const double GUARD_POST_IDLE_WANDER_BUCKET_SECONDS = 8.0;

        // ItemAwarenessSystem
        public const float ITEM_GRAB_BASE_MID_FIGHT_MAX_DISTANCE_METRES = 6f;
        public const float ITEM_GRAB_MELEE_REACH_METRES = 2.5f;
        public const float ITEM_HEAL_IN_COMBAT_HEALTH_RATIO = 0.35f;
        public const float ITEM_HEAL_IN_COMBAT_MAX_ITEM_DISTANCE_METRES = 8f;
        public const float ITEM_HEAL_IN_COMBAT_MIN_HOSTILE_DISTANCE_METRES = 3f;

        // RangedAttackAwarenessSystem
        public const float KEEP_RANGE_PREFERRED_FRACTION = 0.3f;
        public const double KEEP_RANGE_COOLDOWN_SECONDS = 4.0;
        public const float KEEP_RANGE_FAN_STEP_DEGREES = 20f;
        public const float LINE_OF_FIRE_CLEARANCE_METRES = 0.3f;
        public const float LINE_OF_FIRE_DISCIPLINE_THRESHOLD = 0.35f;
        public const float RANGED_INTOXICATED_LEVEL_FOR_CARELESSNESS = 0.5f;
        public const float RANGED_INTOXICATED_DISCIPLINE_PENALTY = 0.5f;
        public const float RANGED_SIDE_STEP_METRES = 2.5f;
        public const float RANGED_SIDE_STEP_ALLY_COUNT_RADIUS_METRES = 10f;

        // RetreatAwarenessSystem
        public const float RETREAT_HEALTH_RATIO = 0.3f;
        public const float RETREAT_OUTNUMBERED_RADIUS_METRES = 10f;
        public const float RETREAT_SAFER_BY_METRES = 3f;
        public const int RETREAT_SLOT_COUNT = 6;

        // ScheduleAwarenessSystem
        public const int SCHEDULE_ORDINARY_SEARCH_CELL_RANGE = 1;
        public const int SCHEDULE_LEAVING_TOWN_SEARCH_CELL_RANGE = 4;
    }

    public static class Minions
    {
        // ThinkRate
        // Idle units re-think this often instead of every frame (AF-D8)
        public const float IDLE_THINK_INTERVAL_SECONDS = 0.1f;

        // SquadCommandManager
        public const float SQUAD_DEFAULT_ON_FOOT_COMMAND_RADIUS_METRES = 15f;
        public const float SQUAD_HOLD_DEFEND_RADIUS_METRES = 5f;
        // SquadCommandManager (OS-D34): on foot, a zombie this close and under the cursor can be commanded or regrouped on its own
        public const float POINTED_ZOMBIE_REACH_METRES = 4f;
        public const float POINTED_ZOMBIE_HEIGHT_METRES = 1.8f;
        // How far off the body the cursor may be, in body heights
        public const float POINTED_ZOMBIE_CURSOR_BODY_HEIGHTS = 0.4f;
        public const float POINTED_ZOMBIE_AIM_HALF_ANGLE_DEGREES = 30f;
        public const float SQUAD_ORDER_TARGET_HALF_ANGLE_DEGREES = 35f;
        public const float SQUAD_GATHER_SEARCH_RADIUS_METRES = 20f;

        // MinionGatherSystem
        public const float GATHER_NODE_REACH_METRES = 1.6f;
        public const float GATHER_STATION_REACH_METRES = 1.8f;
        // Both from the middle of a 2 x 2 m camp building. The stand spot clears its corners (1.41 m); the reach allows for stopping short of the spot.
        public const float BUILDING_STAND_DISTANCE_METRES = 1.6f;
        public const float BUILDING_REACH_METRES = 2.2f;
        public const float GATHER_NEXT_NODE_SEARCH_RADIUS_METRES = 15f;
        public const float GATHER_CORPSE_HARVEST_SECONDS = 1.5f;
        public const float GATHER_GOAL_MOVED_METRES = 1.0f;

        // MinionGatherSystem, MinionStandingOrderSystem
        public const double ORDER_REISSUE_INTERVAL_SECONDS = 2.0;

        // MinionStandingOrderSystem
        public const float STANDING_ORDER_ARRIVED_METRES = 1.0f;
        public const float STANDING_ORDER_KEEP_FIGHTING_RADIUS_FACTOR = 1.6f;

        // BehaviorQualifiers
        public const float DEFAULT_LOOP_TIMEOUT_SECONDS = 60f;

        // FactionSpatialIndexMath
        public const float FACTION_SPATIAL_INDEX_CELL_SIZE_METRES = 5f;

        // FormationSlots
        public const float FORMATION_DEFAULT_SPACING_METRES = 1.2f;
        // How many slots a rally point fills front-to-back before it starts growing outward.
        public const int RALLY_FORMATION_CAPACITY = 24;

        // MovementCommands
        public const float MOB_CLOSES_IN_ALONE_WITHIN_METRES = 8f;
        public const float REPATH_THRESHOLD_SQUARED_METRES = 1f;
        public const float ARRIVE_SQUARED_METRES = 0.25f;

        // WaitForClipFinishedCommand
        // Used when Duration is not authored, so a clip that never reports cannot freeze a unit.
        public const float WAIT_FOR_CLIP_DEFAULT_TIMEOUT_SECONDS = 5f;
    }

    public static class Gathering
    {
        // PlayerHarvestSystem (OS-D7): one unit straight to the ledger per hold of this length
        public const float PLAYER_HARVEST_SECONDS = 2f;

        // PlayerHarvestSystem, smelter tending (OS-D11/12): one collect or one load per tick while E is held
        public const float SMELTER_TEND_TICK_SECONDS = 0.5f;

        // SmelterSystem (OS-D9): 1 ore + 1 wood -> 1 scrap per cycle
        public const float SMELTER_CYCLE_SECONDS = 6f;
        // Each of ore and wood
        public const int SMELTER_HOPPER_CAP = 10;
        public const int SMELTER_OUTPUT_CAP = 20;

        // CampStorage (OS-D33, OS-D35): smelters and stores this close to the caravan are at its camp. Must reach the corners of the build zone.
        public const float CAMP_RANGE_METRES = 30f;
        // Most ore, wood and scrap a worker carries of each; also the scrap pile that sends it to storage
        public const int SMELTER_WORKER_LOAD = 6;
        // MinionCaravanLoadSystem (OS-D37): most a zombie carries from a store to the caravan per trip
        public const int CARAVAN_LOADER_LOAD = 6;
        // CargoSpace (OS-D37): wood, scrap and ore take 1 each
        public const int CARAVAN_SPACE_PER_BODY = 3;
        // PlayerHarvestSystem at a store (OS-D37): this much moves per tick while E is held, so a full store takes about 12 s
        public const float STORE_TRANSFER_TICK_SECONDS = 0.4f;
        public const int STORE_TRANSFER_PER_TICK = 2;
        // Refill trip starts with this many cycles still burning, so the fire lasts while the worker is away
        public const int SMELTER_REFILL_AT_CYCLES_LEFT = 3;

        // SalvageDropSystem (OS-D2)
        public const int SALVAGE_SCRAP_PER_RAIDER = 2;

        // TreeFellingSystem (OS-D30): the top card swings to the ground over this long, then breaks into logs
        public const float TREE_TOPPLE_SECONDS = 0.6f;
        public const int TREE_MINIMUM_LOG_COUNT = 2;
        public const int TREE_MAXIMUM_LOG_COUNT = 3;
        // TreeFellingAuthoring default: how far from the stump the fallen trunk reaches; logs spread along it
        public const float TREE_FALLEN_TRUNK_LENGTH_METRES = 5f;
        // Each log turns up to this far off the trunk line, so a row of logs does not look stamped
        public const float LOG_YAW_JITTER_DEGREES = 20f;
        // LogCarrySystem: a carried log rides this high above its carrier's feet
        public const float LOG_CARRY_HEIGHT_METRES = 1.3f;

        // PlayerBagBodySystem: E held this long over a dead NPC ties it up in a sack
        public const float BAG_BODY_SECONDS = 1.5f;
        public const float BODY_SACK_CARRY_HEIGHT_METRES = 1.45f;
        // TerrainSurfaceSpeedApplySystem: a slight slowdown, never sluggish (owner, 2026-12-16). Rolls keep their full distance
        public const float BODY_SACK_CARRY_SPEED_MULTIPLIER = 0.85f;
        // Across the view, so a sack shows its side on the ground and on the shoulder
        public const float BODY_SACK_YAW_DEGREES = 75f;
        // PlayerBodyCarrySystem: this close to the caravan's back edge, and behind it, E loads the body
        public const float BODY_SACK_LOAD_REACH_METRES = 3f;
        public const float BODY_SACK_PUT_DOWN_DISTANCE_METRES = 0.9f;
        // Any physics world but the game's (0): a carried sack's collider must not push its carrier
        public const uint BODY_SACK_CARRIED_PHYSICS_WORLD = 1;
    }

    // Phase 1b readability (OpenWorldSlice_P1b_Run.md §3a): what the screen shows about nodes, harvesting and the smelter.
    public static class Feedback
    {
        // InteractPromptPresenter / SmelterStatusPresenter: label anchor above the node's origin
        public const float PROMPT_HEIGHT_METRES = 2.2f;
        public const float SMELTER_PANEL_HEIGHT_METRES = 3.2f;
        public const float STORE_PANEL_HEIGHT_METRES = 1.8f;
        // CampStoreArtSystem: a store holding this much of its limit is drawn full; anything less but not empty is drawn part full
        public const int STORE_LOOKS_FULL_FROM_PERCENT = 60;
        // SmelterStatusPresenter: panels show for smelters this close to the player
        public const float SMELTER_PANEL_RANGE_METRES = 25f;

        // InteractPromptPresenter: the "+1 Wood" pop rises this far (screen pixels) and fades over this long
        public const float YIELD_POP_SECONDS = 1.1f;
        public const float YIELD_POP_RISE_PIXELS = 60f;

        // ResourceNodeAuthoring defaults: a node's visual scale when full and when empty (ResourceNodeVisualStepMath.Scale)
        public const float NODE_DEFAULT_FULL_SCALE = 1f;
        public const float NODE_DEFAULT_EMPTY_SCALE = 0.5f;
    }

    public static class CrowdLife
    {
        // CameraAttentionSystem
        public const float CAMERA_ATTENTION_TALK_ARRIVAL_DISTANCE_METRES = 3f;

        // CrowdActivitySystem
        public const float ACTIVITY_MINIMUM_LEG_METRES = 3f;
        public const float ACTIVITY_LEG_TIMEOUT_SECONDS = 60f;
        public const float ACTIVITY_ARRIVAL_DISTANCE_METRES = 1f;
        public const float ACTIVITY_ARRIVAL_SLACK_METRES = 0.5f;
        public const float ACTIVITY_REST_SCALE_MINIMUM = 0.5f;
        public const float ACTIVITY_REST_SCALE_MAXIMUM = 1.5f;
        public const int ACTIVITY_WAYPOINT_CELL_RANGE = 2;
        public const float ACTIVITY_SPOT_STAY_SECONDS = 20f;
        public const int ACTIVITY_SCHEDULE_SPOT_CELL_RANGE = 2;
        public const int ACTIVITY_MAXIMUM_SPOT_CANDIDATES = 16;

        // IndoorsSystem
        public const float INDOORS_DOOR_REACH_METRES = 1.5f;

        // IntoxicationDecaySystem
        public const float INTOXICATION_DECAY_PER_SECOND = 0.015f;
        public const float TIPSY_INTOXICATION_THRESHOLD = 0.3f;
        public const float INTOXICATION_BRAWL_COOLDOWN_SECONDS = 60f;

        // MobSteeringSystem
        public const float MOB_MEMBERS_CLOSE_IN_ALONE_WITHIN_METRES = 8f;

        // DrunkStumbleSystem
        public const float DRUNK_WOBBLE_HERTZ = 0.7f;
        public const float DRUNK_WOBBLE_AMPLITUDE_PER_LEVEL = 0.6f;
        public const float DRUNK_SLOWDOWN_PER_LEVEL = 0.35f;

        // EmotePresentationSystem
        public const float EMOTE_WORLD_SIZE_METRES = 0.6f;
        public const float EMOTE_POP_IN_SECONDS = 0.15f;
        public const float EMOTE_FADE_OUT_SECONDS = 0.3f;

        // PersonalityRollSystem
        public const float PERSONALITY_VICE_DECAY_AT_FULL_VICE = 0.6f;

        // CrowdPromotionScanSystem
        public const float CROWD_TALK_APPROACH_WALK_SECONDS = 10f;

        // DrunkAwarenessSystem
        public const float DRUNK_PASS_OUT_LEVEL = 0.9f;
        public const float DRUNK_BRAWL_LEVEL = 0.5f;
        public const float DRUNK_BRAWL_TEMPER = 0.6f;
        public const float DRUNK_BRAWL_RANGE_METRES = 4f;
        public const float DRUNK_BRAWL_UTILITY = 0.95f;

        // CrowdLifeBudget
        public const int UNCROWDED_VISIBLE_HUMANS = 12;
    }

    public static class Population
    {
        // DeliveredUnitDespawnSystem
        public const float DELIVERED_DESPAWN_DISTANCE_FROM_PLAYER_METRES = 60f;
        public const float DELIVERED_DESPAWN_VIEW_PADDING_METRES = 6f;
        public const float DELIVERED_MINIMUM_SECONDS_AT_CLIENT = 3f;

        // DespawnSystem
        public const int DESPAWN_POOL_CAP_PER_UNIT_TYPE = 64;

        // FillerRecycleSystem
        public const float FILLER_RECYCLE_DOOR_REACH_METRES = 1.75f;

        // UnitPoolReturnSystem
        public const float POOL_RETURN_DISTANCE_METRES = 200f;

        // VoiceSelectionSystem
        public const int VOICE_POOL_SIZE = 32;

        // FillerPopulationSystem
        public const float FILLER_POPULATION_PASS_INTERVAL_SECONDS = 1f;
        public const int FILLER_POPULATION_MAXIMUM_BODIES_PER_DOOR_PER_PASS = 3;

        // HeroHouseholdSystem
        public const float HERO_HOUSEHOLD_PASS_INTERVAL_SECONDS = 1f;

        // MobReinforcementSystem
        public const int MOB_REINFORCEMENT_MAXIMUM_BODIES_PER_DOOR_PER_UPDATE = 3;
        public const float MOB_REINFORCEMENT_MAXIMUM_BANKED_ALLOWANCE = 6f;

        // UnitSpawnerSystem
        public const float SPAWN_VIEW_PADDING_METRES = 10f;
        public const int SPAWN_POSITION_ATTEMPTS = 8;

        // WorkstationSummonSpawnSystem
        public const double WORKSTATION_SUMMON_CLAIM_LIFETIME_SECONDS = 6.0;
        public const int WORKSTATION_SUMMON_MAXIMUM_SLOT_SEARCH = 200;

        // DeliveredUnitWalkSystem
        public const float DELIVERED_WALK_ORDER_DELAY_SECONDS = 0.3f;
        public const float DELIVERED_WALK_STOPPING_DISTANCE_METRES = 0.3f;
    }

    public static class Caravan
    {
        // CaravanExitSequenceSystem
        // The back doors stay open this long after the last walk-out unit lands.
        public const float WALK_OUT_SETTLE_SECONDS = 0.2f;
        // Back-to-back exits (OS-D24): the next unit in the exit line starts this long after the previous one.
        public const float EXIT_SPACING_SECONDS = 0.3f;
        // Landing spread: units leaving back to back land on this many points along the tailgate, this far apart.
        public const int EXIT_LANDING_SLOT_COUNT = 3;
        public const float EXIT_LANDING_SLOT_SPACING_METRES = 0.8f;

        // CaravanCrewSystem
        public const float CREW_BOARD_REACH_METRES = 1.6f;
        // A crew member who cannot reach the wagon in this long is put aboard anyway, so one stuck walker never strands it.
        public const double CREW_BOARD_TIMEOUT_SECONDS = 20.0;
        public const float CREW_DEATH_CHECK_INTERVAL_SECONDS = 0.5f;
        public const float CREW_SPACING_METRES = 1.2f;

        // CaravanItinerarySystem
        public const double ITINERARY_RETRY_SECONDS = 30.0;
        public const float ITINERARY_PARKED_SPEED = 0.3f;
        // The wagon lines up with the bay from this far behind it.
        public const float ITINERARY_BAY_APPROACH_METRES = 10f;
        // Road left out at each end of a leg, so the wagon pulls out of and into a bay at a shallow angle.
        public const float ITINERARY_PULL_OUT_METRES = 12f;
        public const float ITINERARY_PULL_IN_METRES = 20f;
        // A wagon placed this close to a bay at the start of the world is standing in it.
        public const float ITINERARY_STARTS_IN_BAY_WITHIN_METRES = 4f;
        public const float ITINERARY_FIRST_DEPARTURE_STAGGER_SECONDS = 20f;

        // CaravanPopulation
        public const float POPULATION_AWAY_FROM_PLAYER_METRES = 60f;

        // CaravanPopulationSystem
        public const float POPULATION_CHECK_INTERVAL_SECONDS = 2f;
        public const float POPULATION_WRECK_DAYS = 2f;

        // ShopTradeSystem
        public const float SHOP_PANEL_CLOSES_BEYOND_METRES = 9f;

        // ShopTalkSystem
        // Closer than the wagon's own reach, so E beside the wagon but away from its crew still means the wagon.
        public const float TALK_REACH_METRES = 2.5f;
        // ShopTradeSystem: a conversation ends once the person is this far off.
        public const float TALK_ENDS_BEYOND_METRES = 5f;

        // CaravanTheft
        public const float ROBBED_THREAT_SCORE = 40f;
        public const float ROBBED_REACTION_DELAY_SECONDS = 0.3f;
        // Far longer than a hit's 4 s: a robbed crew does not forget while the thief is still in sight.
        public const float ROBBED_THREAT_SECONDS = 25f;
    }

    public static class Shops
    {
        // ShopServiceSystem: a keeper this close to their post is serving
        public const float BEHIND_THE_COUNTER_METRES = 2.5f;
        // ShopServiceSystem: how often a keeper who should be serving is called to their post. Shorter than TIER_PROMOTION_HOLD_SECONDS.
        public const float CALL_KEEPER_INTERVAL_SECONDS = 6f;
        // ShopTalkSystem: from the counter or whoever serves, whichever is nearer
        public const float COUNTER_TALK_REACH_METRES = 3f;

        // The player's shop (PlayerShopSystem, ShopSalesSystem, PlayerShopStock)
        public const int MAXIMUM_ZOMBIES_FOR_SALE = 6;
        public const float OFFER_ZOMBIES_WITHIN_METRES = 12f;
        public const float HOURS_BETWEEN_CUSTOMERS_WITH_A_ZOMBIE_IN_CHARGE = 2f;
        public const float HOURS_BETWEEN_CUSTOMERS_WITH_THE_PLAYER_SERVING = 1f;
        // From the counter's middle: the nearest place on each side, then one more step for each after it
        public const float FIRST_SALE_PLACE_METRES = 1.9f;
        public const float SALE_PLACE_SPACING_METRES = 1.1f;
        public const float SALE_WALK_STOPPING_METRES = 0.3f;
        // Together less than BEHIND_THE_COUNTER_METRES, or the zombie in charge would not count as serving
        public const float MINDER_STANDS_BEHIND_METRES = 1.2f;
        public const float MINDER_HAS_ARRIVED_WITHIN_METRES = 1.2f;
        // With the player this near, a customer is a townsperson who walks up, and the sale waits for them, but never longer than this
        public const float CUSTOMERS_ARE_SEEN_WITHIN_METRES = 40f;
        public const float CUSTOMER_COMES_FROM_WITHIN_METRES = 25f;
        public const float SALE_WAITS_AT_MOST_SECONDS = 20f;
        public const float CUSTOMER_STANDS_IN_FRONT_METRES = 1.5f;
        public const float CUSTOMER_HAS_ARRIVED_WITHIN_METRES = 1.2f;
        public const float CUSTOMER_SMILE_SECONDS = 2.5f;
        // A sold zombie walks off this far along the street
        public const float SOLD_ZOMBIE_WALKS_OFF_METRES = 18f;
    }

    public static class Building
    {
        // BuildGridMath
        public const float CELL_SIZE_METRES = 1f;

        // BuildTakeDownSystem (OS-D38)
        public const float TAKE_DOWN_HOLD_SECONDS = 0.7f;
        public const float TAKE_DOWN_REFUND_SHARE01 = 0.5f;

        // WorkstationFurnaceSystem: below this much room in the caravan the furnace also looks for a battery. At least one wood's charge.
        public const int BATTERY_CHARGES_WHEN_CARAVAN_ROOM_BELOW = 10;

        // OS-D32: the camp zone is a square of whole cells centred on the caravan's cell, 2 * 20 + 1 = 41 cells a side.
        public const int CAMP_ZONE_HALF_SIZE_CELLS = 20;

        // BuildCellValidation
        public const float MAXIMUM_SLOPE_NORMAL_Y = Player.WORKSTATION_MINIMUM_SURFACE_NORMAL_Y;
        public const float GROUND_PROBE_HALF_HEIGHT_METRES = 30f;
        public const float OBSTRUCTION_GROUND_CLEARANCE_METRES = 0.3f;
        public const float OBSTRUCTION_HEIGHT_METRES = 2f;
        public const float OBSTRUCTION_CELL_INSET_METRES = 0.05f;

        // BuildPreviewSystem
        public const float CURSOR_RAY_LENGTH_METRES = 500f;

        // Build mode presentation (BuildGridOverlayPresenter)
        public const float ZONE_EDGE_LINE_WIDTH_METRES = 0.15f;
        // Wide enough to stay over a pixel from the build camera; 0.04 m broke into patchy dashes there.
        public const float GRID_LINE_WIDTH_METRES = 0.1f;
        public const float OVERLAY_HEIGHT_OFFSET_METRES = 0.05f;
        // Build camera (P1b §3a item 4): build mode holds the strategic rig at this partial mix, a moderate height where the camp
        // fills the screen; 1 = the full strategic zoom. Placeholder, tune in Play.
        public const bool CAMERA_PULL_UP_ON_ENTER = true;
        public const float BUILD_CAMERA_MIX01 = 0.3f;

        // BuildGridOverlayPresenter: alpha floor over the serialized colours so the footprint reads at the build camera
        public const float OVERLAY_FOOTPRINT_MINIMUM_ALPHA = 0.85f;
    }

    // Camp electricity (CampPower_System.md). Rates are electricity a minute. Placeholders, tune in Play.
    public static class Power
    {
        // PowerRules, generators
        public const float WOOD_GENERATOR_SECONDS_PER_WOOD = 15f;
        public const int WOOD_GENERATOR_ELECTRICITY_PER_WOOD = 3; // the caravan's furnace gives 2
        public const int WOOD_GENERATOR_HOPPER_CAP = 20;
        public const float WATER_WHEEL_PER_MINUTE = 8f;
        public const float WIND_TURBINE_PER_MINUTE_IN_A_STORM = 20f;
        // Weather presets: calm 0.12, overcast 0.3, breezy 0.35, rain 0.45, storm 0.9
        public const float WIND_TOO_WEAK_BELOW = 0.15f;
        public const float WIND_FULL_FROM = 0.9f;
        public const float WIND_WITHOUT_WEATHER = 0.35f;

        // PowerRules, what uses it
        public const float BODY_COOLER_PER_MINUTE = 3f;
        public const float SMELTER_PER_MINUTE = 4f;
        public const float POWERED_SMELTER_SPEED = 2f;

        // BodyCoolerSystem
        public const float COOLER_STAYS_COLD_SECONDS = 120f;
        public const float COOLER_SECONDS_PER_SPOILED_BODY = 60f;
        public const float COOLER_COOLS_DOWN_TIMES_FASTER = 4f;

        // BuildWireSystem, PowerWirePresenter
        public const float LONGEST_WIRE_METRES = 12f;
        public const float WIRE_WIDTH_METRES = 0.07f;
        public const float WIRE_SAG_SHARE_OF_LENGTH = 0.07f;
        public const float WIRE_MARKER_SIZE_METRES = 0.28f;

        // RiverRules: how far a water wheel's middle may stand from the water's edge, and how often a river is measured
        public const float RIVERSIDE_NEAREST_METRES = 0.5f;
        public const float RIVERSIDE_FARTHEST_METRES = 1.6f;
        public const float RIVER_SAMPLE_METRES = 3f;

        // GeneratorSpinSystem
        public const float SPIN_TURNS_PER_SECOND_AT_FULL = 0.5f;

        // MinionGeneratorWorkSystem
        public const int GENERATOR_WORKER_LOAD = 6;
        public const int GENERATOR_REFILL_AT_WOOD_LEFT = 4;
    }

    // Animals outside the game loop (Wildlife_System.md)
    public static class Wildlife
    {
        public static AnimalTraits TraitsOf(AnimalKind kind)
        {
            switch (kind)
            {
                case AnimalKind.Bird:
                    return new AnimalTraits { walkSpeed = 0.8f, runSpeed = 7f, sightMetres = 9f, fleeMetres = 5.5f, wanderMetres = 4f,
                        restSecondsMin = 0.8f, restSecondsMax = 3f, strideMetres = 0.28f, hopMetres = 0.12f,
                        groupSizeMin = 3, groupSizeMax = 7, groupsNearPlayer = 3 };
                case AnimalKind.Rabbit:
                    return new AnimalTraits { walkSpeed = 1.6f, runSpeed = 7.5f, sightMetres = 11f, fleeMetres = 6f, wanderMetres = 7f,
                        restSecondsMin = 1.5f, restSecondsMax = 5f, strideMetres = 0.9f, hopMetres = 0.35f, foodAmount = 1,
                        groupSizeMin = 1, groupSizeMax = 3, groupsNearPlayer = 2 };
                case AnimalKind.Squirrel:
                    return new AnimalTraits { walkSpeed = 2.4f, runSpeed = 6.5f, sightMetres = 9f, fleeMetres = 6f, wanderMetres = 5f,
                        restSecondsMin = 1f, restSecondsMax = 3.5f, strideMetres = 0.5f, hopMetres = 0.14f, foodAmount = 1,
                        groupSizeMin = 1, groupSizeMax = 2, groupsNearPlayer = 2 };
                case AnimalKind.Deer:
                    return new AnimalTraits { walkSpeed = 1.3f, runSpeed = 9f, sightMetres = 19f, fleeMetres = 12f, wanderMetres = 12f,
                        restSecondsMin = 3f, restSecondsMax = 9f, strideMetres = 2.6f, hopMetres = 0.55f, extraHitRadiusMetres = 0.4f, foodAmount = 3,
                        groupSizeMin = 2, groupSizeMax = 4, groupsNearPlayer = 1 };
                case AnimalKind.Wolf:
                    return new AnimalTraits { walkSpeed = 1.7f, runSpeed = 6.2f, sightMetres = 24f, fleeMetres = 15f, wanderMetres = 14f,
                        restSecondsMin = 2f, restSecondsMax = 6f, strideMetres = 1.5f, hopMetres = 0.16f, biteMetres = 1.5f, biteDamage = 15, extraHitRadiusMetres = 0.4f, foodAmount = 2,
                        groupSizeMin = 3, groupSizeMax = 4, groupsNearPlayer = 1 };
                default:
                    return new AnimalTraits { walkSpeed = 1.2f, runSpeed = 5.6f, sightMetres = 16f, fleeMetres = 7f, wanderMetres = 14f,
                        restSecondsMin = 3f, restSecondsMax = 8f, strideMetres = 1.5f, hopMetres = 0.1f, biteMetres = 1.9f, biteDamage = 25, extraHitRadiusMetres = 0.8f, foodAmount = 5,
                        groupSizeMin = 1, groupSizeMax = 1, groupsNearPlayer = 1 };
            }
        }

        // WildlifeBehaviourSystem
        public const float THINK_SECONDS_MIN = 0.12f;
        public const float THINK_SECONDS_MAX = 0.3f;
        public const float GUNSHOT_SCARES_WITHIN_METRES = 30f;
        public const float WATCH_SECONDS = 1.2f;
        public const float WATCH_CHANCE_PER_THOUGHT = 0.12f;
        public const float MOVE_RATHER_THAN_REST_CHANCE = 0.65f;
        public const float ARRIVED_METRES = 0.3f;
        public const float STEERING_RADIANS_PER_SECOND = 9f;
        public const float SPEED_CHANGE_PER_SECOND = 9f;
        public const float FLEE_SECONDS = 2.6f;
        public const float FLEE_DISTANCE_METRES = 16f;
        public const float FLEE_SPREAD_RADIANS = 0.7f;
        public const float FLEE_NEW_LINE_WITHIN_METRES = 3f;
        public const float RABBIT_ZIGZAG_SECONDS = 0.45f;
        public const float RABBIT_ZIGZAG_RADIANS = 0.95f;
        public const float GROUP_ALARM_SECONDS = 1f;
        public const float SQUIRREL_CLIMB_SPEED = 3.2f;
        public const float SQUIRREL_PERCH_HEIGHT_METRES = 3.2f;
        public const float SQUIRREL_UP_A_TREE_SECONDS = 5f;
        public const float CARCASS_SECONDS = 90f;       // long enough to finish the fight and come back for the food
        public const float FALL_SPEED = 8f;

        // Birds: they climb, swerve at random, then make for a spot the whole flock agreed on
        public const float FLIGHT_SECONDS_MIN = 4.5f;
        public const float FLIGHT_SECONDS_MAX = 8.5f;
        public const float FLIGHT_HEIGHT_METRES = 3f;      // much higher and they leave the top of the screen
        public const float FLIGHT_CLIMB_SPEED = 4.5f;
        public const float FLIGHT_STEERING_RADIANS_PER_SECOND = 3.2f;
        public const float FLIGHT_BOB_METRES = 0.8f;
        public const float FLIGHT_SWERVE_SECONDS_MIN = 0.35f;
        public const float FLIGHT_SWERVE_SECONDS_MAX = 1.3f;
        public const float FLIGHT_SWERVE_RADIANS = 1.5f;
        public const float FLIGHT_LANDING_METRES = 18f;
        public const float FLIGHT_LANDING_SPREAD_METRES = 2.5f;
        public const float BIRDS_LEAVE_FOR_NO_REASON_CHANCE = 0.06f; // each time one finishes resting

        // Predators. Wolves only dare at night, and never against a player with company.
        public const float NIGHT_STARTS_01 = 0.8f;
        public const float NIGHT_ENDS_01 = 0.23f;
        public const float COMPANY_WITHIN_METRES = 10f;
        public const int COMPANY_THAT_SCARES_WOLVES = 3;
        public const float WOLF_KEEPS_AWAY_METRES = 10f;
        public const float WOLF_CIRCLE_METRES = 7f;
        public const float WOLF_CIRCLE_SECONDS_MIN = 1.5f;
        public const float WOLF_CIRCLE_SECONDS_MAX = 4f;
        public const float WOLF_HUNTS_PREY_WITHIN_METRES = 16f;
        public const float WOLF_GIVES_UP_BELOW_HEALTH_SHARE = 0.35f;
        public const float BEAR_WARNING_SECONDS = 1.7f;
        public const float BEAR_GIVES_UP_METRES = 17f;
        public const float PROWL_METRES = 8f;                // how far a predator's home drifts each time it sets off
        public const float EATING_SECONDS = 8f;
        public const float CHASE_SECONDS = 7f;
        public const float BITE_WIND_UP_SECONDS = 0.5f;
        public const float BITE_RECOVER_SECONDS = 1.3f;
        public const float BITE_REACH_EXTRA_METRES = 0.7f;   // stepping back during the tell makes it miss
        // A wolf straight behind the player, seen from the camera, is hidden by them: within the first angle it comes round to the second before it bites
        public const float WOLF_HIDDEN_WITHIN_DEGREES = 30f;
        public const float WOLF_STRIKES_FROM_DEGREES = 45f;
        public const float WOLF_STRIKE_DISTANCE_SHARE = 0.8f;  // of its bite reach

        // WildlifeSpawnSystem
        public const double SPAWN_PASS_SECONDS = 2.0;
        public const float SPAWN_NEAREST_METRES = 30f;
        public const float SPAWN_RING_METRES = 26f;
        public const float FIRST_FILL_NEAREST_METRES = 13f;  // the first animals may already be in view
        public const float OUT_OF_VIEW_MARGIN_METRES = 4f;
        public const float FORGET_BEYOND_METRES = 85f;
        public const int SPAWN_TRIES = 8;
        public const float GROUP_SPREAD_METRES = 2.2f;
        public const float SQUIRREL_FROM_TREE_METRES = 1.2f;
        public const float PREDATORS_FIRST_AFTER_SECONDS = 40f;
        public const float PREDATORS_AGAIN_AFTER_SECONDS = 150f;
        public const float BEAR_CHANCE = 0.35f;              // otherwise the next predators are a wolf pack

        // AnimalPoseSystem. Degrees the animal has turned from facing the camera; 90 is straight across the screen.
        public const float FRONT_VIEW_WITHIN_DEGREES = 25f;
        public const float SIDE_VIEW_WITHIN_DEGREES = 110f;
        public const float AWAY_VIEW_WITHIN_DEGREES = 155f;
        public const float VIEW_HOLDS_PAST_EDGE_DEGREES = 6f;
        public const float HEAD_ON_SQUASH_PER_TILT_RADIAN = 0.35f;
        public const float HEAD_ON_LUNGE_GROWTH = 0.15f;
        public const float RUN_TILT_RADIANS = 0.16f;
        public const float WALK_TILT_RADIANS = 0.05f;
        public const float FLAPS_PER_SECOND = 5.5f;
        public const float FLAP_BOB_METRES = 0.06f;
        public const float LUNGING_FEET_REACH = 0.46f;       // how far the lowest feet stand from the middle of the card, as a share of its height
        public const float CROUCHED_FEET_REACH = 0.22f;
        public const float STANDING_FEET_REACH = 0.34f;
        // Which step frame a hop shows, by how high in the hop it is (0 = on the ground, 1 = the top). Half the time each, and a quarter each for the walk.
        public const float RUN_STRETCHED_ABOVE_01 = 0.707f;
        public const float WALK_STRETCHED_ABOVE_01 = 0.924f;
        public const float WALK_GATHERED_BELOW_01 = 0.383f;
        public const float TURN_PER_SECOND = 9f;             // how fast a card swings round to face the other way
        public const float GRAZE_TILT_RADIANS = 0.32f;
        public const float PREDATOR_REST_TILT_RADIANS = 0.05f;       // small: the hind paws leave the ground by twice the lift
    }

    // LeftBehindBuildingSystem (OS-D16): what happens to a camp the player has left. Placeholders, tune in Play.
    public static class LeftBehind
    {
        // Closer than this to the player or their caravan and nothing happens. Far enough out that it is never seen happening.
        public const float NEAR_METRES = 80f;
        public const float FAR_METRES = 600f;
        public const float DAYS_WHEN_JUST_AWAY = 2f;
        public const float DAYS_WHEN_FAR_AWAY = 0.75f;
        // A store takes this much longer between robberies than another building takes to be lost
        public const float STORE_LASTS_TIMES = 1.5f;
        public const int ROBBERIES_BEFORE_A_STORE_GOES = 2;
        public const float ROBBED_SHARE01 = 0.4f;
        public const float SHORTEST_LIFE_SHARE = 0.8f;
        public const float LONGEST_LIFE_SHARE = 1.3f;
        public const float RUIN_LASTS_DAYS = 4f;
        public const float CHECK_EVERY_WORLD_SECONDS = 5f;
        // 1440 world seconds a day, so about two real minutes
        public const float NEWS_SHOWN_WORLD_SECONDS = 120f;
    }

    public static class CaravanDriving
    {
        // Shared by CaravanDriveSystem and CaravanYieldSystem: anything flatter than this is ground, not a wall or obstacle in the way.
        public const float WALL_NORMAL_MAX_Y = 0.6f;

        // CaravanCrashSystem
        // Roughly a unit capsule's mid-height, so the crash box meets the capsule, not the floor.
        public const float CRASH_BOX_HEIGHT_METRES = 0.9f;
        // Below this the caravan is creeping, not ramming: nothing is hit at all.
        public const float CRASH_CREEPING_SPEED_METRES_PER_SECOND = 0.5f;

        // CaravanDriveSystem
        public const float DRIVE_WALL_STOP_GAP_METRES = 0.05f;
        // Far enough ahead that a 15 degree limit is a measurable rise (0.4 m), short enough to see only the next bit of hill.
        public const float DRIVE_SLOPE_LOOKAHEAD_METRES = 1.5f;
        // Long enough that the front probe of a pitched body still finds the ground on a steep descent.
        public const float DRIVE_GROUND_PROBE_ABOVE_METRES = 8f;
        public const float DRIVE_GROUND_PROBE_BELOW_METRES = 14f;
        // Fallback only when neither the short ray nor the tile height field found ground (scenes without terrain tiles).
        public const float DRIVE_REGROUND_PROBE_METRES = 1000f;
        // The body only swings round after the heading while it is actually rolling.
        public const float DRIVE_ROLLING_SPEED_METRES_PER_SECOND = 0.03f;
        // Heading this far ahead of the body puts the front axle at full lock.
        public const float DRIVE_FULL_LOCK_DEGREES = 30f;
        public const float DRIVE_SEATED_SIZE_HOLD_SECONDS = 0.25f;
        public const float DRIVE_MAX_PITCH_RADIANS = 0.61f;
        public const float DRIVE_MAX_ROLL_RADIANS = 0.45f;
        // Keeps the nose from snapping over triangle edges of the ground mesh.
        public const float DRIVE_PITCH_FOLLOW_RATE_PER_SECOND = 10f;

        // CaravanTakeoverSystem
        // The player's Target only says "this is the nearest thing": the reins are within this reach of the wagon's side.
        public const float TAKEOVER_REACH_METRES = 6f;
        // A wagon left to the player this close wins the press over whatever else is nearest.
        public const float TAKEOVER_ABANDONED_WAGON_WINS_PRESS_METRES = 4.5f;

        // CaravanYieldSystem
        // Stops with this much road between its bumper and whatever it stopped for.
        public const float YIELD_STOP_GAP_METRES = 2.5f;
        public const float YIELD_MINIMUM_LOOKAHEAD_METRES = 5f;
        public const float YIELD_STANDING_SPEED_METRES_PER_SECOND = 0.2f;
        public const float YIELD_PIVOT_CRAWL_SPEED_FRACTION = 0.03f;
        public const float YIELD_GO_ROUND_PROBE_DEGREES = 35f;
        public const float YIELD_GO_ROUND_PROBE_METRES = 12f;
        public const float YIELD_GO_ROUND_SECONDS = 7f;
        public const float YIELD_GO_ROUND_CLEARANCE_METRES = 3f;
        // A cart stopped against something keeps to the side it chose this many times longer than it waited before trying the other.
        public const float YIELD_SWITCH_SIDES_AFTER_WAITS = 3f;
        public const float YIELD_ONCOMING_DOT_MAX = -0.5f;

        // CaravanDriveMath
        // Read by the Editor terrain builder to size hill banks, so it lives here and not in the drive system.
        public const float CARAVAN_MAX_SLOPE_DEGREES = 15f;

        // CaravanRoadFollowMath
        public const float ROAD_FOLLOW_FULL_SPEED_BEND_DEGREES = 15f;
        public const float ROAD_FOLLOW_SLOWEST_BEND_DEGREES = 70f;
        public const float ROAD_FOLLOW_SLOWEST_BEND_SPEED_FRACTION = 0.35f;
        // Aim to be stopped this far short of the end, so the last metre is crept, not overshot.
        public const float ROAD_FOLLOW_ARRIVAL_MARGIN_METRES = 0.5f;
        public const float ROAD_FOLLOW_MINIMUM_ARRIVAL_SPEED_FRACTION = 0.12f;
        public const float ROAD_FOLLOW_MINIMUM_ROUTE_LEFT_AFTER_TRIM_METRES = 5f;

        // CaravanWorldEdgeGuard
        // Room for a zone's bays (14 m off the road) and its houses and benches (up to about 25 m off the road).
        public const float ZONE_CLEAR_OF_EDGE_METRES = 30f;
    }

    public static class Hud
    {
        // CommandFeedbackToastUI
        public const float TOAST_LIFETIME_SECONDS = 2f;
        public const float TOAST_FADE_SECONDS = 0.3f;
        public const int TOAST_MAX_VISIBLE_COUNT = 3;
        public const float TOAST_FONT_SIZE_PIXELS = 18f;
        public const float TOAST_BOTTOM_MARGIN_PIXELS = 90f;

        // SaveListView
        public const float SAVE_LIST_THUMBNAIL_WIDTH_PIXELS = 96f;
        public const float SAVE_LIST_THUMBNAIL_HEIGHT_PIXELS = 54f;

        // UITKTitleMenuView
        public const long TITLE_SPLASH_PULSE_INTERVAL_MILLISECONDS = 800;

        // OnFootCommandRing
        public const float COMMAND_RING_WIDTH_METRES = 0.08f;
        public const float COMMAND_RING_GROUND_LIFT_METRES = 0.05f;

        // PlayerVitalsUI
        public const float VITALS_HEART_SIZE_PIXELS = 32f;
        public const float VITALS_HEART_GAP_PIXELS = 6f;
        public const float VITALS_EDGE_PIXELS = 16f;
        public const float VITALS_HURT_BLINK_HERTZ = 8f;
        public const float VITALS_HURT_BLINK_LOW_OPACITY = 0.25f;

        // QuickCommandRadialUI
        public const float RADIAL_CIRCLE_DIAMETER_PIXELS = 220f;
        public const float RADIAL_LABEL_OFFSET_PIXELS = 72f;
        public const float RADIAL_SELECTION_MAX_LENGTH_PIXELS = 80f;
        public const float RADIAL_SELECTION_DEADZONE_PIXELS = 25f;
        public const float RADIAL_STICK_DEADZONE = 0.5f;
        public const float RADIAL_ORDER_FLASH_SECONDS = 0.25f;
        public const float RADIAL_LABEL_WIDTH_PIXELS = 96f;
        public const float RADIAL_LABEL_HEIGHT_PIXELS = 26f;

        // ResourceHudUI
        public const float RESOURCE_SHORTFALL_TINT_SECONDS = 1f;

        // SaveIndicatorUI
        public const float SAVE_INDICATOR_SAVED_TOAST_SECONDS = 1.5f;
        public const float SAVE_INDICATOR_BLOCKED_TOAST_SECONDS = 2.5f;
        public const float SAVE_INDICATOR_GEAR_DEGREES_PER_SECOND = 180f;

        // ScopeReticleUI
        public const float SCOPE_RETICLE_SIZE_PIXELS = 56f;
        public const float SCOPE_LINE_THICKNESS_PIXELS = 2f;
        public const float SCOPE_CENTRE_GAP_PIXELS = 10f;

        // SettingsMenuUI
        public const long SETTINGS_CONFIRM_WINDOW_MILLISECONDS = 3000;

        // SquadHudUI
        public const float SQUAD_HUD_INACTIVE_ALPHA = 0.35f;
        public const float SQUAD_HUD_ACTIVE_BORDER_WIDTH_PIXELS = 2f;

        // TradeOrdersHudUI
        public const float TRADE_ORDERS_BLINK_SECONDS = 0.5f;
        public const float TRADE_ORDERS_TOAST_SECONDS = 4f;
    }

    public static class Seat
    {
        // Two presses of the same squad number inside this window jump the camera to that squad (mounted).
        public const float SQUAD_DOUBLE_TAP_WINDOW_SECONDS = 0.35f;
    }

    // The one squad palette (OpenWorldSlice OS-D25), read by the squad HUD, the selection rings and the cursor.
    // sRGB values, as a designer picks them; a [MaterialProperty] writer must convert to linear (see Gotchas).
    // A switch rather than a static array so Burst jobs can call it.
    public static class Squads
    {
        public const int SQUAD_COUNT = 4;

        public static readonly Unity.Mathematics.float4 NEUTRAL_COLOUR = new Unity.Mathematics.float4(0.9f, 0.9f, 0.9f, 1f);

        // 0 = no squad, 1..SQUAD_COUNT = PlayerMinionGroupsData slots; anything else reads as no squad.
        public static Unity.Mathematics.float4 GetSquadColour(int squadIndex)
        {
            switch (squadIndex)
            {
                case 1: return new Unity.Mathematics.float4(0.85f, 0.25f, 0.25f, 1f); // red
                case 2: return new Unity.Mathematics.float4(0.3f, 0.5f, 0.95f, 1f);   // blue
                case 3: return new Unity.Mathematics.float4(0.3f, 0.8f, 0.4f, 1f);    // green
                case 4: return new Unity.Mathematics.float4(0.95f, 0.85f, 0.3f, 1f);  // yellow
                default: return new Unity.Mathematics.float4(0.9f, 0.9f, 0.9f, 1f);   // neutral, same as NEUTRAL_COLOUR
            }
        }
    }

    // The lever-booth raise bar at the caravan seat (OpenWorldSlice OS-D23, P2 run §3a).
    public static class RaiseBar
    {
        // Empty booths pad the row up to at least this many, so it reads as "more to find".
        public const int MINIMUM_BOOTH_COUNT = 8;
        public const float SLIDE_SECONDS = 0.15f;
        public const float LEVER_PULL_SECONDS = 0.25f;
        public const float LEVER_PULL_DEGREES = 70f;
        public const float BOOTH_SHAKE_PIXELS = 4f;
        // Shift+click raises this many (fewer if the ledger cannot pay for them all).
        public const int MULTI_RAISE_COUNT = 5;
        public const float BOOTH_WIDTH_PIXELS = 132f;
        public const float BOOTH_HEIGHT_PIXELS = 236f;
    }

    public static class BuildBar
    {
        // Experiment (OS-D36): the cursor anywhere below this share of the screen height raises the bar. 0 = Space only.
        public const float RAISE_ZONE_SCREEN_HEIGHT01 = 0.5f;
        public const int MINIMUM_CARD_COUNT = 8;
        public const float SLIDE_SECONDS = 0.15f;
        public const float CARD_WIDTH_PIXELS = 132f;
        public const float CARD_HEIGHT_PIXELS = 190f;
        public const float FOOTPRINT_CELL_PIXELS = 24f;
    }

    public static class Markers
    {
        // CommandTargetMarkerPresenter
        public const float COMMAND_TARGET_MARKER_VISIBLE_SECONDS = 6f;
        public const float COMMAND_TARGET_RING_RADIUS_METRES = 0.8f;
        public const int COMMAND_TARGET_RING_SEGMENTS = 32;
        public const float COMMAND_TARGET_RING_GROUND_LIFT_METRES = 0.08f;
        public const float COMMAND_TARGET_RING_BASE_WIDTH_METRES = 0.12f;
        public const float COMMAND_TARGET_RING_PULSE_WIDTH_METRES = 0.04f;
        public const float COMMAND_TARGET_RING_PULSE_SPEED = 5f;

        // OrderMarks, OrderMarkPresenter (OS-D18)
        public const float ORDER_MARK_ARRIVED_METRES = 2.5f;
        public const float ORDER_MARK_ARRIVED_METRES_PER_UNIT = 0.25f; // a big group spreads out around the spot
        public const float ORDER_MARK_LONGEST_SECONDS = 60f;
        public const float ORDER_MARK_LABEL_HEIGHT_METRES = 0.9f;
        public const float THREAT_ARROW_RANGE_METRES = 80f;
        public const float THREAT_ARROW_SIZE_PIXELS = 48f;
        public const float THREAT_ARROW_EDGE_PIXELS = 110f; // clear of the resource bar and the squad chips
        public const float THREAT_LABEL_INSET_PIXELS = 84f; // sideways a label is wider than it is tall, so this is the sideways inset

        // RifleAimLinesPresenter
        public const float AIM_LINES_FALLBACK_START_HALF_ANGLE_DEGREES = 25f;
        public const float AIM_LINES_FALLBACK_CLOSE_SECONDS = 0.9f;
        public const float AIM_LINES_FALLBACK_POWER_MAX_HALF_ANGLE_DEGREES = 2f;
        public const float AIM_LINES_FALLBACK_RANGE_METRES = 20f;
        public const float AIM_LINES_CHEST_HEIGHT_METRES = 1f;
        public const float AIM_LINES_WIDTH_METRES = 0.07f;
        public const float AIM_LINES_DASH_LENGTH_METRES = 0.4f;

        // TradeOrderMarkerPresenter
        public const float TRADE_ORDER_POLE_HEIGHT_METRES = 3f;
    }

    public static class Sound
    {
        // SoundMixRules.ListeningPoint: measured in play, the camera is 35 m from the player on foot, up to 70 m when commanding and 87 m when
        // driving the caravan. All of those hear the ground they look at. Further out the point hangs in the air, and the ground goes quiet by itself.
        public const float LISTENING_POINT_IN_FRONT_OF_CAMERA_METRES = 90f;
        // AudioManager: far enough that Unity never adds its own distance falloff to ours
        public const float UNITY_ROLLOFF_STARTS_AT_METRES = 10000f;

        // UnitSoundCueSystem
        public const float FOOTSTEP_STRIDE_METRES = 0.8f;
        public const float SLOWEST_FOOTSTEPS_PER_SECOND = 1.6f;
        public const float FASTEST_FOOTSTEPS_PER_SECOND = 3.6f;
        public const float UNDEAD_FOOTSTEP_PITCH = 0.85f;
        public const float SECONDS_BETWEEN_GATHER_STROKES = 0.67f; // three strokes to the player's two-second harvest
        public const float SHORTEST_SECONDS_BETWEEN_GROANS = 12f;
        public const float LONGEST_SECONDS_BETWEEN_GROANS = 26f;

        // HitFeedbackSystem
        public const float UNDEAD_DEATH_PITCH = 0.75f;
    }

    public static class Menus
    {
        // PauseMenuController
        public const double UNSAVED_PROGRESS_WARNING_SECONDS = 60.0;

        // DialogueUIManager, NarrativeEventManager
        public const float UNRESOLVED_MANAGER_GRACE_SECONDS = 5f;

        // InputRebinding
        public const float REBIND_TIMEOUT_SECONDS = 15f;
    }
}
