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
    }
}
