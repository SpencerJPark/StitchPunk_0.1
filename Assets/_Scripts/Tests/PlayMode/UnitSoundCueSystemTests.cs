using DotsAnimationToolkit;
using DotsMovementToolkit;
using NUnit.Framework;
using Unity.Collections;
using Unity.Core;
using Unity.Entities;

namespace StitchPunk.Tests.PlayMode
{
    // Who steps on the timed beat. The player has no CameraVisible, which once left them without footsteps.
    public sealed class UnitSoundCueSystemTests
    {
        private World testWorld;
        private EntityManager entityManager;

        [SetUp]
        public void SetUp()
        {
            testWorld = new World("UnitSoundCueSystemTests");
            entityManager = testWorld.EntityManager;
        }

        [TearDown]
        public void TearDown()
        {
            testWorld.Dispose();
        }

        [Test]
        public void ThePlayerAndUnitsOnScreenWithNoAnimation_StepOnTheBeat_OthersDoNot()
        {
            Entity player = CreateWalker(typeof(Player));
            Entity unitOnScreen = CreateWalker(typeof(CameraVisible));
            Entity unitOffScreen = CreateWalker(typeof(CameraVisible));
            entityManager.SetComponentEnabled<CameraVisible>(unitOffScreen, false);
            Entity animalOnScreen = CreateWalker(typeof(CameraVisible), typeof(Animal));
            Entity animatedUnitOnScreen = CreateWalker(typeof(CameraVisible), typeof(PlaybackLayer));

            // Two seconds in one frame: every walker is due a step.
            testWorld.SetTime(new TimeData(10.0, 2f));
            EndSimulationEntityCommandBufferSystem endSimulation = testWorld.GetOrCreateSystemManaged<EndSimulationEntityCommandBufferSystem>();
            testWorld.GetOrCreateSystem<UnitSoundCueSystem>().Update(testWorld.Unmanaged);
            endSimulation.Update();

            using EntityQuery soundQuery = entityManager.CreateEntityQuery(typeof(PlaySound));
            using NativeArray<PlaySound> sounds = soundQuery.ToComponentDataArray<PlaySound>(Allocator.Temp);
            NativeHashSet<Entity> heardWalking = new NativeHashSet<Entity>(4, Allocator.Temp);
            foreach (PlaySound sound in sounds)
            {
                Assert.AreEqual(SoundType.Footstep, sound.type);
                heardWalking.Add(sound.source);
            }

            Assert.IsTrue(heardWalking.Contains(player), "player");
            Assert.IsTrue(heardWalking.Contains(unitOnScreen), "unit on screen");
            Assert.IsFalse(heardWalking.Contains(unitOffScreen), "unit off screen");
            Assert.IsFalse(heardWalking.Contains(animalOnScreen), "animal");
            Assert.IsFalse(heardWalking.Contains(animatedUnitOnScreen), "animated unit: its walk clip plays its steps, so these would double them");
            heardWalking.Dispose();
        }

        private Entity CreateWalker(params ComponentType[] extraComponents)
        {
            Entity walker = entityManager.CreateEntity(typeof(Unit), typeof(Movement), typeof(Dead));
            foreach (ComponentType extraComponent in extraComponents)
                entityManager.AddComponent(walker, extraComponent);
            entityManager.SetComponentEnabled<Dead>(walker, false);
            entityManager.SetComponentData(walker, new Movement { moveSpeed = 3f, isMoving = true });
            return walker;
        }
    }
}
