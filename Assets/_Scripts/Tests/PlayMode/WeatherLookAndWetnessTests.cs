using NUnit.Framework;
using Unity.Collections;
using Unity.Core;
using Unity.Entities;
using Unity.Mathematics;

namespace StitchPunk.Tests.PlayMode
{
    public sealed class WeatherLookAndWetnessTests
    {
        private World testWorld;
        private BlobAssetReference<WeatherLibraryBlob> libraryBlob;

        [SetUp]
        public void SetUp()
        {
            testWorld = new World("WeatherLookAndWetnessTests");
            libraryBlob = default;
        }

        [TearDown]
        public void TearDown()
        {
            if (testWorld != null && testWorld.IsCreated)
            {
                testWorld.Dispose();
            }
            testWorld = null;

            if (libraryBlob.IsCreated)
            {
                libraryBlob.Dispose();
            }
        }

        private static WeatherPresetBlob CalmPreset()
        {
            return new WeatherPresetBlob
            {
                windDirection = new float2(1f, 0f),
                windStrength = 0f,
                gustiness = 0f,
                cloudCover = 1f,
                cloudSpeed = 1f,
                rain01 = 0f,
                lightningMinSeconds = 0f,
                lightningMaxSeconds = 0f,
                ambientScale = 1f,
                saturation = 1f,
            };
        }

        private static WeatherPresetBlob StormPreset()
        {
            WeatherPresetBlob storm = CalmPreset();
            storm.windStrength = 1f;
            storm.rain01 = 1f;
            storm.lightningMinSeconds = 4f;
            storm.lightningMaxSeconds = 11f;
            storm.ambientScale = 0.5f;
            storm.saturation = 0.4f;
            return storm;
        }

        private void CreateLibrarySingleton()
        {
            BlobBuilder blobBuilder = new BlobBuilder(Allocator.Temp);
            ref WeatherLibraryBlob root = ref blobBuilder.ConstructRoot<WeatherLibraryBlob>();
            BlobBuilderArray<WeatherPresetBlob> presets = blobBuilder.Allocate(ref root.presets, 5);
            for (int presetIndex = 0; presetIndex < 5; presetIndex++)
            {
                presets[presetIndex] = CalmPreset();
            }
            presets[(int)WeatherPresetType.Storm] = StormPreset();
            BlobBuilderArray<float> weights = blobBuilder.Allocate(ref root.presetWeights, 5);
            for (int presetIndex = 0; presetIndex < 5; presetIndex++)
            {
                weights[presetIndex] = 1f;
            }
            root.minMinutesBetweenChanges = 4f;
            root.maxMinutesBetweenChanges = 10f;
            root.blendSeconds = 40f;
            root.secondsToSoakInFullRain = 90f;
            root.secondsToDryOut = 300f;
            libraryBlob = blobBuilder.CreateBlobAssetReference<WeatherLibraryBlob>(Allocator.Persistent);
            blobBuilder.Dispose();

            Entity libraryEntity = testWorld.EntityManager.CreateEntity(typeof(WeatherLibrary));
            testWorld.EntityManager.SetComponentData(libraryEntity, new WeatherLibrary { library = libraryBlob });
        }

        private Entity CreateCalmWeatherEntityWithWetness(float wetness01)
        {
            Entity weatherEntity = testWorld.EntityManager.CreateEntity(typeof(WeatherState), typeof(WeatherBlend), typeof(WeatherSchedule));
            testWorld.EntityManager.SetComponentData(weatherEntity, new WeatherState
            {
                windDirection = new float2(1f, 0f),
                cloudCover = 1f,
                cloudSpeed = 1f,
                ambientScale = 1f,
                saturation = 1f,
                wetness01 = wetness01,
            });
            testWorld.EntityManager.SetComponentData(weatherEntity, new WeatherSchedule { currentPreset = WeatherPresetType.Calm });
            return weatherEntity;
        }

        private void CreateStormRequest(float blendSeconds)
        {
            Entity requestEntity = testWorld.EntityManager.CreateEntity(typeof(WeatherChangeRequest));
            testWorld.EntityManager.SetComponentData(requestEntity, new WeatherChangeRequest { preset = WeatherPresetType.Storm, blendSeconds = blendSeconds });
        }

        private void UpdateBlendSystemThenCommandBuffers(float deltaTime)
        {
            testWorld.SetTime(new TimeData(0d, deltaTime));
            SystemHandle commandBufferSystemHandle = testWorld.GetOrCreateSystem<EndSimulationEntityCommandBufferSystem>();
            SystemHandle blendSystemHandle = testWorld.GetOrCreateSystem<WeatherBlendSystem>();
            blendSystemHandle.Update(testWorld.Unmanaged);
            commandBufferSystemHandle.Update(testWorld.Unmanaged);
            testWorld.EntityManager.CompleteAllTrackedJobs();
        }

        private void UpdateWetnessSystem(float deltaTime)
        {
            testWorld.SetTime(new TimeData(0d, deltaTime));
            SystemHandle wetnessSystemHandle = testWorld.GetOrCreateSystem<WeatherWetnessSystem>();
            wetnessSystemHandle.Update(testWorld.Unmanaged);
            testWorld.EntityManager.CompleteAllTrackedJobs();
        }

        [Test]
        public void Blend_NewFields_Lerp_WhileLightningSnaps_AndWetnessIsKept()
        {
            CreateLibrarySingleton();
            Entity weatherEntity = CreateCalmWeatherEntityWithWetness(0.6f);
            CreateStormRequest(10f);

            UpdateBlendSystemThenCommandBuffers(5f);

            WeatherState weatherState = testWorld.EntityManager.GetComponentData<WeatherState>(weatherEntity);
            Assert.AreEqual(0.5f, weatherState.rain01, 1e-4f);
            Assert.AreEqual(0.75f, weatherState.ambientScale, 1e-4f);
            Assert.AreEqual(0.7f, weatherState.saturation, 1e-4f);
            Assert.AreEqual(4f, weatherState.lightningMinSeconds, 1e-5f, "Lightning interval snaps to the target, it is not blended.");
            Assert.AreEqual(11f, weatherState.lightningMaxSeconds, 1e-5f, "Lightning interval snaps to the target, it is not blended.");
            Assert.AreEqual(0.6f, weatherState.wetness01, 1e-5f, "The blend must never overwrite wetness.");
            Assert.AreEqual(WeatherPresetType.Storm, testWorld.EntityManager.GetComponentData<WeatherSchedule>(weatherEntity).currentPreset);
        }

        [Test]
        public void Blend_ZeroSeconds_SnapsLook_AndKeepsWetness()
        {
            CreateLibrarySingleton();
            Entity weatherEntity = CreateCalmWeatherEntityWithWetness(0.6f);
            CreateStormRequest(0f);

            UpdateBlendSystemThenCommandBuffers(1f);

            WeatherState weatherState = testWorld.EntityManager.GetComponentData<WeatherState>(weatherEntity);
            Assert.AreEqual(1f, weatherState.rain01, 1e-5f);
            Assert.AreEqual(4f, weatherState.lightningMinSeconds, 1e-5f);
            Assert.AreEqual(11f, weatherState.lightningMaxSeconds, 1e-5f);
            Assert.AreEqual(0.6f, weatherState.wetness01, 1e-5f, "A snap must not overwrite wetness.");
        }

        [Test]
        public void Wetness_RisesInRain_ThenDriesAfter()
        {
            CreateLibrarySingleton();
            Entity weatherEntity = testWorld.EntityManager.CreateEntity(typeof(WeatherState));
            testWorld.EntityManager.SetComponentData(weatherEntity, new WeatherState { rain01 = 1f, wetness01 = 0f });

            UpdateWetnessSystem(45f);
            Assert.AreEqual(0.5f, testWorld.EntityManager.GetComponentData<WeatherState>(weatherEntity).wetness01, 1e-4f);

            UpdateWetnessSystem(60f);
            Assert.AreEqual(1f, testWorld.EntityManager.GetComponentData<WeatherState>(weatherEntity).wetness01, 1e-4f, "Wetness clamps at 1.");

            WeatherState dryingState = testWorld.EntityManager.GetComponentData<WeatherState>(weatherEntity);
            dryingState.rain01 = 0f;
            testWorld.EntityManager.SetComponentData(weatherEntity, dryingState);

            UpdateWetnessSystem(150f);
            Assert.AreEqual(0.5f, testWorld.EntityManager.GetComponentData<WeatherState>(weatherEntity).wetness01, 1e-4f);

            UpdateWetnessSystem(400f);
            Assert.AreEqual(0f, testWorld.EntityManager.GetComponentData<WeatherState>(weatherEntity).wetness01, 1e-4f, "Wetness clamps at 0.");
        }

        [Test]
        public void Wetness_LightRain_SoaksSlowerInProportion()
        {
            CreateLibrarySingleton();
            Entity weatherEntity = testWorld.EntityManager.CreateEntity(typeof(WeatherState));
            testWorld.EntityManager.SetComponentData(weatherEntity, new WeatherState { rain01 = 0.5f, wetness01 = 0f });

            UpdateWetnessSystem(90f);

            Assert.AreEqual(0.5f, testWorld.EntityManager.GetComponentData<WeatherState>(weatherEntity).wetness01, 1e-4f);
        }
    }
}
