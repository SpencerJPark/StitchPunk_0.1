using Unity.Burst;
using Unity.Collections;
using Unity.Entities;

// Consumes consumable items flagged with PickupRequest BEFORE ItemEquipSystem links them to a
// hand socket. Weapons (and any non-consumable category) are left untouched and fall through to
// the equip path. Effect resolution mirrors the legacy PickupItemActionSystem consume branch:
//   - EffectType.Healing -> HealRequest on the owner.
//   - Otherwise          -> MotivationChangeRequest (Add) per effect behaviour on the owner.
// The item is destroyed end-of-frame via ECB; both requests are disabled same-frame so the
// attach/equip systems never see it.
[BurstCompile]
[UpdateInGroup(typeof(ItemEquipSystemGroup))]
[UpdateBefore(typeof(ItemEquipSystem))]
public partial struct ItemConsumeSystem : ISystem
{
    private ComponentLookup<HealRequest> _healRequestLookup;
    private ComponentLookup<Player> _playerLookup;
    private ComponentLookup<PlayerCombatSettings> _combatSettingsLookup;
    private ComponentLookup<ResourceLedgerLink> _resourceLedgerLinkLookup;
    private BufferLookup<ResourceChangeRequest> _resourceChangeRequestLookup;

    [BurstCompile]
    public void OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<GameSceneTag>();
        state.RequireForUpdate<ItemLibrary>();
        state.RequireForUpdate<EffectLibrary>();

        _healRequestLookup = state.GetComponentLookup<HealRequest>(false);
        _playerLookup = state.GetComponentLookup<Player>(true);
        _combatSettingsLookup = state.GetComponentLookup<PlayerCombatSettings>(true);
        _resourceLedgerLinkLookup = state.GetComponentLookup<ResourceLedgerLink>(true);
        _resourceChangeRequestLookup = state.GetBufferLookup<ResourceChangeRequest>(false);
    }

    [BurstCompile]
    public void OnUpdate(ref SystemState state)
    {
        _healRequestLookup.Update(ref state);
        _playerLookup.Update(ref state);
        _combatSettingsLookup.Update(ref state);
        _resourceLedgerLinkLookup.Update(ref state);
        _resourceChangeRequestLookup.Update(ref state);

        BlobAssetReference<ItemLibraryBlob> itemLibrary =
            SystemAPI.GetSingleton<ItemLibrary>().library;
        BlobAssetReference<EffectLibraryBlob> effectLibrary =
            SystemAPI.GetSingleton<EffectLibrary>().library;

        EntityCommandBuffer ecb = SystemAPI
            .GetSingleton<EndSimulationEntityCommandBufferSystem.Singleton>()
            .CreateCommandBuffer(state.WorldUnmanaged);

        // Single-threaded: writes to arbitrary owner entities via lookup, mirroring ItemEquipSystem.
        state.Dependency = new ItemConsumeJob
        {
            itemLibrary       = itemLibrary,
            effectLibrary     = effectLibrary,
            healRequestLookup = _healRequestLookup,
            playerLookup                = _playerLookup,
            combatSettingsLookup        = _combatSettingsLookup,
            resourceLedgerLinkLookup    = _resourceLedgerLinkLookup,
            resourceChangeRequestLookup = _resourceChangeRequestLookup,
            ecb              = ecb,
        }.Schedule(state.Dependency);
    }
}

[BurstCompile]
[WithAll(typeof(PickupRequest))]
public partial struct ItemConsumeJob : IJobEntity
{
    [ReadOnly] public BlobAssetReference<ItemLibraryBlob>   itemLibrary;
    [ReadOnly] public BlobAssetReference<EffectLibraryBlob> effectLibrary;
    public ComponentLookup<HealRequest> healRequestLookup;
    [ReadOnly] public ComponentLookup<Player>               playerLookup;
    [ReadOnly] public ComponentLookup<PlayerCombatSettings> combatSettingsLookup;
    [ReadOnly] public ComponentLookup<ResourceLedgerLink>   resourceLedgerLinkLookup;
    public BufferLookup<ResourceChangeRequest>              resourceChangeRequestLookup;
    public EntityCommandBuffer          ecb;

    public void Execute(
        Entity                         itemEntity,
        in Item                        item,
        in EquipBy                     equipBy,
        EnabledRefRW<PickupRequest>    pickupRequestEnabled,
        EnabledRefRW<AttachItemRequest> attachItemRequestEnabled)
    {
        int typeIndex = (int)item.itemType;
        if (typeIndex < 0 || typeIndex >= itemLibrary.Value.items.Length) return;

        ref ItemBlob blob = ref itemLibrary.Value.items[typeIndex];
        if (blob.category != ItemCategory.Consumable) return;

        Entity owner = equipBy.owner;
        if (owner == Entity.Null) return;

        bool ownerIsPlayer = playerLookup.HasComponent(owner);
        bool medKitBecameBandage = false;
        if (ownerIsPlayer && item.itemType == ItemType.MedKit)
        {
            // The player banks a med kit as a bandage; the bandage channel does the healing.
            Entity ledgerHolder = ResourceLedger.HolderOf(owner, in resourceLedgerLinkLookup);
            if (resourceChangeRequestLookup.HasBuffer(ledgerHolder))
            {
                DynamicBuffer<ResourceChangeRequest> requests = resourceChangeRequestLookup[ledgerHolder];
                ResourceLedger.QueueAdd(ref requests, ResourceType.Bandage, 1);
                medKitBecameBandage = true;
            }
        }

        int effectIndex = (int)blob.consumeEffect;
        if (!medKitBecameBandage && effectIndex >= 0 && effectIndex < effectLibrary.Value.effects.Length)
        {
            ref EffectBlob effectBlob = ref effectLibrary.Value.effects[effectIndex];

            if (effectBlob.effectType == EffectType.Healing)
            {
                if (healRequestLookup.HasComponent(owner))
                {
                    int healAmount = (int)effectBlob.value;
                    if (ownerIsPlayer && combatSettingsLookup.TryGetComponent(owner, out PlayerCombatSettings combatSettings))
                        healAmount = combatSettings.halfHeartsPerHeal;
                    healRequestLookup[owner] = new HealRequest { healAmount = healAmount };
                    healRequestLookup.SetComponentEnabled(owner, true);
                }
            }
            else
            {
                for (int b = 0; b < effectBlob.behaviours.Length; b++)
                {
                    NeedType need = effectBlob.behaviours[b];
                    if (need == NeedType.None) continue;
                    ecb.AppendToBuffer(owner, new MotivationChangeRequest
                    {
                        needType   = need,
                        changeType = MotivationChangeType.Add,
                        value      = effectBlob.value,
                    });
                }
            }
        }

        pickupRequestEnabled.ValueRW     = false;
        attachItemRequestEnabled.ValueRW = false;
        ecb.DestroyEntity(itemEntity);
    }
}
