using DotsAnimationToolkit;
using NUnit.Framework;
using Unity.Core;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Physics;
using Unity.Transforms;

namespace StitchPunk.Tests.PlayMode
{
    public sealed class WildlifeBehaviourSystemTests
    {
        private const float TICK_SECONDS = 0.05f;

        private World testWorld;
        private EntityManager entityManager;
        private PhysicsWorld physicsWorld;
        private Entity player;
        private Entity clock;
        private double elapsedSeconds;

        [SetUp]
        public void SetUp()
        {
            testWorld = new World("WildlifeBehaviourSystemTests");
            entityManager = testWorld.EntityManager;
            elapsedSeconds = 0.0;

            // No ground in it: GroundProbe then leaves every animal at the height it has.
            physicsWorld = new PhysicsWorld(0, 0, 0);
            Entity physicsEntity = entityManager.CreateEntity(typeof(PhysicsWorldSingleton));
            entityManager.SetComponentData(physicsEntity, new PhysicsWorldSingleton { PhysicsWorld = physicsWorld });

            clock = entityManager.CreateEntity(typeof(WorldClock));
            SetTimeOfDay(0.5f);
            player = entityManager.CreateEntity(typeof(Player), typeof(LocalTransform));
            MovePlayer(new float3(500f, 0f, 0f));
        }

        [TearDown]
        public void TearDown()
        {
            entityManager.CompleteAllTrackedJobs();
            if (testWorld != null && testWorld.IsCreated) testWorld.Dispose();
            testWorld = null;
            physicsWorld.Dispose();
        }

        private void SetTimeOfDay(float timeOfDay01)
        {
            entityManager.SetComponentData(clock, new WorldClock { timeOfDay01 = timeOfDay01 });
        }

        private void MovePlayer(float3 position)
        {
            entityManager.SetComponentData(player, LocalTransform.FromPosition(position));
        }

        private Entity CreateAnimal(AnimalKind kind, float3 position, int health, int groupId)
        {
            Entity animal = entityManager.CreateEntity(typeof(Animal), typeof(LocalTransform), typeof(Health), typeof(Dead));
            entityManager.SetComponentEnabled<Dead>(animal, false);
            entityManager.SetComponentData(animal, LocalTransform.FromPosition(position));
            entityManager.SetComponentData(animal, new Health { healthAmount = health, healthAmountMax = health });
            entityManager.SetComponentData(animal, new Animal
            {
                kind = kind,
                groupId = groupId,
                home = position,
                goal = position,
                heading = new float3(1f, 0f, 0f),
                activitySecondsLeft = 100f,
                lastSeenHealth = health,
                random = new Unity.Mathematics.Random(7u),
            });
            return animal;
        }

        private void Tick(float seconds)
        {
            int tickCount = (int)math.round(seconds / TICK_SECONDS);
            for (int tickIndex = 0; tickIndex < tickCount; tickIndex++)
            {
                elapsedSeconds += TICK_SECONDS;
                testWorld.SetTime(new TimeData(elapsedSeconds, TICK_SECONDS));
                testWorld.GetOrCreateSystem<WildlifeBehaviourSystem>().Update(testWorld.Unmanaged);
                entityManager.CompleteAllTrackedJobs();
            }
        }

        private Animal AnimalOf(Entity animal)
        {
            return entityManager.GetComponentData<Animal>(animal);
        }

        private float DistanceToPlayer(Entity animal)
        {
            return math.distance(entityManager.GetComponentData<LocalTransform>(animal).Position,
                entityManager.GetComponentData<LocalTransform>(player).Position);
        }

        [Test]
        public void ARabbitKeepsRunningWhileItIsFollowed()
        {
            Entity rabbit = CreateAnimal(AnimalKind.Rabbit, float3.zero, 10, 1);
            for (int chaseIndex = 0; chaseIndex < 8; chaseIndex++)
            {
                float3 rabbitPosition = entityManager.GetComponentData<LocalTransform>(rabbit).Position;
                MovePlayer(rabbitPosition - new float3(3f, 0f, 0f));
                Tick(1f);
                Assert.Greater(DistanceToPlayer(rabbit), 5f, "chase " + chaseIndex);
            }
        }

        [Test]
        public void AFrightenedBirdFliesAndLandsAgain()
        {
            Entity bird = CreateAnimal(AnimalKind.Bird, float3.zero, 10, 1);
            MovePlayer(new float3(3f, 0f, 0f));
            Tick(1.5f);
            Assert.AreEqual(AnimalActivity.Flying, AnimalOf(bird).activity);
            Assert.Greater(AnimalOf(bird).height, 2f);

            MovePlayer(new float3(500f, 0f, 0f));
            bool hasLanded = false;
            for (int secondIndex = 0; secondIndex < 25 && !hasLanded; secondIndex++)
            {
                Tick(1f);
                hasLanded = AnimalOf(bird).activity != AnimalActivity.Flying;
            }
            Assert.IsTrue(hasLanded);
            Assert.AreEqual(0f, AnimalOf(bird).height);
        }

        [Test]
        public void OneFrightenedDeerTakesTheHerdWithIt()
        {
            CreateAnimal(AnimalKind.Deer, float3.zero, 60, 1);
            Entity farDeer = CreateAnimal(AnimalKind.Deer, new float3(8f, 0f, 0f), 60, 1);
            Entity stranger = CreateAnimal(AnimalKind.Deer, new float3(8f, 0f, 2f), 60, 2);
            MovePlayer(new float3(-10f, 0f, 0f));
            Tick(0.8f);
            Assert.AreEqual(AnimalActivity.Fleeing, AnimalOf(farDeer).activity);
            Assert.AreNotEqual(AnimalActivity.Fleeing, AnimalOf(stranger).activity);
        }

        [Test]
        public void ABearWarnsBeforeItCharges()
        {
            Entity bear = CreateAnimal(AnimalKind.Bear, float3.zero, 300, 1);
            MovePlayer(new float3(6f, 0f, 0f));
            Tick(1f);
            Assert.AreEqual(AnimalActivity.Watching, AnimalOf(bear).activity);
            Assert.Greater(DistanceToPlayer(bear), 5.5f);
            Tick(1.2f);
            Assert.AreEqual(AnimalActivity.Charging, AnimalOf(bear).activity);
        }

        [Test]
        public void ABearLeavesZombiesAloneUntilItIsHurt()
        {
            Entity bear = CreateAnimal(AnimalKind.Bear, float3.zero, 200, 1);
            Entity minion = entityManager.CreateEntity(typeof(UnitData), typeof(Minion), typeof(LocalTransform));
            entityManager.SetComponentData(minion, LocalTransform.FromPosition(new float3(4f, 0f, 0f)));
            Tick(4f);
            Assert.AreEqual(Entity.Null, AnimalOf(bear).quarry);

            entityManager.SetComponentData(bear, new Health { healthAmount = 190, healthAmountMax = 200 });
            Tick(0.2f);
            Assert.AreEqual(minion, AnimalOf(bear).quarry);
        }

        [Test]
        public void ABearLosesInterestInAFallenPlayer()
        {
            Entity bear = CreateAnimal(AnimalKind.Bear, float3.zero, 200, 1);
            StartCharging(bear);
            MovePlayer(new float3(4f, 0f, 0f));
            entityManager.AddComponentData(player, new Health { healthAmount = 0, healthAmountMax = 6 });
            Tick(1f);
            Assert.AreEqual(AnimalActivity.Resting, AnimalOf(bear).activity);
            Assert.AreEqual(Entity.Null, AnimalOf(bear).quarry);
        }

        [Test]
        public void SteppingBackDuringTheTellMakesABiteMiss()
        {
            Entity bear = CreateAnimal(AnimalKind.Bear, float3.zero, 300, 1);
            StartCharging(bear);
            MovePlayer(new float3(1.5f, 0f, 0f));
            Tick(0.2f);
            Assert.AreEqual(AnimalActivity.WindingUp, AnimalOf(bear).activity);
            MovePlayer(new float3(6f, 0f, 0f));
            Tick(0.6f);
            Assert.AreEqual(AnimalActivity.Recovering, AnimalOf(bear).activity);
            Assert.AreEqual(Entity.Null, AnimalOf(bear).biteTarget);
        }

        [Test]
        public void StandingStillGetsBitten()
        {
            Entity bear = CreateAnimal(AnimalKind.Bear, float3.zero, 300, 1);
            StartCharging(bear);
            MovePlayer(new float3(1.5f, 0f, 0f));
            Tick(0.8f);
            Assert.AreEqual(player, AnimalOf(bear).biteTarget);
        }

        // The camera looks along +z, so the wolf starts hidden behind the player.
        [TestCase(0f)]
        [TestCase(-0.3f)]
        public void AWolfBehindThePlayerComesRoundIntoSightBeforeItBites(float sidewaysMetres)
        {
            SetTimeOfDay(0.95f);
            Entity toolkitCamera = entityManager.CreateEntity(typeof(AnimationToolkitCameraData));
            entityManager.SetComponentData(toolkitCamera, new AnimationToolkitCameraData { forward = new float3(0f, -0.5f, 1f) });
            MovePlayer(float3.zero);
            Entity wolf = CreateAnimal(AnimalKind.Wolf, new float3(sidewaysMetres, 0f, 4f), 80, 1);
            StartCharging(wolf);
            Animal charging = AnimalOf(wolf);
            charging.activitySecondsLeft = ConstGameData.Wildlife.CHASE_SECONDS;
            charging.heading = new float3(0f, 0f, -1f);
            entityManager.SetComponentData(wolf, charging);

            for (int tickIndex = 0; tickIndex < 60 && AnimalOf(wolf).activity == AnimalActivity.Charging; tickIndex++) Tick(TICK_SECONDS);

            Assert.AreEqual(AnimalActivity.WindingUp, AnimalOf(wolf).activity);
            float3 bitePosition = entityManager.GetComponentData<LocalTransform>(wolf).Position;
            Assert.Greater(math.abs(bitePosition.x), bitePosition.z * 0.5f);
            if (sidewaysMetres < 0f) Assert.Less(bitePosition.x, 0f);
            Tick(ConstGameData.Wildlife.BITE_WIND_UP_SECONDS + TICK_SECONDS * 2f);
            Assert.AreEqual(player, AnimalOf(wolf).biteTarget);
        }

        private void StartCharging(Entity predator)
        {
            Animal animal = AnimalOf(predator);
            animal.activity = AnimalActivity.Charging;
            animal.quarry = player;
            entityManager.SetComponentData(predator, animal);
        }

        [Test]
        public void WolvesLeaveThePlayerAloneByDayAndStalkAtNight()
        {
            Entity wolf = CreateAnimal(AnimalKind.Wolf, float3.zero, 80, 1);
            MovePlayer(new float3(14f, 0f, 0f));
            Tick(2f);
            Assert.AreNotEqual(AnimalActivity.Stalking, AnimalOf(wolf).activity);
            Assert.AreEqual(Entity.Null, AnimalOf(wolf).quarry);

            SetTimeOfDay(0.95f);
            Tick(0.5f);
            Assert.AreEqual(AnimalActivity.Stalking, AnimalOf(wolf).activity);
            Assert.AreEqual(player, AnimalOf(wolf).quarry);
        }

        [Test]
        public void OnlyOneWolfOfAPackChargesAtATime()
        {
            SetTimeOfDay(0.95f);
            Entity[] pack = new Entity[4];
            for (int wolfIndex = 0; wolfIndex < pack.Length; wolfIndex++)
            {
                pack[wolfIndex] = CreateAnimal(AnimalKind.Wolf, new float3(wolfIndex, 0f, wolfIndex), 80, 1);
                Animal wolf = AnimalOf(pack[wolfIndex]);
                wolf.random = new Unity.Mathematics.Random((uint)(1000 + wolfIndex * 7919));
                entityManager.SetComponentData(pack[wolfIndex], wolf);
            }
            MovePlayer(new float3(12f, 0f, 0f));

            int mostAttackersAtOnce = 0;
            for (int tickIndex = 0; tickIndex < 300; tickIndex++)
            {
                Tick(TICK_SECONDS);
                int attackerCount = 0;
                for (int wolfIndex = 0; wolfIndex < pack.Length; wolfIndex++)
                {
                    AnimalActivity activity = AnimalOf(pack[wolfIndex]).activity;
                    if (activity == AnimalActivity.Charging || activity == AnimalActivity.WindingUp
                        || activity == AnimalActivity.Recovering) attackerCount++;
                }
                mostAttackersAtOnce = math.max(mostAttackersAtOnce, attackerCount);
            }
            Assert.AreEqual(1, mostAttackersAtOnce);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void OnlyThePlayersOwnCompanyKeepsWolvesOffAtNight(bool companyIsThePlayersOwn)
        {
            SetTimeOfDay(0.95f);
            Entity wolf = CreateAnimal(AnimalKind.Wolf, float3.zero, 80, 1);
            MovePlayer(new float3(14f, 0f, 0f));
            for (int minionIndex = 0; minionIndex < ConstGameData.Wildlife.COMPANY_THAT_SCARES_WOLVES; minionIndex++)
            {
                Entity minion = entityManager.CreateEntity(typeof(UnitData), typeof(Minion), typeof(LocalTransform));
                entityManager.SetComponentData(minion, LocalTransform.FromPosition(new float3(16f, 0f, minionIndex)));
                entityManager.SetComponentEnabled<Minion>(minion, companyIsThePlayersOwn);
            }
            Tick(1f);
            Assert.AreEqual(!companyIsThePlayersOwn, AnimalOf(wolf).activity == AnimalActivity.Stalking);
        }

        [Test]
        public void AWolfRestsByThePreyItKilled()
        {
            Entity wolf = CreateAnimal(AnimalKind.Wolf, float3.zero, 80, 1);
            Entity rabbit = CreateAnimal(AnimalKind.Rabbit, new float3(1f, 0f, 0f), 10, 2);
            Animal hunting = AnimalOf(wolf);
            hunting.activity = AnimalActivity.Charging;
            hunting.quarry = rabbit;
            entityManager.SetComponentData(wolf, hunting);
            entityManager.SetComponentEnabled<Dead>(rabbit, true);

            Tick(0.5f);
            Assert.AreEqual(AnimalActivity.Resting, AnimalOf(wolf).activity);
            Assert.AreEqual(AnimalActivity.Dead, AnimalOf(rabbit).activity);
        }

        [Test]
        public void AFrightenedSquirrelGoesUpItsTree()
        {
            Entity tree = entityManager.CreateEntity(typeof(TreeFelling), typeof(LocalTransform));
            Entity squirrel = CreateAnimal(AnimalKind.Squirrel, new float3(4f, 0f, 0f), 10, 1);
            Animal animal = AnimalOf(squirrel);
            animal.home = float3.zero;
            animal.homeTree = tree;
            entityManager.SetComponentData(squirrel, animal);

            MovePlayer(new float3(8f, 0f, 0f));
            Tick(2.5f);
            Assert.AreEqual(AnimalActivity.UpATree, AnimalOf(squirrel).activity);
            Assert.Greater(AnimalOf(squirrel).height, 2f);

            // Felling the tree brings it down.
            entityManager.SetComponentData(tree, new TreeFelling { phase = TreeFellingPhase.Felled });
            Tick(1.5f);
            Assert.AreEqual(0f, AnimalOf(squirrel).height);
        }
    }
}
