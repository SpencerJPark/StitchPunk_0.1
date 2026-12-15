using NUnit.Framework;
using Unity.Mathematics;

namespace StitchPunk.Tests
{
    [TestFixture]
    public sealed class GrassTrampleWindowTests
    {
        private const float WindowSizeMetres = ConstGameData.Grass.DEFAULT_WINDOW_SIZE_METRES;
        private const int TexelsPerSide = GrassTrampleWindow.DefaultTexelsPerSide;
        // 64 / 256 = 0.25 is a power of two, so every multiple of it is exact in float.
        private const float TexelSizeMetres = 0.25f;

        [Test]
        public void SnappedOriginIsWholeTexelMultipleAndWindowStillContainsFocus()
        {
            float2[] foci =
            {
                new float2(0.07f, 0.13f), new float2(-0.07f, -0.13f), new float2(123.456f, -78.91f),
                new float2(-1000.37f, 555.55f), new float2(0f, 0f), new float2(31.99f, -32.01f),
            };
            foreach (float2 focus in foci)
            {
                float2 origin = GrassTrampleWindow.SnapOriginForFocus(focus, WindowSizeMetres, TexelsPerSide);
                float2 originInTexels = origin / TexelSizeMetres;
                Assert.AreEqual(math.round(originInTexels.x), originInTexels.x, 0f, "x origin off the texel grid for " + focus);
                Assert.AreEqual(math.round(originInTexels.y), originInTexels.y, 0f, "z origin off the texel grid for " + focus);
                Assert.IsTrue(GrassTrampleWindow.ContainsWorld(focus, origin, WindowSizeMetres), "window lost focus " + focus);
            }
        }

        [Test]
        public void FarAndCloseWindowsSnapToTheirOwnTexelGridAndCloseLiesInsideFar()
        {
            float2[] foci =
            {
                new float2(0.07f, 0.13f), new float2(-0.07f, -0.13f), new float2(123.456f, -78.91f),
                new float2(-1000.37f, 555.55f), new float2(31.99f, -32.01f),
            };
            foreach (float2 focus in foci)
            {
                float2 farOrigin = GrassTrampleWindow.SnapOriginForFocus(focus, ConstGameData.Grass.FAR_WINDOW_SIZE_METRES, GrassTrampleLayers.FarTexelsPerSide);
                float2 closeOrigin = GrassTrampleWindow.SnapOriginForFocus(focus, ConstGameData.Grass.CLOSE_WINDOW_SIZE_METRES, GrassTrampleLayers.CloseTexelsPerSide);

                Assert.AreEqual(math.round(farOrigin.x), farOrigin.x, 0f, "far x off 1 m grid for " + focus);
                Assert.AreEqual(math.round(farOrigin.y), farOrigin.y, 0f, "far z off 1 m grid for " + focus);
                Assert.IsTrue(GrassTrampleWindow.ContainsWorld(focus, farOrigin, ConstGameData.Grass.FAR_WINDOW_SIZE_METRES), "far window lost focus " + focus);

                float2 closeOriginInTexels = closeOrigin / 0.25f;
                Assert.AreEqual(math.round(closeOriginInTexels.x), closeOriginInTexels.x, 0f, "close x off 0.25 m grid for " + focus);
                Assert.AreEqual(math.round(closeOriginInTexels.y), closeOriginInTexels.y, 0f, "close z off 0.25 m grid for " + focus);

                float2 closeMax = closeOrigin + ConstGameData.Grass.CLOSE_WINDOW_SIZE_METRES;
                float2 farMax = farOrigin + ConstGameData.Grass.FAR_WINDOW_SIZE_METRES;
                Assert.IsTrue(math.all(closeOrigin >= farOrigin), "close min outside far for " + focus);
                Assert.IsTrue(math.all(closeMax <= farMax), "close max outside far for " + focus);
            }
        }

        [Test]
        public void CloseMaskWeightFadesFromZeroOnTheEdgeToOneInsideTheBand()
        {
            float closeSize = ConstGameData.Grass.CLOSE_WINDOW_SIZE_METRES;
            float2 origin = new float2(100f, -50f);
            float2 centre = origin + closeSize * 0.5f;
            float halfBandMetres = ConstGameData.Grass.CLOSE_EDGE_BAND_SHARE * 0.5f * closeSize;

            Assert.AreEqual(1f, GrassTrampleLayers.CloseMaskWeight(centre, origin, closeSize), 1e-6f);
            Assert.AreEqual(0f, GrassTrampleLayers.CloseMaskWeight(new float2(origin.x, centre.y), origin, closeSize), 1e-6f);
            Assert.AreEqual(0f, GrassTrampleLayers.CloseMaskWeight(new float2(origin.x + closeSize, centre.y), origin, closeSize), 1e-6f);
            Assert.AreEqual(0f, GrassTrampleLayers.CloseMaskWeight(new float2(origin.x - 5f, centre.y), origin, closeSize), 1e-6f);
            Assert.AreEqual(0f, GrassTrampleLayers.CloseMaskWeight(new float2(centre.x, origin.y + closeSize + 5f), origin, closeSize), 1e-6f);

            Assert.AreEqual(0.5f, GrassTrampleLayers.CloseMaskWeight(new float2(origin.x + halfBandMetres, centre.y), origin, closeSize), 1e-4f);
            Assert.AreEqual(
                GrassTrampleLayers.CloseMaskWeight(new float2(origin.x + halfBandMetres, centre.y), origin, closeSize),
                GrassTrampleLayers.CloseMaskWeight(new float2(origin.x + closeSize - halfBandMetres, centre.y), origin, closeSize), 1e-4f);

            float previousWeight = -1f;
            for (int stepIndex = 0; stepIndex <= 64; stepIndex++)
            {
                float2 sample = new float2(origin.x + stepIndex * 0.5f, centre.y);
                float weight = GrassTrampleLayers.CloseMaskWeight(sample, origin, closeSize);
                Assert.GreaterOrEqual(weight, previousWeight, "weight dropped walking inward at step " + stepIndex);
                previousWeight = weight;
            }
        }

        [Test]
        public void MinimumStampRadiusIsOneAndAHalfTexels()
        {
            Assert.AreEqual(1.5f, GrassTrampleLayers.MinimumStampRadiusMetres(ConstGameData.Grass.FAR_WINDOW_SIZE_METRES, GrassTrampleLayers.FarTexelsPerSide), 1e-6f);
            Assert.AreEqual(0.375f, GrassTrampleLayers.MinimumStampRadiusMetres(ConstGameData.Grass.CLOSE_WINDOW_SIZE_METRES, GrassTrampleLayers.CloseTexelsPerSide), 1e-6f);
        }

        [Test]
        public void WholeTexelFocusMoveScrollsExactlyThatManyTexelsAndSubTexelMoveDoesNot()
        {
            float2 startFocus = new float2(10.05f, -20.05f);
            float2 startOrigin = GrassTrampleWindow.SnapOriginForFocus(startFocus, WindowSizeMetres, TexelsPerSide);

            int2 wholeTexelMove = new int2(7, -3);
            float2 movedFocus = startFocus + (float2)wholeTexelMove * TexelSizeMetres;
            float2 movedOrigin = GrassTrampleWindow.SnapOriginForFocus(movedFocus, WindowSizeMetres, TexelsPerSide);
            int2 scroll = GrassTrampleWindow.ScrollTexels(startOrigin, movedOrigin, WindowSizeMetres, TexelsPerSide);
            Assert.AreEqual(wholeTexelMove, scroll);

            float2 nudgedFocus = startFocus + new float2(0.1f, -0.1f);
            float2 nudgedOrigin = GrassTrampleWindow.SnapOriginForFocus(nudgedFocus, WindowSizeMetres, TexelsPerSide);
            Assert.AreEqual(int2.zero, GrassTrampleWindow.ScrollTexels(startOrigin, nudgedOrigin, WindowSizeMetres, TexelsPerSide));
        }

        [Test]
        public void StampedWorldPointKeepsItsPositionAcrossScrollsWithoutDrift()
        {
            System.Random random = new System.Random(12345);
            float2 focus = new float2(3.3f, -4.4f);
            float2 oldOrigin = GrassTrampleWindow.SnapOriginForFocus(focus, WindowSizeMetres, TexelsPerSide);
            for (int stepIndex = 0; stepIndex < 1000; stepIndex++)
            {
                focus += new float2((float)(random.NextDouble() * 6.0 - 3.0), (float)(random.NextDouble() * 6.0 - 3.0));
                float2 newOrigin = GrassTrampleWindow.SnapOriginForFocus(focus, WindowSizeMetres, TexelsPerSide);
                int2 scrollTexels = GrassTrampleWindow.ScrollTexels(oldOrigin, newOrigin, WindowSizeMetres, TexelsPerSide);
                float2 stampWorld = focus + new float2(2.5f, -1.5f);

                float2 oldUv = GrassTrampleWindow.WorldToUv(stampWorld, oldOrigin, WindowSizeMetres);
                float2 newUv = GrassTrampleWindow.WorldToUv(stampWorld, newOrigin, WindowSizeMetres);
                float2 shiftedNewUv = newUv + GrassTrampleWindow.ScrollUvOffset(scrollTexels, TexelsPerSide);

                Assert.AreEqual(oldUv.x, shiftedNewUv.x, 1e-5f, "x drift at step " + stepIndex);
                Assert.AreEqual(oldUv.y, shiftedNewUv.y, 1e-5f, "z drift at step " + stepIndex);
                oldOrigin = newOrigin;
            }
        }
    }
}
