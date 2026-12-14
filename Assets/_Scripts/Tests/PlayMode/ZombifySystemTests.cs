using NUnit.Framework;
using Unity.Collections;
using Unity.Core;
using Unity.Entities;

namespace StitchPunk.Tests.PlayMode
{
    // ZombieConversion §5/§11: target resolution (None -> becomesUnitType) and deferring while a
    // SwapBrainRequest is in flight so a same-frame revive swap is never clobbered.
    public sealed class ZombifySystemTests
    {
        private World testWorld;
        private BlobAssetReference<UnitLibraryBlob> unitLibraryBlob;

        [SetUp]
        public void SetUp()
        {
            testWorld = new World("ZombifySystemTests");
            unitLibraryBlob = BuildLibrary();
            testWorld.EntityManager.AddComponentData(
                testWorld.EntityManager.CreateEntity(), new UnitDataLibrary { library = unitLibraryBlob });
            testWorld.SetTime(new TimeData(1.0, 0.5f));
        }

        [TearDown]
        public void TearDown()
        {
            if (testWorld != null && testWorld.IsCreated) testWorld.Dispose();
            testWorld = null;
            if (unitLibraryBlob.IsCreated) unitLibraryBlob.Dispose();
        }

        [Test]
        public void NoneTarget_ResolvesThroughBecomesUnitType()
        {
            EntityManager entityManager = testWorld.EntityManager;
            Entity unit = CreateUnit(UnitType.MaleCitizen, UnitType.None, 0f, false);

            RunZombifySystem();

            Assert.IsTrue(entityManager.IsComponentEnabled<SwapBrainRequest>(unit));
            Assert.AreEqual(UnitType.PlayerZombie, entityManager.GetComponentData<SwapBrainRequest>(unit).newUnit);
            Assert.IsFalse(entityManager.IsComponentEnabled<ZombifyRequest>(unit));
            Assert.IsTrue(entityManager.IsComponentEnabled<Undead>(unit));
        }

        [Test]
        public void NoConvertedForm_ConsumesRequestWithoutSwap()
        {
            EntityManager entityManager = testWorld.EntityManager;
            Entity unit = CreateUnit(UnitType.FemaleCitizen, UnitType.None, 0f, false);

            RunZombifySystem();

            Assert.IsFalse(entityManager.IsComponentEnabled<SwapBrainRequest>(unit));
            Assert.IsFalse(entityManager.IsComponentEnabled<ZombifyRequest>(unit));
        }

        [Test]
        public void AlreadyInTargetForm_ConsumesRequestWithoutSwap()
        {
            EntityManager entityManager = testWorld.EntityManager;
            Entity unit = CreateUnit(UnitType.PlayerZombie, UnitType.PlayerZombie, 0f, false);

            RunZombifySystem();

            Assert.IsFalse(entityManager.IsComponentEnabled<SwapBrainRequest>(unit));
            Assert.IsFalse(entityManager.IsComponentEnabled<ZombifyRequest>(unit));
        }

        [Test]
        public void SwapAlreadyInFlight_DefersAndLeavesTheExistingSwapUntouched()
        {
            EntityManager entityManager = testWorld.EntityManager;
            Entity unit = CreateUnit(UnitType.MaleCitizen, UnitType.None, 0f, true);

            RunZombifySystem();

            Assert.IsTrue(entityManager.IsComponentEnabled<ZombifyRequest>(unit), "request must stay enabled to retry");
            Assert.AreEqual(UnitType.FemaleCitizen, entityManager.GetComponentData<SwapBrainRequest>(unit).newUnit);

            entityManager.SetComponentEnabled<SwapBrainRequest>(unit, false);
            RunZombifySystem();

            Assert.IsFalse(entityManager.IsComponentEnabled<ZombifyRequest>(unit));
            Assert.AreEqual(UnitType.PlayerZombie, entityManager.GetComponentData<SwapBrainRequest>(unit).newUnit);
        }

        [Test]
        public void Delay_HoldsTheRequestUntilItCountsDown()
        {
            EntityManager entityManager = testWorld.EntityManager;
            Entity unit = CreateUnit(UnitType.MaleCitizen, UnitType.None, 0.75f, false);

            RunZombifySystem();
            Assert.IsTrue(entityManager.IsComponentEnabled<ZombifyRequest>(unit));
            Assert.IsFalse(entityManager.IsComponentEnabled<SwapBrainRequest>(unit));

            RunZombifySystem();
            Assert.IsFalse(entityManager.IsComponentEnabled<ZombifyRequest>(unit));
            Assert.IsTrue(entityManager.IsComponentEnabled<SwapBrainRequest>(unit));
        }

        private void RunZombifySystem()
        {
            SystemHandle zombifyHandle = testWorld.GetOrCreateSystem<ZombifySystem>();
            zombifyHandle.Update(testWorld.Unmanaged);
            testWorld.EntityManager.CompleteAllTrackedJobs();
        }

        // swapInFlight stamps an enabled SwapBrainRequest for FemaleCitizen, standing in for a revive's swap.
        private Entity CreateUnit(UnitType unitType, UnitType targetUnitType, float delaySeconds, bool swapInFlight)
        {
            EntityManager entityManager = testWorld.EntityManager;
            Entity unit = entityManager.CreateEntity(
                typeof(UnitData), typeof(ZombifyRequest), typeof(SwapBrainRequest), typeof(Dead), typeof(Undead));
            entityManager.SetComponentData(unit, new UnitData { unitType = unitType });
            entityManager.SetComponentData(unit, new ZombifyRequest
            {
                targetUnitType = targetUnitType,
                delaySeconds   = delaySeconds,
            });
            entityManager.SetComponentData(unit, new SwapBrainRequest { newUnit = UnitType.FemaleCitizen });
            entityManager.SetComponentEnabled<SwapBrainRequest>(unit, swapInFlight);
            entityManager.SetComponentEnabled<Dead>(unit, false);
            entityManager.SetComponentEnabled<Undead>(unit, false);
            return unit;
        }

        private static BlobAssetReference<UnitLibraryBlob> BuildLibrary()
        {
            using BlobBuilder builder = new BlobBuilder(Allocator.Temp);
            ref UnitLibraryBlob root = ref builder.ConstructRoot<UnitLibraryBlob>();
            BlobBuilderArray<UnitDataBlob> unitsBuilder = builder.Allocate(ref root.units, 3);

            ConfigureUnit(builder, ref unitsBuilder[0], UnitType.MaleCitizen, UnitType.PlayerZombie);
            ConfigureUnit(builder, ref unitsBuilder[1], UnitType.FemaleCitizen, UnitType.None);
            ConfigureUnit(builder, ref unitsBuilder[2], UnitType.PlayerZombie, UnitType.PlayerZombie);

            return builder.CreateBlobAssetReference<UnitLibraryBlob>(Allocator.Persistent);
        }

        private static void ConfigureUnit(BlobBuilder builder, ref UnitDataBlob unit, UnitType unitType, UnitType becomesUnitType)
        {
            unit.unitType = unitType;
            unit.becomesUnitType = becomesUnitType;
            builder.Allocate(ref unit.motivation, 0);
            builder.Allocate(ref unit.randomMotivations, 0);
            builder.Allocate(ref unit.attackFactions, 0);
            builder.Allocate(ref unit.socialFactions, 0);
            builder.Allocate(ref unit.attacks, 0);
            builder.Allocate(ref unit.actionAnimationKeys, 0);
            builder.Allocate(ref unit.faceAnimationKeys, 0);
            builder.Allocate(ref unit.stanceAnimationKeys, 0);
        }
    }
}
