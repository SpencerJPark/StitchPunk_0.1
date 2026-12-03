using NUnit.Framework;
using Unity.Collections;
using Unity.Core;
using Unity.Entities;
using Unity.Mathematics;

namespace StitchPunk.Tests.PlayMode
{
    public sealed class WeatherBlendSystemTests
    {
        private World testWorld;
        private BlobAssetReference<WeatherLibraryBlob> libraryBlob;

        [SetUp]
        public void SetUp()
        {
            testWorld = new World("WeatherBlendSystemTests");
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

        private void CreateLibrarySingleton()
        {
            BlobBuilder blobBuilder = new BlobBuilder(Allocator.Temp);
            ref WeatherLibraryBlob root = ref blobBuilder.ConstructRoot<WeatherLibraryBlob>();
            BlobBuilderArray<WeatherPresetBlob> presets = blobBuilder.Allocate(ref root.presets, 4);
            for (int presetIndex = 0; presetIndex < 4; presetIndex++)
            {
                presets[presetIndex] = new WeatherPresetBlob
                {
                    windDirection = new float2(1f, 0f),
                    windStrength = 0f,
                    gustiness = 0f,
                    cloudCover = 1f,
                    cloudSpeed = 1f,
                };
            }
            presets[(int)WeatherPresetType.Storm] = new WeatherPresetBlob
            {
                windDirection = new float2(0f, 3f),
                windStrength = 10f,
                gustiness = 1f,
                cloudCover = 3f,
                cloudSpeed = 5f,
            };
            presets[(int)WeatherPresetType.Breezy] = new WeatherPresetBlob
            {
                windDirection = new float2(2f, 0f),
                windStrength = 10f,
                gustiness = 1f,
                cloudCover = 3f,
                cloudSpeed = 5f,
            };
            libraryBlob = blobBuilder.CreateBlobAssetReference<WeatherLibraryBlob>(Allocator.Persistent);
            blobBuilder.Dispose();

            Entity libraryEntity = testWorld.EntityManager.CreateEntity(typeof(WeatherLibrary));
            testWorld.EntityManager.SetComponentData(libraryEntity, new WeatherLibrary { library = libraryBlob });
        }

        private Entity CreateWeatherEntity(WeatherState initialState)
        {
            Entity weatherEntity = testWorld.EntityManager.CreateEntity(typeof(WeatherState), typeof(WeatherBlend));
            testWorld.EntityManager.SetComponentData(weatherEntity, initialState);
            return weatherEntity;
        }

        private static WeatherState CalmState()
        {
            return new WeatherState
            {
                windDirection = new float2(1f, 0f),
                windStrength = 2f,
                gustiness = 0.5f,
                cloudCover = 1f,
                cloudSpeed = 1f,
            };
        }

        private Entity CreateRequest(WeatherPresetType preset, float blendSeconds)
        {
            Entity requestEntity = testWorld.EntityManager.CreateEntity(typeof(WeatherChangeRequest));
            testWorld.EntityManager.SetComponentData(requestEntity, new WeatherChangeRequest { preset = preset, blendSeconds = blendSeconds });
            return requestEntity;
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

        [Test]
        public void ZeroBlendSeconds_SnapsToNormalisedPreset_AndDestroysRequest()
        {
            CreateLibrarySingleton();
            Entity weatherEntity = CreateWeatherEntity(CalmState());
            Entity requestEntity = CreateRequest(WeatherPresetType.Storm, 0f);

            UpdateBlendSystemThenCommandBuffers(1f);

            WeatherState weatherState = testWorld.EntityManager.GetComponentData<WeatherState>(weatherEntity);
            Assert.AreEqual(0f, weatherState.windDirection.x, 1e-5f);
            Assert.AreEqual(1f, weatherState.windDirection.y, 1e-5f, "Preset direction (0,3) should be normalised.");
            Assert.AreEqual(10f, weatherState.windStrength, 1e-5f);
            Assert.AreEqual(3f, weatherState.cloudCover, 1e-5f);
            Assert.AreEqual(5f, weatherState.cloudSpeed, 1e-5f);
            Assert.IsFalse(testWorld.EntityManager.Exists(requestEntity), "The request entity should be destroyed after the ECB plays back.");
        }

        [Test]
        public void TenSecondBlend_AtFiveSeconds_IsHalfwayBetweenFromAndTarget()
        {
            CreateLibrarySingleton();
            Entity weatherEntity = CreateWeatherEntity(CalmState());
            CreateRequest(WeatherPresetType.Breezy, 10f);

            UpdateBlendSystemThenCommandBuffers(5f);

            WeatherState weatherState = testWorld.EntityManager.GetComponentData<WeatherState>(weatherEntity);
            Assert.AreEqual(6f, weatherState.windStrength, 1e-4f);
            Assert.AreEqual(0.75f, weatherState.gustiness, 1e-4f);
            Assert.AreEqual(2f, weatherState.cloudCover, 1e-4f);
            Assert.AreEqual(3f, weatherState.cloudSpeed, 1e-4f);
            Assert.AreEqual(1f, weatherState.windDirection.x, 1e-4f);
        }

        [Test]
        public void Request_WithoutLibrary_IsDestroyed_AndStateUnchanged()
        {
            WeatherState initialState = CalmState();
            Entity weatherEntity = CreateWeatherEntity(initialState);
            Entity requestEntity = CreateRequest(WeatherPresetType.Storm, 0f);

            UpdateBlendSystemThenCommandBuffers(1f);

            Assert.IsFalse(testWorld.EntityManager.Exists(requestEntity), "A request with no library should still be consumed.");
            WeatherState weatherState = testWorld.EntityManager.GetComponentData<WeatherState>(weatherEntity);
            Assert.AreEqual(initialState.windStrength, weatherState.windStrength, 1e-5f);
            Assert.AreEqual(initialState.cloudCover, weatherState.cloudCover, 1e-5f);
            Assert.AreEqual(initialState.windDirection.x, weatherState.windDirection.x, 1e-5f);
        }
    }
}
