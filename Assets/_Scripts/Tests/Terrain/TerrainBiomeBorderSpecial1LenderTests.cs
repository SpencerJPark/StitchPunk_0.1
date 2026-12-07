using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace StitchPunk.Tests
{
    public class TerrainBiomeBorderSpecial1LenderTests
    {
        readonly List<Object> createdObjects = new List<Object>();

        [TearDown]
        public void DestroyCreatedObjects()
        {
            foreach (Object createdObject in createdObjects) Object.DestroyImmediate(createdObject);
            createdObjects.Clear();
        }

        TerrainPalette CreatePalette(bool hasSpecial1Texture)
        {
            TerrainPalette palette = ScriptableObject.CreateInstance<TerrainPalette>();
            createdObjects.Add(palette);
            if (hasSpecial1Texture)
            {
                Texture2D texture = new Texture2D(2, 2);
                createdObjects.Add(texture);
                palette.special1.layerTexture = texture;
            }
            return palette;
        }

        [Test]
        public void SecondOtherPaletteLendsWhenOnlyItHasSpecial1()
        {
            TerrainPalette own = CreatePalette(false);
            TerrainPalette first = CreatePalette(false);
            TerrainPalette second = CreatePalette(true);
            Assert.AreSame(second, TerrainBiomeBorderBaker.PaletteLendingSpecial1(own, first, second));
        }

        [Test]
        public void FirstOtherPaletteWinsWhenBothHaveSpecial1()
        {
            TerrainPalette own = CreatePalette(false);
            TerrainPalette first = CreatePalette(true);
            TerrainPalette second = CreatePalette(true);
            Assert.AreSame(first, TerrainBiomeBorderBaker.PaletteLendingSpecial1(own, first, second));
        }

        [Test]
        public void NoBorrowWhenOwnPaletteHasSpecial1()
        {
            TerrainPalette own = CreatePalette(true);
            TerrainPalette first = CreatePalette(true);
            Assert.IsNull(TerrainBiomeBorderBaker.PaletteLendingSpecial1(own, first, null));
        }

        [Test]
        public void NoBorrowWhenNoPaletteHasSpecial1()
        {
            TerrainPalette own = CreatePalette(false);
            TerrainPalette first = CreatePalette(false);
            TerrainPalette second = CreatePalette(false);
            Assert.IsNull(TerrainBiomeBorderBaker.PaletteLendingSpecial1(own, first, second));
        }
    }
}
