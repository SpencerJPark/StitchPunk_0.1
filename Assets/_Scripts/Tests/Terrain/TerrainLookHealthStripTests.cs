#if UNITY_EDITOR
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace StitchPunk.Tests
{
    [TestFixture]
    public sealed class TerrainLookHealthStripTests
    {
        [Test]
        public void FailingCheckReportsLineAndStopsFailingAfterFix()
        {
            bool broken = true;
            TerrainLookHealthCheck check = new TerrainLookHealthCheck(
                () => broken ? "Broken thing" : null,
                () => broken = false);

            Assert.IsTrue(check.IsFailing(out string line));
            Assert.AreEqual("Broken thing", line);

            check.Fix();

            Assert.IsFalse(check.IsFailing(out string lineAfterFix));
            Assert.IsNull(lineAfterFix);
        }

        [Test]
        public void CollectFailingLinesReturnsOnlyFailingChecksInOrder()
        {
            ITerrainLookHealthCheck[] checks =
            {
                new TerrainLookHealthCheck(() => "first", () => { }),
                new TerrainLookHealthCheck(() => null, () => { }),
                new TerrainLookHealthCheck(() => "third", () => { }),
            };

            List<string> failingLines = TerrainLookHealthChecks.CollectFailingLines(checks);

            CollectionAssert.AreEqual(new[] { "first", "third" }, failingLines);
        }

        [Test]
        public void FindLayersWithoutTextureReturnsTheOtherThreeLayers()
        {
            TerrainPalette palette = ScriptableObject.CreateInstance<TerrainPalette>();
            Texture2D texture = new Texture2D(2, 2);
            try
            {
                palette.grass.layerTexture = texture;

                List<string> layerNames = TerrainLookHealthChecks.FindLayersWithoutTexture(palette);

                Assert.AreEqual(3, layerNames.Count);
                CollectionAssert.DoesNotContain(layerNames, palette.grass.displayName);
                CollectionAssert.Contains(layerNames, palette.dirt.displayName);
                CollectionAssert.Contains(layerNames, palette.forest.displayName);
                CollectionAssert.Contains(layerNames, palette.stone.displayName);
            }
            finally
            {
                Object.DestroyImmediate(texture);
                Object.DestroyImmediate(palette);
            }
        }
    }
}
#endif
