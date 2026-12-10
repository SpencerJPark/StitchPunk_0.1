using NUnit.Framework;
using UnityEngine;

namespace StitchPunk.Tests
{
    [TestFixture]
    public sealed class CachedShadowRefreshSchedulerTests
    {
        private const int RingCount = 4;
        private const float InnermostRingWidthMetres = 64f;
        private const float SmallViewHalfExtentMetres = 10f;

        private static CachedShadowRingState[] RingsAllDrawnAtOrigin()
        {
            CachedShadowRingState[] ringStates = new CachedShadowRingState[RingCount];
            for (int ringIndex = 0; ringIndex < RingCount; ringIndex++)
            {
                ringStates[ringIndex].isDrawn = true;
                ringStates[ringIndex].widthMetres = CachedShadowRingMath.RingWidthMetres(InnermostRingWidthMetres, ringIndex);
            }
            return ringStates;
        }

        [Test]
        public void NothingIsRedrawnWhileTheFocusStaysNearTheRingCentres()
        {
            CachedShadowRingState[] ringStates = RingsAllDrawnAtOrigin();
            int ring = CachedShadowRefreshScheduler.RingToRedrawThisFrame(ringStates, RingCount, 0, new Vector2(10f, -10f), SmallViewHalfExtentMetres);
            Assert.AreEqual(CachedShadowRefreshScheduler.NoRing, ring);
        }

        [Test]
        public void RingTheViewIsInGoesFirstThenTheFinerRingThenTheNextRingOut()
        {
            CachedShadowRingState[] ringStates = RingsAllDrawnAtOrigin();
            ringStates[0].isDirty = true;
            ringStates[1].isDirty = true;
            ringStates[2].isDirty = true;

            Assert.AreEqual(1, CachedShadowRefreshScheduler.RingToRedrawThisFrame(ringStates, RingCount, 1, Vector2.zero, SmallViewHalfExtentMetres));
            ringStates[1].isDirty = false;
            Assert.AreEqual(0, CachedShadowRefreshScheduler.RingToRedrawThisFrame(ringStates, RingCount, 1, Vector2.zero, SmallViewHalfExtentMetres));
            ringStates[0].isDirty = false;
            Assert.AreEqual(2, CachedShadowRefreshScheduler.RingToRedrawThisFrame(ringStates, RingCount, 1, Vector2.zero, SmallViewHalfExtentMetres));
        }

        [Test]
        public void FocusPastAQuarterOfTheWidthRedrawsOnlyThatRing()
        {
            CachedShadowRingState[] ringStates = RingsAllDrawnAtOrigin();
            // 20 m is past a quarter of ring 0 (16 m) and well inside a quarter of ring 1 (64 m).
            Vector2 focusInLightSpace = new Vector2(20f, 0f);
            Assert.AreEqual(0, CachedShadowRefreshScheduler.RingToRedrawThisFrame(ringStates, RingCount, 0, focusInLightSpace, SmallViewHalfExtentMetres));
            ringStates[0].centreInLightSpace = focusInLightSpace;
            Assert.AreEqual(CachedShadowRefreshScheduler.NoRing,
                CachedShadowRefreshScheduler.RingToRedrawThisFrame(ringStates, RingCount, 0, focusInLightSpace, SmallViewHalfExtentMetres));
        }

        [Test]
        public void RingsTheViewIsNotUsingAreNeverRedrawn()
        {
            CachedShadowRingState[] ringStates = RingsAllDrawnAtOrigin();
            ringStates[2].isDrawn = false;
            ringStates[3].isDirty = true;
            Vector2 farFromEveryCentre = new Vector2(5000f, 5000f);
            ringStates[0].centreInLightSpace = farFromEveryCentre;
            ringStates[1].centreInLightSpace = farFromEveryCentre;
            // With the view in ring 0, rings 2 and 3 are two and three steps out: nobody is looking at them.

            int ring = CachedShadowRefreshScheduler.RingToRedrawThisFrame(ringStates, RingCount, 0, farFromEveryCentre, SmallViewHalfExtentMetres);
            Assert.AreEqual(CachedShadowRefreshScheduler.NoRing, ring);
        }

        [Test]
        public void ChangedCastersKeepFreshRingsVisibleAndDropTheOthers()
        {
            CachedShadowRingState[] ringStates = RingsAllDrawnAtOrigin();
            CachedShadowRefreshScheduler.MarkEveryRingChanged(ringStates, RingCount, 0);

            Assert.IsTrue(ringStates[0].isDrawn && ringStates[0].isDirty);
            Assert.IsTrue(ringStates[1].isDrawn && ringStates[1].isDirty);
            Assert.IsTrue(ringStates[2].isDrawn == false, "ring 2 is not kept fresh at this zoom, so its old picture must stop being sampled");
            Assert.IsTrue(ringStates[3].isDrawn == false);
        }
    }
}
