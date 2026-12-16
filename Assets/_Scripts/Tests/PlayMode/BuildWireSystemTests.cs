using NUnit.Framework;
using Unity.Collections;
using Unity.Core;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace StitchPunk.Tests.PlayMode
{
    // Build mode's wire tool and the rule that a water wheel stands at a river's edge (CampPower_System.md CP-D4, CP-D5).
    public sealed class BuildWireSystemTests
    {
        private const int WireIndex = 0;
        private const int WaterWheelIndex = 1;

        private World testWorld;
        private EntityManager entityManager;
        private BlobAssetReference<BuildingLibraryBlob> libraryBlob;
        private Entity player;

        [SetUp]
        public void SetUp()
        {
            testWorld = new World("BuildWireSystemTests");
            testWorld.SetTime(new TimeData(10.0, 0.5f));
            entityManager = testWorld.EntityManager;

            BlobBuilder blobBuilder = new BlobBuilder(Allocator.Temp);
            ref BuildingLibraryBlob root = ref blobBuilder.ConstructRoot<BuildingLibraryBlob>();
            BlobBuilderArray<BuildingDefinitionBlob> definitions = blobBuilder.Allocate(ref root.definitions, 2);
            definitions[WireIndex].placement = BuildingPlacementRule.Wire;
            definitions[WireIndex].footprintCells = new int2(1, 1);
            definitions[WaterWheelIndex].placement = BuildingPlacementRule.BesideRiver;
            definitions[WaterWheelIndex].footprintCells = new int2(2, 2);
            blobBuilder.Allocate(ref definitions[WireIndex].cost, 0);
            blobBuilder.Allocate(ref definitions[WaterWheelIndex].cost, 0);
            libraryBlob = blobBuilder.CreateBlobAssetReference<BuildingLibraryBlob>(Allocator.Persistent);
            blobBuilder.Dispose();
            entityManager.AddComponentData(entityManager.CreateEntity(), new BuildingLibrary { library = libraryBlob });

            player = entityManager.CreateEntity(
                typeof(Player), typeof(PlayerBuildMode), typeof(PlayerWireTool), typeof(BuildCursorInput), typeof(OnBuildPlaceInput),
                typeof(BuildPreview), typeof(BuildPreviewFootprintCell), typeof(BuildGridCornerHeight));
            entityManager.SetComponentEnabled<OnBuildPlaceInput>(player, false);
            Choose(WireIndex);
        }

        [TearDown]
        public void TearDown()
        {
            if (testWorld != null && testWorld.IsCreated) testWorld.Dispose();
            testWorld = null;
            if (libraryBlob.IsCreated) libraryBlob.Dispose();
            while (CommandFeedback.TryDequeue(out string ignoredMessage)) { }
        }

        [Test]
        public void ClickingThreeBuildings_MakesAChain_AndTheSamePairAgainTakesTheWireOff()
        {
            Entity first = CreateNode(new float3(0f, 0f, 0f));
            Entity second = CreateNode(new float3(6f, 0f, 0f));
            Entity third = CreateNode(new float3(12f, 0f, 0f));

            Click(new float3(0.3f, 0f, 0f));
            Click(new float3(6f, 0f, 0.3f));
            Click(new float3(12f, 0f, 0f));
            AssertWires(new PowerWire { firstNode = first, secondNode = second }, new PowerWire { firstNode = second, secondNode = third });

            Click(new float3(6f, 0f, 0f));
            AssertWires(new PowerWire { firstNode = first, secondNode = second });
        }

        [Test]
        public void AWireThatIsTooLong_IsRefused()
        {
            CreateNode(float3.zero);
            CreateNode(new float3(ConstGameData.Power.LONGEST_WIRE_METRES + 1f, 0f, 0f));

            Click(float3.zero);
            Click(new float3(ConstGameData.Power.LONGEST_WIRE_METRES + 1f, 0f, 0f));

            AssertWires();
            Assert.AreEqual(WireProblem.TooFar, entityManager.GetComponentData<PlayerWireTool>(player).problem);
        }

        [Test]
        public void PuttingTheToolAway_LetsGoOfTheWire()
        {
            CreateNode(float3.zero);
            Click(float3.zero);
            Assert.AreNotEqual(Entity.Null, entityManager.GetComponentData<PlayerWireTool>(player).startNode);

            Choose(WaterWheelIndex);
            RunSystem<BuildWireSystem>();
            Assert.AreEqual(Entity.Null, entityManager.GetComponentData<PlayerWireTool>(player).startNode);
            Assert.IsFalse(entityManager.GetComponentData<PlayerWireTool>(player).isActive);
        }

        [TestCase(5f, false, Description = "Away from the water")]
        [TestCase(1.5f, true, Description = "On the bank")]
        [TestCase(0f, false, Description = "Half in the water")]
        public void AWaterWheel_StandsOnlyOnTheBank_FacingTheRiver(float metresFromWater, bool fits)
        {
            // Runs along x; its near edge is at z = 4.
            Entity river = entityManager.CreateEntity();
            entityManager.AddBuffer<RiverSegment>(river).Add(new RiverSegment { startXZ = new float2(-30f, 6f), endXZ = new float2(30f, 6f), startHalfWidth = 2f, endHalfWidth = 2f });
            Choose(WaterWheelIndex);
            PointAt(new float3(0.5f, 0f, 4f - metresFromWater));

            RunSystem<BuildPreviewSystem>();

            BuildPreview preview = entityManager.GetComponentData<BuildPreview>(player);
            Assert.IsTrue(preview.hasPreview);
            Assert.AreEqual(fits, preview.isValid);
            float3 front = math.rotate(preview.ghostRotation, new float3(0f, 0f, -1f));
            Assert.Greater(front.z, 0.99f, "The wheel hangs over the water");
        }

        private void Choose(int definitionIndex)
        {
            entityManager.SetComponentData(player, new PlayerBuildMode { selectedDefinitionIndex = definitionIndex });
        }

        private Entity CreateNode(float3 position)
        {
            Entity node = entityManager.CreateEntity(typeof(LocalTransform), typeof(PowerNode));
            entityManager.SetComponentData(node, LocalTransform.FromPosition(position));
            entityManager.SetComponentData(node, new PowerNode { pickRadiusMetres = 1f });
            return node;
        }

        private void PointAt(float3 groundPoint)
        {
            entityManager.SetComponentData(player, new BuildCursorInput
            {
                rayOrigin = groundPoint + new float3(0f, 10f, 0f), rayDirection = new float3(0f, -1f, 0f), hasRay = true
            });
        }

        private void Click(float3 groundPoint)
        {
            PointAt(groundPoint);
            entityManager.SetComponentEnabled<OnBuildPlaceInput>(player, true);
            RunSystem<BuildWireSystem>();
            Assert.IsFalse(entityManager.IsComponentEnabled<OnBuildPlaceInput>(player), "The click must not also place a building");
        }

        private void AssertWires(params PowerWire[] expectedWires)
        {
            NativeArray<PowerWire> wires = entityManager.CreateEntityQuery(typeof(PowerWire)).ToComponentDataArray<PowerWire>(Allocator.Temp);
            CollectionAssert.AreEquivalent(expectedWires, wires.ToArray());
            wires.Dispose();
        }

        private void RunSystem<TSystem>() where TSystem : unmanaged, ISystem
        {
            testWorld.GetOrCreateSystem<TSystem>().Update(testWorld.Unmanaged);
            entityManager.CompleteAllTrackedJobs();
        }
    }
}
