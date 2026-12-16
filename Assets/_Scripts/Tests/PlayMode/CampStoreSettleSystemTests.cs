using NUnit.Framework;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace StitchPunk.Tests.PlayMode
{
    public sealed class CampStoreSettleSystemTests
    {
        private static readonly float3 AtCamp = new float3(10f, 0f, 0f);
        private static readonly float3 FarAway = new float3(200f, 0f, 0f);

        private World testWorld;
        private EntityManager entityManager;
        private Entity caravan;

        [SetUp]
        public void SetUp()
        {
            testWorld = new World("CampStoreSettleSystemTests");
            entityManager = testWorld.EntityManager;
            entityManager.CreateEntity(typeof(Player));
            caravan = CreateHolder(float3.zero, 10, 1000);
        }

        [TearDown]
        public void TearDown()
        {
            if (testWorld != null && testWorld.IsCreated) testWorld.Dispose();
            testWorld = null;
        }

        [Test]
        public void SpendingAtCamp_EmptiesTheStoresFirst_ThenTheCaravan()
        {
            Entity firstStore = CreateStore(AtCamp, 4);
            Entity secondStore = CreateStore(AtCamp, 3);
            RunLedger();
            Assert.AreEqual(17, Spendable());

            Queue(ResourceChangeType.Add, -5);
            RunLedger();
            Assert.AreEqual(2, HeldBy(firstStore) + HeldBy(secondStore));
            Assert.AreEqual(10, HeldBy(caravan));

            Queue(ResourceChangeType.Add, -6);
            RunLedger();
            Assert.AreEqual(0, HeldBy(firstStore) + HeldBy(secondStore));
            Assert.AreEqual(6, HeldBy(caravan));
            Assert.AreEqual(6, Spendable());
        }

        [Test]
        public void DrivingOff_LeavesTheStoreWithItsStock()
        {
            Entity store = CreateStore(AtCamp, 4);
            RunLedger();
            entityManager.SetComponentData(caravan, LocalTransform.FromPosition(FarAway));
            RunLedger();

            Queue(ResourceChangeType.Add, -12);
            RunLedger();

            Assert.AreEqual(4, HeldBy(store));
            Assert.AreEqual(0, Spendable());
        }

        [Test]
        public void TakenFromTheCaravanByHand_DoesNotTouchTheStores()
        {
            Entity store = CreateStore(AtCamp, 4);
            RunLedger();

            Queue(ResourceChangeType.AddToHolderOnly, -6);
            RunLedger();

            Assert.AreEqual(4, HeldBy(store));
            Assert.AreEqual(4, HeldBy(caravan));
        }

        private Entity CreateStore(float3 position, int wood)
        {
            Entity store = CreateHolder(position, wood, 60);
            entityManager.AddComponentData(store, new CampStore { resourceType = ResourceType.Wood });
            return store;
        }

        private Entity CreateHolder(float3 position, int wood, int capacity)
        {
            Entity holder = entityManager.CreateEntity(
                typeof(LocalTransform), typeof(ResourceStack), typeof(StorageCapacity), typeof(ResourceChangeRequest));
            entityManager.SetComponentData(holder, LocalTransform.FromPosition(position));
            entityManager.GetBuffer<ResourceStack>(holder).Add(new ResourceStack { resourceType = ResourceType.Wood, amount = wood });
            entityManager.GetBuffer<StorageCapacity>(holder).Add(new StorageCapacity { resourceType = ResourceType.Wood, cap = capacity });
            return holder;
        }

        private void Queue(ResourceChangeType changeType, int value)
        {
            entityManager.GetBuffer<ResourceChangeRequest>(caravan).Add(
                new ResourceChangeRequest { resourceType = ResourceType.Wood, changeType = changeType, value = value });
        }

        private int HeldBy(Entity holder) => entityManager.GetBuffer<ResourceStack>(holder)[0].amount;

        private int Spendable()
        {
            DynamicBuffer<ResourceStack> stack = entityManager.GetBuffer<ResourceStack>(caravan);
            return ResourceLedger.Get(in stack, ResourceType.Wood);
        }

        private void RunLedger()
        {
            testWorld.GetOrCreateSystem<ResourceChangeSystem>().Update(testWorld.Unmanaged);
            testWorld.GetOrCreateSystem<CampStoreSettleSystem>().Update(testWorld.Unmanaged);
            entityManager.CompleteAllTrackedJobs();
        }
    }
}
