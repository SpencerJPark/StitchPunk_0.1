using NUnit.Framework;
using Unity.Collections;
using Unity.Core;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace StitchPunk.Tests.PlayMode
{
    // OS-D26: a player-raised minion runs no utility brain; orders and the minion reactions key off PlayerUnitBrain only.
    public sealed class PlayerMinionBrainRuleTests
    {
        private World testWorld;
        private BlobAssetReference<BrainLibraryBlob> brainLibraryBlob;
        private BlobAssetReference<UnitLibraryBlob> unitLibraryBlob;

        [SetUp]
        public void SetUp()
        {
            testWorld = new World("PlayerMinionBrainRuleTests");
            testWorld.SetTime(new TimeData(10.0, 0.1f));
            brainLibraryBlob = default;
            unitLibraryBlob = default;
        }

        [TearDown]
        public void TearDown()
        {
            if (testWorld != null && testWorld.IsCreated)
            {
                testWorld.Dispose();
            }
            testWorld = null;
            if (brainLibraryBlob.IsCreated)
            {
                brainLibraryBlob.Dispose();
            }
            if (unitLibraryBlob.IsCreated)
            {
                unitLibraryBlob.Dispose();
            }
        }

        [Test]
        public void RuleSystem_SwitchesOffUtilityBrain_OnPlayerMinion()
        {
            EntityManager entityManager = testWorld.EntityManager;
            Entity minion = entityManager.CreateEntity(typeof(PlayerUnitBrain), typeof(UtilityBrain));
            entityManager.SetComponentEnabled<PlayerUnitBrain>(minion, true);
            entityManager.SetComponentEnabled<UtilityBrain>(minion, true);
            Entity citizen = entityManager.CreateEntity(typeof(PlayerUnitBrain), typeof(UtilityBrain));
            entityManager.SetComponentEnabled<PlayerUnitBrain>(citizen, false);
            entityManager.SetComponentEnabled<UtilityBrain>(citizen, true);

            SystemHandle ruleHandle = testWorld.GetOrCreateSystem<PlayerMinionBrainRuleSystem>();
            ruleHandle.Update(testWorld.Unmanaged);
            entityManager.CompleteAllTrackedJobs();

            Assert.IsFalse(entityManager.IsComponentEnabled<UtilityBrain>(minion));
            Assert.IsTrue(entityManager.IsComponentEnabled<UtilityBrain>(citizen));
        }

        [Test]
        public void TierRelease_DoesNotHandBrainBack_ToWalkingOutMinion()
        {
            Entity minion = CreateCrowdCutsceneUnit(true);
            Entity npc = CreateCrowdCutsceneUnit(false);

            UpdateTierSystem();

            EntityManager entityManager = testWorld.EntityManager;
            Assert.IsFalse(entityManager.IsComponentEnabled<CrowdAgent>(minion));
            Assert.IsFalse(entityManager.IsComponentEnabled<UtilityBrain>(minion), "A player minion never gets the utility brain back.");
            Assert.IsFalse(entityManager.IsComponentEnabled<CrowdAgent>(npc));
            Assert.IsTrue(entityManager.IsComponentEnabled<UtilityBrain>(npc), "The cutscene hand-back still works for NPCs.");
        }

        [Test]
        public void SelfDefence_HeldByGatherOrder()
        {
            Entity minion = CreateSelfDefenceScene(GatherPhase.ToNode, out Entity attacker);

            RunSelfDefenceSystem();

            Assert.AreEqual(0, testWorld.EntityManager.GetBuffer<UtilityActions>(minion).Length);
            Assert.IsTrue(testWorld.EntityManager.Exists(attacker));
        }

        [Test]
        public void SelfDefence_FightsBackWhenUncommanded()
        {
            Entity minion = CreateSelfDefenceScene(GatherPhase.None, out Entity attacker);

            RunSelfDefenceSystem();

            DynamicBuffer<UtilityActions> actions = testWorld.EntityManager.GetBuffer<UtilityActions>(minion);
            Assert.AreEqual(1, actions.Length);
            Assert.AreEqual(ActionType.MeleeContinuous, actions[0].actionType);
            Assert.AreEqual(attacker, actions[0].targetEntity);
        }

        [Test]
        public void Gather_RunsOnPlayerMinion_WhoseUtilityBrainIsStillEnabled()
        {
            EntityManager entityManager = testWorld.EntityManager;
            BuildLibraries();
            entityManager.AddComponentData(entityManager.CreateEntity(), new BrainLibrary { blob = brainLibraryBlob });
            testWorld.GetOrCreateSystemManaged<EndSimulationEntityCommandBufferSystem>();

            Entity player = entityManager.CreateEntity(typeof(Player), typeof(LocalTransform), typeof(ResourceChangeRequest));
            entityManager.SetComponentData(player, LocalTransform.Identity);
            Entity station = entityManager.CreateEntity(typeof(Workstation), typeof(LocalTransform));
            entityManager.SetComponentData(station, LocalTransform.FromPosition(float3.zero));
            entityManager.SetComponentData(station, new Workstation { ownerPlayer = player });
            Entity emptiedTree = CreateTree(entityManager, new float3(20f, 0f, 0f), 0);
            Entity nextTree = CreateTree(entityManager, new float3(25f, 0f, 0f), 3);

            Entity minion = CreateMinion(entityManager, new float3(10f, 0f, 0f));
            entityManager.SetComponentEnabled<UtilityBrain>(minion, true);
            entityManager.AddComponentData(minion, new MinionGatherOrder
            {
                phase = GatherPhase.ToNode,
                node = emptiedTree,
                resourceType = ResourceType.Wood,
                station = station,
                lastIssuedDestination = new float3(1000f, 0f, 1000f),
            });

            SystemHandle gatherHandle = testWorld.GetOrCreateSystem<MinionGatherSystem>();
            gatherHandle.Update(testWorld.Unmanaged);
            entityManager.CompleteAllTrackedJobs();

            Assert.AreEqual(nextTree, entityManager.GetComponentData<MinionGatherOrder>(minion).node);
            Assert.AreEqual(1, entityManager.GetBuffer<UtilityActions>(minion).Length);
        }

        private Entity CreateCrowdCutsceneUnit(bool isMinion)
        {
            EntityManager entityManager = testWorld.EntityManager;
            if (!entityManager.CreateEntityQuery(typeof(SimulationTierSettings)).TryGetSingletonEntity<SimulationTierSettings>(out Entity _))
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
            }

            Entity unit = entityManager.CreateEntity(
                typeof(UnitSimulationTier), typeof(LocalTransform), typeof(StateMachine), typeof(ThinkRate),
                typeof(UtilityBrain), typeof(CrowdAgent), typeof(TierPromotionRequest), typeof(ActionInterruptRequest),
                typeof(CutsceneActor), typeof(PlayerUnitBrain));
            entityManager.SetComponentData(unit, LocalTransform.FromPosition(float3.zero));
            entityManager.SetComponentData(unit, new UnitSimulationTier
            {
                current = SimulationTier.Crowd,
                wanted = SimulationTier.Crowd,
                bakedThinkIntervalSeconds = 0.25f,
            });
            entityManager.SetComponentData(unit, new ThinkRate { interval = 0.25f });
            entityManager.SetComponentData(unit, new UtilityBrain { unitType = UnitType.MaleCitizen });
            entityManager.SetComponentEnabled<UtilityBrain>(unit, false);
            entityManager.SetComponentEnabled<CrowdAgent>(unit, true);
            entityManager.SetComponentEnabled<TierPromotionRequest>(unit, false);
            entityManager.SetComponentEnabled<ActionInterruptRequest>(unit, false);
            entityManager.SetComponentEnabled<CutsceneActor>(unit, true);
            entityManager.SetComponentEnabled<PlayerUnitBrain>(unit, isMinion);
            return unit;
        }

        private void UpdateTierSystem()
        {
            SystemHandle tierHandle = testWorld.GetOrCreateSystem<SimulationTierAssignmentSystem>();
            tierHandle.Update(testWorld.Unmanaged);
            testWorld.EntityManager.CompleteAllTrackedJobs();
        }

        private Entity CreateSelfDefenceScene(GatherPhase phase, out Entity attacker)
        {
            EntityManager entityManager = testWorld.EntityManager;
            BuildLibraries();
            entityManager.AddComponentData(entityManager.CreateEntity(), new BrainLibrary { blob = brainLibraryBlob });
            entityManager.AddComponentData(entityManager.CreateEntity(), new UnitDataLibrary { library = unitLibraryBlob });
            // MinionSelfDefenceAwarenessSystem requires GameSceneTag; without it the system never runs and both tests pass or fail vacuously.
            entityManager.CreateEntity(typeof(GameSceneTag));
            testWorld.GetOrCreateSystemManaged<EndSimulationEntityCommandBufferSystem>();

            attacker = entityManager.CreateEntity(typeof(LocalTransform), typeof(Dead));
            entityManager.SetComponentEnabled<Dead>(attacker, false);
            entityManager.SetComponentData(attacker, LocalTransform.FromPosition(new float3(2f, 0f, 0f)));

            Entity minion = CreateMinion(entityManager, float3.zero);
            entityManager.AddComponent<Awareness>(minion);
            entityManager.SetComponentData(minion, new Awareness { range = 10f });
            entityManager.AddComponent<StateMachine>(minion);
            entityManager.AddComponentData(minion, new MinionGatherOrder { phase = phase });
            DynamicBuffer<ThreatEntry> threats = entityManager.AddBuffer<ThreatEntry>(minion);
            threats.Add(new ThreatEntry { attackerEntity = attacker, threatScore = 5f, reactionDelay = 0f, staleTimer = 5f });
            return minion;
        }

        private void RunSelfDefenceSystem()
        {
            SystemHandle selfDefenceHandle = testWorld.GetOrCreateSystem<MinionSelfDefenceAwarenessSystem>();
            selfDefenceHandle.Update(testWorld.Unmanaged);
            testWorld.EntityManager.CompleteAllTrackedJobs();
            // Plays back the system's log commands; the fight-back option itself is written straight to the buffer.
            testWorld.GetExistingSystemManaged<EndSimulationEntityCommandBufferSystem>().Update();
        }

        private static Entity CreateMinion(EntityManager entityManager, float3 position)
        {
            Entity minion = entityManager.CreateEntity(
                typeof(PlayerUnitBrain), typeof(UtilityBrain), typeof(Dead), typeof(LocalTransform), typeof(UnitData), typeof(UtilityActions));
            entityManager.SetComponentEnabled<UtilityBrain>(minion, false);
            entityManager.SetComponentEnabled<Dead>(minion, false);
            entityManager.SetComponentData(minion, LocalTransform.FromPosition(position));
            entityManager.SetComponentData(minion, new UnitData { unitType = UnitType.MaleCitizen });
            return minion;
        }

        private static Entity CreateTree(EntityManager entityManager, float3 position, int remaining)
        {
            Entity node = entityManager.CreateEntity(typeof(ResourceNode), typeof(LocalTransform));
            entityManager.SetComponentData(node, LocalTransform.FromPosition(position));
            entityManager.SetComponentData(node, new ResourceNode
            {
                resourceType = ResourceType.Wood,
                remaining = remaining,
                harvestSeconds = 3f,
                loadPerTrip = 1,
            });
            return node;
        }

        // MaleCitizen brain has Wander (def 0, used by gather) and MeleeContinuous (def 1, used by self-defence).
        private void BuildLibraries()
        {
            BlobBuilder brainBuilder = new BlobBuilder(Allocator.Temp);
            ref BrainLibraryBlob brainRoot = ref brainBuilder.ConstructRoot<BrainLibraryBlob>();
            int brainCount = BlobLibraryUtils.EnumCount<UnitType>();
            BlobBuilderArray<BrainBlob> brains = brainBuilder.Allocate(ref brainRoot.brains, brainCount);
            for (int brainIndex = 0; brainIndex < brainCount; brainIndex++)
            {
                brains[brainIndex].unitType = (UnitType)brainIndex;
                if ((UnitType)brainIndex == UnitType.MaleCitizen)
                {
                    BlobBuilderArray<int> defIndices = brainBuilder.Allocate(ref brains[brainIndex].actionDefIndices, 2);
                    defIndices[0] = 0;
                    defIndices[1] = 1;
                }
                else
                {
                    brainBuilder.Allocate(ref brains[brainIndex].actionDefIndices, 0);
                }
            }
            BlobBuilderArray<ActionDefBlob> actionDefs = brainBuilder.Allocate(ref brainRoot.actionDefs, 2);
            actionDefs[0].actionType = ActionType.Wander;
            brainBuilder.Allocate(ref actionDefs[0].considerations, 0);
            actionDefs[1].actionType = ActionType.MeleeContinuous;
            actionDefs[1].behavior = BehaviorType.MeleeContinuous;
            brainBuilder.Allocate(ref actionDefs[1].considerations, 0);
            brainLibraryBlob = brainBuilder.CreateBlobAssetReference<BrainLibraryBlob>(Allocator.Persistent);
            brainBuilder.Dispose();

            BlobBuilder unitBuilder = new BlobBuilder(Allocator.Temp);
            ref UnitLibraryBlob unitRoot = ref unitBuilder.ConstructRoot<UnitLibraryBlob>();
            BlobBuilderArray<UnitDataBlob> units = unitBuilder.Allocate(ref unitRoot.units, 1);
            units[0].unitType = UnitType.MaleCitizen;
            unitBuilder.Allocate(ref units[0].motivation, 0);
            unitBuilder.Allocate(ref units[0].randomMotivations, 0);
            unitBuilder.Allocate(ref units[0].attackFactions, 0);
            unitBuilder.Allocate(ref units[0].socialFactions, 0);
            BlobBuilderArray<AttackActionMappingBlob> attackMappings = unitBuilder.Allocate(ref units[0].attacks, 1);
            attackMappings[0].action = ActionType.MeleeContinuous;
            attackMappings[0].attack = DamageSource.Punch;
            unitBuilder.Allocate(ref units[0].actionAnimationKeys, 0);
            unitBuilder.Allocate(ref units[0].faceAnimationKeys, 0);
            unitBuilder.Allocate(ref units[0].stanceAnimationKeys, 0);
            unitLibraryBlob = unitBuilder.CreateBlobAssetReference<UnitLibraryBlob>(Allocator.Persistent);
            unitBuilder.Dispose();
        }
    }
}
