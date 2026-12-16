using DotsMovementToolkit;
using Unity.Entities;
using UnityEngine;

public class PlayerControllerAuthoring : MonoBehaviour
{
    [Tooltip("Drag the empty hand socket child (EquipSocketAuthoring) here.")]
    public GameObject handSocket;

    [Tooltip("Child GameObject that acts as the aim arrow visual (shown while aiming).")]
    public GameObject aimIndicator;

    [Header("Combat")]
    [SearchableEnum] public DamageSource defaultAttack = DamageSource.Slash;

    [Header("Roll")]
    [Tooltip("World units covered by one roll.")]
    public float rollDistance = 3.2f;
    [Tooltip("Seconds from start to landing.")]
    public float rollDuration = 0.34f;
    [Tooltip("How sharply the roll slows down. 0 = constant speed, higher = faster start and longer glide out.")]
    public float rollSpeedCurvePower = 1.6f;
    [Tooltip("Invulnerable from the start of the roll until this fraction of it (0-1).")]
    [Range(0f, 1f)] public float rollInvulnerableUntilFraction = 0.8f;
    [Tooltip("Seconds after landing before the next roll can start.")]
    public float rollCooldown = 0.2f;
    [Tooltip("A roll pressed this many seconds before it is allowed still comes out.")]
    public float rollInputBufferWindow = 0.15f;
    [Tooltip("An attack pressed in the last this-many seconds of a roll fires on landing.")]
    public float rollAttackBufferWindow = 0.15f;
    [Range(0, 8)] public int rollAfterimageCount = 3;
    public float rollAfterimageLifetime = 0.18f;
    public Color rollAfterimageTint = new Color(0.6f, 0.95f, 0.9f, 0.55f);
    [Tooltip("Full turns the visual spins during one roll.")]
    public float rollSpinTurns = 1f;
    [Tooltip("Height above the feet that the visual spins around (about the middle of the body).")]
    public float rollVisualPivotHeight = 0.9f;
    public float rollLandingSquashDuration = 0.12f;
    [Tooltip("Hostile units closer than this (centre to centre) push the walking player out. Rolling ignores it.")]
    public float bodyBlockRadius = 1f;
    [Tooltip("Fastest the push-out moves the player. Keep it above walk speed or enemies stop blocking.")]
    public float bodyBlockPushSpeed = 8f;

    [Header("Debug — Starting Equipment")]
    [SearchableEnum] public ItemType debugSlot1 = ItemType.None;
    [SearchableEnum] public ItemType debugSlot2 = ItemType.None;
    [SearchableEnum] public ItemType debugSlot3 = ItemType.None;
    [SearchableEnum] public ItemType debugSlot4 = ItemType.None;

    [Header("Player Combat")]
    public float comboChainWindowSeconds = 0.45f;
    public float heavyChargeStartSeconds = 0.25f;
    public float heavyChargeFullSeconds = 0.8f;
    public float swordAssistRange = 5f;
    public float swordAssistHalfAngleDegrees = 60f;
    public float swordArcHalfAngleDegrees = 70f;
    public float lungeDistance = 0.35f;
    public float heavyLungeDistance = 0.6f;
    public float lungeSeconds = 0.1f;
    public float parryWindowSeconds = 0.18f;
    public float parryRecoverySeconds = 0.4f;
    public float parryFrontHalfAngleDegrees = 100f;
    public float staggerSeconds = 0.9f;
    public float parryMarkSeconds = 4f;
    public float bulletDeflectSpeedMultiplier = 1.2f;
    public int halfHeartsPerHit = 2;
    public int halfHeartsPerHeal = 2;
    public float hurtInvulnerableSeconds = 1f;
    public float bandageChannelSeconds = 1f;
    public float deathToGameOverSeconds = 1.5f;
    public float gunAssistHalfAngleDegrees = 12f;
    public float scopedMoveSpeedMultiplier = 0.35f;
    public float onFootOrderRange = 15f;

    [Header("Minion Groups")]
    [Tooltip("Number of group slots available at start (1–4). Upgrade system will write this at runtime.")]
    [Range(1, 4)] public int startingGroupCount = 1; // OS-D20: one squad; SquadUnlockRequest adds more

    [Tooltip("On foot, quick commands only reach squad members within this distance (CampLoop CL-D7).")]
    public float onFootCommandRadius = 15f;

    [Tooltip("One scene-object marker per group slot (index 0 = group 1). Shown at the order destination, hidden on arrival or overwrite.")]
    public GameObject[] groupOrderMarkers = new GameObject[4];

    [Header("Resources")]
    public int startingWood = 10;
    public int startingScrapMetal = 5;
    public int startingCorpses = 2;
    public int startingElectricity = 5;
    public int startingCurrency = 0;
    public int startingRevivalRounds = 3;

    [Header("Debug — Start Kit (test scenes only; a new game starts with none, PC-Q4)")]
    public bool debugStartWithAllGuns;
    public int debugStartingPistolRounds;
    public int debugStartingBlunderbussShot;
    public int debugStartingRifleRounds;
    public int debugStartingBandages;

    [Header("Workstation")]
    [Tooltip("Prefab with WorkstationAuthoring, instantiated when the player deploys (CampLoop_System.md §5).")]
    public GameObject workstationPrefab;

    [BakingVersion("stitchpunk", 10)]
    public class Baker : Baker<PlayerControllerAuthoring> {

        public override void Bake(PlayerControllerAuthoring controllerAuthoring) {
            Entity entity = GetEntity(TransformUsageFlags.Dynamic);
            AddComponent(entity, new Player());
            if (GetComponent<UnitAuthoring>(controllerAuthoring) == null)
            {
                GrassTrampleStampBaking.AddDefaultStamp(this, entity, controllerAuthoring, controllerAuthoring.bodyBlockRadius);
            }

            AddComponent(entity, new PlayerActionMap{ activeActionMap = ActionMaps.Player});
            
            AddComponent(entity, new Faction
            {
                factionType = FactionType.Player,
            });

            // Reviver systems query WithPresent<Target>, so Target must exist on the player (baked disabled).
            // The player is not a UnitAuthoring entity, so this is the only place it gets added.

            AddComponent(entity, new MovePlayerInput());
            SetComponentEnabled<MovePlayerInput>(entity, false);

            AddComponent(entity, new LookPlayerInput());
            SetComponentEnabled<LookPlayerInput>(entity, false);

            AddComponent(entity, new CursorPlayerInput());
            SetComponentEnabled<CursorPlayerInput>(entity, false);

            AddComponent(entity, new ZoomPlayerInput());
            SetComponentEnabled<ZoomPlayerInput>(entity, false);

            AddComponent(entity, new PlayerSelectedAttack { damageSource = controllerAuthoring.defaultAttack });

            AddComponent(entity, new CombatTarget());
            SetComponentEnabled<CombatTarget>(entity, false);

            AddComponent(entity, new AttackCooldown());
            SetComponentEnabled<AttackCooldown>(entity, false);

            AddComponent(entity, new OnAttackPlayerInput());
            SetComponentEnabled<OnAttackPlayerInput>(entity, false);

            AddComponent(entity, new OnInteractPlayerInput());
            SetComponentEnabled<OnInteractPlayerInput>(entity, false);

            AddComponent(entity, new OnRollPlayerInput());
            SetComponentEnabled<OnRollPlayerInput>(entity, false);

            AddComponent(entity, new PlayerRollSettings
            {
                rollDistance = controllerAuthoring.rollDistance,
                rollDuration = Mathf.Max(0.05f, controllerAuthoring.rollDuration),
                speedCurvePower = Mathf.Max(0f, controllerAuthoring.rollSpeedCurvePower),
                invulnerableUntilFraction = controllerAuthoring.rollInvulnerableUntilFraction,
                cooldownAfterRoll = controllerAuthoring.rollCooldown,
                inputBufferWindow = controllerAuthoring.rollInputBufferWindow,
                attackBufferWindow = controllerAuthoring.rollAttackBufferWindow,
                afterimageCount = controllerAuthoring.rollAfterimageCount,
                afterimageLifetime = controllerAuthoring.rollAfterimageLifetime,
                afterimageTint = new Unity.Mathematics.float4(
                    controllerAuthoring.rollAfterimageTint.r,
                    controllerAuthoring.rollAfterimageTint.g,
                    controllerAuthoring.rollAfterimageTint.b,
                    controllerAuthoring.rollAfterimageTint.a),
                spinTurns = controllerAuthoring.rollSpinTurns,
                visualPivotHeight = controllerAuthoring.rollVisualPivotHeight,
                landingSquashDuration = controllerAuthoring.rollLandingSquashDuration,
                bodyBlockRadius = controllerAuthoring.bodyBlockRadius,
                bodyBlockPushSpeed = controllerAuthoring.bodyBlockPushSpeed,
            });

            AddComponent(entity, new PlayerRoll());
            SetComponentEnabled<PlayerRoll>(entity, false);

            AddComponent(entity, new RollCooldown());
            SetComponentEnabled<RollCooldown>(entity, false);

            AddComponent(entity, new DodgeInvulnerable());
            SetComponentEnabled<DodgeInvulnerable>(entity, false);

            AddComponent(entity, new OnSneakPlayerInput());
            SetComponentEnabled<OnSneakPlayerInput>(entity, false);

            AddComponent(entity, new OnEquipmentSlotPlayerInput());
            SetComponentEnabled<OnEquipmentSlotPlayerInput>(entity, false);
            AddComponent(entity, new PlayerEquipmentSlots
            {
                itemSlot1 = ItemType.Pistol,
                itemSlot2 = ItemType.Blunderbuss,
                itemSlot3 = ItemType.Rifle,
                itemSlot4 = ItemType.Reviver,
            });

            AddComponent(entity, new PlayerCombatSettings
            {
                comboChainWindowSeconds = controllerAuthoring.comboChainWindowSeconds,
                heavyChargeStartSeconds = controllerAuthoring.heavyChargeStartSeconds,
                heavyChargeFullSeconds = controllerAuthoring.heavyChargeFullSeconds,
                swordAssistRange = controllerAuthoring.swordAssistRange,
                swordAssistHalfAngleDegrees = controllerAuthoring.swordAssistHalfAngleDegrees,
                swordArcHalfAngleDegrees = controllerAuthoring.swordArcHalfAngleDegrees,
                lungeDistance = controllerAuthoring.lungeDistance,
                heavyLungeDistance = controllerAuthoring.heavyLungeDistance,
                lungeSeconds = controllerAuthoring.lungeSeconds,
                parryWindowSeconds = controllerAuthoring.parryWindowSeconds,
                parryRecoverySeconds = controllerAuthoring.parryRecoverySeconds,
                parryFrontHalfAngleDegrees = controllerAuthoring.parryFrontHalfAngleDegrees,
                staggerSeconds = controllerAuthoring.staggerSeconds,
                parryMarkSeconds = controllerAuthoring.parryMarkSeconds,
                bulletDeflectSpeedMultiplier = controllerAuthoring.bulletDeflectSpeedMultiplier,
                halfHeartsPerHit = controllerAuthoring.halfHeartsPerHit,
                halfHeartsPerHeal = controllerAuthoring.halfHeartsPerHeal,
                hurtInvulnerableSeconds = controllerAuthoring.hurtInvulnerableSeconds,
                bandageChannelSeconds = controllerAuthoring.bandageChannelSeconds,
                deathToGameOverSeconds = controllerAuthoring.deathToGameOverSeconds,
                gunAssistHalfAngleDegrees = controllerAuthoring.gunAssistHalfAngleDegrees,
                scopedMoveSpeedMultiplier = controllerAuthoring.scopedMoveSpeedMultiplier,
                onFootOrderRange = controllerAuthoring.onFootOrderRange,
            });

            AddComponent(entity, new PlayerAimPoint());
            AddComponent(entity, new PlayerMeleeCombo());
            bool startWithAllGuns = controllerAuthoring.debugStartWithAllGuns;
            AddComponent(entity, new PlayerArsenal
            {
                hasPistol = startWithAllGuns,
                hasBlunderbuss = startWithAllGuns,
                hasRifle = startWithAllGuns,
                equippedGun = ItemType.None,
            });
            AddComponent(entity, new PlayerGunMagazines());

            AddComponent(entity, new AttackHeldPlayerInput());
            SetComponentEnabled<AttackHeldPlayerInput>(entity, false);
            AddComponent(entity, new OnAttackReleasedPlayerInput());
            SetComponentEnabled<OnAttackReleasedPlayerInput>(entity, false);
            AddComponent(entity, new FireHeldPlayerInput());
            SetComponentEnabled<FireHeldPlayerInput>(entity, false);
            AddComponent(entity, new OnFireReleasedPlayerInput());
            SetComponentEnabled<OnFireReleasedPlayerInput>(entity, false);
            AddComponent(entity, new OnFirePressedPlayerInput());
            SetComponentEnabled<OnFirePressedPlayerInput>(entity, false);
            AddComponent(entity, new ScopePlayerInput());
            SetComponentEnabled<ScopePlayerInput>(entity, false);
            AddComponent(entity, new OnParryPlayerInput());
            SetComponentEnabled<OnParryPlayerInput>(entity, false);
            AddComponent(entity, new OnReloadPlayerInput());
            SetComponentEnabled<OnReloadPlayerInput>(entity, false);
            AddComponent(entity, new BandageHeldPlayerInput());
            SetComponentEnabled<BandageHeldPlayerInput>(entity, false);
            AddComponent(entity, new InteractHeldPlayerInput());
            SetComponentEnabled<InteractHeldPlayerInput>(entity, false);
            AddComponent(entity, new PlayerHarvest());
            SetComponentEnabled<PlayerHarvest>(entity, false);
            AddComponent(entity, new CommandLayerPlayerInput());
            SetComponentEnabled<CommandLayerPlayerInput>(entity, false);
            AddComponent(entity, new OnOrderPlayerInput());
            SetComponentEnabled<OnOrderPlayerInput>(entity, false);
            AddComponent(entity, new OnSquadSelectPlayerInput());
            SetComponentEnabled<OnSquadSelectPlayerInput>(entity, false);

            AddComponent(entity, new PlayerMeleeArcSwing());
            SetComponentEnabled<PlayerMeleeArcSwing>(entity, false);
            AddComponent(entity, new PlayerLunge());
            SetComponentEnabled<PlayerLunge>(entity, false);
            AddComponent(entity, new PlayerParry());
            SetComponentEnabled<PlayerParry>(entity, false);
            AddComponent(entity, new ParryLanded());
            SetComponentEnabled<ParryLanded>(entity, false);
            AddComponent(entity, new HurtInvulnerable());
            SetComponentEnabled<HurtInvulnerable>(entity, false);
            AddComponent(entity, new PlayerDeath());
            SetComponentEnabled<PlayerDeath>(entity, false);
            AddComponent(entity, new PlayerBandageChannel());
            SetComponentEnabled<PlayerBandageChannel>(entity, false);
            AddComponent(entity, new PlayerReload());
            SetComponentEnabled<PlayerReload>(entity, false);
            AddComponent(entity, new PlayerGunCooldown());
            SetComponentEnabled<PlayerGunCooldown>(entity, false);
            AddComponent(entity, new PlayerRifleCharge());
            SetComponentEnabled<PlayerRifleCharge>(entity, false);

            AddComponent(entity, new OnDropPlayerInput());
            SetComponentEnabled<OnDropPlayerInput>(entity, false);

            AddComponent(entity, new AimPlayerInput());
            SetComponentEnabled<AimPlayerInput>(entity, false);

            AddComponent(entity, new AimDirection { direction = new Unity.Mathematics.float3(0f, 0f, 1f) });

            Entity indicatorEntity = controllerAuthoring.aimIndicator != null
                ? GetEntity(controllerAuthoring.aimIndicator, TransformUsageFlags.Dynamic)
                : Entity.Null;
            AddComponent(entity, new AimIndicatorRef { visualEntity = indicatorEntity });

            AddComponent(entity, new OnMinionMoveCommand());
            SetComponentEnabled<OnMinionMoveCommand>(entity, false);

            AddComponent(entity, new OnMinionInteractCommand());
            SetComponentEnabled<OnMinionInteractCommand>(entity, false);

            AddComponent(entity, new OnMinionAttackCommand());
            SetComponentEnabled<OnMinionAttackCommand>(entity, false);

            AddComponent(entity, new OnMinionDefendCommand());
            SetComponentEnabled<OnMinionDefendCommand>(entity, false);

            AddComponent(entity, new OnMinionFollowCommand());
            SetComponentEnabled<OnMinionFollowCommand>(entity, false);

            AddComponent(entity, new OnCycleGroupInput());
            SetComponentEnabled<OnCycleGroupInput>(entity, false);

            AddComponent(entity, new OnQuickCommandInput());
            SetComponentEnabled<OnQuickCommandInput>(entity, false);

            AddComponent(entity, new OnSelectPlayerInput());
            SetComponentEnabled<OnSelectPlayerInput>(entity, false);

            AddComponent(entity, new OnCommandPlayerInput());
            SetComponentEnabled<OnCommandPlayerInput>(entity, false);

            AddComponent(entity, new OnSnapCameraBackInput());
            SetComponentEnabled<OnSnapCameraBackInput>(entity, false);

            AddComponent(entity, new PlayerMinionGroupsData
            {
                unlockedGroupCount = controllerAuthoring.startingGroupCount,
                assignmentGroupIndex = 0
            });

            AddComponent(entity, new PlayerSquadSettings { onFootCommandRadius = controllerAuthoring.onFootCommandRadius });

            DynamicBuffer<PlayerHordeSlot> hordeSlots = AddBuffer<PlayerHordeSlot>(entity);
            for (int slotIndex = 0; slotIndex < 4; slotIndex++)
            {
                // Named so the Entities window doesn't show these as "Player" duplicates.
                Entity hordeEntity = CreateAdditionalEntity(
                    TransformUsageFlags.None, false, $"Player Horde {slotIndex + 1}");

                Entity markerEntity = Entity.Null;
                if (controllerAuthoring.groupOrderMarkers != null
                    && slotIndex < controllerAuthoring.groupOrderMarkers.Length
                    && controllerAuthoring.groupOrderMarkers[slotIndex] != null)
                {
                    markerEntity = GetEntity(controllerAuthoring.groupOrderMarkers[slotIndex], TransformUsageFlags.Dynamic);
                }

                AddComponent(hordeEntity, new Horde
                {
                    hordeId        = slotIndex + 1,
                    targetPosition = new Unity.Mathematics.float3(0f, 0f, 0f),
                    targetEntity   = Entity.Null,
                    flowFieldIndex = -1,
                    memberCount    = 0,
                    isActive       = true,
                    needsPathUpdate = false,
                });
                AddComponent(hordeEntity, new HordeOrderMarker { markerEntity = markerEntity });
                AddBuffer<HordeMemberBuffer>(hordeEntity);
                hordeSlots.Add(new PlayerHordeSlot { hordeEntity = hordeEntity });
            }

            AddComponent(entity, new SelectionBoxData());
            SetComponentEnabled<SelectionBoxData>(entity, false);

            AddComponent(entity, new CursorScreenPosition());

            Entity socketEntity = controllerAuthoring.handSocket != null
                ? GetEntity(controllerAuthoring.handSocket, TransformUsageFlags.Dynamic)
                : Entity.Null;
            AddComponent(entity, new UnitEquip { socketEntity = socketEntity });

            // One row per ResourceType in enum order so the ledger and snapshot agree on a fixed layout.
            DynamicBuffer<ResourceStack> resourceStacks = AddBuffer<ResourceStack>(entity);
            resourceStacks.Add(new ResourceStack { resourceType = ResourceType.Wood, amount = controllerAuthoring.startingWood });
            resourceStacks.Add(new ResourceStack { resourceType = ResourceType.ScrapMetal, amount = controllerAuthoring.startingScrapMetal });
            resourceStacks.Add(new ResourceStack { resourceType = ResourceType.Corpse, amount = controllerAuthoring.startingCorpses });
            resourceStacks.Add(new ResourceStack { resourceType = ResourceType.Electricity, amount = controllerAuthoring.startingElectricity });
            resourceStacks.Add(new ResourceStack { resourceType = ResourceType.Currency, amount = controllerAuthoring.startingCurrency });
            resourceStacks.Add(new ResourceStack { resourceType = ResourceType.RevivalRound, amount = controllerAuthoring.startingRevivalRounds });
            resourceStacks.Add(new ResourceStack { resourceType = ResourceType.PistolRounds, amount = controllerAuthoring.debugStartingPistolRounds });
            resourceStacks.Add(new ResourceStack { resourceType = ResourceType.BlunderbussShot, amount = controllerAuthoring.debugStartingBlunderbussShot });
            resourceStacks.Add(new ResourceStack { resourceType = ResourceType.RifleRounds, amount = controllerAuthoring.debugStartingRifleRounds });
            resourceStacks.Add(new ResourceStack { resourceType = ResourceType.Bandage, amount = controllerAuthoring.debugStartingBandages });
            resourceStacks.Add(new ResourceStack { resourceType = ResourceType.Ore, amount = 0 });
            resourceStacks.Add(new ResourceStack { resourceType = ResourceType.Food, amount = 0 });
            AddBuffer<StorageCapacity>(entity);
            AddBuffer<ResourceChangeRequest>(entity);
            AddComponent(entity, new ResourceShortfall());
            SetComponentEnabled<ResourceShortfall>(entity, false);
            // Null = the player holds the ledger; a caravan takes it over when it links.
            AddComponent(entity, new ResourceLedgerLink { ledgerHolder = Entity.Null });
            AddComponent(entity, new PlayerResourcesSnapshot
            {
                wood          = controllerAuthoring.startingWood,
                scrapMetal    = controllerAuthoring.startingScrapMetal,
                corpse        = controllerAuthoring.startingCorpses,
                electricity   = controllerAuthoring.startingElectricity,
                currency      = controllerAuthoring.startingCurrency,
                revivalRound  = controllerAuthoring.startingRevivalRounds,
            });

            Entity workstationPrefabEntity = controllerAuthoring.workstationPrefab != null
                ? GetEntity(controllerAuthoring.workstationPrefab, TransformUsageFlags.Dynamic)
                : Entity.Null;
            AddComponent(entity, new WorkstationPrefabReference { prefab = workstationPrefabEntity });
            AddComponent(entity, new PlayerWorkstationLink { workstation = Entity.Null });
            AddComponent(entity, new OnDeployWorkstationInput());
            SetComponentEnabled<OnDeployWorkstationInput>(entity, false);
            AddComponent(entity, new PlayerWorkstationPlacement());
            SetComponentEnabled<PlayerWorkstationPlacement>(entity, false);
            AddComponent(entity, new WorkstationMounted());
            SetComponentEnabled<WorkstationMounted>(entity, false);
            AddComponent(entity, new WorkstationDismountRequest());
            SetComponentEnabled<WorkstationDismountRequest>(entity, false);
            AddComponent(entity, new DrivingCaravan { caravan = Entity.Null });
            SetComponentEnabled<DrivingCaravan>(entity, false);
            AddComponent(entity, new PlayerTalkTarget());
            AddComponent(entity, new CaravanDriveInput());
            AddComponent(entity, new OnExitVehicleInput());
            SetComponentEnabled<OnExitVehicleInput>(entity, false);

            // Camp build mode (OpenWorldSlice OS-D13/OS-D14).
            AddComponent(entity, new PlayerBuildMode());
            SetComponentEnabled<PlayerBuildMode>(entity, false);
            AddComponent(entity, new OnBuildModeEntryRequest());
            SetComponentEnabled<OnBuildModeEntryRequest>(entity, false);
            AddComponent(entity, new BuildCursorInput());
            AddComponent(entity, new OnBuildPlaceInput());
            SetComponentEnabled<OnBuildPlaceInput>(entity, false);
            AddComponent(entity, new OnBuildRotateInput());
            SetComponentEnabled<OnBuildRotateInput>(entity, false);
            AddComponent(entity, new OnBuildCycleInput());
            SetComponentEnabled<OnBuildCycleInput>(entity, false);
            AddComponent(entity, new OnBuildExitInput());
            SetComponentEnabled<OnBuildExitInput>(entity, false);
            AddComponent(entity, new BuildPreview());
            AddComponent(entity, new PlayerWireTool());
            AddBuffer<BuildPreviewFootprintCell>(entity);
            AddBuffer<BuildGridCornerHeight>(entity);

            // Health and Dead come from HealthAuthoring on the BaseUnit parent prefab (100 HP there);
            // adding them here is a duplicate-component bake error. PlayerDeathSystem clears Dead.
            // Threat bookkeeping only registers sources whose faction is in the victim's AttackFaction list.
            AddBuffer<ThreatEntry>(entity);
            DynamicBuffer<AttackFaction> attackFactions = AddBuffer<AttackFaction>(entity);
            attackFactions.Add(new AttackFaction { faction = FactionType.Bandits });
            attackFactions.Add(new AttackFaction { faction = FactionType.Rottens });

            AddComponent(entity, new CutsceneActor());
            SetComponentEnabled<CutsceneActor>(entity, false);

            AddComponent(entity, new CoatMenuOpen());
            SetComponentEnabled<CoatMenuOpen>(entity, false);

            AddComponent(entity, new PlayerViewCorridor());
            SetComponentEnabled<PlayerViewCorridor>(entity, false);
        }
    }
}

