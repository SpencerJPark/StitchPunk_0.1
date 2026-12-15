using System.Collections.Generic;
using NUnit.Framework;
using Unity.Collections;
using Unity.Core;
using Unity.Entities;
using Unity.Mathematics;

namespace StitchPunk.Tests.PlayMode
{
    public sealed class WeatherScheduleSystemTests
    {
        private const double StartingTotalWorldSeconds = 1000d;
        private const double SecondsPerChangeStep = 700d;

        private readonly List<World> createdWorlds = new List<World>();
        private readonly List<BlobAssetReference<WeatherLibraryBlob>> createdBlobs = new List<BlobAssetReference<WeatherLibraryBlob>>();

        [TearDown]
        public void TearDown()
        {
            foreach (World createdWorld in createdWorlds)
            {
                if (createdWorld != null && createdWorld.IsCreated)
                {
                    createdWorld.Dispose();
                }
            }
            createdWorlds.Clear();

            foreach (BlobAssetReference<WeatherLibraryBlob> createdBlob in createdBlobs)
            {
                if (createdBlob.IsCreated)
                {
                    createdBlob.Dispose();
                }
            }
            createdBlobs.Clear();
        }

        private static float[] DefaultWeights()
        {
            float[] weights = new float[5];
            weights[(int)WeatherPresetType.Calm] = 30f;
            weights[(int)WeatherPresetType.Breezy] = 25f;
            weights[(int)WeatherPresetType.Overcast] = 20f;
            weights[(int)WeatherPresetType.Storm] = 10f;
            weights[(int)WeatherPresetType.Rain] = 15f;
            return weights;
        }

        private BlobAssetReference<WeatherLibraryBlob> BuildLibraryBlob(float[] presetWeights)
        {
            BlobBuilder blobBuilder = new BlobBuilder(Allocator.Temp);
            ref WeatherLibraryBlob root = ref blobBuilder.ConstructRoot<WeatherLibraryBlob>();
            BlobBuilderArray<WeatherPresetBlob> presets = blobBuilder.Allocate(ref root.presets, 5);
            for (int presetIndex = 0; presetIndex < 5; presetIndex++)
            {
                presets[presetIndex] = new WeatherPresetBlob
                {
                    windDirection = new float2(1f, 0f),
                    cloudCover = 1f,
                    cloudSpeed = 1f,
                    ambientScale = 1f,
                    saturation = 1f,
                };
            }
            BlobBuilderArray<float> weights = blobBuilder.Allocate(ref root.presetWeights, 5);
            for (int presetIndex = 0; presetIndex < 5; presetIndex++)
            {
                weights[presetIndex] = presetWeights[presetIndex];
            }
            root.minMinutesBetweenChanges = 4f;
            root.maxMinutesBetweenChanges = 10f;
            root.blendSeconds = 40f;
            root.secondsToSoakInFullRain = 90f;
            root.secondsToDryOut = 300f;

            BlobAssetReference<WeatherLibraryBlob> blob = blobBuilder.CreateBlobAssetReference<WeatherLibraryBlob>(Allocator.Persistent);
            blobBuilder.Dispose();
            createdBlobs.Add(blob);
            return blob;
        }

        private World CreateScheduleWorld(string worldName, uint worldSeed, float[] weights, out Entity weatherEntity, out Entity clockEntity)
        {
            World world = new World(worldName);
            createdWorlds.Add(world);
            EntityManager entityManager = world.EntityManager;

            clockEntity = entityManager.CreateEntity(typeof(WorldClock));
            entityManager.SetComponentData(clockEntity, new WorldClock { totalWorldSeconds = StartingTotalWorldSeconds });

            Entity tradeBoardEntity = entityManager.CreateEntity(typeof(TradeBoard));
            entityManager.SetComponentData(tradeBoardEntity, new TradeBoard { worldSeed = worldSeed });

            Entity libraryEntity = entityManager.CreateEntity(typeof(WeatherLibrary));
            entityManager.SetComponentData(libraryEntity, new WeatherLibrary { library = BuildLibraryBlob(weights) });

            weatherEntity = entityManager.CreateEntity(typeof(WeatherState), typeof(WeatherBlend), typeof(WeatherSchedule));
            entityManager.SetComponentData(weatherEntity, new WeatherSchedule
            {
                currentPreset = WeatherPresetType.Calm,
                lastSeenTotalWorldSeconds = -1d,
            });
            return world;
        }

        private static List<WeatherPresetType> StepAndCollectRequests(World world, Entity clockEntity, double totalWorldSeconds, float deltaTime)
        {
            EntityManager entityManager = world.EntityManager;
            WorldClock clock = entityManager.GetComponentData<WorldClock>(clockEntity);
            clock.totalWorldSeconds = totalWorldSeconds;
            entityManager.SetComponentData(clockEntity, clock);

            world.SetTime(new TimeData(0d, deltaTime));
            SystemHandle commandBufferSystemHandle = world.GetOrCreateSystem<EndSimulationEntityCommandBufferSystem>();
            SystemHandle scheduleSystemHandle = world.GetOrCreateSystem<WeatherScheduleSystem>();
            scheduleSystemHandle.Update(world.Unmanaged);
            commandBufferSystemHandle.Update(world.Unmanaged);
            entityManager.CompleteAllTrackedJobs();

            List<WeatherPresetType> requestedPresets = new List<WeatherPresetType>();
            EntityQuery requestQuery = entityManager.CreateEntityQuery(typeof(WeatherChangeRequest));
            NativeArray<WeatherChangeRequest> requests = requestQuery.ToComponentDataArray<WeatherChangeRequest>(Allocator.Temp);
            NativeArray<Entity> requestEntities = requestQuery.ToEntityArray(Allocator.Temp);
            for (int requestIndex = 0; requestIndex < requests.Length; requestIndex++)
            {
                requestedPresets.Add(requests[requestIndex].preset);
            }
            entityManager.DestroyEntity(requestEntities);
            requests.Dispose();
            requestEntities.Dispose();
            requestQuery.Dispose();
            return requestedPresets;
        }

        private List<WeatherPresetType> RunChanges(uint worldSeed, float[] weights, int changeCount)
        {
            World world = CreateScheduleWorld("WeatherScheduleRun" + createdWorlds.Count, worldSeed, weights, out Entity _, out Entity clockEntity);
            double totalWorldSeconds = StartingTotalWorldSeconds;

            List<WeatherPresetType> firstStepRequests = StepAndCollectRequests(world, clockEntity, totalWorldSeconds, 0.1f);
            Assert.AreEqual(0, firstStepRequests.Count, "The first step only rolls the countdown and must not request a change.");

            List<WeatherPresetType> presetSequence = new List<WeatherPresetType>();
            for (int changeIndex = 0; changeIndex < changeCount; changeIndex++)
            {
                totalWorldSeconds += SecondsPerChangeStep;
                List<WeatherPresetType> stepRequests = StepAndCollectRequests(world, clockEntity, totalWorldSeconds, 0.1f);
                Assert.AreEqual(1, stepRequests.Count, "Change step " + changeIndex + " should produce exactly one request.");
                presetSequence.Add(stepRequests[0]);
            }
            return presetSequence;
        }

        [Test]
        public void SameSeed_InTwoWorlds_ProducesTheSameSequence()
        {
            List<WeatherPresetType> firstSequence = RunChanges(12345u, DefaultWeights(), 30);
            List<WeatherPresetType> secondSequence = RunChanges(12345u, DefaultWeights(), 30);

            CollectionAssert.AreEqual(firstSequence, secondSequence);
        }

        [Test]
        public void DifferentSeeds_ProduceDifferentSequences()
        {
            List<WeatherPresetType> firstSequence = RunChanges(12345u, DefaultWeights(), 30);
            List<WeatherPresetType> secondSequence = RunChanges(98765u, DefaultWeights(), 30);

            CollectionAssert.AreNotEqual(firstSequence, secondSequence);
        }

        [Test]
        public void NeverRollsTheSamePresetTwiceInARow_AndSkipsZeroWeight()
        {
            float[] weights = DefaultWeights();
            weights[(int)WeatherPresetType.Rain] = 0f;

            List<WeatherPresetType> presetSequence = RunChanges(12345u, weights, 200);

            WeatherPresetType previousPreset = WeatherPresetType.Calm;
            for (int changeIndex = 0; changeIndex < presetSequence.Count; changeIndex++)
            {
                Assert.AreNotEqual(previousPreset, presetSequence[changeIndex], "Change " + changeIndex + " repeated the previous preset.");
                Assert.AreNotEqual(WeatherPresetType.Rain, presetSequence[changeIndex], "Zero-weight Rain was rolled at change " + changeIndex + ".");
                previousPreset = presetSequence[changeIndex];
            }
        }

        [Test]
        public void Countdown_Pauses_WhenGameTimeDoesNotAdvance()
        {
            World world = CreateScheduleWorld("WeatherSchedulePause", 12345u, DefaultWeights(), out Entity weatherEntity, out Entity clockEntity);
            EntityManager entityManager = world.EntityManager;

            List<WeatherPresetType> firstStepRequests = StepAndCollectRequests(world, clockEntity, StartingTotalWorldSeconds, 10f);
            Assert.AreEqual(0, firstStepRequests.Count);
            float secondsAtStart = entityManager.GetComponentData<WeatherSchedule>(weatherEntity).secondsUntilNextChange;
            Assert.GreaterOrEqual(secondsAtStart, 240f);
            Assert.LessOrEqual(secondsAtStart, 600f);

            for (int stepIndex = 0; stepIndex < 50; stepIndex++)
            {
                List<WeatherPresetType> pausedRequests = StepAndCollectRequests(world, clockEntity, StartingTotalWorldSeconds, 10f);
                Assert.AreEqual(0, pausedRequests.Count);
            }
            float secondsAfterPause = entityManager.GetComponentData<WeatherSchedule>(weatherEntity).secondsUntilNextChange;
            Assert.AreEqual(secondsAtStart, secondsAfterPause, 1e-4f, "The countdown must not move while game time is frozen, whatever the frame delta.");

            List<WeatherPresetType> advancedRequests = StepAndCollectRequests(world, clockEntity, StartingTotalWorldSeconds + 30d, 10f);
            Assert.AreEqual(0, advancedRequests.Count);
            float secondsAfterAdvance = entityManager.GetComponentData<WeatherSchedule>(weatherEntity).secondsUntilNextChange;
            Assert.AreEqual(secondsAtStart - 30f, secondsAfterAdvance, 1e-3f);
        }
    }
}
