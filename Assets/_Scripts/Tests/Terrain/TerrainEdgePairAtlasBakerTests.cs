using NUnit.Framework;
using UnityEngine;

namespace StitchPunk.Tests
{
    [TestFixture]
    public sealed class TerrainEdgePairAtlasBakerTests
    {
        const int SheetSize = 256;
        const int SheetCellSize = SheetSize / 4;

        // Alpha of a sheet pixel is exactly the case's corner quadrants (top-left bit 1, top-right 2, bottom-right 4, bottom-left 8).
        static Color32[] BuildQuadrantSheet()
        {
            Color32[] pixels = new Color32[SheetSize * SheetSize];
            for (int caseIndex = 0; caseIndex < 16; caseIndex++)
            {
                for (int cellY = 0; cellY < SheetCellSize; cellY++)
                {
                    for (int cellX = 0; cellX < SheetCellSize; cellX++)
                    {
                        bool rightHalf = cellX >= SheetCellSize / 2;
                        bool bottomHalf = cellY >= SheetCellSize / 2;
                        int bit = bottomHalf ? (rightHalf ? 4 : 8) : (rightHalf ? 2 : 1);
                        byte alpha = (caseIndex & bit) != 0 ? (byte)255 : (byte)0;
                        int pixelX = (caseIndex % 4) * SheetCellSize + cellX;
                        int pixelY = (caseIndex / 4) * SheetCellSize + cellY;
                        pixels[pixelY * SheetSize + pixelX] = new Color32(200, 200, 200, alpha);
                    }
                }
            }
            return pixels;
        }

        // Revert test: in TerrainEdgePairSetTemplateWriter.SilhouetteMargin change `case 15: return 1f;` to `return -1f;` and it fails.
        [Test]
        public void GeneratedTemplateBakesAsIsAndAlphaMatchesCornerBits()
        {
            const int TemplateSize = 1024;
            const int TemplateCellSize = TemplateSize / 4;
            Color32[] templatePixels = TerrainEdgePairSetTemplateWriter.BuildValidTemplatePixelsFromTop(TemplateSize);
            Color32[] atlasPixels = TerrainEdgePairAtlasBaker.BuildAtlasPixels(templatePixels, TemplateSize, TemplateSize, out string problem);
            Assert.IsNotNull(atlasPixels, problem);

            float[] cornerU = { 0.1f, 0.9f, 0.9f, 0.1f };
            float[] cornerV = { 0.1f, 0.1f, 0.9f, 0.9f };
            for (int caseIndex = 0; caseIndex < 16; caseIndex++)
            {
                for (int corner = 0; corner < 4; corner++)
                {
                    int pixelX = (caseIndex % 4) * TemplateCellSize + (int)(cornerU[corner] * TemplateCellSize);
                    int pixelY = (caseIndex / 4) * TemplateCellSize + (int)(cornerV[corner] * TemplateCellSize);
                    bool expectedInside = (caseIndex & (1 << corner)) != 0;
                    Assert.AreEqual(expectedInside, templatePixels[pixelY * TemplateSize + pixelX].a == 255, "case " + caseIndex + " corner " + corner);
                }
            }
        }

        [Test]
        public void EveryCaseAndVariantCoversExactlyItsCornerBits()
        {
            Color32[] atlas = TerrainEdgePairAtlasBaker.BuildAtlasPixels(BuildQuadrantSheet(), SheetSize, SheetSize, out string problem);
            Assert.IsNull(problem);
            Assert.IsNotNull(atlas);
            float[] quadrantCentreX = { 0.25f, 0.75f, 0.75f, 0.25f };
            float[] quadrantCentreZ = { 0.75f, 0.75f, 0.25f, 0.25f };
            int[] cornerBits = { 1, 2, 4, 8 };
            for (int variant = 0; variant < 2; variant++)
            {
                for (int caseIndex = 0; caseIndex < 16; caseIndex++)
                {
                    for (int corner = 0; corner < 4; corner++)
                    {
                        TerrainEdgeTileCases.AtlasPixelFor(caseIndex, variant, quadrantCentreX[corner], quadrantCentreZ[corner], out int pixelX, out int pixelYFromTop);
                        bool covered = atlas[pixelYFromTop * TerrainEdgePairAtlasBaker.AtlasWidthPixels + pixelX].r > 127;
                        Assert.AreEqual((caseIndex & cornerBits[corner]) != 0, covered, "case " + caseIndex + " variant " + variant + " corner bit " + cornerBits[corner]);
                    }
                }
            }
        }

        [Test]
        public void SheetThatIsNotSquareIsRefusedInPlainWords()
        {
            Color32[] atlas = TerrainEdgePairAtlasBaker.BuildAtlasPixels(new Color32[256 * 128], 256, 128, out string problem);
            Assert.IsNull(atlas);
            StringAssert.Contains("square", problem);
        }

        [Test]
        public void SheetWhoseFullCaseIsNotFilledIsRefused()
        {
            Color32[] sheet = BuildQuadrantSheet();
            for (int cellY = 0; cellY < SheetCellSize; cellY++)
                for (int cellX = 0; cellX < SheetCellSize; cellX++)
                    sheet[(3 * SheetCellSize + cellY) * SheetSize + 3 * SheetCellSize + cellX].a = 0;
            Assert.IsNull(TerrainEdgePairAtlasBaker.BuildAtlasPixels(sheet, SheetSize, SheetSize, out string problem));
            StringAssert.Contains("Case 15", problem);
        }
    }
}
