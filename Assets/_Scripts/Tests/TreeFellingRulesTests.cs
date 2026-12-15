using NUnit.Framework;
using Unity.Mathematics;

namespace StitchPunk.Tests
{
    [TestFixture]
    public sealed class TreeFellingRulesTests
    {
        private const float Tolerance = 0.0001f;

        [Test]
        public void WoodForLog_SplitsTheTotalAcrossLogs_DifferingByAtMostOne()
        {
            for (int logCount = 2; logCount <= 3; logCount++)
            {
                int sum = 0;
                int smallestShare = int.MaxValue;
                int largestShare = int.MinValue;
                for (int logIndex = 0; logIndex < logCount; logIndex++)
                {
                    int share = TreeFellingRules.WoodForLog(10, logCount, logIndex);
                    sum += share;
                    smallestShare = math.min(smallestShare, share);
                    largestShare = math.max(largestShare, share);
                }

                Assert.AreEqual(10, sum);
                Assert.LessOrEqual(largestShare - smallestShare, 1);
            }

            Assert.AreEqual(4, TreeFellingRules.WoodForLog(10, 3, 0));
            Assert.AreEqual(3, TreeFellingRules.WoodForLog(10, 3, 1));
            Assert.AreEqual(3, TreeFellingRules.WoodForLog(10, 3, 2));
        }

        [Test]
        public void LogCountForWood_StaysInRange_AndNeverExceedsTheWood()
        {
            for (uint seed = 1u; seed <= 200u; seed++)
            {
                int logCount = TreeFellingRules.LogCountForWood(seed, 10);
                Assert.GreaterOrEqual(logCount, 2);
                Assert.LessOrEqual(logCount, 3);
                Assert.AreEqual(1, TreeFellingRules.LogCountForWood(seed, 1));
                Assert.LessOrEqual(TreeFellingRules.LogCountForWood(seed, 2), 2);
            }
        }

        [Test]
        public void AddChop_BelowRemaining_LeavesTheTreeStanding()
        {
            TreeFelling treeFelling = new TreeFelling { phase = TreeFellingPhase.Standing };
            ResourceNode resourceNode = new ResourceNode { resourceType = ResourceType.Wood, remaining = 5 };

            bool choppedThrough = TreeFellingRules.AddChopAndStartToppleWhenChoppedThrough(
                ref treeFelling, ref resourceNode, 2f, float3.zero, new float3(-3f, 0f, 0f));

            Assert.IsFalse(choppedThrough);
            Assert.AreEqual(TreeFellingPhase.Standing, treeFelling.phase);
            Assert.AreEqual(5, resourceNode.remaining);
            Assert.AreEqual(2f, treeFelling.choppedWood, Tolerance);
        }

        [Test]
        public void AddChop_ReachingRemaining_StartsToppleAwayFromTheChopper()
        {
            TreeFelling treeFelling = new TreeFelling { phase = TreeFellingPhase.Standing, choppedWood = 4f };
            ResourceNode resourceNode = new ResourceNode { resourceType = ResourceType.Wood, remaining = 5 };

            bool choppedThrough = TreeFellingRules.AddChopAndStartToppleWhenChoppedThrough(
                ref treeFelling, ref resourceNode, 1f, float3.zero, new float3(-3f, 0f, 0f));

            Assert.IsTrue(choppedThrough);
            Assert.AreEqual(TreeFellingPhase.Toppling, treeFelling.phase);
            Assert.AreEqual(5, treeFelling.woodForLogs);
            Assert.AreEqual(0, resourceNode.remaining);
            Assert.AreEqual(1f, treeFelling.fallDirection.x, Tolerance);
            Assert.AreEqual(0f, treeFelling.fallDirection.z, Tolerance);
        }

        [Test]
        public void AddChop_OnATopplingTree_ReturnsFalse()
        {
            TreeFelling treeFelling = new TreeFelling { phase = TreeFellingPhase.Toppling, woodForLogs = 5 };
            ResourceNode resourceNode = new ResourceNode { resourceType = ResourceType.Wood, remaining = 0 };

            bool choppedThrough = TreeFellingRules.AddChopAndStartToppleWhenChoppedThrough(
                ref treeFelling, ref resourceNode, 10f, float3.zero, new float3(-3f, 0f, 0f));

            Assert.IsFalse(choppedThrough);
            Assert.AreEqual(5, treeFelling.woodForLogs);
        }

        [Test]
        public void ToppledMatrix_AtQuarterTurn_TipsUpOntoTheFallDirection_KeepingTheBase()
        {
            float4x4 resting = float4x4.Translate(new float3(7f, 1f, -2f));

            float4x4 toppled = TreeFellingRules.ToppledMatrix(resting, new float3(1f, 0f, 0f), math.PI * 0.5f);

            Assert.AreEqual(1f, toppled.c1.x, Tolerance);
            Assert.AreEqual(0f, toppled.c1.y, Tolerance);
            Assert.AreEqual(0f, toppled.c1.z, Tolerance);
            Assert.AreEqual(resting.c3.x, toppled.c3.x, Tolerance);
            Assert.AreEqual(resting.c3.y, toppled.c3.y, Tolerance);
            Assert.AreEqual(resting.c3.z, toppled.c3.z, Tolerance);
        }
    }
}
