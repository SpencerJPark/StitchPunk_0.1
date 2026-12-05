using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace StitchPunk.Tests
{
    [TestFixture]
    public sealed class GroundPlantPerTileTests
    {
        private readonly List<Object> createdObjects = new List<Object>();
        private GrassCardShapeSet growableShapeSet;
        private GrassCoverSettings coverA;
        private GrassCoverSettings coverB;
        private GroundPlantSet plantSet;

        [SetUp]
        public void CreateSetWithTwoCovers()
        {
            growableShapeSet = CreateTracked<GrassCardShapeSet>();
            growableShapeSet.shapeSprites = new Sprite[1];
            coverA = CreateGrowableCover("CoverA");
            coverB = CreateGrowableCover("CoverB");

            plantSet = CreateTracked<GroundPlantSet>();
            plantSet.covers = new[] { coverA, coverB };
            plantSet.rows = new GroundPlantSet.PlantRow[2];
            Texture2DArray atlas = new Texture2DArray(2, 2, 1, TextureFormat.RGBA32, false);
            createdObjects.Add(atlas);
            plantSet.builtAtlas = atlas;
        }

        [TearDown]
        public void DestroyCreatedObjects()
        {
            foreach (Object createdObject in createdObjects)
            {
                if (createdObject != null) Object.DestroyImmediate(createdObject);
            }
            createdObjects.Clear();
        }

        [Test]
        public void PerTileLookup_SameLayerIndexGivesDifferentPlantIdsForTwoPalettes()
        {
            TerrainPalette firstPalette = CreatePalette(coverA, null, null);
            TerrainPalette secondPalette = CreatePalette(coverB, null, null);

            int[] firstIds = GrassCarpetRenderer.ResolvePlantIdPerLayer(firstPalette, plantSet, null, null);
            int[] secondIds = GrassCarpetRenderer.ResolvePlantIdPerLayer(secondPalette, plantSet, null, null);

            Assert.AreEqual(0, firstIds[1]);
            Assert.AreEqual(1, secondIds[1]);
            Assert.AreEqual(-1, firstIds[0]);
        }

        [Test]
        public void PerTileLookup_CoverOutsideTheSetGrowsNothingAndIsReported()
        {
            GrassCoverSettings strangerCover = CreateGrowableCover("StrangerCover");
            TerrainPalette palette = CreatePalette(strangerCover, coverA, null);
            List<GrassCoverSettings> growingCovers = new List<GrassCoverSettings>();
            List<string> reports = new List<string>();

            int[] ids = GrassCarpetRenderer.ResolvePlantIdPerLayer(palette, plantSet, growingCovers, reports.Add);

            Assert.AreEqual(-1, ids[1]);
            Assert.AreEqual(0, ids[2]);
            Assert.AreEqual(1, reports.Count);
            StringAssert.Contains("StrangerCover", reports[0]);
            CollectionAssert.DoesNotContain(growingCovers, strangerCover);
            CollectionAssert.AreEqual(new[] { coverA }, growingCovers);
        }

        [Test]
        public void GroundPlantIds_MatchTheSetAndAreMinusOneWithoutCover()
        {
            TerrainPalette palette = CreatePalette(coverB, coverA, null);

            Assert.AreEqual(new Vector4(-1f, 1f, 0f, -1f), palette.ResolveGroundPlantIdsDirtToStone(plantSet));
        }

        [Test]
        public void GroundPlantIds_FallBackToCoverOwnPlantSetWhenNoneGiven()
        {
            coverA.plantSet = plantSet;
            coverB.plantSet = plantSet;
            TerrainPalette palette = CreatePalette(coverB, coverA, null);

            Assert.AreEqual(new Vector4(-1f, 1f, 0f, -1f), palette.ResolveGroundPlantIdsDirtToStone(null));
        }

        private TerrainPalette CreatePalette(GrassCoverSettings grassCover, GrassCoverSettings forestCover, GrassCoverSettings stoneCover)
        {
            TerrainPalette palette = CreateTracked<TerrainPalette>();
            palette.grass.grassCover = grassCover;
            palette.forest.grassCover = forestCover;
            palette.stone.grassCover = stoneCover;
            return palette;
        }

        private GrassCoverSettings CreateGrowableCover(string coverName)
        {
            GrassCoverSettings cover = CreateTracked<GrassCoverSettings>();
            cover.name = coverName;
            cover.cardsPerSquareMetre = 6f;
            cover.shapeSet = growableShapeSet;
            return cover;
        }

        private TObject CreateTracked<TObject>() where TObject : ScriptableObject
        {
            TObject created = ScriptableObject.CreateInstance<TObject>();
            createdObjects.Add(created);
            return created;
        }
    }
}
