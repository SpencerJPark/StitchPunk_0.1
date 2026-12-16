using NUnit.Framework;
using Unity.Collections;
using Unity.Core;
using Unity.Entities;
using Unity.Mathematics;

namespace StitchPunk.Tests.PlayMode
{
    // What keeps an army from being a wall of noise: the gap between two of a kind, the cap that lasts across frames, and distance.
    public sealed class VoiceSelectionSystemTests
    {
        private const float GapSeconds = 0.1f;
        private const float ClipSeconds = 1f;
        private const int MostAtOnce = 2;
        private const float SilentFromMetres = 30f;

        private World testWorld;
        private EntityManager entityManager;
        private SystemHandle voiceSelection;
        private BlobAssetReference<SoundLibraryBlob> libraryBlob;

        [SetUp]
        public void SetUp()
        {
            testWorld = new World("VoiceSelectionSystemTests");
            entityManager = testWorld.EntityManager;
            entityManager.CreateEntity(typeof(GameSceneTag));

            BlobBuilder blobBuilder = new BlobBuilder(Allocator.Temp);
            ref SoundLibraryBlob root = ref blobBuilder.ConstructRoot<SoundLibraryBlob>();
            BlobBuilderArray<SoundBlob> sounds = blobBuilder.Allocate(ref root.sounds, BlobLibraryUtils.EnumCount<SoundType>());
            for (int soundIndex = 0; soundIndex < sounds.Length; soundIndex++)
            {
                sounds[soundIndex] = new SoundBlob
                {
                    type = (SoundType)soundIndex, variationCount = 1, volumeMin = 1f, volumeMax = 1f, pitchMin = 1f, pitchMax = 1f,
                    priority = 128, minDistance = 5f, maxDistance = SilentFromMetres, maxConcurrent = MostAtOnce,
                    dedupWindow = GapSeconds, longestVariationSeconds = ClipSeconds,
                    heardEverywhere = soundIndex == (int)SoundType.RaidWarning,
                };
            }
            libraryBlob = blobBuilder.CreateBlobAssetReference<SoundLibraryBlob>(Allocator.Persistent);
            blobBuilder.Dispose();
            entityManager.SetComponentData(entityManager.CreateEntity(typeof(SoundLibrary)), new SoundLibrary { library = libraryBlob });

            voiceSelection = testWorld.GetOrCreateSystem<VoiceSelectionSystem>();
        }

        [TearDown]
        public void TearDown()
        {
            testWorld.Dispose();
            libraryBlob.Dispose();
        }

        [Test]
        public void ManyFootstepsInOneFrame_PlayOnce_AndTheNearestWins()
        {
            Request(SoundType.Footstep, 20f);
            Request(SoundType.Footstep, 1f);
            Request(SoundType.Footstep, 10f);

            NativeList<ResolvedVoice> voices = RunAt(0.0);

            Assert.AreEqual(1, voices.Length);
            Assert.AreEqual(1f, voices[0].pos.x);
            Assert.AreEqual(0, entityManager.CreateEntityQuery(typeof(PlaySound)).CalculateEntityCount(), "dropped requests must still be consumed");
        }

        [Test]
        public void SoundsStillPlayingFromEarlierFrames_CountTowardsTheCap()
        {
            Request(SoundType.Footstep, 0f);
            Assert.AreEqual(1, RunAt(0.0).Length);
            Request(SoundType.Footstep, 0f);
            Assert.AreEqual(1, RunAt(0.2).Length);
            Request(SoundType.Footstep, 0f);
            Assert.AreEqual(0, RunAt(0.4).Length, "two are still sounding");
            Request(SoundType.Footstep, 0f);
            Assert.AreEqual(1, RunAt(1.1).Length, "the first has ended");
        }

        [Test]
        public void DistanceQuietensAndThenSilences_UnlessHeardEverywhere()
        {
            Request(SoundType.ChopWood, 20f);
            Request(SoundType.MineRock, SilentFromMetres + 1f);
            Request(SoundType.RaidWarning, 500f);

            NativeList<ResolvedVoice> voices = RunAt(0.0);

            Assert.AreEqual(2, voices.Length);
            foreach (ResolvedVoice voice in voices)
            {
                if (voice.type == SoundType.RaidWarning)
                    Assert.AreEqual(1f, voice.volume);
                else
                    Assert.That(voice.volume, Is.GreaterThan(0f).And.LessThan(0.5f));
            }
        }

        private void Request(SoundType type, float metresAway)
        {
            Entity request = entityManager.CreateEntity(typeof(PlaySound));
            entityManager.SetComponentData(request, new PlaySound { type = type, position = new float3(metresAway, 0f, 0f), volumeMul = 1f, pitchMul = 1f });
        }

        private NativeList<ResolvedVoice> RunAt(double elapsedSeconds)
        {
            testWorld.SetTime(new TimeData(elapsedSeconds, 0.016f));
            voiceSelection.Update(testWorld.Unmanaged);
            return entityManager.CreateEntityQuery(typeof(ResolvedVoices)).GetSingleton<ResolvedVoices>().voices;
        }
    }
}
