using Unity.Burst;
using Unity.Entities;

// Runs in PlayerInputSystemGroup, not PlayerEquipmentSystemGroup: PlayerEquipmentInputSystem disables
// OnEquipmentSlotPlayerInput the same frame, so by the equipment group the press is already gone.
// This system only reads the slot press and never consumes it.
[BurstCompile]
[UpdateInGroup(typeof(PlayerInputSystemGroup))]
[UpdateBefore(typeof(PlayerEquipmentInputSystem))]
public partial struct PlayerGunEquipReloadSystem : ISystem
{
    [BurstCompile]
    public void OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<Player>();
        state.RequireForUpdate<PlayerArsenal>();
        state.RequireForUpdate<PlayerGunMagazines>();
        state.RequireForUpdate<ItemLibrary>();
        state.RequireForUpdate<EndSimulationEntityCommandBufferSystem.Singleton>();
    }

    [BurstCompile]
    public void OnUpdate(ref SystemState state)
    {
        Entity playerEntity = SystemAPI.GetSingletonEntity<Player>();
        float deltaTime = SystemAPI.Time.DeltaTime;

        if (SystemAPI.HasComponent<PlayerGunCooldown>(playerEntity) && SystemAPI.IsComponentEnabled<PlayerGunCooldown>(playerEntity))
        {
            RefRW<PlayerGunCooldown> gunCooldown = SystemAPI.GetComponentRW<PlayerGunCooldown>(playerEntity);
            gunCooldown.ValueRW.remaining -= deltaTime;
            if (gunCooldown.ValueRO.remaining <= 0f)
                SystemAPI.SetComponentEnabled<PlayerGunCooldown>(playerEntity, false);
        }

        bool playerIsDead = SystemAPI.HasComponent<PlayerDeath>(playerEntity) && SystemAPI.IsComponentEnabled<PlayerDeath>(playerEntity);
        bool playerIsRolling = SystemAPI.HasComponent<PlayerRoll>(playerEntity) && SystemAPI.IsComponentEnabled<PlayerRoll>(playerEntity);
        bool reloadComponentPresent = SystemAPI.HasComponent<PlayerReload>(playerEntity);
        bool reloadRunning = reloadComponentPresent && SystemAPI.IsComponentEnabled<PlayerReload>(playerEntity);

        RefRW<PlayerArsenal> arsenal = SystemAPI.GetComponentRW<PlayerArsenal>(playerEntity);
        RefRW<PlayerGunMagazines> magazines = SystemAPI.GetComponentRW<PlayerGunMagazines>(playerEntity);

        if (playerIsDead || playerIsRolling)
        {
            if (reloadRunning) SystemAPI.SetComponentEnabled<PlayerReload>(playerEntity, false);
            if (playerIsDead) return;
            reloadRunning = false;
        }

        // A save can carry an equipped gun the player no longer owns; holster it rather than fire an unowned gun.
        if (!OwnsGun(in arsenal.ValueRO, arsenal.ValueRO.equippedGun)) arsenal.ValueRW.equippedGun = ItemType.None;

        ApplySlotPress(ref state, playerEntity, ref arsenal.ValueRW, reloadRunning);
        if (reloadRunning && arsenal.ValueRO.equippedGun != SystemAPI.GetComponent<PlayerReload>(playerEntity).gun)
        {
            SystemAPI.SetComponentEnabled<PlayerReload>(playerEntity, false);
            reloadRunning = false;
        }

        ItemType equippedGun = arsenal.ValueRO.equippedGun;
        if (equippedGun == ItemType.None || !reloadComponentPresent) return;

        BlobAssetReference<ItemLibraryBlob> itemLibrary = SystemAPI.GetSingleton<ItemLibrary>().library;
        int itemIndex = (int)equippedGun;
        if (itemIndex < 0 || itemIndex >= itemLibrary.Value.items.Length) return;
        int magazineSize = itemLibrary.Value.items[itemIndex].magazineSize;
        float reloadSeconds = itemLibrary.Value.items[itemIndex].reloadSeconds;
        ResourceType ammoResource = itemLibrary.Value.items[itemIndex].ammoResource;

        ComponentLookup<ResourceLedgerLink> resourceLedgerLinkLookup = SystemAPI.GetComponentLookup<ResourceLedgerLink>(true);
        Entity ledgerHolder = ResourceLedger.HolderOf(playerEntity, in resourceLedgerLinkLookup);
        bool ledgerReadable = SystemAPI.HasBuffer<ResourceStack>(ledgerHolder);
        int reserve = 0;
        if (ledgerReadable)
        {
            DynamicBuffer<ResourceStack> resourceStack = SystemAPI.GetBuffer<ResourceStack>(ledgerHolder);
            reserve = ResourceLedger.Get(in resourceStack, ammoResource);
        }

        int loaded = PlayerGunMagazineAccess.GetLoaded(in magazines.ValueRO, equippedGun);

        if (reloadRunning)
        {
            RefRW<PlayerReload> reload = SystemAPI.GetComponentRW<PlayerReload>(playerEntity);
            reload.ValueRW.remaining -= deltaTime;
            if (reload.ValueRO.remaining > 0f) return;

            SystemAPI.SetComponentEnabled<PlayerReload>(playerEntity, false);
            FinishReload(ref state, playerEntity, ledgerHolder, ledgerReadable, ref magazines.ValueRW, equippedGun,
                magazineSize, loaded, reserve, ammoResource);
            return;
        }

        bool reloadPressed = false;
        if (SystemAPI.HasComponent<OnReloadPlayerInput>(playerEntity) && SystemAPI.IsComponentEnabled<OnReloadPlayerInput>(playerEntity))
        {
            reloadPressed = true;
            SystemAPI.SetComponentEnabled<OnReloadPlayerInput>(playerEntity, false);
        }

        if (playerIsRolling) return;

        bool magazineEmptyWithReserve = loaded <= 0 && reserve > 0;
        int roundsToLoad = PlayerCombatRules.RoundsToReload(magazineSize, loaded, reserve);
        if ((reloadPressed || magazineEmptyWithReserve) && roundsToLoad > 0)
        {
            SystemAPI.SetComponent(playerEntity, new PlayerReload { gun = equippedGun, remaining = reloadSeconds });
            SystemAPI.SetComponentEnabled<PlayerReload>(playerEntity, true);
            EntityCommandBuffer reloadSoundCommandBuffer = SystemAPI
                .GetSingleton<EndSimulationEntityCommandBufferSystem.Singleton>()
                .CreateCommandBuffer(state.WorldUnmanaged);
            SoundUtil.PlayOn(ref reloadSoundCommandBuffer, SoundType.Reload, playerEntity);
            return;
        }

        bool firePressed = SystemAPI.HasComponent<OnFirePressedPlayerInput>(playerEntity)
            && SystemAPI.IsComponentEnabled<OnFirePressedPlayerInput>(playerEntity);
        bool mountedOrDriving = (SystemAPI.HasComponent<WorkstationMounted>(playerEntity) && SystemAPI.IsComponentEnabled<WorkstationMounted>(playerEntity))
            || (SystemAPI.HasComponent<DrivingCaravan>(playerEntity) && SystemAPI.IsComponentEnabled<DrivingCaravan>(playerEntity));
        if (firePressed && loaded <= 0 && reserve <= 0 && !mountedOrDriving)
        {
            EntityCommandBuffer entityCommandBuffer = SystemAPI
                .GetSingleton<EndSimulationEntityCommandBufferSystem.Singleton>()
                .CreateCommandBuffer(state.WorldUnmanaged);
            SoundUtil.PlayOn(ref entityCommandBuffer, SoundType.DryFire, playerEntity);
        }
    }

    private static bool OwnsGun(in PlayerArsenal arsenal, ItemType gun)
    {
        return gun switch
        {
            ItemType.None => true,
            ItemType.Pistol => arsenal.hasPistol,
            ItemType.Blunderbuss => arsenal.hasBlunderbuss,
            ItemType.Rifle => arsenal.hasRifle,
            _ => false,
        };
    }

    // Pressing a gun slot equips it; pressing the slot of the gun already in hand holsters it. Unowned guns are ignored.
    private void ApplySlotPress(ref SystemState state, Entity playerEntity, ref PlayerArsenal arsenal, bool reloadRunning)
    {
        if (!SystemAPI.HasComponent<OnEquipmentSlotPlayerInput>(playerEntity)
            || !SystemAPI.IsComponentEnabled<OnEquipmentSlotPlayerInput>(playerEntity)
            || !SystemAPI.HasComponent<PlayerEquipmentSlots>(playerEntity)) return;

        int slot = SystemAPI.GetComponent<OnEquipmentSlotPlayerInput>(playerEntity).slot;
        PlayerEquipmentSlots slots = SystemAPI.GetComponent<PlayerEquipmentSlots>(playerEntity);
        ItemType slotItem = slot switch
        {
            1 => slots.itemSlot1,
            2 => slots.itemSlot2,
            3 => slots.itemSlot3,
            4 => slots.itemSlot4,
            _ => ItemType.None,
        };

        bool owned = slotItem switch
        {
            ItemType.Pistol => arsenal.hasPistol,
            ItemType.Blunderbuss => arsenal.hasBlunderbuss,
            ItemType.Rifle => arsenal.hasRifle,
            _ => false,
        };
        if (!owned) return;

        arsenal.equippedGun = arsenal.equippedGun == slotItem ? ItemType.None : slotItem;
        if (reloadRunning) SystemAPI.SetComponentEnabled<PlayerReload>(playerEntity, false);
    }

    private void FinishReload(
        ref SystemState state, Entity playerEntity, Entity ledgerHolder, bool ledgerReadable,
        ref PlayerGunMagazines magazines, ItemType gun, int magazineSize, int loaded, int reserve, ResourceType ammoResource)
    {
        if (!ledgerReadable || !SystemAPI.HasComponent<ResourceShortfall>(ledgerHolder)) return;

        // Spend only what the ledger really holds so a drained reserve never conjures rounds.
        int roundsToLoad = PlayerCombatRules.RoundsToReload(magazineSize, loaded, reserve);
        if (roundsToLoad <= 0) return;

        DynamicBuffer<ResourceStack> resourceStack = SystemAPI.GetBuffer<ResourceStack>(ledgerHolder);
        DynamicBuffer<ResourceChangeRequest> requests = SystemAPI.GetBuffer<ResourceChangeRequest>(ledgerHolder);
        ComponentLookup<ResourceShortfall> resourceShortfallLookup = SystemAPI.GetComponentLookup<ResourceShortfall>();
        bool paid = ResourceLedger.TrySpendSingle(
            in resourceStack, ref requests, ammoResource, roundsToLoad,
            SystemAPI.Time.ElapsedTime, ref resourceShortfallLookup.GetRefRW(ledgerHolder).ValueRW,
            resourceShortfallLookup.GetEnabledRefRW<ResourceShortfall>(ledgerHolder));
        if (!paid) return;

        PlayerGunMagazineAccess.SetLoaded(ref magazines, gun, loaded + roundsToLoad);
    }

    [BurstCompile]
    public void OnDestroy(ref SystemState state) { }
}

public static class PlayerGunMagazineAccess
{
    public static int GetLoaded(in PlayerGunMagazines magazines, ItemType gun)
    {
        switch (gun)
        {
            case ItemType.Pistol: return magazines.pistolLoaded;
            case ItemType.Blunderbuss: return magazines.blunderbussLoaded;
            case ItemType.Rifle: return magazines.rifleLoaded;
            default: return 0;
        }
    }

    public static void SetLoaded(ref PlayerGunMagazines magazines, ItemType gun, int loaded)
    {
        switch (gun)
        {
            case ItemType.Pistol: magazines.pistolLoaded = loaded; break;
            case ItemType.Blunderbuss: magazines.blunderbussLoaded = loaded; break;
            case ItemType.Rifle: magazines.rifleLoaded = loaded; break;
        }
    }
}
