using NUnit.Framework;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace StitchPunk.Tests.PlayMode
{
    public sealed class GrassTrampleCollectSystemTests
    {
        private World testWorld;
        private SystemHandle collectSystemHandle;
        private Entity stampSingleton;

        [SetUp]
        public void SetUp()
        {
            testWorld = new World("GrassTrampleCollectSystemTests");
            collectSystemHandle = testWorld.GetOrCreateSystem<GrassTrampleCollectSystem>();
            EntityQuery singletonQuery = testWorld.EntityManager.CreateEntityQuery(typeof(GrassTrampleWindowRequest));
            stampSingleton = singletonQuery.GetSingletonEntity();
            testWorld.EntityManager.SetComponentData(stampSingleton, new GrassTrampleWindowRequest { originXZ = new float2(-32f, -32f), sizeMetres = 64f });
        }

        [TearDown]
        public void TearDown()
        {
            if (testWorld != null && testWorld.IsCreated)
            {
                testWorld.Dispose();
            }
            testWorld = null;
        }

        private Entity CreateStamper(float3 position, bool isCorpse)
        {
            Entity stamper = testWorld.EntityManager.CreateEntity(typeof(GrassTrampleStamp), typeof(LocalToWorld), typeof(Dead));
            testWorld.EntityManager.SetComponentData(stamper, new GrassTrampleStamp { radiusMetres = 0.6f });
            testWorld.EntityManager.SetComponentEnabled<Dead>(stamper, isCorpse);
            MoveTo(stamper, position);
            return stamper;
        }

        private void MoveTo(Entity stamper, float3 position)
        {
            testWorld.EntityManager.SetComponentData(stamper, new LocalToWorld { Value = float4x4.Translate(position) });
        }

        private int UpdateAndCountStamps()
        {
            collectSystemHandle.Update(testWorld.Unmanaged);
            testWorld.EntityManager.CompleteAllTrackedJobs();
            return testWorld.EntityManager.GetBuffer<GrassTrampleStampEntry>(stampSingleton, true).Length;
        }

        [Test]
        public void ACorpsePressesWhileItIsThrownAndOnceMoreWhereItComesToRest()
        {
            Entity corpse = CreateStamper(new float3(1f, 0f, 1f), true);

            Assert.AreEqual(1, UpdateAndCountStamps(), "a body that dies standing still presses once");
            Assert.AreEqual(0, UpdateAndCountStamps(), "and then lets the grass stand back up");
            Assert.AreEqual(0, UpdateAndCountStamps());

            MoveTo(corpse, new float3(3f, 0f, 1f));
            Assert.AreEqual(1, UpdateAndCountStamps(), "a thrown body presses along its path");
            Assert.AreEqual(1, UpdateAndCountStamps(), "and once more where it lands");
            Assert.AreEqual(0, UpdateAndCountStamps());
        }

        [Test]
        public void ALivingUnitStandingStillKeepsPressingAndARevivedCorpsePressesAgain()
        {
            Entity unit = CreateStamper(new float3(1f, 0f, 1f), false);
            Assert.AreEqual(1, UpdateAndCountStamps());
            Assert.AreEqual(1, UpdateAndCountStamps());

            testWorld.EntityManager.SetComponentEnabled<Dead>(unit, true);
            Assert.AreEqual(1, UpdateAndCountStamps());
            Assert.AreEqual(0, UpdateAndCountStamps());

            testWorld.EntityManager.SetComponentEnabled<Dead>(unit, false);
            Assert.AreEqual(1, UpdateAndCountStamps(), "revived, it stands in the grass again");
        }
    }
}
