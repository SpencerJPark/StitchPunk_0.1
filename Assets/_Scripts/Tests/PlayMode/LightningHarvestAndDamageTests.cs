using System.Collections.Generic;
using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace StitchPunk.Tests.PlayMode
{
    // Weather_System.md 3.3: rod catches bank electricity, install pays scrap once, ground strikes hurt and stun.
    public sealed class LightningHarvestAndDamageTests
    {
        private const int ElectricityPerStrike = 10;
        private const int ElectricityCap = 100;
        private const int ScrapCost = 10;
        private const int StrikeDamage = 25;
        private const float StrikeRadius = 4f;
        private const float StrikeStunSeconds = 2f;

        private readonly List<World> createdWorlds = new List<World>();
        private readonly List<BlobAssetReference<WeatherLibraryBlob>> createdBlobs = new List<BlobAssetReference<WeatherLibraryBlob>>();
        private readonly List<DamageBus> createdBuses = new List<DamageBus>();

        [TearDown]
        public void TearDown()
        {
            foreach (World createdWorld in createdWorlds)
            {
                if (createdWorld != null && createdWorld.IsCreated)
                    createdWorld.Dispose();
            }
            createdWorlds.Clear();

            foreach (BlobAssetReference<WeatherLibraryBlob> createdBlob in createdBlobs)
            {
                if (createdBlob.IsCreated)
                    createdBlob.Dispose();
            }
            createdBlobs.Clear();

            foreach (DamageBus createdBus in createdBuses)
            {
                if (createdBus.raw.IsCreated) createdBus.raw.Dispose();
                if (createdBus.resolved.IsCreated) createdBus.resolved.Dispose();
            }
            createdBuses.Clear();
        }

        private BlobAssetReference<WeatherLibraryBlob> BuildLibraryBlob()
        {
            BlobBuilder blobBuilder = new BlobBuilder(Allocator.Temp);
            ref WeatherLibraryBlob root = ref blobBuilder.ConstructRoot<WeatherLibraryBlob>();
            blobBuilder.Allocate(ref root.presets, 0);
            blobBuilder.Allocate(ref root.presetWeights, 0);
            root.electricityPerRodStrike = ElectricityPerStrike;
            root.lightningRodScrapCost = ScrapCost;
            root.strikeDamageRadiusMetres = StrikeRadius;
            root.strikeDamage = StrikeDamage;
            root.strikeStunSeconds = StrikeStunSeconds;
            root.strikeRagdollForce = 2f;
            root.strikeLaunchForceY = 3f;
            root.strikeLaunchForceX = 4f;

            BlobAssetReference<WeatherLibraryBlob> blob = blobBuilder.CreateBlobAssetReference<WeatherLibraryBlob>(Allocator.Persistent);
            blobBuilder.Dispose();
            createdBlobs.Add(blob);
            return blob;
        }

        private World CreateWorld(string worldName, bool withDamageBus)
        {
            World world = new World(worldName);
            createdWorlds.Add(world);
            EntityManager entityManager = world.EntityManager;

            Entity libraryEntity = entityManager.CreateEntity(typeof(WeatherLibrary));
            entityManager.SetComponentData(libraryEntity, new WeatherLibrary { library = BuildLibraryBlob() });

            if (withDamageBus)
            {
                DamageBus damageBus = new DamageBus
                {
                    raw = new NativeQueue<DamageEvent>(Allocator.Persistent),
                    resolved = new NativeQueue<DamageEvent>(Allocator.Persistent),
                };
                createdBuses.Add(damageBus);
                Entity busEntity = entityManager.CreateEntity();
                entityManager.AddComponentData(busEntity, damageBus);
            }
            return world;
        }

        private static Entity CreatePlayerLedger(EntityManager entityManager, int scrap, bool withElectricityCap = true)
        {
            Entity playerEntity = entityManager.CreateEntity(
                typeof(Player), typeof(ResourceLedgerLink), typeof(ResourceStack), typeof(StorageCapacity),
                typeof(ResourceChangeRequest), typeof(ResourceShortfall));
            entityManager.SetComponentData(playerEntity, new ResourceLedgerLink { ledgerHolder = Entity.Null });
            entityManager.SetComponentEnabled<ResourceShortfall>(playerEntity, false);
            DynamicBuffer<ResourceStack> stacks = entityManager.GetBuffer<ResourceStack>(playerEntity);
            stacks.Add(new ResourceStack { resourceType = ResourceType.Electricity, amount = 0 });
            stacks.Add(new ResourceStack { resourceType = ResourceType.ScrapMetal, amount = scrap });
            if (!withElectricityCap)
                return playerEntity;
            DynamicBuffer<StorageCapacity> capacities = entityManager.GetBuffer<StorageCapacity>(playerEntity);
            capacities.Add(new StorageCapacity { resourceType = ResourceType.Electricity, cap = ElectricityCap });
            return playerEntity;
        }

        private static Entity CreateWorkstation(EntityManager entityManager, Entity playerEntity, bool rodEnabled, bool requestEnabled)
        {
            Entity workstationEntity = entityManager.CreateEntity(
                typeof(Workstation), typeof(LightningRod), typeof(InstallLightningRodRequest));
            entityManager.SetComponentData(workstationEntity, new Workstation { ownerPlayer = playerEntity });
            entityManager.SetComponentEnabled<LightningRod>(workstationEntity, rodEnabled);
            entityManager.SetComponentEnabled<InstallLightningRodRequest>(workstationEntity, requestEnabled);
            return workstationEntity;
        }

        private static Entity CreateStrike(EntityManager entityManager, float3 position, byte wasRodCatch, Entity struckEntity, int strikeSequence)
        {
            Entity strikeEntity = entityManager.CreateEntity(typeof(LightningStrike));
            entityManager.SetComponentData(strikeEntity, new LightningStrike
            {
                position = position,
                energy = 1f,
                struckEntity = struckEntity,
                wasRodCatch = wasRodCatch,
                strikeSequence = strikeSequence,
            });
            return strikeEntity;
        }

        private static Entity CreateUnit(EntityManager entityManager, float3 position, bool withPlayer)
        {
            Entity unitEntity = entityManager.CreateEntity(typeof(UnitData), typeof(LocalTransform), typeof(Dead));
            entityManager.SetComponentData(unitEntity, LocalTransform.FromPosition(position));
            entityManager.SetComponentEnabled<Dead>(unitEntity, false);
            entityManager.AddComponentData(unitEntity, new Health { healthAmount = 100, healthAmountMax = 100 });
            if (withPlayer)
                entityManager.AddComponent<Player>(unitEntity);
            return unitEntity;
        }

        private static void Update<T>(World world) where T : unmanaged, ISystem
        {
            SystemHandle systemHandle = world.GetOrCreateSystem<T>();
            systemHandle.Update(world.Unmanaged);
            world.EntityManager.CompleteAllTrackedJobs();
        }

        private static int ReadAmount(EntityManager entityManager, Entity ledgerEntity, ResourceType resourceType)
        {
            DynamicBuffer<ResourceStack> stacks = entityManager.GetBuffer<ResourceStack>(ledgerEntity);
            for (int stackIndex = 0; stackIndex < stacks.Length; stackIndex++)
            {
                if (stacks[stackIndex].resourceType == resourceType)
                    return stacks[stackIndex].amount;
            }
            return -1;
        }

        private List<DamageEvent> DrainRaw(int busIndex)
        {
            List<DamageEvent> events = new List<DamageEvent>();
            NativeQueue<DamageEvent> raw = createdBuses[busIndex].raw;
            while (raw.TryDequeue(out DamageEvent damageEvent))
                events.Add(damageEvent);
            return events;
        }

        private static bool IsStunned(EntityManager entityManager, Entity unitEntity)
        {
            return entityManager.HasComponent<StunnedState>(unitEntity)
                && entityManager.IsComponentEnabled<StunnedState>(unitEntity);
        }

        // Owner 2026-12-15: a catch fills Electricity to the ledger's cap rather than adding a fixed amount.
        [Test]
        public void RodCatch_FillsElectricityToTheCap()
        {
            World world = CreateWorld("RodCatchWorld", false);
            EntityManager entityManager = world.EntityManager;
            Entity playerEntity = CreatePlayerLedger(entityManager, 0);
            Entity workstationEntity = CreateWorkstation(entityManager, playerEntity, true, false);

            CreateStrike(entityManager, float3.zero, 1, workstationEntity, 1);
            Update<LightningRodSystem>(world);
            Update<ResourceChangeSystem>(world);
            Assert.AreEqual(ElectricityCap, ReadAmount(entityManager, playerEntity, ResourceType.Electricity));
        }

        [Test]
        public void RodCatch_WithoutACapRow_AddsTheFallbackAmount()
        {
            World world = CreateWorld("RodCatchUncappedWorld", false);
            EntityManager entityManager = world.EntityManager;
            Entity playerEntity = CreatePlayerLedger(entityManager, 0, false);
            Entity workstationEntity = CreateWorkstation(entityManager, playerEntity, true, false);

            CreateStrike(entityManager, float3.zero, 1, workstationEntity, 1);
            Update<LightningRodSystem>(world);
            Update<ResourceChangeSystem>(world);
            Assert.AreEqual(ElectricityPerStrike, ReadAmount(entityManager, playerEntity, ResourceType.Electricity));
        }

        [Test]
        public void InstallRequest_SpendsScrapOnce_AndEnablesTheRod()
        {
            World world = CreateWorld("InstallRodWorld", false);
            EntityManager entityManager = world.EntityManager;
            Entity playerEntity = CreatePlayerLedger(entityManager, 25);
            Entity workstationEntity = CreateWorkstation(entityManager, playerEntity, false, true);

            Update<LightningRodSystem>(world);
            Update<ResourceChangeSystem>(world);
            Assert.IsTrue(entityManager.IsComponentEnabled<LightningRod>(workstationEntity));
            Assert.AreEqual(25 - ScrapCost, ReadAmount(entityManager, playerEntity, ResourceType.ScrapMetal));

            entityManager.SetComponentEnabled<InstallLightningRodRequest>(workstationEntity, true);
            Update<LightningRodSystem>(world);
            Update<ResourceChangeSystem>(world);
            Assert.AreEqual(25 - ScrapCost, ReadAmount(entityManager, playerEntity, ResourceType.ScrapMetal));
        }

        [Test]
        public void GroundStrike_DamagesUnitsInsideTheRadius_PlayerIncluded()
        {
            World world = CreateWorld("GroundStrikeWorld", true);
            EntityManager entityManager = world.EntityManager;
            Entity playerUnit = CreateUnit(entityManager, new float3(2f, 0f, 0f), true);
            Entity plainUnit = CreateUnit(entityManager, new float3(3f, 0f, 1f), false);
            Entity farUnit = CreateUnit(entityManager, new float3(10f, 0f, 0f), false);
            CreateStrike(entityManager, float3.zero, 0, Entity.Null, 1);

            Update<LightningDamageSystem>(world);

            List<DamageEvent> events = DrainRaw(0);
            Assert.AreEqual(2, events.Count);
            HashSet<Entity> targets = new HashSet<Entity>();
            foreach (DamageEvent damageEvent in events)
            {
                targets.Add(damageEvent.targetEntity);
                Assert.AreEqual(DamageSource.Lightning, damageEvent.damageSource);
                Assert.AreEqual(StrikeDamage, damageEvent.damageAmount);
            }
            Assert.IsTrue(targets.Contains(playerUnit));
            Assert.IsTrue(targets.Contains(plainUnit));
            Assert.IsTrue(IsStunned(entityManager, playerUnit));
            Assert.IsTrue(IsStunned(entityManager, plainUnit));
            Assert.IsFalse(entityManager.HasComponent<StunnedState>(farUnit));
        }

        [Test]
        public void RodCatch_DamagesNoOne()
        {
            World world = CreateWorld("RodCatchNoDamageWorld", true);
            EntityManager entityManager = world.EntityManager;
            Entity playerUnit = CreateUnit(entityManager, new float3(2f, 0f, 0f), true);
            Entity plainUnit = CreateUnit(entityManager, new float3(3f, 0f, 1f), false);
            Entity farUnit = CreateUnit(entityManager, new float3(10f, 0f, 0f), false);
            CreateStrike(entityManager, float3.zero, 1, Entity.Null, 1);

            Update<LightningDamageSystem>(world);

            Assert.AreEqual(0, DrainRaw(0).Count);
            Assert.IsFalse(entityManager.HasComponent<StunnedState>(playerUnit));
            Assert.IsFalse(entityManager.HasComponent<StunnedState>(plainUnit));
            Assert.IsFalse(entityManager.HasComponent<StunnedState>(farUnit));
        }
    }
}
