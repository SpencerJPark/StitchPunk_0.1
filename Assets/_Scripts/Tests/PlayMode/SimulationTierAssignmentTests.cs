using NUnit.Framework;
using Unity.Collections;
using Unity.Core;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace StitchPunk.Tests.PlayMode
{
    public sealed class SimulationTierAssignmentTests
    {
        private const int DistanceCheckUpdateCount = 40;
        private const float DistanceCheckDeltaSeconds = 0.1f;

        private World testWorld;
        private BlobAssetReference<BrainLibraryBlob> brainLibraryBlob;
        private double elapsedSeconds;

        [SetUp]
        public void SetUp()
        {
            testWorld = new World("SimulationTierAssignmentTests");
            elapsedSeconds = 0d;
            brainLibraryBlob = default;
        }

        [TearDown]
        public void TearDown()
        {
            if (brainLibraryBlob.IsCreated)
            {
                brainLibraryBlob.Dispose();
            }
            brainLibraryBlob = default;
            if (testWorld != null && testWorld.IsCreated)
            {
                testWorld.Dispose();
            }
            testWorld = null;
        }

        [Test]
        public void Budget_SixtyCitizensOverBudgetOfForty_DemotesTwentyToPuppet_AndRottersAllStayFull()
        {
            EntityManager entityManager = testWorld.EntityManager;
            CreateWorldSingletons(entityManager, -1f);

            Entity[] citizenUnits = new Entity[60];
            for (int index = 0; index < citizenUnits.Length; index++)
            {
                citizenUnits[index] = CreateUnit(entityManager, new float3(index % 10, 0f, index / 10), UnitType.MaleCitizen, SimulationTier.Full);
            }

            UpdateSystemOnce(DistanceCheckDeltaSeconds);

            int fullCount = 0;
            int puppetCount = 0;
            for (int index = 0; index < citizenUnits.Length; index++)
            {
                SimulationTier currentTier = entityManager.GetComponentData<UnitSimulationTier>(citizenUnits[index]).current;
                if (currentTier == SimulationTier.Full) { fullCount++; }
                if (currentTier == SimulationTier.Puppet) { puppetCount++; }
                Assert.IsTrue(entityManager.IsComponentEnabled<UtilityBrain>(citizenUnits[index]), "A Puppet keeps its brain enabled.");
            }
            Assert.AreEqual(40, fullCount, "Budget of 40 at weight 1 each leaves 40 Full citizens.");
            Assert.AreEqual(20, puppetCount, "The 20 over budget become Puppet.");

            for (int index = 0; index < citizenUnits.Length; index++)
            {
                entityManager.DestroyEntity(citizenUnits[index]);
            }

            Entity[] rotterUnits = new Entity[60];
            for (int index = 0; index < rotterUnits.Length; index++)
            {
                rotterUnits[index] = CreateUnit(entityManager, new float3(index % 10, 0f, index / 10), UnitType.MaleRotter, SimulationTier.Full);
            }

            UpdateSystemOnce(DistanceCheckDeltaSeconds);

            for (int index = 0; index < rotterUnits.Length; index++)
            {
                Assert.AreEqual(SimulationTier.Full, entityManager.GetComponentData<UnitSimulationTier>(rotterUnits[index]).current,
                    "Rotters weigh 0.25 each so 60 of them cost 15, inside the budget of 40.");
            }
        }

        [Test]
        public void Promotion_CrowdUnitFarAway_BecomesFullInOneUpdate()
        {
            EntityManager entityManager = testWorld.EntityManager;
            CreateWorldSingletons(entityManager, -1f);

            Entity crowdUnit = CreateUnit(entityManager, new float3(500f, 0f, 0f), UnitType.MaleCitizen, SimulationTier.Crowd);
            entityManager.SetComponentData(crowdUnit, new TierPromotionRequest { reason = TierPromotionReason.TookDamage });
            entityManager.SetComponentEnabled<TierPromotionRequest>(crowdUnit, true);

            UpdateSystemOnce(DistanceCheckDeltaSeconds);

            Assert.AreEqual(SimulationTier.Full, entityManager.GetComponentData<UnitSimulationTier>(crowdUnit).current);
            Assert.IsTrue(entityManager.IsComponentEnabled<UtilityBrain>(crowdUnit));
            Assert.IsFalse(entityManager.IsComponentEnabled<CrowdAgent>(crowdUnit));
            Assert.IsFalse(entityManager.IsComponentEnabled<TierPromotionRequest>(crowdUnit));
            Assert.AreEqual(0.25f, entityManager.GetComponentData<ThinkRate>(crowdUnit).interval, 0.0001f);
        }

        [Test]
        public void Demotion_BusyFullUnitFarAway_InterruptsFirst_ThenBecomesCrowdOnceIdle()
        {
            EntityManager entityManager = testWorld.EntityManager;
            CreateWorldSingletons(entityManager, -1f);

            Entity busyUnit = CreateUnit(entityManager, new float3(500f, 0f, 0f), UnitType.MaleCitizen, SimulationTier.Full);
            entityManager.SetComponentData(busyUnit, new StateMachine { activeBehavior = BehaviorType.Wander });

            UpdateSystemForDistanceCheck();

            Assert.IsTrue(entityManager.IsComponentEnabled<ActionInterruptRequest>(busyUnit), "A busy unit is asked to interrupt before it is demoted.");
            Assert.IsTrue(entityManager.IsComponentEnabled<UtilityBrain>(busyUnit));
            Assert.AreNotEqual(SimulationTier.Crowd, entityManager.GetComponentData<UnitSimulationTier>(busyUnit).current);

            entityManager.SetComponentData(busyUnit, new StateMachine { activeBehavior = BehaviorType.None });
            UpdateSystemOnce(DistanceCheckDeltaSeconds);

            Assert.AreEqual(SimulationTier.Crowd, entityManager.GetComponentData<UnitSimulationTier>(busyUnit).current);
            Assert.IsFalse(entityManager.IsComponentEnabled<UtilityBrain>(busyUnit));
            Assert.IsTrue(entityManager.IsComponentEnabled<CrowdAgent>(busyUnit));
        }

        [Test]
        public void FarView_FiveIdleNearbyUnits_OnlyThePromotedOneStaysFull()
        {
            EntityManager entityManager = testWorld.EntityManager;
            CreateWorldSingletons(entityManager, 1f);

            Entity[] nearbyUnits = new Entity[5];
            for (int index = 0; index < nearbyUnits.Length; index++)
            {
                nearbyUnits[index] = CreateUnit(entityManager, new float3(index, 0f, 0f), UnitType.MaleCitizen, SimulationTier.Full);
            }
            entityManager.SetComponentData(nearbyUnits[0], new TierPromotionRequest { reason = TierPromotionReason.TookDamage });
            entityManager.SetComponentEnabled<TierPromotionRequest>(nearbyUnits[0], true);

            UpdateSystemForDistanceCheck();

            Assert.AreEqual(SimulationTier.Full, entityManager.GetComponentData<UnitSimulationTier>(nearbyUnits[0]).current, "The promoted unit holds Full.");
            for (int index = 1; index < nearbyUnits.Length; index++)
            {
                Assert.AreEqual(SimulationTier.Crowd, entityManager.GetComponentData<UnitSimulationTier>(nearbyUnits[index]).current,
                    "At full strategic mix the radii are zero so unpromoted units drop to Crowd.");
            }
        }

        private void CreateWorldSingletons(EntityManager entityManager, float strategicMix01)
        {
            Entity settingsEntity = entityManager.CreateEntity(typeof(SimulationTierSettings));
            entityManager.SetComponentData(settingsEntity, new SimulationTierSettings
            {
                fullRadiusMetres = 40f,
                puppetRadiusMetres = 90f,
                dropRadiusMultiplier = 1.25f,
                strategicMixAtWhichRadiiReachZero = 0.6f,
                maximumFullBrainCost = 40f,
                minimumBrainCostWeight = 0.1f,
                tierChangeDelaySeconds = 1f,
                puppetThinkIntervalSeconds = 1f,
            });

            Entity focusEntity = entityManager.CreateEntity(typeof(TerrainNavFocus), typeof(LocalTransform));
            entityManager.SetComponentData(focusEntity, LocalTransform.FromPosition(float3.zero));

            if (strategicMix01 >= 0f)
            {
                Entity viewStateEntity = entityManager.CreateEntity(typeof(SimulationViewState));
                entityManager.SetComponentData(viewStateEntity, new SimulationViewState { strategicMix01 = strategicMix01 });
            }

            brainLibraryBlob = BuildBrainLibraryBlob();
            Entity brainLibraryEntity = entityManager.CreateEntity(typeof(BrainLibrary));
            entityManager.SetComponentData(brainLibraryEntity, new BrainLibrary { blob = brainLibraryBlob });
        }

        private static BlobAssetReference<BrainLibraryBlob> BuildBrainLibraryBlob()
        {
            BlobBuilder blobBuilder = new BlobBuilder(Allocator.Temp);
            ref BrainLibraryBlob root = ref blobBuilder.ConstructRoot<BrainLibraryBlob>();
            int brainCount = (int)UnitType.MobMember + 1;
            BlobBuilderArray<BrainBlob> brains = blobBuilder.Allocate(ref root.brains, brainCount);
            for (int index = 0; index < brainCount; index++)
            {
                brains[index].unitType = (UnitType)index;
                brains[index].totalConsiderationCount = 0;
                blobBuilder.Allocate(ref brains[index].actionDefIndices, 0);
            }
            brains[(int)UnitType.MaleCitizen].totalConsiderationCount = 20;
            brains[(int)UnitType.MaleRotter].totalConsiderationCount = 5;
            blobBuilder.Allocate(ref root.actionDefs, 0);
            root.largestTotalConsiderationCount = 20;

            BlobAssetReference<BrainLibraryBlob> createdBlob = blobBuilder.CreateBlobAssetReference<BrainLibraryBlob>(Allocator.Persistent);
            blobBuilder.Dispose();
            return createdBlob;
        }

        private static Entity CreateUnit(EntityManager entityManager, float3 position, UnitType unitType, SimulationTier startingTier)
        {
            Entity unit = entityManager.CreateEntity(
                typeof(UnitSimulationTier), typeof(LocalTransform), typeof(StateMachine), typeof(ThinkRate),
                typeof(UtilityBrain), typeof(CrowdAgent), typeof(TierPromotionRequest), typeof(ActionInterruptRequest));

            entityManager.SetComponentData(unit, LocalTransform.FromPosition(position));
            entityManager.SetComponentData(unit, new UnitSimulationTier
            {
                current = startingTier,
                wanted = startingTier,
                bakedThinkIntervalSeconds = 0.25f,
            });
            entityManager.SetComponentData(unit, new ThinkRate { interval = 0.25f });
            entityManager.SetComponentData(unit, new UtilityBrain { unitType = unitType });

            bool isCrowd = startingTier == SimulationTier.Crowd;
            entityManager.SetComponentEnabled<UtilityBrain>(unit, !isCrowd);
            entityManager.SetComponentEnabled<CrowdAgent>(unit, isCrowd);
            entityManager.SetComponentEnabled<TierPromotionRequest>(unit, false);
            entityManager.SetComponentEnabled<ActionInterruptRequest>(unit, false);
            return unit;
        }

        private void UpdateSystemOnce(float deltaSeconds)
        {
            elapsedSeconds += deltaSeconds;
            testWorld.SetTime(new TimeData(elapsedSeconds, deltaSeconds));
            SystemHandle systemHandle = testWorld.GetOrCreateSystem<SimulationTierAssignmentSystem>();
            systemHandle.Update(testWorld.Unmanaged);
            testWorld.EntityManager.CompleteAllTrackedJobs();
        }

        private void UpdateSystemForDistanceCheck()
        {
            for (int updateIndex = 0; updateIndex < DistanceCheckUpdateCount; updateIndex++)
            {
                UpdateSystemOnce(DistanceCheckDeltaSeconds);
            }
        }
    }
}
