using DotsAnimationToolkit;
using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;

namespace StitchPunk.Tests.PlayMode
{
    // Sounds authored on clips. Every finished clip raises key 1, which the mapping also holds for cutscenes: on a unit it must stay silent.
    public sealed class AnimEventSoundSystemTests
    {
        private World testWorld;
        private EntityManager entityManager;
        private BlobAssetReference<AnimSoundEventMappingBlob> mapping;

        [SetUp]
        public void SetUp()
        {
            testWorld = new World("AnimEventSoundSystemTests");
            entityManager = testWorld.EntityManager;

            using BlobBuilder builder = new BlobBuilder(Allocator.Temp);
            ref AnimSoundEventMappingBlob root = ref builder.ConstructRoot<AnimSoundEventMappingBlob>();
            BlobBuilderArray<AnimSoundEventEntryBlob> entries = builder.Allocate(ref root.entries, 2);
            entries[0] = new AnimSoundEventEntryBlob { eventKey = (uint)ReservedEventKeys.ClipFinished, sound = SoundType.AttackSwing };
            entries[1] = new AnimSoundEventEntryBlob { eventKey = AnimEvents.Sound, soundFromIntParam = true };
            mapping = builder.CreateBlobAssetReference<AnimSoundEventMappingBlob>(Allocator.Persistent);
            entityManager.CreateSingleton(new AnimSoundEventLibrary { blob = mapping });
        }

        [TearDown]
        public void TearDown()
        {
            mapping.Dispose();
            testWorld.Dispose();
        }

        [Test]
        public void AFootPlant_IsHeardFromLivingUnitsOnScreen_AndAFinishedClipIsSilent()
        {
            Entity human = CreateActor(AnimEvents.Sound, isOnScreen: true, isDead: false);
            Entity zombie = CreateActor(AnimEvents.Sound, isOnScreen: true, isDead: false);
            entityManager.AddComponent<Undead>(zombie);
            CreateActor(AnimEvents.Sound, isOnScreen: false, isDead: false);
            CreateActor(AnimEvents.Sound, isOnScreen: true, isDead: true);
            CreateActor((uint)ReservedEventKeys.ClipFinished, isOnScreen: true, isDead: false);

            EndSimulationEntityCommandBufferSystem endSimulation = testWorld.GetOrCreateSystemManaged<EndSimulationEntityCommandBufferSystem>();
            testWorld.GetOrCreateSystem<AnimEventSoundSystem>().Update(testWorld.Unmanaged);
            endSimulation.Update();

            using EntityQuery soundQuery = entityManager.CreateEntityQuery(typeof(PlaySound));
            using NativeArray<PlaySound> sounds = soundQuery.ToComponentDataArray<PlaySound>(Allocator.Temp);
            Assert.AreEqual(2, sounds.Length);
            foreach (PlaySound sound in sounds)
            {
                Assert.AreEqual(SoundType.Footstep, sound.type);
                Assert.IsTrue(sound.source == human || sound.source == zombie);
                Assert.AreEqual(sound.source == zombie ? ConstGameData.Sound.UNDEAD_FOOTSTEP_PITCH : 1f, sound.pitchMul);
            }
        }

        private Entity CreateActor(uint eventKey, bool isOnScreen, bool isDead)
        {
            Entity actor = entityManager.CreateEntity(typeof(AnimEventOutput), typeof(AnimEventsPending), typeof(CameraVisible), typeof(Dead));
            entityManager.SetComponentEnabled<CameraVisible>(actor, isOnScreen);
            entityManager.SetComponentEnabled<Dead>(actor, isDead);
            entityManager.GetBuffer<AnimEventOutput>(actor).Add(new AnimEventOutput { eventKey = eventKey, intParam = (int)SoundType.Footstep });
            return actor;
        }
    }
}
