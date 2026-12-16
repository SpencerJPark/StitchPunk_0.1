using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace StitchPunk.Tests
{
    [TestFixture]
    public sealed class GroundPlantSetTests
    {
        private readonly List<Object> createdObjects = new List<Object>();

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
        public void LayoutUsesLargestSpriteAsSliceAndStacksPlantsInOrder()
        {
            GroundPlantSet.AtlasLayout layout = GroundPlantSet.ComputeLayout(
                new[] { new Vector2Int(24, 24), new Vector2Int(64, 192) },
                new[] { 2, 3 },
                new[] { 1, 0 });

            Assert.AreEqual(64, layout.sliceWidth);
            Assert.AreEqual(192, layout.sliceHeight);
            Assert.AreEqual(6, layout.totalSliceCount);
            Assert.AreEqual(0, layout.rows[0].sliceStart);
            Assert.AreEqual(3, layout.rows[1].sliceStart);
            Assert.AreEqual(0.375f, layout.rows[0].uvScale.x, 1e-6f);
            Assert.AreEqual(0.125f, layout.rows[0].uvScale.y, 1e-6f);
            Assert.AreEqual(1f, layout.rows[1].uvScale.x, 1e-6f);
            Assert.AreEqual(1f, layout.rows[1].uvScale.y, 1e-6f);
            Assert.AreEqual(2, layout.rows[0].shapeSliceCount);
            Assert.AreEqual(1, layout.rows[0].accentSliceCount);
            Assert.AreEqual(3, layout.rows[1].shapeSliceCount);
            Assert.AreEqual(0, layout.rows[1].accentSliceCount);
        }

        [Test]
        public void SingleSmallPlantFillsItsOwnSlice()
        {
            GroundPlantSet.AtlasLayout layout = GroundPlantSet.ComputeLayout(
                new[] { new Vector2Int(24, 24) }, new[] { 1 }, new[] { 0 });

            Assert.AreEqual(24, layout.sliceWidth);
            Assert.AreEqual(24, layout.sliceHeight);
            Assert.AreEqual(1f, layout.rows[0].uvScale.x, 1e-6f);
            Assert.AreEqual(1f, layout.rows[0].uvScale.y, 1e-6f);
        }

        [Test]
        public void SpriteCopyOriginCentresHorizontallyOnTheBottomRow()
        {
            Assert.AreEqual(new Vector2Int(20, 0), GroundPlantSet.SpriteCopyOrigin(new Vector2Int(24, 24), 64));
            Assert.AreEqual(new Vector2Int(0, 0), GroundPlantSet.SpriteCopyOrigin(new Vector2Int(64, 192), 64));
        }

        [Test]
        public void TryGetRowFindsTheRowOfTheMatchingCoverOnly()
        {
            GrassCoverSettings firstCover = CreateTracked<GrassCoverSettings>();
            GrassCoverSettings secondCover = CreateTracked<GrassCoverSettings>();
            GrassCoverSettings strangerCover = CreateTracked<GrassCoverSettings>();
            GrassCoverSettings copyOfSecondCover = CreateTracked<GrassCoverSettings>();
            // Covers also match by name, because a player build loads two copies of each one.
            firstCover.name = "FirstCover";
            secondCover.name = "SecondCover";
            strangerCover.name = "StrangerCover";
            copyOfSecondCover.name = "SecondCover";
            GroundPlantSet plantSet = CreateTracked<GroundPlantSet>();
            plantSet.covers = new[] { firstCover, secondCover };
            plantSet.rows = new[]
            {
                new GroundPlantSet.PlantRow { sliceStart = 0, shapeSliceCount = 2 },
                new GroundPlantSet.PlantRow { sliceStart = 2, shapeSliceCount = 5 },
            };

            Texture2DArray atlas = new Texture2DArray(1, 1, 1, TextureFormat.RGBA32, false);
            createdObjects.Add(atlas);
            plantSet.builtAtlas = atlas;

            Assert.IsTrue(plantSet.TryGetRow(secondCover, out GroundPlantSet.PlantRow secondRow));
            Assert.AreEqual(2, secondRow.sliceStart);
            Assert.AreEqual(5, secondRow.shapeSliceCount);
            Assert.IsFalse(plantSet.TryGetRow(strangerCover, out GroundPlantSet.PlantRow _));
            Assert.IsTrue(plantSet.TryGetRow(copyOfSecondCover, out GroundPlantSet.PlantRow copiedRow));
            Assert.AreEqual(2, copiedRow.sliceStart);

            plantSet.builtAtlas = null;
            Assert.IsFalse(plantSet.TryGetRow(secondCover, out GroundPlantSet.PlantRow _));
        }

        private TObject CreateTracked<TObject>() where TObject : ScriptableObject
        {
            TObject created = ScriptableObject.CreateInstance<TObject>();
            createdObjects.Add(created);
            return created;
        }
    }
}
