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
        private const int FRONT_STAND = 20;
        private const int AWAY_STAND = 30;
        private const int BACK_STAND = 40;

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

        // A view's drawings are numbered from its stand.
        private static AnimalFrameShapes ShapesFrom(int stand, int graze)
        {
            return new AnimalFrameShapes { stand = stand, stepA = stand + 1, stepB = stand + 2, wingsUp = stand + 3, wingsDown = stand + 4, graze = graze };
        }

        private Entity PoseCardOf(Animal animal, int grazeShapeIndex = STAND)
        {
            if (math.all(animal.heading == float3.zero)) animal.heading = new float3(1f, 0f, 0f);
            Entity animalEntity = entityManager.CreateEntity(typeof(Animal));
            entityManager.SetComponentData(animalEntity, animal);
            Entity cardEntity = entityManager.CreateEntity(typeof(AnimalCard), typeof(ShapeIndexProperty), typeof(PostTransformMatrix), typeof(Parent));
            entityManager.SetComponentData(cardEntity, new AnimalCard
            {
                heightMetres = 2f, standingHeightMetres = 1f, facing = 1f,
                sideShapes = ShapesFrom(STAND, grazeShapeIndex), frontShapes = ShapesFrom(FRONT_STAND, FRONT_STAND),
                awayShapes = ShapesFrom(AWAY_STAND, AWAY_STAND), backShapes = ShapesFrom(BACK_STAND, BACK_STAND),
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

        // The camera looks along +Z. Both sides share a drawing, mirrored for the one going left.
        [TestCase(0f, -1f, FRONT_STAND, 1f)]
        [TestCase(1f, 0f, STAND, 1f)]
        [TestCase(-1f, 0f, STAND, -1f)]
        [TestCase(0.7f, -0.7f, STAND, 1f)]
        [TestCase(0.7f, 0.7f, AWAY_STAND, 1f)]
        [TestCase(-0.7f, 0.7f, AWAY_STAND, -1f)]
        [TestCase(0f, 1f, BACK_STAND, 1f)]
        public void Animal_ShowsTheSideTheCameraSees(float headingX, float headingZ, int expectedShape, float expectedFacing)
        {
            Entity cardEntity = PoseCardOf(new Animal { kind = AnimalKind.Wolf, activity = AnimalActivity.Watching, heading = new float3(headingX, 0f, headingZ) });
            for (int tick = 1; tick < 30; tick++)
            {
                testWorld.SetTime(new TimeData(tick * 0.1, 0.1f));
                testWorld.GetExistingSystem<AnimalPoseSystem>().Update(testWorld.Unmanaged);
            }

            entityManager.CompleteAllTrackedJobs();
            Assert.AreEqual(expectedShape, ShapeShownBy(cardEntity));
            Assert.AreEqual(expectedFacing, entityManager.GetComponentData<AnimalCard>(cardEntity).facing, 0.001f);
        }

        // Turned upside down, a head-on drawing would stand on its ears.
        [Test]
        public void DeadAnimal_IsShownFromTheSideWhicheverWayItFaced()
        {
            Assert.AreEqual(STAND, ShapeShownBy(PoseCardOf(new Animal { kind = AnimalKind.Deer, activity = AnimalActivity.Dead, heading = new float3(0f, 0f, -1f) })));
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
