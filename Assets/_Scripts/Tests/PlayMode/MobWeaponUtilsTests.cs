using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace StitchPunk.Tests.PlayMode
{
    public sealed class MobWeaponUtilsTests
    {
        private World testWorld;
        private EntityManager entityManager;
        private Entity socketEntity;
        private Entity unitEntity;
        private Entity itemPrefab;

        [SetUp]
        public void SetUp()
        {
            testWorld = new World("MobWeaponUtilsTests");
            entityManager = testWorld.EntityManager;

            socketEntity = entityManager.CreateEntity(typeof(EquipSocket));
            unitEntity = entityManager.CreateEntity(typeof(UnitEquip), typeof(LocalTransform));
            entityManager.SetComponentData(unitEntity, new UnitEquip { socketEntity = socketEntity });
            entityManager.SetComponentData(unitEntity, LocalTransform.FromPosition(new float3(5f, 0f, 5f)));

            itemPrefab = entityManager.CreateEntity(
                typeof(Prefab), typeof(LocalTransform), typeof(EquipBy), typeof(AttachedTo),
                typeof(PickupRequest), typeof(AttachItemRequest));
            entityManager.SetComponentEnabled<PickupRequest>(itemPrefab, false);
            entityManager.SetComponentEnabled<AttachItemRequest>(itemPrefab, false);
        }

        [TearDown]
        public void TearDown()
        {
            if (testWorld != null && testWorld.IsCreated)
            {
                testWorld.Dispose();
            }
            testWorld = null;
        }

        private NativeArray<Entity> GetItemInstances()
        {
            EntityQuery itemQuery = entityManager.CreateEntityQuery(
                ComponentType.ReadOnly<EquipBy>(),
                ComponentType.ReadOnly<LocalTransform>());
            NativeArray<Entity> instances = itemQuery.ToEntityArray(Allocator.Temp);
            itemQuery.Dispose();
            return instances;
        }

        [Test]
        public void Give_ToEmptyHandedUnit_CreatesOneArmedItemAtTheUnit()
        {
            bool gave = MobWeaponUtils.TryGiveImprovisedWeapon(entityManager, unitEntity, itemPrefab);

            Assert.IsTrue(gave);
            NativeArray<Entity> instances = GetItemInstances();
            Assert.AreEqual(1, instances.Length);
            Entity item = instances[0];
            instances.Dispose();
            Assert.AreEqual(unitEntity, entityManager.GetComponentData<EquipBy>(item).owner);
            Assert.AreEqual(socketEntity, entityManager.GetComponentData<AttachedTo>(item).socket);
            Assert.IsTrue(entityManager.IsComponentEnabled<PickupRequest>(item));
            Assert.IsTrue(entityManager.IsComponentEnabled<AttachItemRequest>(item));
            Assert.AreEqual(new float3(5f, 0f, 5f), entityManager.GetComponentData<LocalTransform>(item).Position);
        }

        [Test]
        public void Give_ToUnitHoldingItemOrWithNullPrefab_ReturnsFalseAndCreatesNothing()
        {
            Entity heldItem = entityManager.CreateEntity();
            entityManager.SetComponentData(unitEntity, new UnitEquip { socketEntity = socketEntity, equipItemEntity = heldItem });

            Assert.IsFalse(MobWeaponUtils.TryGiveImprovisedWeapon(entityManager, unitEntity, itemPrefab));
            Assert.IsFalse(MobWeaponUtils.TryGiveImprovisedWeapon(entityManager, unitEntity, Entity.Null));

            NativeArray<Entity> instances = GetItemInstances();
            Assert.AreEqual(0, instances.Length);
            instances.Dispose();
        }

        [Test]
        public void Remove_AfterLink_DestroysItemClearsHandAndSocket_AndIsRepeatable()
        {
            Assert.IsTrue(MobWeaponUtils.TryGiveImprovisedWeapon(entityManager, unitEntity, itemPrefab));
            NativeArray<Entity> instances = GetItemInstances();
            Entity item = instances[0];
            instances.Dispose();
            entityManager.SetComponentData(unitEntity, new UnitEquip { socketEntity = socketEntity, equipItemEntity = item });
            entityManager.SetComponentData(socketEntity, new EquipSocket { attachedItem = item });

            MobWeaponUtils.RemoveHeldWeapon(entityManager, unitEntity);

            Assert.IsFalse(entityManager.Exists(item));
            Assert.AreEqual(Entity.Null, entityManager.GetComponentData<UnitEquip>(unitEntity).equipItemEntity);
            Assert.AreEqual(Entity.Null, entityManager.GetComponentData<EquipSocket>(socketEntity).attachedItem);
            Assert.DoesNotThrow(() => MobWeaponUtils.RemoveHeldWeapon(entityManager, unitEntity));
        }
    }
}
