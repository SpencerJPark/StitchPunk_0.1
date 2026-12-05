#if UNITY_EDITOR
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace StitchPunk.Tests
{
    [TestFixture]
    public sealed class TerrainArtValidatorTests
    {
        private const int Size = 64;

        private static TerrainArtSlotDefinition CreateSlot(
            TerrainArtSizeRule sizeRule, int width, int height, bool tilesHorizontally, bool tilesVertically, bool needsAlpha)
        {
            TerrainArtSlotDefinition slot = new TerrainArtSlotDefinition();
            slot.id = TerrainArtSlotId.GroundLayerFill;
            slot.displayName = "Test slot";
            slot.folderName = "GroundFills";
            slot.width = width;
            slot.height = height;
            slot.sizeRule = sizeRule;
            slot.tilesHorizontally = tilesHorizontally;
            slot.tilesVertically = tilesVertically;
            slot.needsAlpha = needsAlpha;
            return slot;
        }

        private static Color32[] CreatePeriodicPixels(int width, int height)
        {
            Color32[] pixels = new Color32[width * height];
            for (int row = 0; row < height; row++)
            {
                for (int column = 0; column < width; column++)
                {
                    float wave = Mathf.Sin(column * 2f * Mathf.PI / width) + Mathf.Sin(row * 2f * Mathf.PI / height);
                    byte level = (byte)Mathf.RoundToInt(128f + wave * 30f);
                    pixels[row * width + column] = new Color32(level, level, level, 255);
                }
            }
            return pixels;
        }

        private static Color32[] CreateHorizontalRamp(int width, int height)
        {
            Color32[] pixels = new Color32[width * height];
            for (int row = 0; row < height; row++)
            {
                for (int column = 0; column < width; column++)
                {
                    byte level = (byte)(column * 255 / (width - 1));
                    pixels[row * width + column] = new Color32(level, level, level, 255);
                }
            }
            return pixels;
        }

        private static Color32[] CreateFlatWithMismatchedEdgeColumns(int width, int height)
        {
            Color32[] pixels = new Color32[width * height];
            for (int index = 0; index < pixels.Length; index++)
            {
                pixels[index] = new Color32(128, 128, 128, 255);
            }
            for (int row = 0; row < height; row++)
            {
                pixels[row * width] = new Color32(0, 0, 0, 255);
                pixels[row * width + width - 1] = new Color32(255, 255, 255, 255);
            }
            return pixels;
        }

        private static Color32[] CreateSolid(int width, int height, byte alpha)
        {
            Color32[] pixels = new Color32[width * height];
            for (int index = 0; index < pixels.Length; index++)
            {
                pixels[index] = new Color32(100, 100, 100, alpha);
            }
            return pixels;
        }

        [Test]
        public void SeamlesslyTilingFillAtTheRightSize_ReportsNoProblems()
        {
            TerrainArtSlotDefinition slot = CreateSlot(TerrainArtSizeRule.Exact, Size, Size, true, true, false);

            List<TerrainArtProblem> problems = TerrainArtValidator.Validate(slot, CreatePeriodicPixels(Size, Size), Size, Size);

            Assert.AreEqual(0, problems.Count);
        }

        [Test]
        public void WrongSize_ReportsOneProblemNamingTheActualAndTheRequiredSize()
        {
            TerrainArtSlotDefinition slot = CreateSlot(TerrainArtSizeRule.Exact, Size, Size, false, false, false);

            List<TerrainArtProblem> problems = TerrainArtValidator.Validate(slot, CreateSolid(32, Size, 255), 32, Size);

            Assert.AreEqual(1, problems.Count);
            StringAssert.Contains("32 x 64", problems[0].message);
            StringAssert.Contains("64 x 64", problems[0].message);
        }

        [Test]
        public void HorizontalRampThatDoesNotWrap_ReportsATilingProblemOnlyWhenTheSlotTilesHorizontally()
        {
            Color32[] ramp = CreateHorizontalRamp(Size, Size);
            TerrainArtSlotDefinition tilingSlot = CreateSlot(TerrainArtSizeRule.Exact, Size, Size, true, false, false);
            TerrainArtSlotDefinition nonTilingSlot = CreateSlot(TerrainArtSizeRule.Exact, Size, Size, false, false, false);

            Assert.AreEqual(1, TerrainArtValidator.Validate(tilingSlot, ramp, Size, Size).Count);
            Assert.AreEqual(0, TerrainArtValidator.Validate(nonTilingSlot, ramp, Size, Size).Count);
        }

        [Test]
        public void MismatchedLeftAndRightEdgeColumns_ReportATilingProblemOnlyWhenTheSlotTilesHorizontally()
        {
            Color32[] pixels = CreateFlatWithMismatchedEdgeColumns(Size, Size);
            TerrainArtSlotDefinition tilingSlot = CreateSlot(TerrainArtSizeRule.Exact, Size, Size, true, false, false);
            TerrainArtSlotDefinition nonTilingSlot = CreateSlot(TerrainArtSizeRule.Exact, Size, Size, false, false, false);

            List<TerrainArtProblem> problems = TerrainArtValidator.Validate(tilingSlot, pixels, Size, Size);

            Assert.AreEqual(1, problems.Count);
            StringAssert.Contains("does not tile", problems[0].message);
            Assert.AreEqual(0, TerrainArtValidator.Validate(nonTilingSlot, pixels, Size, Size).Count);
        }

        [Test]
        public void CutOutSlot_ReportsAProblemWhenEveryPixelIsOpaqueAndNoneWhenSomeAreTransparent()
        {
            TerrainArtSlotDefinition slot = CreateSlot(TerrainArtSizeRule.Exact, Size, Size, false, false, true);
            Color32[] withHole = CreateSolid(Size, Size, 255);
            withHole[10] = new Color32(0, 0, 0, 0);

            Assert.AreEqual(1, TerrainArtValidator.Validate(slot, CreateSolid(Size, Size, 255), Size, Size).Count);
            Assert.AreEqual(0, TerrainArtValidator.Validate(slot, withHole, Size, Size).Count);
        }

        [Test]
        public void LookUpTable_WidthMustBeTheHeightSquared()
        {
            TerrainArtSlotDefinition slot = CreateSlot(TerrainArtSizeRule.WidthIsHeightSquared, 1024, 32, false, false, false);

            Assert.AreEqual(1, TerrainArtValidator.Validate(slot, CreateSolid(1024, 64, 255), 1024, 64).Count);
            Assert.AreEqual(0, TerrainArtValidator.Validate(slot, CreateSolid(1024, 32, 255), 1024, 32).Count);
            Assert.AreEqual(0, TerrainArtValidator.Validate(slot, CreateSolid(256, 16, 255), 256, 16).Count);
        }

        [Test]
        public void AtMostSlot_AcceptsASmallerPictureAndRejectsALargerOne()
        {
            TerrainArtSlotDefinition slot = CreateSlot(TerrainArtSizeRule.AtMost, Size, Size, false, false, false);

            Assert.AreEqual(0, TerrainArtValidator.Validate(slot, CreateSolid(32, 16, 255), 32, 16).Count);
            Assert.AreEqual(1, TerrainArtValidator.Validate(slot, CreateSolid(128, 64, 255), 128, 64).Count);
        }

        [Test]
        public void AssetPathLookup_FindsTheSlotForItsFolderAndSplitsTheSharedRockReliefFolderByFileName()
        {
            TerrainArtSlotDefinition found;

            Assert.IsTrue(TerrainArtSlots.TryGetForAssetPath("Assets/Textures/Terrain/GroundFills/Fill_Dirt.png", out found));
            Assert.AreEqual(TerrainArtSlotId.GroundLayerFill, found.id);

            Assert.IsTrue(TerrainArtSlots.TryGetForAssetPath("Assets/Textures/Terrain/RockRelief/RockRelief_Normal.png", out found));
            Assert.AreEqual(TerrainArtSlotId.RockReliefNormal, found.id);
            Assert.IsTrue(TerrainArtSlots.TryGetForAssetPath("Assets/Textures/Terrain/RockRelief/RockRelief_Cavity.png", out found));
            Assert.AreEqual(TerrainArtSlotId.RockReliefCavity, found.id);
            Assert.IsTrue(TerrainArtSlots.TryGetForAssetPath("Assets/Textures/Terrain/RockRelief/RockRelief_TopWrap.png", out found));
            Assert.AreEqual(TerrainArtSlotId.RockReliefTopWrap, found.id);
        }

        [Test]
        public void AssetPathLookup_RejectsTemplatesAndPathsOutsideTheTerrainTextureRoot()
        {
            TerrainArtSlotDefinition found;

            Assert.IsFalse(TerrainArtSlots.TryGetForAssetPath("Assets/Textures/Terrain/_Templates/Template_GroundLayerFill.png", out found));
            Assert.IsNull(found);
            Assert.IsFalse(TerrainArtSlots.TryGetForAssetPath("Assets/Textures/Other/GroundFills/Fill_Dirt.png", out found));
        }
    }
}
#endif
