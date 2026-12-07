using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace StitchPunk.Tests
{
    [TestFixture]
    public sealed class TerrainFeatureEditApplierTests
    {
        private GameObject editsHolder;
        private TerrainFeatureEdits edits;

        [SetUp]
        public void SetUp()
        {
            editsHolder = new GameObject("FeatureEditsTest");
            edits = editsHolder.AddComponent<TerrainFeatureEdits>();
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(editsHolder);
        }

        private static TerrainPlacementResult CreatePlacement(uint placementId, Vector2 localXZ)
        {
            return new TerrainPlacementResult { placementId = placementId, localXZ = localXZ, scale = 1f };
        }

        [Test]
        public void MovedPoint_KeepsEditedPositionWhenPlanIsReapplied()
        {
            edits.SetMoved(7u, new Vector2(5f, 6f));
            List<TerrainPlacementResult> plan = new List<TerrainPlacementResult> { CreatePlacement(7u, new Vector2(1f, 1f)) };

            TerrainFeatureEditApplier.Apply(plan, edits);
            List<TerrainPlacementResult> reapplied = TerrainFeatureEditApplier.Apply(plan, edits);

            Assert.AreEqual(new Vector2(5f, 6f), reapplied[0].localXZ);
        }

        [Test]
        public void DeletedId_DoesNotReappearWhenPlanIsRegenerated()
        {
            edits.MarkDeleted(3u);
            List<TerrainPlacementResult> regenerated = new List<TerrainPlacementResult>
            {
                CreatePlacement(3u, Vector2.zero),
                CreatePlacement(4u, Vector2.one),
            };

            List<TerrainPlacementResult> result = TerrainFeatureEditApplier.Apply(regenerated, edits);

            Assert.AreEqual(1, result.Count);
            Assert.AreEqual(4u, result[0].placementId);
        }

        [Test]
        public void AddedPoint_SurvivesAnUnrelatedPlan()
        {
            edits.AddPoint(new Vector2(9f, 9f), 2);
            List<TerrainPlacementResult> otherSeedPlan = new List<TerrainPlacementResult>
            {
                CreatePlacement(100u, new Vector2(-3f, 4f)),
                CreatePlacement(101u, new Vector2(8f, 1f)),
            };

            List<TerrainPlacementResult> result = TerrainFeatureEditApplier.Apply(otherSeedPlan, edits);

            Assert.AreEqual(3, result.Count);
            Assert.AreEqual(new Vector2(9f, 9f), result[2].localXZ);
            Assert.AreEqual(2, result[2].placeableIndex);
            Assert.AreNotEqual(0u, result[2].placementId & 0x80000000u);
        }

        [Test]
        public void MovedPoint_FollowsTheFeatureTransformWhileLocalPositionStaysFixed()
        {
            edits.SetMoved(1u, new Vector2(2f, 3f));
            List<TerrainPlacementResult> plan = new List<TerrainPlacementResult> { CreatePlacement(1u, Vector2.zero) };
            Vector2 local = TerrainFeatureEditApplier.Apply(plan, edits)[0].localXZ;
            Matrix4x4 featureA = Matrix4x4.TRS(new Vector3(10f, 0f, 0f), Quaternion.identity, Vector3.one);
            Matrix4x4 featureB = Matrix4x4.TRS(new Vector3(-40f, 0f, 25f), Quaternion.identity, Vector3.one);

            Vector3 worldA = featureA.MultiplyPoint3x4(new Vector3(local.x, 0f, local.y));
            Vector3 worldB = featureB.MultiplyPoint3x4(new Vector3(local.x, 0f, local.y));

            Assert.AreEqual(new Vector2(2f, 3f), local);
            Assert.AreNotEqual(worldA, worldB);
            Assert.AreEqual(new Vector3(12f, 0f, 3f), worldA);
        }
    }
}
