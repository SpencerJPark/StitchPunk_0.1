using NUnit.Framework;
using UnityEngine;
using MathRandom = Unity.Mathematics.Random;

namespace StitchPunk.Tests
{
    [TestFixture]
    public sealed class LightningStrikeMathTests
    {
        private const float Tolerance = 0.001f;
        // The director's mid-zoom capture: cloud about 365 m up, camera framing the lowest 100 m.
        private const float MidZoomCloudHeightMetres = 365f;
        private const int SeedCount = 200;

        [Test]
        public void StrikePoint_StaysOnTheFocusHeightAndInsideTheRadius()
        {
            Vector3 focus = new Vector3(120f, 7.5f, -40f);
            for (int angleStep = 0; angleStep <= 8; angleStep++)
            {
                for (int distanceStep = 0; distanceStep <= 4; distanceStep++)
                {
                    Vector3 strikePoint = LightningStrikeMath.StrikePointAroundFocus(focus, 60f, angleStep / 8f, distanceStep / 4f);
                    Vector3 offset = strikePoint - focus;
                    Assert.AreEqual(0f, offset.y, Tolerance);
                    Assert.LessOrEqual(new Vector2(offset.x, offset.z).magnitude, 60f + Tolerance);
                }
            }
            Vector3 edgePoint = LightningStrikeMath.StrikePointAroundFocus(focus, 60f, 0.25f, 1f);
            Assert.AreEqual(60f, Vector3.Distance(edgePoint, focus), Tolerance);
        }

        [Test]
        public void StrikePoint_SpreadsEvenlyOverTheDisc()
        {
            // Even over area: a quarter of the strikes fall inside half the radius.
            Vector3 strikePoint = LightningStrikeMath.StrikePointAroundFocus(Vector3.zero, 60f, 0f, 0.25f);
            Assert.AreEqual(30f, strikePoint.magnitude, Tolerance);
        }

        [Test]
        public void ThunderDelay_IsDistanceOverTheSpeedOfSound()
        {
            Assert.AreEqual(1f, LightningStrikeMath.ThunderDelaySeconds(343f), Tolerance);
            Assert.AreEqual(2.5f, LightningStrikeMath.ThunderDelaySeconds(857.5f), Tolerance);
            Assert.AreEqual(0f, LightningStrikeMath.ThunderDelaySeconds(-5f), Tolerance);
        }

        [Test]
        public void ThunderVolume_IsFullCloseFallsWithDistanceAndIsSilentFar()
        {
            Assert.AreEqual(1f, LightningStrikeMath.ThunderVolume01(10f, 40f, 1200f), Tolerance);
            float atEighty = LightningStrikeMath.ThunderVolume01(80f, 40f, 1200f);
            float atFourHundred = LightningStrikeMath.ThunderVolume01(400f, 40f, 1200f);
            Assert.Less(atEighty, 1f);
            Assert.Greater(atEighty, atFourHundred);
            Assert.Greater(atFourHundred, 0f);
            Assert.AreEqual(0f, LightningStrikeMath.ThunderVolume01(1300f, 40f, 1200f), Tolerance);
        }

        [Test]
        public void Bolt_ForkRootsSitOnTheLowerMainChannelAndOneIsNearTheGround()
        {
            Vector3 groundPoint = new Vector3(40f, 12f, -25f);
            Vector3[] points = new Vector3[LightningStrikeMath.MaxPointCount];
            int[] polylineFirstPoint = new int[LightningStrikeMath.MaxPolylineCount];
            int[] polylinePointCount = new int[LightningStrikeMath.MaxPolylineCount];
            for (uint seed = 1; seed <= SeedCount; seed++)
            {
                MathRandom random = new MathRandom(seed);
                int polylineCount = LightningStrikeMath.BuildBoltPolylines(groundPoint, MidZoomCloudHeightMetres, Vector3.right, ref random,
                    points, polylineFirstPoint, polylinePointCount);
                Assert.GreaterOrEqual(polylineCount, 1 + LightningStrikeMath.MinForkCount);
                Assert.AreEqual(groundPoint, points[polylinePointCount[0] - 1]);

                float lowestRootHeightAboveGround = float.MaxValue;
                for (int forkIndex = 1; forkIndex < polylineCount; forkIndex++)
                {
                    Vector3 rootPoint = points[polylineFirstPoint[forkIndex]];
                    Vector3 tipPoint = points[polylineFirstPoint[forkIndex] + polylinePointCount[forkIndex] - 1];
                    Assert.IsTrue(MainChannelContains(points, polylinePointCount[0], rootPoint), $"seed {seed}: fork {forkIndex} does not start on the main channel");
                    float rootHeightAboveGround = rootPoint.y - groundPoint.y;
                    Assert.LessOrEqual(rootHeightAboveGround, ConstGameData.Weather.LIGHTNING_FORK_ROOTS_WITHIN_LOWEST_FRACTION * MidZoomCloudHeightMetres + Tolerance, $"seed {seed}");
                    Assert.Less(tipPoint.y, rootPoint.y, $"seed {seed}: fork {forkIndex} does not angle down");
                    Assert.GreaterOrEqual(tipPoint.y, groundPoint.y - Tolerance, $"seed {seed}");
                    Assert.LessOrEqual(Vector3.Distance(rootPoint, tipPoint), ConstGameData.Weather.LIGHTNING_FORK_MAX_LENGTH_FRACTION_OF_CLOUD_HEIGHT * MidZoomCloudHeightMetres + Tolerance, $"seed {seed}");
                    lowestRootHeightAboveGround = Mathf.Min(lowestRootHeightAboveGround, rootHeightAboveGround);
                }
                Assert.LessOrEqual(lowestRootHeightAboveGround, 100f, $"seed {seed}: no fork starts in the lowest 100 m");
            }
        }

        [Test]
        public void Bolt_MainChannelShowsSharpKinksOnScreenInItsLowest100Metres()
        {
            Vector3 groundPoint = Vector3.zero;
            Vector3[] points = new Vector3[LightningStrikeMath.MaxPointCount];
            int[] polylineFirstPoint = new int[LightningStrikeMath.MaxPolylineCount];
            int[] polylinePointCount = new int[LightningStrikeMath.MaxPolylineCount];
            int totalKinkCount = 0;
            for (uint seed = 1; seed <= SeedCount; seed++)
            {
                MathRandom random = new MathRandom(seed);
                LightningStrikeMath.BuildBoltPolylines(groundPoint, MidZoomCloudHeightMetres, Vector3.right, ref random, points, polylineFirstPoint, polylinePointCount);
                int mainPointCount = polylinePointCount[0];
                int kinkCount = 0;
                for (int pointIndex = 1; pointIndex < mainPointCount - 1; pointIndex++)
                {
                    if (points[pointIndex].y > 100f)
                    {
                        continue;
                    }
                    // Seen by a camera whose sideways axis is +x: only the x-y shape reaches the screen.
                    Vector2 incoming = ScreenPlane(points[pointIndex] - points[pointIndex - 1]);
                    Vector2 outgoing = ScreenPlane(points[pointIndex + 1] - points[pointIndex]);
                    if (Vector2.Angle(incoming, outgoing) > 20f)
                    {
                        kinkCount++;
                    }
                }
                Assert.GreaterOrEqual(kinkCount, 3, $"seed {seed}");
                totalKinkCount += kinkCount;
            }
            Assert.GreaterOrEqual(totalKinkCount / (float)SeedCount, 6f, "average sharp on-screen kinks per bolt");
        }

        private static Vector2 ScreenPlane(Vector3 worldVector)
        {
            return new Vector2(worldVector.x, worldVector.y);
        }

        private static bool MainChannelContains(Vector3[] points, int mainPointCount, Vector3 candidatePoint)
        {
            for (int pointIndex = 0; pointIndex < mainPointCount; pointIndex++)
            {
                if (points[pointIndex] == candidatePoint)
                {
                    return true;
                }
            }
            return false;
        }
    }
}
