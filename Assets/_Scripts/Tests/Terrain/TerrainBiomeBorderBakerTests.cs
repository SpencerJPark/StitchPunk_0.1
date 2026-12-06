using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace StitchPunk.Tests
{
    public class TerrainBiomeBorderBakerTests
    {
        const int MaskResolution = 64;

        [Test]
        public void SecondBiomeMaskIsRedExactlyWhereTheLookupSaysAnotherBiomeOwnsTheGround()
        {
            List<TerrainBiome> biomes = new List<TerrainBiome>();
            for (int biomeIndex = 0; biomeIndex < 3; biomeIndex++) biomes.Add(ScriptableObject.CreateInstance<TerrainBiome>());
            try
            {
                bool borderTileFound = false;
                for (int seed = 1; seed <= 40 && !borderTileFound; seed++)
                {
                    for (int coordinateX = -2; coordinateX <= 2 && !borderTileFound; coordinateX++)
                    {
                        Vector2Int coordinate = new Vector2Int(coordinateX, 0);
                        TerrainBiome tileBiome;
                        TerrainBiome secondBiome;
                        Color32[] mask = TerrainBiomeBorderBaker.BuildSecondBiomeMask(biomes, seed, coordinate, MaskResolution, out tileBiome, out secondBiome);
                        if (secondBiome == null) continue;
                        borderTileFound = true;

                        Assert.AreNotSame(tileBiome, secondBiome);
                        float texelSizeMetres = TerrainTile.TileSizeMetres / MaskResolution;
                        int redTexels = 0;
                        for (int texelZ = 0; texelZ < MaskResolution; texelZ++)
                        {
                            for (int texelX = 0; texelX < MaskResolution; texelX++)
                            {
                                Vector2 texelWorld = new Vector2(
                                    coordinate.x * TerrainTile.TileSizeMetres - TerrainTile.TileSizeMetres * 0.5f + (texelX + 0.5f) * texelSizeMetres,
                                    coordinate.y * TerrainTile.TileSizeMetres - TerrainTile.TileSizeMetres * 0.5f + (texelZ + 0.5f) * texelSizeMetres);
                                bool lookupSaysOtherBiome = !ReferenceEquals(TerrainBiomeLookup.BiomeAt(biomes, seed, texelWorld).biome, tileBiome);
                                Color32 maskTexel = mask[texelZ * MaskResolution + texelX];
                                bool maskIsRed = maskTexel.r > 127 || maskTexel.g > 127;
                                Assert.AreEqual(lookupSaysOtherBiome, maskIsRed, "texel " + texelX + ", " + texelZ);
                                if (maskIsRed) redTexels++;
                            }
                        }
                        Assert.Greater(redTexels, 0);
                        Assert.Less(redTexels, MaskResolution * MaskResolution, "the tile's own biome must own its centre");
                    }
                }
                Assert.IsTrue(borderTileFound, "no tile with a biome border in 40 seeds");
            }
            finally
            {
                foreach (TerrainBiome biome in biomes) Object.DestroyImmediate(biome);
            }
        }

        [Test]
        public void SecondOtherBiomeOnlyFillsGreenAndNeverOverlapsRed()
        {
            List<TerrainBiome> biomes = new List<TerrainBiome>();
            for (int biomeIndex = 0; biomeIndex < 4; biomeIndex++) biomes.Add(ScriptableObject.CreateInstance<TerrainBiome>());
            try
            {
                for (int seed = 1; seed <= 200; seed++)
                {
                    for (int coordinateX = -3; coordinateX <= 3; coordinateX++)
                    {
                        for (int coordinateZ = -3; coordinateZ <= 3; coordinateZ++)
                        {
                            Vector2 tileCentreWorld = new Vector2(coordinateX * TerrainTile.TileSizeMetres, coordinateZ * TerrainTile.TileSizeMetres);
                            Vector2 regionMin = tileCentreWorld - new Vector2(TerrainTile.TileSizeMetres, TerrainTile.TileSizeMetres) * 0.5f;
                            TerrainBiome referenceBiome = TerrainBiomeLookup.BiomeAt(biomes, seed, tileCentreWorld).biome;
                            TerrainBiome firstOtherBiome;
                            TerrainBiome secondOtherBiome;
                            Color32[] mask = TerrainBiomeBorderBaker.BuildOtherBiomeMasks(biomes, seed, regionMin, TerrainTile.TileSizeMetres, MaskResolution,
                                referenceBiome, out firstOtherBiome, out secondOtherBiome);
                            if (secondOtherBiome == null) continue;

                            float texelSizeMetres = TerrainTile.TileSizeMetres / MaskResolution;
                            int greenTexels = 0;
                            for (int texelZ = 0; texelZ < MaskResolution; texelZ++)
                            {
                                for (int texelX = 0; texelX < MaskResolution; texelX++)
                                {
                                    Color32 maskTexel = mask[texelZ * MaskResolution + texelX];
                                    Assert.IsFalse(maskTexel.r > 127 && maskTexel.g > 127, "texel " + texelX + ", " + texelZ);
                                    if (maskTexel.g <= 127) continue;
                                    greenTexels++;
                                    Vector2 texelWorld = regionMin + new Vector2((texelX + 0.5f) * texelSizeMetres, (texelZ + 0.5f) * texelSizeMetres);
                                    Assert.IsTrue(ReferenceEquals(TerrainBiomeLookup.BiomeAt(biomes, seed, texelWorld).biome, secondOtherBiome));
                                }
                            }
                            Assert.Greater(greenTexels, 0);
                            return;
                        }
                    }
                }
                Assert.Inconclusive("no tile with two other biomes in 200 seeds and tiles -3..3");
            }
            finally
            {
                foreach (TerrainBiome biome in biomes) Object.DestroyImmediate(biome);
            }
        }

        [Test]
        public void TintedOwnGroundScaledByTheRatioEqualsTheNeighbourTintedGround()
        {
            Color ownAverage = new Color(0.4f, 0.5f, 0.2f, 1f) * new Color(1f, 1f, 1f, 1f);
            Color otherAverage = new Color(0.4f, 0.5f, 0.2f, 1f) * new Color(0.5f, 0.8f, 1f, 1f);
            Vector4 ratio = TerrainBiomeBorderBaker.ColourRatioOfAverages(ownAverage, otherAverage);
            Assert.AreEqual(otherAverage.r, ownAverage.r * ratio.x, 0.0001f);
            Assert.AreEqual(otherAverage.g, ownAverage.g * ratio.y, 0.0001f);
            Assert.AreEqual(otherAverage.b, ownAverage.b * ratio.z, 0.0001f);
        }

        [Test]
        public void SameTextureWithDifferentTintStillGetsATintRatio()
        {
            Texture2D sharedTexture = new Texture2D(4, 4, TextureFormat.RGBA32, false, true);
            sharedTexture.SetPixels(new Color[16].Select(delegate (Color unused) { return Color.white; }).ToArray());
            sharedTexture.Apply();
            try
            {
                TerrainPaletteLayer ownLayer = new TerrainPaletteLayer { layerTexture = sharedTexture, tint = Color.white };
                TerrainPaletteLayer otherLayer = new TerrainPaletteLayer { layerTexture = sharedTexture, tint = new Color(0.5f, 0.5f, 0.5f, 1f) };
                Vector4 ratio = TerrainBiomeBorderBaker.ColourRatio(ownLayer, otherLayer);
                Assert.AreEqual(0.5f, ratio.x, 0.02f, "a differing tint must change the ratio even when both palettes share the texture");
            }
            finally
            {
                Object.DestroyImmediate(sharedTexture);
            }
        }
    }
}
