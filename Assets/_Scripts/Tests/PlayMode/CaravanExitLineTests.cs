using System.Collections.Generic;
using NUnit.Framework;
using Unity.Collections;
using Unity.Core;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace StitchPunk.Tests.PlayMode
{
    public sealed class CaravanExitLineTests
    {
        private const float FRAME_SECONDS = 0.05f;
        private const float WALK_OUT_SECONDS = 0.35f;
        private const float HOP_SECONDS = 0.25f;

        private World testWorld;
        private BlobAssetReference<UnitLibraryBlob> unitLibraryBlob;

        [SetUp]
        public void SetUp()
        {
            testWorld = new World("CaravanExitLineTests");
            unitLibraryBlob = BuildLibrary();
            testWorld.EntityManager.AddComponentData(
                testWorld.EntityManager.CreateEntity(), new UnitDataLibrary { library = unitLibraryBlob });
            testWorld.SetTime(new TimeData(1.0, 0.016f));
        }

        [TearDown]
        public void TearDown()
        {
            if (testWorld != null && testWorld.IsCreated) testWorld.Dispose();
            testWorld = null;
            if (unitLibraryBlob.IsCreated) unitLibraryBlob.Dispose();
        }

        [Test]
        public void AffordableRequest_ReleasesWalkOutSpawnSameUpdate()
        {
            EntityManager entityManager = testWorld.EntityManager;
            Entity player = CreatePlayer(1, 1, 1);
            Entity caravan = CreateCaravan(player, true, out Entity exitDoor);
            AddRequest(caravan, UnitType.PlayerZombie);

            StepFrame(1.0, 0.016f);

            DynamicBuffer<PendingMinionSpawn> spawns = entityManager.GetBuffer<PendingMinionSpawn>(caravan);
            Assert.AreEqual(1, spawns.Length);
            Assert.IsTrue(spawns[0].walksOutOfCaravan);
            Assert.AreEqual(3, entityManager.GetBuffer<ResourceChangeRequest>(player).Length);
            Assert.AreEqual(0, entityManager.GetBuffer<CaravanExitLineEntry>(caravan).Length);
            Assert.AreEqual(0, entityManager.GetBuffer<WorkstationSummonQueueEntry>(caravan).Length);
        }

        [Test]
        public void ThreeRequests_LeaveSpacedByExitSpacing_OnDifferentLandingPoints()
        {
            EntityManager entityManager = testWorld.EntityManager;
            Entity player = CreatePlayer(3, 3, 3);
            Entity caravan = CreateCaravan(player, true, out Entity exitDoor);
            for (int requestIndex = 0; requestIndex < 3; requestIndex++) AddRequest(caravan, UnitType.PlayerZombie);

            List<double> releaseTimes = new List<double>();
            int previousCount = 0;
            for (int frameIndex = 0; frameIndex < 40; frameIndex++)
            {
                double elapsed = 1.0 + frameIndex * FRAME_SECONDS;
                StepFrame(elapsed, FRAME_SECONDS);
                int count = entityManager.GetBuffer<PendingMinionSpawn>(caravan).Length;
                if (count > previousCount) releaseTimes.Add(elapsed);
                previousCount = count;
            }

            Assert.AreEqual(3, releaseTimes.Count);
            for (int releaseIndex = 1; releaseIndex < releaseTimes.Count; releaseIndex++)
            {
                double gap = releaseTimes[releaseIndex] - releaseTimes[releaseIndex - 1];
                Assert.GreaterOrEqual(gap, ConstGameData.Caravan.EXIT_SPACING_SECONDS - 0.001);
                Assert.LessOrEqual(gap, ConstGameData.Caravan.EXIT_SPACING_SECONDS + FRAME_SECONDS + 0.001);
            }

            DynamicBuffer<PendingMinionSpawn> spawns = entityManager.GetBuffer<PendingMinionSpawn>(caravan);
            for (int firstIndex = 0; firstIndex < 3; firstIndex++)
            for (int secondIndex = firstIndex + 1; secondIndex < 3; secondIndex++)
            {
                float distance = math.distance(
                    spawns[firstIndex].caravanExitWalker.landingPoint, spawns[secondIndex].caravanExitWalker.landingPoint);
                Assert.Greater(distance, 0.5f);
            }
        }

        [Test]
        public void ExitDoors_StayOpenUntilLastUnitLands()
        {
            EntityManager entityManager = testWorld.EntityManager;
            Entity player = CreatePlayer(3, 3, 3);
            Entity caravan = CreateCaravan(player, true, out Entity exitDoor);
            for (int requestIndex = 0; requestIndex < 3; requestIndex++) AddRequest(caravan, UnitType.PlayerZombie);

            double thirdReleaseTime = -1.0;
            int previousCount = 0;
            for (int frameIndex = 0; frameIndex < 80; frameIndex++)
            {
                double elapsed = 1.0 + frameIndex * FRAME_SECONDS;
                StepFrame(elapsed, FRAME_SECONDS);
                int count = entityManager.GetBuffer<PendingMinionSpawn>(caravan).Length;
                if (count > previousCount && count == 3) thirdReleaseTime = elapsed;
                previousCount = count;

                if (thirdReleaseTime < 0.0) continue;
                double sinceRelease = elapsed - thirdReleaseTime;
                Door door = entityManager.GetComponentData<Door>(exitDoor);
                CaravanExitLine line = entityManager.GetComponentData<CaravanExitLine>(caravan);
                if (sinceRelease < WALK_OUT_SECONDS + HOP_SECONDS - 0.001)
                {
                    Assert.AreEqual(DoorOverride.HoldOpen, door.scriptOverride, $"door released early at +{sinceRelease}");
                    Assert.IsTrue(line.ownsExitDoors);
                }
                if (sinceRelease >= WALK_OUT_SECONDS + HOP_SECONDS + ConstGameData.Caravan.WALK_OUT_SETTLE_SECONDS + 0.15)
                {
                    Assert.AreEqual(DoorOverride.None, door.scriptOverride, $"door still held at +{sinceRelease}");
                    Assert.IsFalse(line.ownsExitDoors);
                }
            }

            Assert.GreaterOrEqual(thirdReleaseTime, 0.0, "third unit never released");
        }

        [Test]
        public void UnaffordableRequest_CreatesNothing()
        {
            EntityManager entityManager = testWorld.EntityManager;
            Entity player = CreatePlayer(1, 0, 1);
            Entity caravan = CreateCaravan(player, true, out Entity exitDoor);
            AddRequest(caravan, UnitType.PlayerZombie);

            StepFrame(1.0, 0.016f);

            Assert.AreEqual(0, entityManager.GetBuffer<PendingMinionSpawn>(caravan).Length);
            Assert.AreEqual(0, entityManager.GetBuffer<CaravanExitLineEntry>(caravan).Length);
            Assert.AreEqual(0, entityManager.GetBuffer<ResourceChangeRequest>(player).Length);
            Assert.IsTrue(entityManager.IsComponentEnabled<ResourceShortfall>(player));
        }

        [Test]
        public void RequestWhileNotParked_IsRefusedUnpaid()
        {
            EntityManager entityManager = testWorld.EntityManager;
            Entity player = CreatePlayer(1, 1, 1);
            Entity caravan = CreateCaravan(player, false, out Entity exitDoor);
            AddRequest(caravan, UnitType.PlayerZombie);

            StepFrame(1.0, 0.016f);

            Assert.AreEqual(0, entityManager.GetBuffer<WorkstationSummonRequest>(caravan).Length);
            Assert.AreEqual(0, entityManager.GetBuffer<PendingMinionSpawn>(caravan).Length);
            Assert.AreEqual(0, entityManager.GetBuffer<CaravanExitLineEntry>(caravan).Length);
            Assert.AreEqual(0, entityManager.GetBuffer<ResourceChangeRequest>(player).Length);
        }

        [Test]
        public void PlayerDismount_UsesCaravanExitTimings()
        {
            EntityManager entityManager = testWorld.EntityManager;
            Entity owner = CreatePlayer(0, 0, 0);
            Entity caravan = CreateCaravan(owner, true, out Entity exitDoor);
            Entity player = entityManager.CreateEntity(
                typeof(Player), typeof(LocalTransform), typeof(WorkstationMounted),
                typeof(WorkstationDismountRequest), typeof(OnInteractPlayerInput), typeof(PlayerWorkstationPlacement));
            entityManager.SetComponentData(player, LocalTransform.FromPosition(new float3(0f, 1.93f, -1f)));
            entityManager.SetComponentData(player, new WorkstationMounted { workstation = caravan, healthWhenMounted = int.MinValue });
            entityManager.SetComponentEnabled<WorkstationMounted>(player, true);
            entityManager.SetComponentEnabled<WorkstationDismountRequest>(player, true);
            entityManager.SetComponentEnabled<OnInteractPlayerInput>(player, false);
            entityManager.SetComponentEnabled<PlayerWorkstationPlacement>(player, false);

            SystemHandle mountHandle = testWorld.GetOrCreateSystem<WorkstationMountSystem>();
            mountHandle.Update(testWorld.Unmanaged);
            entityManager.CompleteAllTrackedJobs();

            Assert.IsTrue(entityManager.HasComponent<CaravanExitWalker>(player));
            CaravanExitWalker walker = entityManager.GetComponentData<CaravanExitWalker>(player);
            Assert.AreEqual(caravan, walker.caravan);
            Assert.AreEqual(WALK_OUT_SECONDS, walker.walkOutSeconds, 0.0001f);
            Assert.AreEqual(HOP_SECONDS, walker.hopSeconds, 0.0001f);
            Assert.LessOrEqual(walker.walkOutSeconds + walker.hopSeconds, 0.6f + 0.0001f);
            Assert.IsFalse(entityManager.IsComponentEnabled<WorkstationMounted>(player));
        }

        [Test]
        public void LandingSideOffsets_SpreadTheFirstThreeSlots()
        {
            Assert.AreEqual(0f, CaravanExitSequenceSystem.LandingSideOffsetMetres(0), 0.001f);
            Assert.AreEqual(0.8f, CaravanExitSequenceSystem.LandingSideOffsetMetres(1), 0.001f);
            Assert.AreEqual(-0.8f, CaravanExitSequenceSystem.LandingSideOffsetMetres(2), 0.001f);
        }

        private void StepFrame(double elapsedTime, float deltaTime)
        {
            testWorld.SetTime(new TimeData(elapsedTime, deltaTime));
            SystemHandle summonHandle = testWorld.GetOrCreateSystem<WorkstationSummonSystem>();
            summonHandle.Update(testWorld.Unmanaged);
            SystemHandle exitHandle = testWorld.GetOrCreateSystem<CaravanExitSequenceSystem>();
            exitHandle.Update(testWorld.Unmanaged);
            testWorld.EntityManager.CompleteAllTrackedJobs();
        }

        private void AddRequest(Entity station, UnitType unitType)
        {
            testWorld.EntityManager.GetBuffer<WorkstationSummonRequest>(station).Add(
                new WorkstationSummonRequest { unitType = unitType });
        }

        private Entity CreateCaravan(Entity ownerPlayer, bool parked, out Entity exitDoor)
        {
            EntityManager entityManager = testWorld.EntityManager;
            exitDoor = entityManager.CreateEntity(typeof(Door));
            entityManager.SetComponentData(exitDoor, new Door { phase = DoorPhase.Closed });

            Entity caravan = entityManager.CreateEntity(
                typeof(LocalTransform), typeof(Workstation), typeof(WorkstationSummonOption),
                typeof(WorkstationSummonRequest), typeof(WorkstationSummonQueueEntry), typeof(PendingMinionSpawn),
                typeof(CaravanExitLineEntry), typeof(CaravanSummonExitDoor), typeof(Caravan), typeof(CaravanExitLine),
                typeof(CaravanShake), typeof(CaravanPresentationEvents), typeof(CaravanExitTuning),
                typeof(CaravanParked), typeof(CaravanBroken));
            entityManager.SetComponentData(caravan, LocalTransform.Identity);
            entityManager.SetComponentData(caravan, new Workstation { ownerPlayer = ownerPlayer });
            entityManager.GetBuffer<WorkstationSummonOption>(caravan).Add(
                new WorkstationSummonOption { unitType = UnitType.PlayerZombie, buildSeconds = 4f });
            entityManager.GetBuffer<CaravanSummonExitDoor>(caravan).Add(new CaravanSummonExitDoor { door = exitDoor });
            entityManager.SetComponentData(caravan, new Caravan
            {
                interiorStartLocalOffset = new float3(0f, 1.93f, -0.6f),
                tailgateEdgeLocalOffset = new float3(0f, 1.93f, -2.35f),
                hopLandingLocalOffset = new float3(0f, 0f, -3.6f),
                smokeBurstSpawnLocalOffset = new float3(0f, 0f, -4f),
            });
            entityManager.SetComponentData(caravan, new CaravanExitTuning
            {
                walkOutSeconds = WALK_OUT_SECONDS,
                hopSeconds = HOP_SECONDS,
                hopArcHeight = 0.5f,
                shakeBeforeBurstSeconds = 0.3f,
                shakeBeforeBurstAmplitude = 0.05f,
                burstShakeSeconds = 0.3f,
                burstShakeAmplitude = 0.14f,
                smokeCoverDelaySeconds = 0.35f,
                smokeLingerSeconds = 1.5f,
            });
            entityManager.SetComponentEnabled<CaravanParked>(caravan, parked);
            entityManager.SetComponentEnabled<CaravanBroken>(caravan, false);
            return caravan;
        }

        private Entity CreatePlayer(int corpses, int scrapMetal, int electricity)
        {
            EntityManager entityManager = testWorld.EntityManager;
            Entity player = entityManager.CreateEntity(
                typeof(Player), typeof(ResourceStack), typeof(ResourceChangeRequest), typeof(ResourceShortfall));
            entityManager.SetComponentEnabled<ResourceShortfall>(player, false);
            DynamicBuffer<ResourceStack> stack = entityManager.GetBuffer<ResourceStack>(player);
            stack.Add(new ResourceStack { resourceType = ResourceType.Wood, amount = 0 });
            stack.Add(new ResourceStack { resourceType = ResourceType.ScrapMetal, amount = scrapMetal });
            stack.Add(new ResourceStack { resourceType = ResourceType.Corpse, amount = corpses });
            stack.Add(new ResourceStack { resourceType = ResourceType.Electricity, amount = electricity });
            stack.Add(new ResourceStack { resourceType = ResourceType.Currency, amount = 0 });
            stack.Add(new ResourceStack { resourceType = ResourceType.RevivalRound, amount = 0 });
            return player;
        }

        private static BlobAssetReference<UnitLibraryBlob> BuildLibrary()
        {
            using BlobBuilder builder = new BlobBuilder(Allocator.Temp);
            ref UnitLibraryBlob root = ref builder.ConstructRoot<UnitLibraryBlob>();
            BlobBuilderArray<UnitDataBlob> unitsBuilder = builder.Allocate(ref root.units, 1);
            ref UnitDataBlob unit = ref unitsBuilder[0];
            unit.unitType = UnitType.PlayerZombie;
            unit.summonCost = new SummonCostBlob { corpses = 1, scrapMetal = 1, electricity = 1 };
            builder.Allocate(ref unit.motivation, 0);
            builder.Allocate(ref unit.randomMotivations, 0);
            builder.Allocate(ref unit.attackFactions, 0);
            builder.Allocate(ref unit.socialFactions, 0);
            builder.Allocate(ref unit.attacks, 0);
            builder.Allocate(ref unit.actionAnimationKeys, 0);
            builder.Allocate(ref unit.faceAnimationKeys, 0);
            builder.Allocate(ref unit.stanceAnimationKeys, 0);
            return builder.CreateBlobAssetReference<UnitLibraryBlob>(Allocator.Persistent);
        }
    }
}
