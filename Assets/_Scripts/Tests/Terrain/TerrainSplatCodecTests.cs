using System;
using NUnit.Framework;
using UnityEngine;

namespace StitchPunk.Tests
{
    [TestFixture]
    public sealed class TerrainSplatCodecTests
    {
        private const int Resolution = 128;
        private const float TileSizeMetres = 100f;
        private const int StampRadiusTexels = 9;
        private const int SmallResolution = 64;
        private const float SmallTileSizeMetres = 32f;

        [Test]
        public void RegionEncodeAfterABrushStamp_EqualsTheFullEncodeEverywhere()
        {
            System.Random random = new System.Random(11);
            Color32[] mask = TerrainSplatCodec.CreateFilledMask(Resolution, TerrainSplatLayer.Dirt);
            for (int discIndex = 0; discIndex < 4; discIndex++)
            {
                StampDisc(mask, random.Next(0, Resolution), random.Next(0, Resolution), 12 + random.Next(0, 10), RandomLayer(random));
            }

            Color32[] signedDistanceField = TerrainSplatCodec.EncodeSignedDistanceField(mask, Resolution, TileSizeMetres);

            Vector2Int[] stampCentres = new Vector2Int[]
            {
                new Vector2Int(random.Next(20, 100), random.Next(20, 100)),
                new Vector2Int(2, 3),
                new Vector2Int(random.Next(20, 100), random.Next(20, 100)),
                new Vector2Int(random.Next(20, 100), random.Next(20, 100)),
                new Vector2Int(60, 60)
            };

            for (int stampIndex = 0; stampIndex < stampCentres.Length; stampIndex++)
            {
                Vector2Int centre = stampCentres[stampIndex];
                if (stampIndex == 4)
                    centre = new Vector2Int(stampCentres[2].x + 5, stampCentres[2].y + 4);

                StampDisc(mask, centre.x, centre.y, StampRadiusTexels, RandomLayer(random));
                int minX = Mathf.Max(0, centre.x - StampRadiusTexels);
                int minY = Mathf.Max(0, centre.y - StampRadiusTexels);
                int maxX = Mathf.Min(Resolution - 1, centre.x + StampRadiusTexels);
                int maxY = Mathf.Min(Resolution - 1, centre.y + StampRadiusTexels);
                RectInt dirtyTexels = new RectInt(minX, minY, maxX - minX + 1, maxY - minY + 1);

                TerrainSplatCodec.EncodeSignedDistanceFieldRegion(mask, Resolution, TileSizeMetres, dirtyTexels, signedDistanceField);

                Color32[] expected = TerrainSplatCodec.EncodeSignedDistanceField(mask, Resolution, TileSizeMetres);
                for (int texelIndex = 0; texelIndex < expected.Length; texelIndex++)
                {
                    Color32 actualTexel = signedDistanceField[texelIndex];
                    Color32 expectedTexel = expected[texelIndex];
                    bool matches = actualTexel.r == expectedTexel.r && actualTexel.g == expectedTexel.g
                        && actualTexel.b == expectedTexel.b && actualTexel.a == expectedTexel.a;
                    Assert.IsTrue(matches,
                        "Stamp " + stampIndex + " texel (" + (texelIndex % Resolution) + ", " + (texelIndex / Resolution)
                        + ") region " + actualTexel + " vs full " + expectedTexel);
                }
            }
        }

        [Test]
        public void RegionEncodeWithAnEmptyRect_ChangesNothing()
        {
            System.Random random = new System.Random(11);
            Color32[] mask = TerrainSplatCodec.CreateFilledMask(Resolution, TerrainSplatLayer.Dirt);
            StampDisc(mask, 50, 50, 20, TerrainSplatLayer.Forest);
            Color32[] signedDistanceField = TerrainSplatCodec.EncodeSignedDistanceField(mask, Resolution, TileSizeMetres);
            Color32[] snapshot = (Color32[])signedDistanceField.Clone();

            StampDisc(mask, 70, 70, StampRadiusTexels, RandomLayer(random));
            TerrainSplatCodec.EncodeSignedDistanceFieldRegion(mask, Resolution, TileSizeMetres, new RectInt(60, 60, 0, 10), signedDistanceField);

            for (int texelIndex = 0; texelIndex < snapshot.Length; texelIndex++)
            {
                Color32 actualTexel = signedDistanceField[texelIndex];
                Color32 expectedTexel = snapshot[texelIndex];
                bool matches = actualTexel.r == expectedTexel.r && actualTexel.g == expectedTexel.g
                    && actualTexel.b == expectedTexel.b && actualTexel.a == expectedTexel.a;
                Assert.IsTrue(matches, "Texel " + texelIndex + " changed under an empty rect");
            }
        }

        [Test]
        public void MaskWithNoWhiteTexel_EncodesAlpha255AtEveryTexel()
        {
            Color32[] mask = TerrainSplatCodec.CreateFilledMask(SmallResolution, TerrainSplatLayer.Dirt);
            FillSquare(mask, 4, 4, 20, TerrainSplatLayer.Grass);
            FillSquare(mask, 30, 8, 12, TerrainSplatLayer.Forest);
            FillSquare(mask, 20, 36, 16, TerrainSplatLayer.Stone);

            Color32[] signedDistanceField = TerrainSplatCodec.EncodeSignedDistanceField(mask, SmallResolution, SmallTileSizeMetres);

            for (int texelIndex = 0; texelIndex < signedDistanceField.Length; texelIndex++)
                Assert.AreEqual(255, signedDistanceField[texelIndex].a, "Texel " + texelIndex + " alpha");
        }

        [Test]
        public void WhiteSquareInGrass_ReadsAsSpecial1InAlphaAndNotAsGrassInRed()
        {
            Color32[] mask = TerrainSplatCodec.CreateFilledMask(SmallResolution, TerrainSplatLayer.Grass);
            const int SquareMin = 24;
            const int SquareSide = 16;
            FillSquare(mask, SquareMin, SquareMin, SquareSide, TerrainSplatLayer.Special1);

            Color32[] signedDistanceField = TerrainSplatCodec.EncodeSignedDistanceField(mask, SmallResolution, SmallTileSizeMetres);

            int centreTexelIndex = (SquareMin + SquareSide / 2) * SmallResolution + SquareMin + SquareSide / 2;
            Assert.Less(signedDistanceField[centreTexelIndex].a, 64, "Special1 centre alpha");
            Assert.Less(signedDistanceField[centreTexelIndex].r, 128, "White must not read as grass");

            int farTexelIndex = (SquareMin + SquareSide / 2) * SmallResolution + 2;
            Assert.AreEqual(255, signedDistanceField[farTexelIndex].a, "Alpha beyond the range from the square");

            int borderRow = SquareMin + SquareSide / 2;
            int insideBorderIndex = borderRow * SmallResolution + SquareMin;
            int outsideBorderIndex = borderRow * SmallResolution + SquareMin - 1;
            Assert.LessOrEqual(signedDistanceField[insideBorderIndex].a, 127, "Inside texel beside the border");
            Assert.GreaterOrEqual(signedDistanceField[outsideBorderIndex].a, 128, "Outside texel beside the border");
        }

        [Test]
        public void Special1LayerColour_IsASpecial1TexelAndNoOtherLayerColourIs()
        {
            Assert.IsTrue(TerrainSplatCodec.IsSpecial1Texel(TerrainSplatCodec.ColourOfLayer(TerrainSplatLayer.Special1)));
            Assert.IsFalse(TerrainSplatCodec.IsSpecial1Texel(TerrainSplatCodec.ColourOfLayer(TerrainSplatLayer.Dirt)));
            Assert.IsFalse(TerrainSplatCodec.IsSpecial1Texel(TerrainSplatCodec.ColourOfLayer(TerrainSplatLayer.Grass)));
            Assert.IsFalse(TerrainSplatCodec.IsSpecial1Texel(TerrainSplatCodec.ColourOfLayer(TerrainSplatLayer.Forest)));
            Assert.IsFalse(TerrainSplatCodec.IsSpecial1Texel(TerrainSplatCodec.ColourOfLayer(TerrainSplatLayer.Stone)));
        }

        private static void FillSquare(Color32[] mask, int minX, int minY, int side, TerrainSplatLayer layer)
        {
            Color32 colour = TerrainSplatCodec.ColourOfLayer(layer);
            for (int texelY = minY; texelY < minY + side; texelY++)
            {
                for (int texelX = minX; texelX < minX + side; texelX++)
                    mask[texelY * SmallResolution + texelX] = colour;
            }
        }

        private static TerrainSplatLayer RandomLayer(System.Random random)
        {
            return (TerrainSplatLayer)random.Next(0, 4);
        }

        private static void StampDisc(Color32[] mask, int centreX, int centreY, int radiusTexels, TerrainSplatLayer layer)
        {
            Color32 colour = TerrainSplatCodec.ColourOfLayer(layer);
            int radiusSquared = radiusTexels * radiusTexels;
            for (int texelY = Mathf.Max(0, centreY - radiusTexels); texelY <= Mathf.Min(Resolution - 1, centreY + radiusTexels); texelY++)
            {
                for (int texelX = Mathf.Max(0, centreX - radiusTexels); texelX <= Mathf.Min(Resolution - 1, centreX + radiusTexels); texelX++)
                {
                    int deltaX = texelX - centreX;
                    int deltaY = texelY - centreY;
                    if (deltaX * deltaX + deltaY * deltaY <= radiusSquared)
                        mask[texelY * Resolution + texelX] = colour;
                }
            }
        }
    }
}
