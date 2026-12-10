using NUnit.Framework;
using UnityEngine;

namespace StitchPunk.Tests
{
    [TestFixture]
    public sealed class CachedShadowRingMathTests
    {
        private const float RingWidthMetres = 256f;
        private const int RingResolution = 2048;
        private const float LowestHeightMetres = -60f;
        private const float HighestHeightMetres = 260f;

        private static CachedShadowLightBasis GameSunBasis()
        {
            return CachedShadowRingMath.LightBasis(Quaternion.Euler(50f, 15f, 0f));
        }

        private static Matrix4x4 WorldToRing(Vector2 ringCentreInLightSpace, in CachedShadowLightBasis basis)
        {
            CachedShadowRingMath.RingCaptureBox(ringCentreInLightSpace, basis, RingWidthMetres, LowestHeightMetres, HighestHeightMetres,
                out Vector3 eyePosition, out float depthRangeMetres);
            return CachedShadowRingMath.WorldToRingTexture(
                CachedShadowRingMath.RingViewMatrix(eyePosition, basis),
                CachedShadowRingMath.RingProjectionMatrix(RingWidthMetres, depthRangeMetres),
                false);
        }

        [Test]
        public void FocusMovingInsideOneTexelKeepsTheSameRingMatrix()
        {
            CachedShadowLightBasis basis = GameSunBasis();
            float texelMetres = RingWidthMetres / RingResolution;
            Vector3 focusPoint = new Vector3(123.4f, 7f, -310.2f);
            Vector2 focusInLightSpace = CachedShadowRingMath.LightSpacePoint(focusPoint, basis);
            Vector2 snapped = CachedShadowRingMath.SnapToRingTexels(focusInLightSpace, RingWidthMetres, RingResolution);

            // The same texel cell reached from the other side and from a different height along the sun's direction.
            Vector3 movedFocusPoint = basis.right * (snapped.x + texelMetres * 0.9f) + basis.up * (snapped.y + texelMetres * 0.9f) + basis.forward * 37f;
            Vector2 movedSnapped = CachedShadowRingMath.SnapToRingTexels(
                CachedShadowRingMath.LightSpacePoint(movedFocusPoint, basis), RingWidthMetres, RingResolution);

            Assert.AreEqual(WorldToRing(snapped, basis), WorldToRing(movedSnapped, basis));
        }

        [Test]
        public void CaptureBoxHoldsEveryHeightAcrossTheRing()
        {
            CachedShadowLightBasis basis = GameSunBasis();
            Vector2 ringCentreInLightSpace = new Vector2(512f, -256f);
            Matrix4x4 worldToRing = WorldToRing(ringCentreInLightSpace, basis);
            float halfWidthMetres = RingWidthMetres * 0.5f;

            for (int cornerIndex = 0; cornerIndex < 4; cornerIndex++)
            {
                float acrossRight = ringCentreInLightSpace.x + ((cornerIndex & 1) == 0 ? -halfWidthMetres : halfWidthMetres);
                float acrossUp = ringCentreInLightSpace.y + ((cornerIndex & 2) == 0 ? -halfWidthMetres : halfWidthMetres);
                Vector3 pointOnSunRay = basis.right * acrossRight + basis.up * acrossUp;
                float[] heights = { LowestHeightMetres, HighestHeightMetres };
                for (int heightIndex = 0; heightIndex < heights.Length; heightIndex++)
                {
                    Vector3 worldPoint = pointOnSunRay + basis.forward * ((pointOnSunRay.y - heights[heightIndex]) / -basis.forward.y);
                    Assert.AreEqual(heights[heightIndex], worldPoint.y, 0.01f);
                    float depth01 = worldToRing.MultiplyPoint(worldPoint).z;
                    Assert.That(depth01, Is.InRange(-0.0001f, 1.0001f), "corner " + cornerIndex + " at height " + heights[heightIndex]);
                }
            }
        }

        [Test]
        public void ViewThatNearlyFillsARingMovesToTheNextRingOut()
        {
            // 64 m ring: half width 32, a quarter of the width kept for travel, so the view may reach about 13.9 m with the margin.
            Assert.AreEqual(0, CachedShadowRingMath.SmallestRingCoveringView(13f, 64f, 4));
            Assert.AreEqual(1, CachedShadowRingMath.SmallestRingCoveringView(15f, 64f, 4));
            Assert.AreEqual(3, CachedShadowRingMath.SmallestRingCoveringView(5000f, 64f, 4));
        }

        [Test]
        public void WorldBoxOutsideTheRingDoesNotTouchIt()
        {
            CachedShadowLightBasis basis = GameSunBasis();
            Vector3 ringCentreOnGround = new Vector3(100f, 0f, 100f);
            Vector2 ringCentreInLightSpace = CachedShadowRingMath.LightSpacePoint(ringCentreOnGround, basis);

            Bounds boxAtCentre = new Bounds(ringCentreOnGround, Vector3.one * 4f);
            Bounds boxFarAway = new Bounds(ringCentreOnGround + new Vector3(900f, 0f, 0f), Vector3.one * 4f);
            // High above the far point but on a sun ray that lands inside the ring: its shadow falls in the ring.
            Bounds boxWhoseShadowLandsInside = new Bounds(ringCentreOnGround - basis.forward * 300f, Vector3.one * 4f);

            Assert.IsTrue(CachedShadowRingMath.WorldBoxTouchesRing(boxAtCentre, basis, ringCentreInLightSpace, RingWidthMetres));
            Assert.IsFalse(CachedShadowRingMath.WorldBoxTouchesRing(boxFarAway, basis, ringCentreInLightSpace, RingWidthMetres));
            Assert.IsTrue(CachedShadowRingMath.WorldBoxTouchesRing(boxWhoseShadowLandsInside, basis, ringCentreInLightSpace, RingWidthMetres));
        }
    }
}
