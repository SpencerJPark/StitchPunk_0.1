using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace StitchPunk.Tests
{
    [TestFixture]
    public sealed class TerrainLookApplierTests
    {
        private TerrainPalette wornPalette;
        private TerrainPalette otherPalette;

        [SetUp]
        public void CreatePalettes()
        {
            wornPalette = ScriptableObject.CreateInstance<TerrainPalette>();
            otherPalette = ScriptableObject.CreateInstance<TerrainPalette>();
        }

        [TearDown]
        public void DestroyPalettes()
        {
            Object.DestroyImmediate(wornPalette);
            Object.DestroyImmediate(otherPalette);
        }

        [TestCase(TerrainLookEditKind.Texture, false, true)]
        [TestCase(TerrainLookEditKind.SizeOrColour, false, false)]
        [TestCase(TerrainLookEditKind.PlantAssignment, true, false)]
        public void DecideWorkAlwaysReappliesMaterialAndRebakesGrassOnlyForPlantsAndGroundArrayOnlyForTextures(TerrainLookEditKind kind, bool expectedRebake, bool expectedArrayRebake)
        {
            TerrainLookWork work = TerrainLookApplier.DecideWork(kind);
            Assert.IsTrue(work.reapplyGroundMaterial);
            Assert.AreEqual(expectedRebake, work.rebakeGrassCover);
            Assert.AreEqual(expectedArrayRebake, work.rebakeGroundArray);
        }

        [Test]
        public void MergedTextureThenPlantEditRebakesGrass()
        {
            TerrainLookWork merged = TerrainLookApplier.MergeWork(
                TerrainLookApplier.DecideWork(TerrainLookEditKind.Texture),
                TerrainLookApplier.DecideWork(TerrainLookEditKind.PlantAssignment));
            Assert.IsTrue(merged.reapplyGroundMaterial);
            Assert.IsTrue(merged.rebakeGrassCover);
        }

        [Test]
        public void RouteTilesSendsOpenWearersToApplyAndClosedWearersToStaleOnly()
        {
            List<TerrainLookTileProbe> probes = new List<TerrainLookTileProbe>
            {
                MakeProbe(new Vector2Int(0, 0), true, wornPalette, false),
                MakeProbe(new Vector2Int(1, 0), true, otherPalette, false),
                MakeProbe(new Vector2Int(2, 0), false, null, true),
                MakeProbe(new Vector2Int(3, 0), false, null, false),
            };
            List<TerrainLookTileProbe> toApplyNow = new List<TerrainLookTileProbe>();
            List<TerrainLookTileProbe> toMarkStale = new List<TerrainLookTileProbe>();

            TerrainLookApplier.RouteTiles(probes, wornPalette, toApplyNow, toMarkStale);

            Assert.AreEqual(1, toApplyNow.Count);
            Assert.AreEqual(new Vector2Int(0, 0), toApplyNow[0].coordinate);
            Assert.AreEqual(1, toMarkStale.Count);
            Assert.AreEqual(new Vector2Int(2, 0), toMarkStale[0].coordinate);
        }

        private static TerrainLookTileProbe MakeProbe(Vector2Int coordinate, bool isOpen, TerrainPalette palette, bool closedTileWearsPalette)
        {
            TerrainLookTileProbe probe = new TerrainLookTileProbe();
            probe.coordinate = coordinate;
            probe.isOpen = isOpen;
            probe.palette = palette;
            probe.closedTileWearsPalette = closedTileWearsPalette;
            return probe;
        }
    }
}
