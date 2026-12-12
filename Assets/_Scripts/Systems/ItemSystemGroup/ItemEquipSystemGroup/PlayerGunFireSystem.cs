using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

// Fires the player's equipped gun (PlayerCombat_System.md §3.5, PC-D8): pistol tap, blunderbuss spray,
// rifle quick (hold, lines close, release; power shot) and rifle scoped (exact cursor point).
// Runs after PlayerUnequipSystem so a held rock consumes Fire first; a gun only fires when equippedGun != None.
// Reload, cooldown tick, auto-reload and dry fire belong to PlayerGunEquipReloadSystem (PlayerInputSystemGroup, earlier).
[UpdateInGroup(typeof(ItemEquipSystemGroup))]
[UpdateAfter(typeof(PlayerUnequipSystem))]
[UpdateBefore(typeof(AiShootSystem))]
public partial struct PlayerGunFireSystem : ISystem
{
    private const float FALLBACK_PROJECTILE_SPEED = 25f;
    private const float FALLBACK_PLAYER_PROJECTILE_RANGE = 20f;
    private const float FALLBACK_GUN_ASSIST_HALF_ANGLE_DEGREES = 12f;
    private const float FALLBACK_MUZZLE_HEIGHT = 1f;
    private const float FALLBACK_MUZZLE_FORWARD_OFFSET = 0.5f;

    private const float TRAUMA_PISTOL = 0.1f;
    private const float TRAUMA_RIFLE = 0.15f;
    private const float TRAUMA_BLUNDERBUSS = 0.3f;
    private const float TRAUMA_POWER_SHOT = 0.35f;

    private Random spreadRandom;

    public void OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<Player>();
        state.RequireForUpdate<ItemLibrary>();
        spreadRandom = new Random(0x6E624EB7u);
    }

    public void OnUpdate(ref SystemState state)
    {
        Entity playerEntity = SystemAPI.GetSingletonEntity<Player>();
        EntityManager entityManager = state.EntityManager;
        if (!entityManager.HasComponent<PlayerArsenal>(playerEntity)
            || !entityManager.HasComponent<PlayerGunMagazines>(playerEntity)
            || !entityManager.HasComponent<OnFirePressedPlayerInput>(playerEntity)) return;

        PlayerArsenal arsenal = entityManager.GetComponentData<PlayerArsenal>(playerEntity);
        bool hasRifleCharge = entityManager.HasComponent<PlayerRifleCharge>(playerEntity);

        if (arsenal.equippedGun == ItemType.None)
        {
            DisableRifleCharge(entityManager, playerEntity, hasRifleCharge);
            return;
        }

        // Always consumed while a gun is equipped, even when it cannot fire, so a stale press never fires later.
        bool firePressed = entityManager.IsComponentEnabled<OnFirePressedPlayerInput>(playerEntity);
        bool fireReleased = IsEnabled<OnFireReleasedPlayerInput>(entityManager, playerEntity);
        bool fireHeld = IsEnabled<FireHeldPlayerInput>(entityManager, playerEntity);
        if (firePressed) entityManager.SetComponentEnabled<OnFirePressedPlayerInput>(playerEntity, false);
        if (fireReleased) entityManager.SetComponentEnabled<OnFireReleasedPlayerInput>(playerEntity, false);

        if (!IsGunInputAllowed(ref state, entityManager, playerEntity))
        {
            DisableRifleCharge(entityManager, playerEntity, hasRifleCharge);
            return;
        }

        bool scoped = IsEnabled<ScopePlayerInput>(entityManager, playerEntity);
        bool rifleQuickMode = arsenal.equippedGun == ItemType.Rifle && !scoped;
        if (!rifleQuickMode) DisableRifleCharge(entityManager, playerEntity, hasRifleCharge);

        PlayerGunMagazines magazines = entityManager.GetComponentData<PlayerGunMagazines>(playerEntity);
        bool canFire = GetLoadedRounds(in magazines, arsenal.equippedGun) > 0
                       && !IsEnabled<PlayerReload>(entityManager, playerEntity)
                       && !IsEnabled<PlayerGunCooldown>(entityManager, playerEntity);

        if (rifleQuickMode)
        {
            if (!hasRifleCharge) return;
            bool charging = entityManager.IsComponentEnabled<PlayerRifleCharge>(playerEntity);

            if (firePressed && canFire && !charging)
            {
                // Press and release inside one Update: a zero-length charge still fires (lines fully open).
                if (fireReleased)
                {
                    FireGun(ref state, entityManager, playerEntity, arsenal.equippedGun, false, 0f);
                    return;
                }
                entityManager.SetComponentData(playerEntity, new PlayerRifleCharge { elapsed = 0f });
                entityManager.SetComponentEnabled<PlayerRifleCharge>(playerEntity, true);
                return;
            }
            if (!charging) return;

            PlayerRifleCharge rifleCharge = entityManager.GetComponentData<PlayerRifleCharge>(playerEntity);
            if (fireReleased)
            {
                DisableRifleCharge(entityManager, playerEntity, true);
                if (canFire) FireGun(ref state, entityManager, playerEntity, arsenal.equippedGun, false, rifleCharge.elapsed);
                return;
            }
            if (!fireHeld || !canFire)
            {
                // The release was lost or the shot became impossible (reload, cooldown): drop the charge.
                DisableRifleCharge(entityManager, playerEntity, true);
                return;
            }
            rifleCharge.elapsed += SystemAPI.Time.DeltaTime;
            entityManager.SetComponentData(playerEntity, rifleCharge);
            return;
        }

        if (firePressed && canFire)
            FireGun(ref state, entityManager, playerEntity, arsenal.equippedGun, scoped, 0f);
    }

    private void FireGun(ref SystemState state, EntityManager entityManager, Entity playerEntity, ItemType gunType,
        bool scoped, float rifleChargeElapsed)
    {
        BlobAssetReference<ItemLibraryBlob> itemLibrary = SystemAPI.GetSingleton<ItemLibrary>().library;
        int itemIndex = (int)gunType;
        if (itemIndex < 0 || itemIndex >= itemLibrary.Value.items.Length) return;
        ref ItemBlob gunBlob = ref itemLibrary.Value.items[itemIndex];

        // Copied to a local Entity first: Instantiate is a structural change and invalidates the buffer.
        Entity itemLibraryEntity = SystemAPI.GetSingletonEntity<ItemLibrary>();
        if (!entityManager.HasBuffer<ItemProjectilePrefab>(itemLibraryEntity)) return;
        DynamicBuffer<ItemProjectilePrefab> projectilePrefabs = entityManager.GetBuffer<ItemProjectilePrefab>(itemLibraryEntity, true);
        if (itemIndex >= projectilePrefabs.Length) return;
        Entity projectilePrefab = projectilePrefabs[itemIndex].prefab;
        if (projectilePrefab == Entity.Null) return;

        LocalTransform playerTransform = entityManager.GetComponentData<LocalTransform>(playerEntity);
        float3 aimDirection = ReadPlanarAimDirection(entityManager, playerEntity, playerTransform);
        float3 muzzlePosition = ResolveMuzzlePosition(entityManager, playerEntity, playerTransform, aimDirection);

        float projectileSpeed = gunBlob.projectileSpeed > 0f ? gunBlob.projectileSpeed : FALLBACK_PROJECTILE_SPEED;
        float projectileRange = gunBlob.playerProjectileRange > 0f ? gunBlob.playerProjectileRange : FALLBACK_PLAYER_PROJECTILE_RANGE;
        float lifetimeSeconds = projectileRange / projectileSpeed;

        SoundType gunshotSound = SoundType.GunshotPistol;
        float traumaAmount = TRAUMA_PISTOL;

        if (gunType == ItemType.Blunderbuss)
        {
            float3 sprayCenter = ApplyGunAssist(ref state, entityManager, playerEntity, playerTransform.Position, aimDirection, projectileRange,
                out Entity unusedTarget, out float unusedAngle);
            int pelletCount = math.max(1, gunBlob.pelletCount);
            float spreadHalfAngle = math.max(0f, gunBlob.spreadHalfAngleDegrees);
            for (int pelletIndex = 0; pelletIndex < pelletCount; pelletIndex++)
            {
                // Evenly across ±spread, deterministic: one pellet sits dead centre when the count is odd.
                float fraction = pelletCount == 1 ? 0.5f : (float)pelletIndex / (pelletCount - 1);
                float pelletAngle = math.lerp(-spreadHalfAngle, spreadHalfAngle, fraction);
                ProjectileSpawnUtil.SpawnProjectile(entityManager, projectilePrefab, muzzlePosition,
                    RotatePlanar(sprayCenter, pelletAngle), projectileSpeed, playerEntity, gunBlob.playerAttack, lifetimeSeconds);
            }
            gunshotSound = SoundType.GunshotBlunderbuss;
            traumaAmount = TRAUMA_BLUNDERBUSS;
        }
        else if (gunType == ItemType.Rifle && scoped)
        {
            // Scoped never assists: straight at the cursor ground point.
            float3 flightDirection = aimDirection;
            if (entityManager.HasComponent<PlayerAimPoint>(playerEntity))
            {
                PlayerAimPoint aimPoint = entityManager.GetComponentData<PlayerAimPoint>(playerEntity);
                if (aimPoint.hasCursorPoint)
                {
                    float2 towardCursor = math.normalizesafe((aimPoint.worldPoint - muzzlePosition).xz, aimDirection.xz);
                    flightDirection = new float3(towardCursor.x, 0f, towardCursor.y);
                }
            }
            ProjectileSpawnUtil.SpawnProjectile(entityManager, projectilePrefab, muzzlePosition, flightDirection,
                projectileSpeed, playerEntity, gunBlob.playerAttack, lifetimeSeconds);
            gunshotSound = SoundType.GunshotRifle;
            traumaAmount = TRAUMA_RIFLE;
        }
        else if (gunType == ItemType.Rifle)
        {
            float currentHalfAngle = PlayerCombatRules.RifleLinesHalfAngle(rifleChargeElapsed,
                gunBlob.aimLinesStartHalfAngleDegrees, gunBlob.aimLinesCloseSeconds);
            float3 assistedDirection = ApplyGunAssist(ref state, entityManager, playerEntity, playerTransform.Position, aimDirection, projectileRange,
                out Entity assistTarget, out float angleToTargetDegrees);

            // Power shot needs the lines closed AND the assist target between them (angle measured from the drawn aim).
            bool powerShot = assistTarget != Entity.Null
                && PlayerCombatRules.IsRiflePowerShot(currentHalfAngle, gunBlob.powerShotMaxHalfAngleDegrees, angleToTargetDegrees);

            float3 flightDirection;
            DamageSource damageSource;
            if (powerShot)
            {
                flightDirection = assistedDirection;
                damageSource = gunBlob.powerShotAttack;
                gunshotSound = SoundType.PowerShot;
                traumaAmount = TRAUMA_POWER_SHOT;
            }
            else
            {
                float deviationDegrees = currentHalfAngle > 0f ? spreadRandom.NextFloat(-currentHalfAngle, currentHalfAngle) : 0f;
                flightDirection = RotatePlanar(assistedDirection, deviationDegrees);
                damageSource = gunBlob.playerAttack;
                gunshotSound = SoundType.GunshotRifle;
                traumaAmount = TRAUMA_RIFLE;
            }
            ProjectileSpawnUtil.SpawnProjectile(entityManager, projectilePrefab, muzzlePosition, flightDirection,
                projectileSpeed, playerEntity, damageSource, lifetimeSeconds);
        }
        else
        {
            float3 flightDirection = ApplyGunAssist(ref state, entityManager, playerEntity, playerTransform.Position, aimDirection, projectileRange,
                out Entity unusedTarget, out float unusedAngle);
            ProjectileSpawnUtil.SpawnProjectile(entityManager, projectilePrefab, muzzlePosition, flightDirection,
                projectileSpeed, playerEntity, gunBlob.playerAttack, lifetimeSeconds);
        }

        PlayerGunMagazines magazines = entityManager.GetComponentData<PlayerGunMagazines>(playerEntity);
        SetLoadedRounds(ref magazines, gunType, math.max(0, GetLoadedRounds(in magazines, gunType) - 1));
        entityManager.SetComponentData(playerEntity, magazines);

        if (gunBlob.playerFireCooldownSeconds > 0f && entityManager.HasComponent<PlayerGunCooldown>(playerEntity))
        {
            entityManager.SetComponentData(playerEntity, new PlayerGunCooldown { remaining = gunBlob.playerFireCooldownSeconds });
            entityManager.SetComponentEnabled<PlayerGunCooldown>(playerEntity, true);
        }

        EntityCommandBuffer soundCommandBuffer = new EntityCommandBuffer(Allocator.Temp);
        SoundUtil.PlayOn(ref soundCommandBuffer, gunshotSound, playerEntity);
        soundCommandBuffer.Playback(entityManager);
        soundCommandBuffer.Dispose();

        if (SystemAPI.TryGetSingletonEntity<CameraShake>(out Entity cameraShakeEntity))
        {
            float cameraTrauma = entityManager.GetComponentData<CameraShake>(cameraShakeEntity).trauma;
            entityManager.SetComponentData(cameraShakeEntity, new CameraShake { trauma = math.min(1f, cameraTrauma + traumaAmount) });
        }
    }

    // Snaps toward the best hostile within ±gunAssistHalfAngleDegrees. Same candidate filter as PlayerCombatTargetingSystem
    // (allies, minions, workstation, caravan, dead and immune excluded). Returns the raw aim when nothing qualifies.
    private float3 ApplyGunAssist(ref SystemState state, EntityManager entityManager, Entity playerEntity, float3 playerPosition,
        float3 aimDirection, float assistRange, out Entity assistTarget, out float angleToTargetDegrees)
    {
        assistTarget = Entity.Null;
        angleToTargetDegrees = float.MaxValue;

        float assistHalfAngleDegrees = FALLBACK_GUN_ASSIST_HALF_ANGLE_DEGREES;
        if (entityManager.HasComponent<PlayerCombatSettings>(playerEntity))
            assistHalfAngleDegrees = entityManager.GetComponentData<PlayerCombatSettings>(playerEntity).gunAssistHalfAngleDegrees;
        if (assistHalfAngleDegrees <= 0f) return aimDirection;

        bool playerHasFaction = entityManager.HasComponent<Faction>(playerEntity);
        FactionType playerFactionType = playerHasFaction ? entityManager.GetComponentData<Faction>(playerEntity).factionType : default;

        EntityQuery candidateQuery = SystemAPI.QueryBuilder()
            .WithAll<Health, LocalTransform>()
            .WithNone<Player, PlayerImmune, Dead>()
            .WithNone<Minion, Workstation, Caravan>()
            .Build();
        NativeArray<Entity> candidateEntities = candidateQuery.ToEntityArray(Allocator.Temp);
        NativeArray<LocalTransform> candidateTransforms = candidateQuery.ToComponentDataArray<LocalTransform>(Allocator.Temp);

        float bestScore = float.MaxValue;
        float3 bestPosition = float3.zero;
        for (int candidateIndex = 0; candidateIndex < candidateEntities.Length; candidateIndex++)
        {
            Entity candidateEntity = candidateEntities[candidateIndex];
            if (playerHasFaction && entityManager.HasComponent<Faction>(candidateEntity)
                && entityManager.GetComponentData<Faction>(candidateEntity).factionType == playerFactionType) continue;

            float3 candidatePosition = candidateTransforms[candidateIndex].Position;
            float score = PlayerCombatRules.ScoreAssistTarget(playerPosition, aimDirection, candidatePosition,
                assistRange, assistHalfAngleDegrees);
            if (score < bestScore)
            {
                bestScore = score;
                assistTarget = candidateEntity;
                bestPosition = candidatePosition;
            }
        }
        candidateEntities.Dispose();
        candidateTransforms.Dispose();

        if (assistTarget == Entity.Null) return aimDirection;

        float2 towardTarget = math.normalizesafe(bestPosition.xz - playerPosition.xz, aimDirection.xz);
        float cosine = math.clamp(math.dot(towardTarget, aimDirection.xz), -1f, 1f);
        angleToTargetDegrees = math.degrees(math.acos(cosine));
        return new float3(towardTarget.x, 0f, towardTarget.y);
    }

    private bool IsGunInputAllowed(ref SystemState state, EntityManager entityManager, Entity playerEntity)
    {
        // A scene without the narrative singleton behaves as "no cutscene" (same as PlayerAttackSystem).
        bool cutsceneActive = SystemAPI.TryGetSingletonEntity<NarrativeEventTag>(out Entity narrativeEntity)
            && entityManager.IsComponentEnabled<CutsceneActiveTag>(narrativeEntity);
        if (cutsceneActive) return false;
        if (entityManager.HasComponent<PlayerActionMap>(playerEntity)
            && entityManager.GetComponentData<PlayerActionMap>(playerEntity).activeActionMap != ActionMaps.Player) return false;
        if (IsEnabled<PlayerRoll>(entityManager, playerEntity)) return false;
        if (IsEnabled<PlayerDeath>(entityManager, playerEntity)) return false;
        if (IsEnabled<PlayerParry>(entityManager, playerEntity)) return false;
        if (IsEnabled<WorkstationMounted>(entityManager, playerEntity)) return false;
        if (IsEnabled<DrivingCaravan>(entityManager, playerEntity)) return false;
        return true;
    }

    private static float3 ReadPlanarAimDirection(EntityManager entityManager, Entity playerEntity, in LocalTransform playerTransform)
    {
        float3 forward = playerTransform.Forward();
        float2 fallbackPlanar = math.normalizesafe(forward.xz, new float2(0f, 1f));
        float2 aimPlanar = fallbackPlanar;
        if (entityManager.HasComponent<AimDirection>(playerEntity))
            aimPlanar = math.normalizesafe(entityManager.GetComponentData<AimDirection>(playerEntity).direction.xz, fallbackPlanar);
        return new float3(aimPlanar.x, 0f, aimPlanar.y);
    }

    // The equip socket when the player has one (as AiShootSystem), else chest height a little ahead along the aim.
    private static float3 ResolveMuzzlePosition(EntityManager entityManager, Entity playerEntity, in LocalTransform playerTransform,
        in float3 aimDirection)
    {
        if (entityManager.HasComponent<UnitEquip>(playerEntity))
        {
            Entity socketEntity = entityManager.GetComponentData<UnitEquip>(playerEntity).socketEntity;
            if (socketEntity != Entity.Null && entityManager.Exists(socketEntity) && entityManager.HasComponent<LocalToWorld>(socketEntity))
                return entityManager.GetComponentData<LocalToWorld>(socketEntity).Position;
        }
        return playerTransform.Position + new float3(0f, FALLBACK_MUZZLE_HEIGHT, 0f) + aimDirection * FALLBACK_MUZZLE_FORWARD_OFFSET;
    }

    private static float3 RotatePlanar(in float3 planarDirection, float angleDegrees)
    {
        float3 rotated = math.mul(quaternion.RotateY(math.radians(angleDegrees)), planarDirection);
        float2 rotatedPlanar = math.normalizesafe(rotated.xz, planarDirection.xz);
        return new float3(rotatedPlanar.x, 0f, rotatedPlanar.y);
    }

    private static void DisableRifleCharge(EntityManager entityManager, Entity playerEntity, bool hasRifleCharge)
    {
        if (hasRifleCharge && entityManager.IsComponentEnabled<PlayerRifleCharge>(playerEntity))
            entityManager.SetComponentEnabled<PlayerRifleCharge>(playerEntity, false);
    }

    private static bool IsEnabled<TComponent>(EntityManager entityManager, Entity playerEntity)
        where TComponent : unmanaged, IComponentData, IEnableableComponent
    {
        return entityManager.HasComponent<TComponent>(playerEntity) && entityManager.IsComponentEnabled<TComponent>(playerEntity);
    }

    // Private on purpose: PlayerGunMagazineAccess lives in a parallel worker's file and may not compile yet.
    private static int GetLoadedRounds(in PlayerGunMagazines magazines, ItemType gunType)
    {
        switch (gunType)
        {
            case ItemType.Pistol: return magazines.pistolLoaded;
            case ItemType.Blunderbuss: return magazines.blunderbussLoaded;
            case ItemType.Rifle: return magazines.rifleLoaded;
            default: return 0;
        }
    }

    private static void SetLoadedRounds(ref PlayerGunMagazines magazines, ItemType gunType, int loadedRounds)
    {
        switch (gunType)
        {
            case ItemType.Pistol: magazines.pistolLoaded = loadedRounds; break;
            case ItemType.Blunderbuss: magazines.blunderbussLoaded = loadedRounds; break;
            case ItemType.Rifle: magazines.rifleLoaded = loadedRounds; break;
        }
    }
}
