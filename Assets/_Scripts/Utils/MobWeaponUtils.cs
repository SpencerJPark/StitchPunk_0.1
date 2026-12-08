using Unity.Entities;
using Unity.Transforms;

public static class MobWeaponUtils
{
    // False when the unit cannot hold things, already holds something, or the prefab is Null.
    public static bool TryGiveImprovisedWeapon(EntityManager entityManager, Entity unitEntity, Entity itemPrefab)
    {
        if (itemPrefab == Entity.Null || !entityManager.Exists(unitEntity)) return false;
        if (!entityManager.HasComponent<UnitEquip>(unitEntity)) return false;

        UnitEquip unitEquip = entityManager.GetComponentData<UnitEquip>(unitEntity);
        if (unitEquip.equipItemEntity != Entity.Null && entityManager.Exists(unitEquip.equipItemEntity)) return false;

        Entity weaponEntity = entityManager.Instantiate(itemPrefab);
        if (entityManager.HasComponent<LocalTransform>(weaponEntity) && entityManager.HasComponent<LocalTransform>(unitEntity))
        {
            LocalTransform weaponTransform = entityManager.GetComponentData<LocalTransform>(weaponEntity);
            weaponTransform.Position = entityManager.GetComponentData<LocalTransform>(unitEntity).Position;
            entityManager.SetComponentData(weaponEntity, weaponTransform);
        }

        if (entityManager.HasComponent<EquipBy>(weaponEntity))
            entityManager.SetComponentData(weaponEntity, new EquipBy { owner = unitEntity });
        if (entityManager.HasComponent<AttachedTo>(weaponEntity))
            entityManager.SetComponentData(weaponEntity, new AttachedTo { socket = unitEquip.socketEntity });
        if (entityManager.HasComponent<PickupRequest>(weaponEntity))
            entityManager.SetComponentEnabled<PickupRequest>(weaponEntity, true);
        if (entityManager.HasComponent<AttachItemRequest>(weaponEntity))
            entityManager.SetComponentEnabled<AttachItemRequest>(weaponEntity, true);
        return true;
    }

    // DestroyEntity is a structural change: callers must refresh any ComponentLookup afterwards.
    public static void RemoveHeldWeapon(EntityManager entityManager, Entity unitEntity)
    {
        if (!entityManager.Exists(unitEntity) || !entityManager.HasComponent<UnitEquip>(unitEntity)) return;

        UnitEquip unitEquip = entityManager.GetComponentData<UnitEquip>(unitEntity);
        Entity heldItem = unitEquip.equipItemEntity;
        if (heldItem == Entity.Null) return;

        unitEquip.equipItemEntity = Entity.Null;
        entityManager.SetComponentData(unitEntity, unitEquip);

        Entity socketEntity = unitEquip.socketEntity;
        if (socketEntity != Entity.Null && entityManager.Exists(socketEntity) && entityManager.HasComponent<EquipSocket>(socketEntity))
            entityManager.SetComponentData(socketEntity, new EquipSocket { attachedItem = Entity.Null });

        if (entityManager.Exists(heldItem))
            entityManager.DestroyEntity(heldItem);
    }
}
