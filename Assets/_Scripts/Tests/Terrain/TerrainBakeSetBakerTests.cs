#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace StitchPunk.Tests
{
    [TestFixture]
    public sealed class TerrainBakeSetBakerTests
    {
        private const string TempFolder = "Assets/__TerrainBakeSetTests";
        private const int SliceSize = 8;

        private bool bakedFolderExistedBefore;
        private string bakedAssetPathToDelete;

        [SetUp]
        public void SetUp()
        {
            bakedFolderExistedBefore = AssetDatabase.IsValidFolder(TerrainArtSlots.BakedFolder);
            bakedAssetPathToDelete = null;
            if (AssetDatabase.IsValidFolder(TempFolder))
            {
                AssetDatabase.DeleteAsset(TempFolder);
            }
        }

        [TearDown]
        public void TearDown()
        {
            if (!string.IsNullOrEmpty(bakedAssetPathToDelete))
            {
                AssetDatabase.DeleteAsset(bakedAssetPathToDelete);
            }
            if (AssetDatabase.IsValidFolder(TempFolder))
            {
                AssetDatabase.DeleteAsset(TempFolder);
            }
            if (!bakedFolderExistedBefore && AssetDatabase.IsValidFolder(TerrainArtSlots.BakedFolder)
                && AssetDatabase.FindAssets(string.Empty, new string[] { TerrainArtSlots.BakedFolder }).Length == 0)
            {
                AssetDatabase.DeleteAsset(TerrainArtSlots.BakedFolder);
            }
        }

        private static Color32[] CreateSolid(int count, Color32 colour)
        {
            Color32[] pixels = new Color32[count];
            for (int index = 0; index < count; index++)
            {
                pixels[index] = colour;
            }
            return pixels;
        }

        private static Color32[] CreatePicture(int width, int height, int seed)
        {
            Color32[] pixels = new Color32[width * height];
            for (int row = 0; row < height; row++)
            {
                for (int column = 0; column < width; column++)
                {
                    pixels[row * width + column] = new Color32(
                        (byte)(column * 7 + seed), (byte)(row * 11 + seed), (byte)(seed * 3), 255);
                }
            }
            return pixels;
        }

        private static bool SameColour(Color32 first, Color32 second)
        {
            return first.r == second.r && first.g == second.g && first.b == second.b && first.a == second.a;
        }

        [Test]
        public void PackChannels_PutsEachChosenSourceChannelInItsOutputChannelAndFillsNullSourcesWithTheDefault()
        {
            int pixelCount = 16;
            Color32[] firstSource = CreateSolid(pixelCount, new Color32(10, 20, 30, 40));
            Color32[] secondSource = CreateSolid(pixelCount, new Color32(50, 60, 70, 80));
            Color32[][] sources = new Color32[][] { firstSource, secondSource, null, null };
            int[] sourceChannels = new int[] { 2, 0, 0, 0 };
            float[] defaults = new float[] { 0f, 0f, 1f, 0f };

            Color32[] packed = TerrainBakeSetBaker.PackChannels(sources, sourceChannels, defaults, 4, 4);

            Assert.AreEqual(pixelCount, packed.Length);
            for (int index = 0; index < pixelCount; index++)
            {
                Assert.IsTrue(SameColour(new Color32(30, 50, 255, 0), packed[index]), "pixel " + index);
            }
        }

        [Test]
        public void LayOutAtlas_PlacesEveryPictureInsideTheAtlasWithoutOverlapAndCopiesItsPixelsWithEdgeGutters()
        {
            int gutter = 2;
            List<Vector2Int> sizes = new List<Vector2Int> { new Vector2Int(20, 10), new Vector2Int(30, 40), new Vector2Int(50, 30) };
            List<Color32[]> pictures = new List<Color32[]>();
            for (int index = 0; index < sizes.Count; index++)
            {
                pictures.Add(CreatePicture(sizes[index].x, sizes[index].y, 5 + index * 40));
            }
            List<Rect> uvRects = new List<Rect>();

            int atlasWidth;
            int atlasHeight;
            Color32[] atlas = TerrainBakeSetBaker.LayOutAtlas(pictures, sizes, gutter, out atlasWidth, out atlasHeight, uvRects);

            Assert.AreEqual(atlasWidth * atlasHeight, atlas.Length);
            Assert.AreEqual(3, uvRects.Count);
            RectInt[] pixelRects = new RectInt[3];
            for (int index = 0; index < 3; index++)
            {
                pixelRects[index] = new RectInt(
                    Mathf.RoundToInt(uvRects[index].x * atlasWidth), Mathf.RoundToInt(uvRects[index].y * atlasHeight),
                    Mathf.RoundToInt(uvRects[index].width * atlasWidth), Mathf.RoundToInt(uvRects[index].height * atlasHeight));
                Assert.AreEqual(sizes[index].x, pixelRects[index].width);
                Assert.AreEqual(sizes[index].y, pixelRects[index].height);
                Assert.GreaterOrEqual(pixelRects[index].xMin, 0);
                Assert.GreaterOrEqual(pixelRects[index].yMin, 0);
                Assert.LessOrEqual(pixelRects[index].xMax, atlasWidth);
                Assert.LessOrEqual(pixelRects[index].yMax, atlasHeight);
            }
            for (int first = 0; first < 3; first++)
            {
                for (int second = first + 1; second < 3; second++)
                {
                    Assert.IsFalse(pixelRects[first].Overlaps(pixelRects[second]), "cells " + first + " and " + second + " overlap");
                }
            }

            for (int index = 0; index < 3; index++)
            {
                int width = sizes[index].x;
                int height = sizes[index].y;
                RectInt cell = pixelRects[index];
                int[][] probes = new int[][]
                {
                    new int[] { 0, 0 }, new int[] { width - 1, 0 }, new int[] { 0, height - 1 },
                    new int[] { width - 1, height - 1 }, new int[] { width / 2, height / 2 }
                };
                for (int probe = 0; probe < probes.Length; probe++)
                {
                    int column = probes[probe][0];
                    int row = probes[probe][1];
                    Assert.IsTrue(SameColour(pictures[index][row * width + column], atlas[(cell.y + row) * atlasWidth + cell.x + column]),
                        "picture " + index + " pixel " + column + "," + row);
                }
                Assert.IsTrue(SameColour(pictures[index][0], atlas[(cell.y - 1) * atlasWidth + cell.x - 1]), "picture " + index + " lower-left gutter");
                Assert.IsTrue(SameColour(pictures[index][width - 1], atlas[(cell.y - 1) * atlasWidth + cell.x + width]), "picture " + index + " lower-right gutter");
                Assert.IsTrue(SameColour(pictures[index][(height - 1) * width], atlas[(cell.y + height) * atlasWidth + cell.x - 1]), "picture " + index + " upper-left gutter");
            }
        }

        [Test]
        public void SheetColumnsFor_WrapsToRowsOnlyWhenTheSheetWouldPassEightThousandPixels()
        {
            Assert.AreEqual(5, TerrainBakeSetBaker.SheetColumnsFor(5, 1024));
            Assert.AreEqual(8, TerrainBakeSetBaker.SheetColumnsFor(12, 1024));
            Assert.AreEqual(1, TerrainBakeSetBaker.SheetColumnsFor(1, 1024));
        }

        [Test]
        public void ResampleNearestOrBox_ReturnsTheSourceAtTheSameSizeAndBoxAveragesWhenHalving()
        {
            Color32[] checker = new Color32[16];
            for (int row = 0; row < 4; row++)
            {
                for (int column = 0; column < 4; column++)
                {
                    byte level = (byte)(((row + column) % 2 == 0) ? 0 : 255);
                    checker[row * 4 + column] = new Color32(level, level, level, 255);
                }
            }

            Color32[] same = TerrainBakeSetBaker.ResampleNearestOrBox(checker, 4, 4, 4, 4);
            Color32[] halved = TerrainBakeSetBaker.ResampleNearestOrBox(checker, 4, 4, 2, 2);

            Assert.AreEqual(16, same.Length);
            for (int index = 0; index < 16; index++)
            {
                Assert.IsTrue(SameColour(checker[index], same[index]), "pixel " + index);
            }
            Assert.AreEqual(4, halved.Length);
            for (int index = 0; index < 4; index++)
            {
                Assert.AreEqual(127, halved[index].r, 1);
                Assert.AreEqual(127, halved[index].g, 1);
                Assert.AreEqual(127, halved[index].b, 1);
                Assert.AreEqual(255, halved[index].a);
            }
        }

        private static Texture2D WriteSolidPngAndImport(string assetPath, Color32 colour)
        {
            Texture2D texture = new Texture2D(SliceSize, SliceSize, TextureFormat.RGBA32, false);
            texture.SetPixels32(CreateSolid(SliceSize * SliceSize, colour));
            texture.Apply();
            byte[] pngBytes = texture.EncodeToPNG();
            Object.DestroyImmediate(texture);
            File.WriteAllBytes(assetPath, pngBytes);
            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
            TextureImporter importer = (TextureImporter)AssetImporter.GetAtPath(assetPath);
            importer.isReadable = true;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.mipmapEnabled = false;
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
        }

        // Reads the baked PNG sheet from disk (no GPU): slice index = row * columns + column, sheet row 0 is the top.
        private static Color32[] ReadSlice(string sheetPath, int sliceCount, int slice)
        {
            Texture2D sheet = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            try
            {
                Assert.IsTrue(sheet.LoadImage(File.ReadAllBytes(sheetPath)), "sheet png failed to load");
                Color32[] sheetPixels = sheet.GetPixels32();
                int columns = TerrainBakeSetBaker.SheetColumnsFor(sliceCount, SliceSize);
                int rows = (sliceCount + columns - 1) / columns;
                Assert.AreEqual(columns * SliceSize, sheet.width, "sheet width");
                Assert.AreEqual(rows * SliceSize, sheet.height, "sheet height");
                int sliceColumn = slice % columns;
                int sliceRow = slice / columns;
                int originX = sliceColumn * SliceSize;
                int originY = (rows - 1 - sliceRow) * SliceSize;
                Color32[] result = new Color32[SliceSize * SliceSize];
                for (int row = 0; row < SliceSize; row++)
                {
                    Array.Copy(sheetPixels, (originY + row) * sheet.width + originX, result, row * SliceSize, SliceSize);
                }
                return result;
            }
            finally
            {
                Object.DestroyImmediate(sheet);
            }
        }

        private static string Describe(Color32 colour)
        {
            return "(" + colour.r + "," + colour.g + "," + colour.b + "," + colour.a + ")";
        }

        private static void AssertSliceIsSolid(string sheetPath, int sliceCount, int slice, Color32 expected)
        {
            Color32[] pixels = ReadSlice(sheetPath, sliceCount, slice);
            Assert.AreEqual(SliceSize * SliceSize, pixels.Length);
            for (int index = 0; index < pixels.Length; index++)
            {
                Assert.IsTrue(SameColour(expected, pixels[index]),
                    "slice " + slice + " pixel " + index + " expected " + Describe(expected) + " actual " + Describe(pixels[index]));
            }
        }

        private static void AssertImportedArrayShape(string assetPath, int expectedDepth)
        {
            Texture2DArray imported = AssetDatabase.LoadMainAssetAtPath(assetPath) as Texture2DArray;
            Assert.IsNotNull(imported, "imported main asset is not a Texture2DArray");
            Assert.AreEqual(expectedDepth, imported.depth, "array depth");
            Assert.AreEqual(SliceSize, imported.width, "array width");
            Assert.AreEqual(SliceSize, imported.height, "array height");
        }

        [Test]
        public void TextureArraySet_RoundTripsAndReplacingOneSourceChangesOnlyItsSliceInTheSameAsset()
        {
            AssetDatabase.CreateFolder("Assets", "__TerrainBakeSetTests");
            Color32[] colours = new Color32[] { new Color32(200, 10, 10, 255), new Color32(10, 200, 10, 255), new Color32(10, 10, 200, 255) };
            string[] sourcePaths = new string[3];
            TerrainBakeSet set = ScriptableObject.CreateInstance<TerrainBakeSet>();
            set.name = "BakeSet_Test_" + Guid.NewGuid().ToString("N");
            set.kind = TerrainBakeSetKind.TextureArray;
            set.sliceWidth = SliceSize;
            set.sliceHeight = SliceSize;
            set.outputIsColour = true;
            set.bakedIsCompressed = false;
            for (int index = 0; index < 3; index++)
            {
                sourcePaths[index] = TempFolder + "/Source" + index + ".png";
                TerrainBakeSource source = new TerrainBakeSource();
                source.label = "Source" + index;
                source.image = WriteSolidPngAndImport(sourcePaths[index], colours[index]);
                set.sources.Add(source);
            }
            AssetDatabase.CreateAsset(set, TempFolder + "/" + set.name + ".asset");
            bakedAssetPathToDelete = TerrainBakeSetBaker.BakedAssetPath(set);

            string problem;
            Assert.IsTrue(TerrainBakeSetBaker.Bake(set, out problem), problem);

            Assert.IsFalse(TerrainBakeSetBaker.IsStale(set));
            AssertImportedArrayShape(bakedAssetPathToDelete, 3);
            for (int index = 0; index < 3; index++)
            {
                AssertSliceIsSolid(bakedAssetPathToDelete, 3, index, colours[index]);
            }
            Color32[] firstSliceBefore = ReadSlice(bakedAssetPathToDelete, 3, 0);
            Color32[] thirdSliceBefore = ReadSlice(bakedAssetPathToDelete, 3, 2);
            string guidBefore = AssetDatabase.AssetPathToGUID(bakedAssetPathToDelete);

            Color32 replacement = new Color32(250, 250, 20, 255);
            WriteSolidPngAndImport(sourcePaths[1], replacement);

            Assert.IsTrue(TerrainBakeSetBaker.IsStale(set));
            Assert.IsTrue(TerrainBakeSetBaker.Bake(set, out problem), problem);
            Assert.IsFalse(TerrainBakeSetBaker.IsStale(set));
            AssertImportedArrayShape(bakedAssetPathToDelete, 3);
            AssertSliceIsSolid(bakedAssetPathToDelete, 3, 1, replacement);
            Color32[] firstSliceAfter = ReadSlice(bakedAssetPathToDelete, 3, 0);
            Color32[] thirdSliceAfter = ReadSlice(bakedAssetPathToDelete, 3, 2);
            for (int index = 0; index < firstSliceBefore.Length; index++)
            {
                Assert.IsTrue(SameColour(firstSliceBefore[index], firstSliceAfter[index]),
                    "slice 0 pixel " + index + " before " + Describe(firstSliceBefore[index]) + " after " + Describe(firstSliceAfter[index]));
                Assert.IsTrue(SameColour(thirdSliceBefore[index], thirdSliceAfter[index]),
                    "slice 2 pixel " + index + " before " + Describe(thirdSliceBefore[index]) + " after " + Describe(thirdSliceAfter[index]));
            }
            Assert.AreEqual(guidBefore, AssetDatabase.AssetPathToGUID(bakedAssetPathToDelete));
        }
    }
}
#endif
