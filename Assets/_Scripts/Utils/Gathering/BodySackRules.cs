using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

// Main-thread questions about bodies and sacks, shared by the systems and the on-screen prompt.
public static class BodySackRules
{
    // The same bodies zombies may haul (CL-D26): anyone dead who was not the player's own, and not already on the way out or getting up.
    public static bool CanBeBagged(EntityManager entityManager, Entity body)
    {
        if (!IsEnabled<Dead>(entityManager, body) || !entityManager.HasComponent<UnitData>(body)) return false;
        if (IsEnabled<Despawn>(entityManager, body) || IsEnabled<ReviveRequest>(entityManager, body)) return false;
        if (entityManager.HasComponent<Animal>(body)) return false; // a carcass is food: E gathers it (CarcassFoodSystem)
        return !entityManager.HasComponent<Faction>(body)
            || entityManager.GetComponentData<Faction>(body).factionType != FactionType.Player;
    }

    public static bool CanBeRevived(EntityManager entityManager, Entity body, in UnitDataLibrary unitLibrary)
    {
        return IsEnabled<Dead>(entityManager, body)
            && entityManager.HasComponent<ReviveRequest>(body)
            && entityManager.HasComponent<UnitData>(body)
            && UnitReviveRules.TurnsIntoAnotherUnit(ref unitLibrary.library.Value, entityManager.GetComponentData<UnitData>(body).unitType);
    }

    // The back doors of the player's caravan, else a body store beside them, else a camp workstation that has no caravan.
    public static Entity FindUnloadPlace(EntityManager entityManager, Entity playerEntity)
    {
        float3 playerPosition = entityManager.GetComponentData<LocalTransform>(playerEntity).Position;
        Entity ledgerHolder = ResourceLedger.HolderOf(entityManager, playerEntity);
        if (entityManager.HasComponent<Caravan>(ledgerHolder)
            && IsAtTheBackDoors(
                entityManager.GetComponentData<LocalTransform>(ledgerHolder), entityManager.GetComponentData<Caravan>(ledgerHolder), playerPosition))
            return ledgerHolder;

        if (IsEnabled<Target>(entityManager, playerEntity))
        {
            Entity targetEntity = entityManager.GetComponentData<Target>(playerEntity).entity;
            if (entityManager.HasComponent<CampStore>(targetEntity)
                && entityManager.GetComponentData<CampStore>(targetEntity).resourceType == ResourceType.Corpse)
                return targetEntity;
            if (entityManager.HasComponent<Workstation>(targetEntity) && !entityManager.HasComponent<Caravan>(targetEntity)
                && entityManager.GetComponentData<Workstation>(targetEntity).ownerPlayer == playerEntity)
                return targetEntity;
        }
        return Entity.Null;
    }

    // Where a body left at that place is counted: a camp workstation keeps its goods with the player.
    public static Entity LedgerOf(EntityManager entityManager, Entity playerEntity, Entity unloadPlace)
    {
        return entityManager.HasBuffer<ResourceStack>(unloadPlace) ? unloadPlace : ResourceLedger.HolderOf(entityManager, playerEntity);
    }

    public static bool IsAtTheBackDoors(in LocalTransform caravanTransform, in Caravan caravan, float3 playerPosition)
    {
        if (caravanTransform.InverseTransformPoint(playerPosition).z > caravan.tailgateEdgeLocalOffset.z) return false;
        float3 tailgatePosition = caravanTransform.TransformPoint(caravan.tailgateEdgeLocalOffset);
        return math.distance(playerPosition.xz, tailgatePosition.xz) <= ConstGameData.Gathering.BODY_SACK_LOAD_REACH_METRES;
    }

    // Number key of the reviver, 0 when it is not in any slot.
    public static int ReviverSlot(in PlayerEquipmentSlots slots)
    {
        if (slots.itemSlot1 == ItemType.Reviver) return 1;
        if (slots.itemSlot2 == ItemType.Reviver) return 2;
        if (slots.itemSlot3 == ItemType.Reviver) return 3;
        return slots.itemSlot4 == ItemType.Reviver ? 4 : 0;
    }

    private static bool IsEnabled<TComponent>(EntityManager entityManager, Entity entity)
        where TComponent : unmanaged, IComponentData, IEnableableComponent
    {
        return entityManager.HasComponent<TComponent>(entity) && entityManager.IsComponentEnabled<TComponent>(entity);
    }
}
