using NUnit.Framework;
using Unity.Mathematics;

namespace StitchPunk.Tests
{
    [TestFixture]
    public sealed class GrassTrampleWindowTests
    {
        private const float WindowSizeMetres = GrassTrampleWindow.DefaultWindowSizeMetres;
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
