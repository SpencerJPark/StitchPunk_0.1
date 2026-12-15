using NUnit.Framework;
using UnityEngine;

namespace StitchPunk.Tests
{
    [TestFixture]
    public sealed class LightningStrikeMathTests
    {
        private const float Tolerance = 0.001f;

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
    }
}
