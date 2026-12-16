using NUnit.Framework;
using Unity.Core;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace StitchPunk.Tests.PlayMode
{
    // Camp electricity (CampPower_System.md): what generators, wires, batteries, coolers and smelters do to each other.
    public sealed class PowerGridSystemTests
    {
        private const float StepSeconds = 0.5f;
        private const int BatteryCapacity = 100;

        private World testWorld;
        private EntityManager entityManager;
        private double elapsedSeconds;

        [SetUp]
        public void SetUp()
        {
            testWorld = new World("PowerGridSystemTests");
            entityManager = testWorld.EntityManager;
            elapsedSeconds = 10.0;
            entityManager.CreateEntity(typeof(Player)); // ResourceChangeSystem waits for one
        }

        [TearDown]
        public void TearDown()
        {
            if (testWorld != null && testWorld.IsCreated) testWorld.Dispose();
            testWorld = null;
            while (CommandFeedback.TryDequeue(out string ignoredMessage)) { }
        }

        [Test]
        public void AWaterWheel_ChargesOnlyTheBatteryItIsWiredTo()
        {
            Entity wheel = CreateGenerator(GeneratorKind.Water, 0);
            Entity pole = CreateNode();
            Entity wiredBattery = CreateBattery(0);
            Entity looseBattery = CreateBattery(0);
            Wire(wheel, pole);
            Wire(pole, wiredBattery);

            Simulate(60f);

            Assert.AreEqual(ConstGameData.Power.WATER_WHEEL_PER_MINUTE, AmountIn(wiredBattery, ResourceType.Electricity), 1f);
            Assert.AreEqual(0, AmountIn(looseBattery, ResourceType.Electricity));
        }

        [Test]
        public void AWindTurbine_GivesNothingInCalmWeather_AndMostInAStorm()
        {
            Entity weather = entityManager.CreateEntity(typeof(WeatherState));
            Entity turbine = CreateGenerator(GeneratorKind.Wind, 0);
            Entity battery = CreateBattery(0);
            Wire(turbine, battery);

            entityManager.SetComponentData(weather, new WeatherState { windStrength = 0.12f });
            Simulate(60f);
            Assert.AreEqual(0, AmountIn(battery, ResourceType.Electricity));

            entityManager.SetComponentData(weather, new WeatherState { windStrength = 0.9f });
            Simulate(60f);
            Assert.AreEqual(ConstGameData.Power.WIND_TURBINE_PER_MINUTE_IN_A_STORM, AmountIn(battery, ResourceType.Electricity), 1f);
        }

        [Test]
        public void AWoodGenerator_BurnsOnlyWhatIsNeeded()
        {
            Entity generator = CreateGenerator(GeneratorKind.Wood, 20);
            Entity fullBattery = CreateBattery(BatteryCapacity);
            Entity cooler = CreateCooler(1);
            Wire(generator, fullBattery);

            Simulate(60f);
            Assert.AreEqual(20, WoodIn(generator), "Nothing needs it");

            Wire(generator, cooler);
            Simulate(61f);
            Assert.IsTrue(entityManager.GetComponentData<PowerConsumer>(cooler).isPowered);
            // A cooler takes a quarter of what it can make, so a piece of wood lasts a minute.
            Assert.AreEqual(18, WoodIn(generator));
            Assert.AreEqual(BatteryCapacity, AmountIn(fullBattery, ResourceType.Electricity));
        }

        [Test]
        public void SwitchedOff_AWoodGeneratorKeepsItsWood()
        {
            Entity generator = CreateGenerator(GeneratorKind.Wood, 5);
            Entity battery = CreateBattery(0);
            Wire(generator, battery);
            GeneratorFuel fuel = entityManager.GetComponentData<GeneratorFuel>(generator);
            fuel.isSwitchedOff = true;
            entityManager.SetComponentData(generator, fuel);

            Simulate(30f);

            Assert.AreEqual(5, WoodIn(generator));
            Assert.AreEqual(0, AmountIn(battery, ResourceType.Electricity));
        }

        [Test]
        public void WithTooLittle_TheCoolerStaysOn_AndTheSmelterGoesOff_UntilABatteryHelps()
        {
            Entity turbine = CreateGenerator(GeneratorKind.Wind, 0); // no weather: about 5 a minute, enough for either but not both
            Entity smelter = CreateSmelter();
            Entity cooler = CreateCooler(1);
            Entity battery = CreateBattery(0);
            Wire(turbine, smelter);
            Wire(turbine, cooler);

            Simulate(2f);
            Assert.IsTrue(entityManager.GetComponentData<PowerConsumer>(cooler).isPowered);
            Assert.IsFalse(entityManager.GetComponentData<PowerConsumer>(smelter).isPowered);

            SetAmount(battery, ResourceType.Electricity, 50);
            Wire(battery, smelter);
            Simulate(10f); // before its pile is full and it stops asking
            Assert.IsTrue(entityManager.GetComponentData<PowerConsumer>(cooler).isPowered);
            Assert.IsTrue(entityManager.GetComponentData<PowerConsumer>(smelter).isPowered);
            Assert.Less(AmountIn(battery, ResourceType.Electricity), 50);
        }

        [Test]
        public void TheCaravan_FillsFirst_NeverFeedsTheCamp_AndDropsItsWiresWhenItDrivesOff()
        {
            Entity wheel = CreateGenerator(GeneratorKind.Water, 0);
            Entity caravan = CreateBattery(BatteryCapacity - 4);
            entityManager.SetComponentData(caravan, new PowerStorage { onlyTakes = true });
            entityManager.AddComponent<CaravanParked>(caravan);
            Entity battery = CreateBattery(0);
            Wire(wheel, battery);
            Wire(battery, caravan);

            Simulate(60f);
            Assert.AreEqual(BatteryCapacity, AmountIn(caravan, ResourceType.Electricity));
            Assert.AreEqual(4f, AmountIn(battery, ResourceType.Electricity), 1f);

            entityManager.DestroyEntity(wheel);
            SetAmount(battery, ResourceType.Electricity, 0);
            Entity cooler = CreateCooler(1);
            Wire(cooler, caravan);
            Simulate(5f);
            Assert.IsFalse(entityManager.GetComponentData<PowerConsumer>(cooler).isPowered);
            Assert.AreEqual(BatteryCapacity, AmountIn(caravan, ResourceType.Electricity));

            entityManager.SetComponentEnabled<CaravanParked>(caravan, false);
            Simulate(1f);
            Assert.AreEqual(0, entityManager.CreateEntityQuery(typeof(PowerWire)).CalculateEntityCount(), "One end gone, the other driven off");
        }

        [Test]
        public void ACooler_KeepsBodiesWithPower_AndLosesThemOneByOneWithout()
        {
            Entity wheel = CreateGenerator(GeneratorKind.Water, 0);
            Entity cooler = CreateCooler(3);
            Entity wire = Wire(wheel, cooler);

            Simulate(400f);
            Assert.AreEqual(3, AmountIn(cooler, ResourceType.Corpse));

            entityManager.DestroyEntity(wire);
            Simulate(ConstGameData.Power.COOLER_STAYS_COLD_SECONDS);
            Assert.AreEqual(3, AmountIn(cooler, ResourceType.Corpse));
            Simulate(ConstGameData.Power.COOLER_SECONDS_PER_SPOILED_BODY + 2f);
            Assert.AreEqual(2, AmountIn(cooler, ResourceType.Corpse));
            Simulate(ConstGameData.Power.COOLER_SECONDS_PER_SPOILED_BODY);
            Assert.AreEqual(1, AmountIn(cooler, ResourceType.Corpse));
        }

        [Test]
        public void ASmelter_IsFasterWithPower_AndDrawsNothingWhenIdle()
        {
            Entity wheel = CreateGenerator(GeneratorKind.Water, 0);
            Entity wiredSmelter = CreateSmelter();
            Entity looseSmelter = CreateSmelter();
            Wire(wheel, wiredSmelter);

            Simulate(ConstGameData.Gathering.SMELTER_CYCLE_SECONDS * 4f + 2f);
            Assert.AreEqual(4, entityManager.GetComponentData<ResourceNode>(looseSmelter).remaining);
            Assert.AreEqual(8, entityManager.GetComponentData<ResourceNode>(wiredSmelter).remaining);

            entityManager.SetComponentData(wiredSmelter, new Smelter());
            Simulate(1f);
            Assert.AreEqual(0f, entityManager.GetComponentData<PowerNode>(wheel).gridWantsPerMinute);
        }

        private Entity CreateNode()
        {
            return entityManager.CreateEntity(typeof(PowerNode), typeof(LocalTransform));
        }

        private Entity CreateGenerator(GeneratorKind kind, int wood)
        {
            Entity generator = CreateNode();
            entityManager.AddComponentData(generator, new PowerGenerator { kind = kind });
            if (kind == GeneratorKind.Wood) entityManager.AddComponentData(generator, new GeneratorFuel { woodInHopper = wood });
            return generator;
        }

        private Entity CreateBattery(int charge)
        {
            Entity battery = CreateNode();
            entityManager.AddComponentData(battery, new PowerStorage());
            AddLedger(battery, ResourceType.Electricity, charge, BatteryCapacity);
            return battery;
        }

        private Entity CreateCooler(int bodies)
        {
            Entity cooler = CreateNode();
            entityManager.AddComponentData(cooler, new BodyCooler());
            entityManager.AddComponentData(cooler, new PowerConsumer { use = PowerUse.BodyCooler });
            AddLedger(cooler, ResourceType.Corpse, bodies, 12);
            return cooler;
        }

        private Entity CreateSmelter()
        {
            Entity smelter = CreateNode();
            entityManager.AddComponentData(smelter, new Smelter { oreInHopper = 50, woodInHopper = 50 });
            entityManager.AddComponentData(smelter, new ResourceNode { resourceType = ResourceType.ScrapMetal });
            entityManager.AddComponentData(smelter, new PowerConsumer { use = PowerUse.Smelter });
            return smelter;
        }

        private void AddLedger(Entity entity, ResourceType resourceType, int amount, int capacity)
        {
            entityManager.AddBuffer<ResourceChangeRequest>(entity);
            entityManager.AddComponent<ResourceShortfall>(entity);
            entityManager.AddBuffer<StorageCapacity>(entity).Add(new StorageCapacity { resourceType = resourceType, cap = capacity });
            entityManager.AddBuffer<ResourceStack>(entity).Add(new ResourceStack { resourceType = resourceType, amount = amount });
        }

        private Entity Wire(Entity firstNode, Entity secondNode)
        {
            Entity wire = entityManager.CreateEntity();
            entityManager.AddComponentData(wire, new PowerWire { firstNode = firstNode, secondNode = secondNode });
            return wire;
        }

        private void Simulate(float seconds)
        {
            int stepCount = (int)math.round(seconds / StepSeconds);
            for (int stepIndex = 0; stepIndex < stepCount; stepIndex++)
            {
                elapsedSeconds += StepSeconds;
                testWorld.SetTime(new TimeData(elapsedSeconds, StepSeconds));
                testWorld.GetOrCreateSystem<PowerSourceSystem>().Update(testWorld.Unmanaged);
                testWorld.GetOrCreateSystem<SmelterSystem>().Update(testWorld.Unmanaged);
                testWorld.GetOrCreateSystemManaged<EndSimulationEntityCommandBufferSystem>();
                testWorld.GetOrCreateSystem<PowerGridSystem>().Update(testWorld.Unmanaged);
                testWorld.GetOrCreateSystem<BodyCoolerSystem>().Update(testWorld.Unmanaged);
                testWorld.GetOrCreateSystem<ResourceChangeSystem>().Update(testWorld.Unmanaged);
                testWorld.GetOrCreateSystemManaged<EndSimulationEntityCommandBufferSystem>().Update();
                entityManager.CompleteAllTrackedJobs();
            }
        }

        private int AmountIn(Entity ledger, ResourceType resourceType)
        {
            DynamicBuffer<ResourceStack> stack = entityManager.GetBuffer<ResourceStack>(ledger, true);
            return ResourceLedger.GetHeldHere(in stack, resourceType);
        }

        private void SetAmount(Entity ledger, ResourceType resourceType, int amount)
        {
            DynamicBuffer<ResourceStack> stack = entityManager.GetBuffer<ResourceStack>(ledger);
            stack[0] = new ResourceStack { resourceType = resourceType, amount = amount };
        }

        private int WoodIn(Entity generator) => entityManager.GetComponentData<GeneratorFuel>(generator).woodInHopper;
    }
}
