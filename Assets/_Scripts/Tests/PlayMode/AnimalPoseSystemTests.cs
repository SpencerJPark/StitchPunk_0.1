using DotsAnimationToolkit;
using NUnit.Framework;
using Unity.Core;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace StitchPunk.Tests.PlayMode
{
    // Which drawn frame an animal shows while it stands, runs, flies and lies dead.
    public sealed class AnimalPoseSystemTests
    {
        private const int STAND = 10;
        private const int STEP_A = 11;
        private const int STEP_B = 12;
        private const int WINGS_UP = 13;
        private const int WINGS_DOWN = 14;
        private const int GRAZE = 15;

        private World testWorld;
        private EntityManager entityManager;

        [SetUp]
        public void SetUp()
        {
            testWorld = new World("AnimalPoseSystemTests");
            entityManager = testWorld.EntityManager;
            Entity cameraEntity = entityManager.CreateEntity(typeof(AnimationToolkitCameraData));
            entityManager.SetComponentData(cameraEntity, new AnimationToolkitCameraData { forward = new float3(0f, 0f, 1f) });
        }

        [TearDown]
        public void TearDown()
        {
            entityManager.CompleteAllTrackedJobs();
            testWorld.Dispose();
        }

        private Entity PoseCardOf(Animal animal, int grazeShapeIndex = STAND)
        {
            animal.heading = new float3(1f, 0f, 0f);
            Entity animalEntity = entityManager.CreateEntity(typeof(Animal));
            entityManager.SetComponentData(animalEntity, animal);
            Entity cardEntity = entityManager.CreateEntity(typeof(AnimalCard), typeof(ShapeIndexProperty), typeof(PostTransformMatrix), typeof(Parent));
            entityManager.SetComponentData(cardEntity, new AnimalCard
            {
                heightMetres = 2f, standingHeightMetres = 1f, facing = 1f,
                standShapeIndex = STAND, stepAShapeIndex = STEP_A, stepBShapeIndex = STEP_B,
                wingsUpShapeIndex = WINGS_UP, wingsDownShapeIndex = WINGS_DOWN, grazeShapeIndex = grazeShapeIndex,
            });
            entityManager.SetComponentData(cardEntity, new Parent { Value = animalEntity });

            testWorld.GetOrCreateSystem<AnimalPoseSystem>().Update(testWorld.Unmanaged);
            entityManager.CompleteAllTrackedJobs();
            return cardEntity;
        }

        private int ShapeShownBy(Entity cardEntity)
        {
            return (int)entityManager.GetComponentData<ShapeIndexProperty>(cardEntity).Value;
        }

        [Test]
        public void RunningWolf_IsStretchedInTheAirAndGatheredOnTheGround()
        {
            AnimalTraits wolfTraits = ConstGameData.Wildlife.TraitsOf(AnimalKind.Wolf);
            Animal runningWolf = new Animal { kind = AnimalKind.Wolf, speedNow = wolfTraits.runSpeed, distanceMoved = wolfTraits.strideMetres * 4.5f };
            Assert.AreEqual(STEP_A, ShapeShownBy(PoseCardOf(runningWolf)));

            runningWolf.distanceMoved = wolfTraits.strideMetres * 4f;
            Assert.AreEqual(STEP_B, ShapeShownBy(PoseCardOf(runningWolf)));
        }

        [Test]
        public void Bird_ShowsWingsOnlyInTheAir()
        {
            int flyingShape = ShapeShownBy(PoseCardOf(new Animal { kind = AnimalKind.Bird, activity = AnimalActivity.Flying, height = 3f }));
            Assert.That(flyingShape == WINGS_UP || flyingShape == WINGS_DOWN);
            Assert.AreEqual(STAND, ShapeShownBy(PoseCardOf(new Animal { kind = AnimalKind.Bird, activity = AnimalActivity.Resting })));
        }

        // Tipping the whole card to graze pushes the front hooves into the ground.
        [Test]
        public void GrazingDeer_LowersItsHeadWithoutTippingOver()
        {
            Entity cardEntity = PoseCardOf(new Animal { kind = AnimalKind.Deer, activity = AnimalActivity.Resting }, GRAZE);
            bool hasGrazed = false;
            for (int tick = 0; tick < 50; tick++)
            {
                testWorld.SetTime(new TimeData(tick * 0.1, 0.1f));
                testWorld.GetExistingSystem<AnimalPoseSystem>().Update(testWorld.Unmanaged);
                entityManager.CompleteAllTrackedJobs();
                hasGrazed |= ShapeShownBy(cardEntity) == GRAZE;
                float3 frontHoof = math.transform(entityManager.GetComponentData<PostTransformMatrix>(cardEntity).Value, new float3(0.25f, 0f, 0f));
                Assert.AreEqual(0f, frontHoof.y, 0.001f);
            }

            Assert.IsTrue(hasGrazed);
        }

        [Test]
        public void RestingBear_KeepsItsFrontPawsOutOfTheGround()
        {
            Entity cardEntity = PoseCardOf(new Animal { kind = AnimalKind.Bear, activity = AnimalActivity.Resting });
            for (int tick = 0; tick < 50; tick++)
            {
                testWorld.SetTime(new TimeData(tick * 0.1, 0.1f));
                testWorld.GetExistingSystem<AnimalPoseSystem>().Update(testWorld.Unmanaged);
                entityManager.CompleteAllTrackedJobs();
                float3 frontPaw = math.transform(entityManager.GetComponentData<PostTransformMatrix>(cardEntity).Value, new float3(0.34f, 0f, 0f));
                Assert.GreaterOrEqual(frontPaw.y, -0.001f);
            }
        }

        // A bird fills only the lower half of its drawing cell, so turning the whole cell over would leave it hanging in the air.
        [Test]
        public void DeadAnimal_LiesOnTheGroundWithItsFeetUp()
        {
            Entity cardEntity = PoseCardOf(new Animal { kind = AnimalKind.Bird, activity = AnimalActivity.Dead });
            float4x4 drawnAs = entityManager.GetComponentData<PostTransformMatrix>(cardEntity).Value;
            float3 feet = math.transform(drawnAs, float3.zero);
            float3 topOfTheHead = math.transform(drawnAs, new float3(0f, 0.5f, 0f));
            Assert.AreEqual(1f, feet.y, 0.001f);
            Assert.AreEqual(0f, topOfTheHead.y, 0.001f);
        }
    }
}
