using System.Collections.Generic;
using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace StitchPunk.Tests.PlayMode
{
    public sealed class LightningStrikeSystemTests
    {
        private const double StartingTotalWorldSeconds = 1000d;
        private const int MaxIterationsToFirstStrike = 2000;

        private readonly List<World> createdWorlds = new List<World>();
        private readonly List<BlobAssetReference<WeatherLibraryBlob>> createdBlobs = new List<BlobAssetReference<WeatherLibraryBlob>>();

        private World world;
        private Entity clockEntity;
        private double clockSeconds;
        private int lastSeenSequence;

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

        private BlobAssetReference<WeatherLibraryBlob> BuildLibraryBlob(float rollRadius, float rodRadius, float rodChance)
        {
            BlobBuilder blobBuilder = new BlobBuilder(Allocator.Temp);
            ref WeatherLibraryBlob root = ref blobBuilder.ConstructRoot<WeatherLibraryBlob>();
            blobBuilder.Allocate(ref root.presets, 0);
            blobBuilder.Allocate(ref root.presetWeights, 0);
            root.strikeRollRadiusMetres = rollRadius;
            root.rodCatchRadiusMetres = rodRadius;
            root.rodCatchChance01 = rodChance;

            BlobAssetReference<WeatherLibraryBlob> blob = blobBuilder.CreateBlobAssetReference<WeatherLibraryBlob>(Allocator.Persistent);
            blobBuilder.Dispose();
            createdBlobs.Add(blob);
            return blob;
        }

        private void CreateLightningWorld(float minSeconds, float maxSeconds, float rollRadius, float rodRadius, float rodChance)
        {
            world = new World("LightningStrikeTest" + createdWorlds.Count);
            createdWorlds.Add(world);
            EntityManager entityManager = world.EntityManager;

            clockSeconds = StartingTotalWorldSeconds;
            lastSeenSequence = 0;
            clockEntity = entityManager.CreateEntity(typeof(WorldClock));
            entityManager.SetComponentData(clockEntity, new WorldClock { totalWorldSeconds = clockSeconds });

            Entity libraryEntity = entityManager.CreateEntity(typeof(WeatherLibrary));
            entityManager.SetComponentData(libraryEntity, new WeatherLibrary { library = BuildLibraryBlob(rollRadius, rodRadius, rodChance) });

            Entity weatherEntity = entityManager.CreateEntity(typeof(WeatherState));
            entityManager.SetComponentData(weatherEntity, new WeatherState
            {
                lightningMinSeconds = minSeconds,
                lightningMaxSeconds = maxSeconds,
            });
        }

        private void CreatePlayerAtOrigin()
        {
            EntityManager entityManager = world.EntityManager;
            Entity player = entityManager.CreateEntity(typeof(Player), typeof(LocalTransform));
            entityManager.SetComponentData(player, LocalTransform.FromPosition(float3.zero));
        }

        private Entity CreateRod(float3 position, bool enabled)
        {
            EntityManager entityManager = world.EntityManager;
            Entity rod = entityManager.CreateEntity(typeof(LocalTransform), typeof(LightningRod));
            entityManager.SetComponentData(rod, LocalTransform.FromPosition(position));
            entityManager.SetComponentEnabled<LightningRod>(rod, enabled);
            return rod;
        }

        // Advances the clock, updates once, and returns true when this update produced a new strike.
        private bool StepOnce(double advanceSeconds, out LightningStrike strike)
        {
            EntityManager entityManager = world.EntityManager;
            clockSeconds += advanceSeconds;
            entityManager.SetComponentData(clockEntity, new WorldClock { totalWorldSeconds = clockSeconds });

            SystemHandle systemHandle = world.GetOrCreateSystem<LightningStrikeSystem>();
            systemHandle.Update(world.Unmanaged);
            entityManager.CompleteAllTrackedJobs();

            strike = default;
            EntityQuery strikeQuery = entityManager.CreateEntityQuery(typeof(LightningStrike));
            bool foundNewStrike = false;
            NativeArray<LightningStrike> strikes = strikeQuery.ToComponentDataArray<LightningStrike>(Allocator.Temp);
            for (int strikeIndex = 0; strikeIndex < strikes.Length; strikeIndex++)
            {
                if (strikes[strikeIndex].strikeSequence > lastSeenSequence)
                {
                    lastSeenSequence = strikes[strikeIndex].strikeSequence;
                    strike = strikes[strikeIndex];
                    foundNewStrike = true;
                }
            }
            strikes.Dispose();
            strikeQuery.Dispose();
            return foundNewStrike;
        }

        private LightningStrike RunUntilFirstStrike()
        {
            for (int iteration = 0; iteration < MaxIterationsToFirstStrike; iteration++)
            {
                if (StepOnce(0.5d, out LightningStrike strike))
                {
                    return strike;
                }
            }
            Assert.Fail("No lightning strike occurred within the iteration guard.");
            return default;
        }

        private List<double> RunAndCollectStrikeTimes(double advancePerUpdate, double totalGameSeconds)
        {
            List<double> strikeTimes = new List<double>();
            int updateCount = (int)math.round(totalGameSeconds / advancePerUpdate) + 3;
            for (int updateIndex = 0; updateIndex < updateCount; updateIndex++)
            {
                if (StepOnce(advancePerUpdate, out LightningStrike _))
                {
                    strikeTimes.Add(clockSeconds);
                }
            }
            return strikeTimes;
        }

        [Test]
        public void StrikeTiming_RespectsTheInterval()
        {
            CreateLightningWorld(4f, 6f, 0.01f, 25f, 1f);

            List<double> strikeTimes = RunAndCollectStrikeTimes(0.5d, 120d);

            int minimumStrikes = (int)math.floor(120d / 6d) - 1;
            int maximumStrikes = (int)math.ceil(120d / 4d) + 1;
            Assert.GreaterOrEqual(strikeTimes.Count, minimumStrikes, "Too few strikes.");
            Assert.LessOrEqual(strikeTimes.Count, maximumStrikes, "Too many strikes.");
            for (int strikeIndex = 1; strikeIndex < strikeTimes.Count; strikeIndex++)
            {
                double gap = strikeTimes[strikeIndex] - strikeTimes[strikeIndex - 1];
                Assert.GreaterOrEqual(gap, 4d - 0.0001d, "Strikes " + strikeIndex + " came closer than the minimum interval.");
            }
        }

        [Test]
        public void NoStrikes_WhenLightningIsOff()
        {
            CreateLightningWorld(0f, 0f, 0.01f, 25f, 1f);

            List<double> strikeTimes = RunAndCollectStrikeTimes(0.5d, 120d);

            Assert.AreEqual(0, strikeTimes.Count);
        }

        [Test]
        public void NoStrikes_WhilePaused()
        {
            CreateLightningWorld(4f, 6f, 0.01f, 25f, 1f);

            int strikeCount = 0;
            for (int updateIndex = 0; updateIndex < 200; updateIndex++)
            {
                if (StepOnce(0d, out LightningStrike _))
                {
                    strikeCount++;
                }
            }

            Assert.AreEqual(0, strikeCount);
        }

        [Test]
        public void RodWithinRadius_CatchesTheStrike()
        {
            CreateLightningWorld(4f, 6f, 0.01f, 25f, 1f);
            CreatePlayerAtOrigin();
            Entity rod = CreateRod(new float3(10f, 0f, 0f), true);

            LightningStrike strike = RunUntilFirstStrike();

            Assert.AreEqual(1, strike.wasRodCatch);
            Assert.AreEqual(rod, strike.struckEntity);
        }

        [Test]
        public void RodOutsideRadius_DoesNotCatch()
        {
            CreateLightningWorld(4f, 6f, 0.01f, 25f, 1f);
            CreatePlayerAtOrigin();
            CreateRod(new float3(40f, 0f, 0f), true);
            CreateRod(new float3(10f, 0f, 0f), false);

            LightningStrike strike = RunUntilFirstStrike();

            Assert.AreEqual(0, strike.wasRodCatch);
            Assert.AreEqual(Entity.Null, strike.struckEntity);
        }
    }
}
