// Copyright (c) 2026 Spencer Park. All rights reserved.

using System.Collections.Generic;
using DotsAnimationToolkit.Authoring;
using DotsAnimationToolkit.Editor;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace DotsAnimationToolkit.Tests.EditMode
{
    /// <summary>Guards the texture-array recipe rules: slice wiring, grid stacking, import sizing, flipbook sync and name validation.</summary>
    public sealed class TextureArrayRecipeTests
    {
        private const string SliceSourceKey = "SliceSource.png";
        private const string FakeTextureGuid = "00000000000000000000000000000001";

        private readonly List<Object> createdObjects = new List<Object>();

        [TearDown]
        public void DestroyCreatedObjects()
        {
            foreach (Object createdObject in createdObjects)
            {
                if (createdObject != null)
                {
                    Object.DestroyImmediate(createdObject);
                }
            }

            createdObjects.Clear();
        }

        [Test]
        public void ComposePixels_StraightThroughSlice_ReproducesTheSourceExactly()
        {
            TextureArraySliceRecipe slice = TextureArraySliceRecipe.CreateWiredStraightThrough("Body", FakeTextureGuid);
            PackSourcePixels source = MakeSource();

            bool composed = TexturePackMath.ComposePixels(
                MakeRequestFromSlice(slice), MakeSourcesByPath(source), 2, 2, out Color32[] packedPixels);

            Assert.IsTrue(composed);
            for (int pixelIndex = 0; pixelIndex < source.pixels.Length; pixelIndex++)
            {
                Assert.AreEqual(source.pixels[pixelIndex], packedPixels[pixelIndex], "pixel " + pixelIndex);
            }
        }

        [Test]
        public void ComposePixels_CrossWiredSlice_RoutesInvertsAndFillsTheUnwiredDefault()
        {
            TextureArraySliceRecipe slice = TextureArraySliceRecipe.Create("Cross");
            slice.channels[PackChannelIndex.Red] = new PackChannel { sourceTextureGuid = FakeTextureGuid, sourceChannel = PackChannelIndex.Green, invert = false, defaultValue = 0f };
            slice.channels[PackChannelIndex.Green] = new PackChannel { sourceTextureGuid = FakeTextureGuid, sourceChannel = PackChannelIndex.Red, invert = false, defaultValue = 0f };
            slice.channels[PackChannelIndex.Blue] = new PackChannel { sourceTextureGuid = FakeTextureGuid, sourceChannel = PackChannelIndex.Blue, invert = true, defaultValue = 0f };
            slice.channels[PackChannelIndex.Alpha] = PackChannel.Unwired(0.5f);

            bool composed = TexturePackMath.ComposePixels(
                MakeRequestFromSlice(slice), MakeSourcesByPath(MakeSource()), 2, 2, out Color32[] packedPixels);

            Assert.IsTrue(composed);
            Assert.AreEqual(new Color32(20, 10, 225, 128), packedPixels[0]);
            Assert.AreEqual(new Color32(60, 50, 195, 128), packedPixels[3]);
        }

        [TestCase(FlipbookReadMode.DistanceFieldLayers, true)]
        [TestCase(FlipbookReadMode.DistanceFieldTwoShapes, true)]
        [TestCase(FlipbookReadMode.Colour, false)]
        [TestCase(FlipbookReadMode.Data, false)]
        public void BuildSliceRequest_Profile_SetsDistanceFieldOutputAndCopiesRecipeSizing(FlipbookReadMode profile, bool expectsDistanceField)
        {
            TextureArrayRecipeAsset recipe = CreateRecipe();
            recipe.profile = profile;
            recipe.resolution = new Vector2Int(256, 128);
            recipe.sourcePixelsPerOutputPixel = 4;
            TextureArraySliceRecipe slice = TextureArraySliceRecipe.CreateWiredStraightThrough("Body", FakeTextureGuid);

            PackRequest request = TextureArrayRecipeBaker.BuildSliceRequest(recipe, slice);

            Assert.AreEqual(expectsDistanceField, request.outputAsSignedDistanceField);
            Assert.AreEqual(Vector2Int.one, request.flipbookCellCount);
            Assert.AreEqual(new Vector2Int(256, 128), request.resolution);
            Assert.AreEqual(4, request.sourcePixelsPerOutputPixel);
        }

        [Test]
        public void PlaceLayersInGrid_AfterMovingTheLastSliceToTheFront_StacksInListOrderFromTheTopLeft()
        {
            Dictionary<string, Color32[]> layerPixelsByName = new Dictionary<string, Color32[]>
            {
                { "Red", MakeSolidLayer(new Color32(255, 0, 0, 255)) },
                { "Green", MakeSolidLayer(new Color32(0, 255, 0, 255)) },
                { "Blue", MakeSolidLayer(new Color32(0, 0, 255, 255)) }
            };
            List<TextureArraySliceRecipe> slices = new List<TextureArraySliceRecipe>
            {
                TextureArraySliceRecipe.Create("Red"),
                TextureArraySliceRecipe.Create("Green"),
                TextureArraySliceRecipe.Create("Blue")
            };

            TextureArraySliceRecipe movedSlice = slices[2];
            slices.RemoveAt(2);
            slices.Insert(0, movedSlice);

            List<Color32[]> orderedLayers = new List<Color32[]>();
            foreach (TextureArraySliceRecipe slice in slices)
            {
                orderedLayers.Add(layerPixelsByName[slice.name]);
            }

            Color32[] gridPixels = FlipbookBaker.PlaceLayersInGrid(orderedLayers, new Vector2Int(2, 2));

            Assert.AreEqual(new Color32(0, 0, 255, 255), ReadCell(gridPixels, 0, 0));
            Assert.AreEqual(new Color32(255, 0, 0, 255), ReadCell(gridPixels, 1, 0));
            Assert.AreEqual(new Color32(0, 255, 0, 255), ReadCell(gridPixels, 0, 1));
            Assert.AreEqual(new Color32(0, 0, 0, 0), ReadCell(gridPixels, 1, 1));
        }

        [TestCase(1, 1, 1)]
        [TestCase(2, 2, 1)]
        [TestCase(3, 2, 2)]
        [TestCase(5, 3, 2)]
        [TestCase(10, 4, 3)]
        public void BuildImportPlan_SliceCount_FollowsTheGridLayout(int sliceCount, int expectedColumns, int expectedRows)
        {
            TextureArrayRecipeAsset recipe = CreateRecipe();

            Vector2Int columnsAndRows = FlipbookBaker.GridColumnsAndRows(sliceCount);
            TextureArrayImportPlan plan = TextureArrayRecipeBaker.BuildImportPlan(recipe, sliceCount);

            Assert.AreEqual(new Vector2Int(expectedColumns, expectedRows), columnsAndRows);
            Assert.AreEqual(expectedColumns, plan.columns);
            Assert.AreEqual(expectedRows, plan.rows);
        }

        [Test]
        public void BuildImportPlan_TenSlicesAt512_CapsTextureSizeAtThePowerOfTwoCoveringTheGrid()
        {
            TextureArrayRecipeAsset recipe = CreateRecipe();
            recipe.resolution = new Vector2Int(512, 512);

            TextureArrayImportPlan plan = TextureArrayRecipeBaker.BuildImportPlan(recipe, 10);

            Assert.AreEqual(2048, plan.maxTextureSize);
        }

        [Test]
        public void BuildImportPlan_AfterApplyingProfileDefaults_ChoosesColourSpaceAndCompressionByProfile()
        {
            TextureArrayRecipeAsset recipe = CreateRecipe();

            recipe.profile = FlipbookReadMode.Data;
            recipe.ApplyProfileDefaults();
            TextureArrayImportPlan dataPlan = TextureArrayRecipeBaker.BuildImportPlan(recipe, 2);

            recipe.profile = FlipbookReadMode.Colour;
            recipe.ApplyProfileDefaults();
            TextureArrayImportPlan colourPlan = TextureArrayRecipeBaker.BuildImportPlan(recipe, 2);

            Assert.IsFalse(dataPlan.sRGBTexture);
            Assert.AreEqual(TextureImporterCompression.Uncompressed, dataPlan.compression);
            Assert.IsTrue(colourPlan.sRGBTexture);
            Assert.AreEqual(TextureImporterCompression.Compressed, colourPlan.compression);
        }

        [Test]
        public void WriteFlipbookFrames_AfterRenameAndReorder_RewritesTheSameFlipbookInSliceOrder()
        {
            TextureArrayRecipeAsset recipe = CreateRecipe();
            recipe.profile = FlipbookReadMode.DistanceFieldLayers;
            recipe.resolution = new Vector2Int(64, 32);
            recipe.slices.Add(TextureArraySliceRecipe.Create("Body"));
            recipe.slices.Add(TextureArraySliceRecipe.Create("Head"));
            recipe.slices.Add(TextureArraySliceRecipe.Create("Arm"));
            FlipbookAsset flipbook = ScriptableObject.CreateInstance<FlipbookAsset>();
            createdObjects.Add(flipbook);
            TextureArrayRecipeBaker.WriteFlipbookFrames(flipbook, recipe, null);

            recipe.slices[1].name = "Skull";
            TextureArraySliceRecipe armSlice = recipe.slices[2];
            recipe.slices.RemoveAt(2);
            recipe.slices.Insert(0, armSlice);
            TextureArrayRecipeBaker.WriteFlipbookFrames(flipbook, recipe, null);

            string[] expectedNames = { "Arm", "Body", "Skull" };
            Assert.AreEqual(3, flipbook.frames.Count);
            for (int framePosition = 0; framePosition < expectedNames.Length; framePosition++)
            {
                Assert.AreEqual(expectedNames[framePosition], flipbook.frames[framePosition].name);
                Assert.AreEqual(framePosition, flipbook.frames[framePosition].index);
                Assert.IsNull(flipbook.frames[framePosition].source);
            }

            Assert.AreEqual(FlipbookReadMode.DistanceFieldLayers, flipbook.readMode);
            Assert.AreEqual(new Vector2Int(64, 32), flipbook.layerSize);
        }

        [Test]
        public void Validation_BadNames_AreFlaggedWhileAValidUniqueNameIsNot()
        {
            TextureArraySliceRecipe emptyName = TextureArraySliceRecipe.Create(string.Empty);
            TextureArraySliceRecipe blankName = TextureArraySliceRecipe.Create("   ");
            TextureArraySliceRecipe slashName = TextureArraySliceRecipe.Create("Left/Arm");
            TextureArraySliceRecipe upperHead = TextureArraySliceRecipe.Create("Head");
            TextureArraySliceRecipe lowerHead = TextureArraySliceRecipe.Create("head");
            TextureArraySliceRecipe validName = TextureArraySliceRecipe.Create("Torso");
            List<TextureArraySliceRecipe> slices = new List<TextureArraySliceRecipe>
            {
                emptyName, blankName, slashName, upperHead, lowerHead, validName
            };

            HashSet<string> invalidSliceIds = TextureArrayRecipeValidation.FindSlicesWithInvalidNames(slices);

            Assert.IsTrue(invalidSliceIds.Contains(emptyName.stableId));
            Assert.IsTrue(invalidSliceIds.Contains(blankName.stableId));
            Assert.IsTrue(invalidSliceIds.Contains(slashName.stableId));
            Assert.IsTrue(invalidSliceIds.Contains(upperHead.stableId));
            Assert.IsTrue(invalidSliceIds.Contains(lowerHead.stableId));
            Assert.IsFalse(invalidSliceIds.Contains(validName.stableId));
        }

        [TestCase("")]
        [TestCase("   ")]
        [TestCase("Left/Arm")]
        public void CollectBakeErrors_InvalidSliceName_ReportsAnError(string badName)
        {
            TextureArrayRecipeAsset recipe = CreateRecipe();
            recipe.slices.Add(TextureArraySliceRecipe.Create("Body"));
            recipe.slices.Add(TextureArraySliceRecipe.Create(badName));

            Assert.IsNotEmpty(TextureArrayRecipeValidation.CollectBakeErrors(recipe));
        }

        [Test]
        public void CollectBakeErrors_CaseInsensitiveDuplicateNames_ReportsAnError()
        {
            TextureArrayRecipeAsset recipe = CreateRecipe();
            recipe.slices.Add(TextureArraySliceRecipe.Create("Head"));
            recipe.slices.Add(TextureArraySliceRecipe.Create("head"));

            Assert.IsNotEmpty(TextureArrayRecipeValidation.CollectBakeErrors(recipe));
        }

        [Test]
        public void CollectBakeErrors_ValidTwoSliceRecipe_ReportsNothing()
        {
            TextureArrayRecipeAsset recipe = CreateRecipe();
            recipe.slices.Add(TextureArraySliceRecipe.Create("Body"));
            recipe.slices.Add(TextureArraySliceRecipe.Create("Head"));

            Assert.IsEmpty(TextureArrayRecipeValidation.CollectBakeErrors(recipe));
        }

        [Test]
        public void CollectBakeErrors_RecipeWithNoSlices_ReportsAnError()
        {
            TextureArrayRecipeAsset recipe = CreateRecipe();

            Assert.IsNotEmpty(TextureArrayRecipeValidation.CollectBakeErrors(recipe));
        }

        [Test]
        public void MakeUniqueSliceName_PreferredNameTaken_AppendsTheFirstFreeNumber()
        {
            List<TextureArraySliceRecipe> slices = new List<TextureArraySliceRecipe>
            {
                TextureArraySliceRecipe.Create("Head"),
                TextureArraySliceRecipe.Create("Head 2")
            };

            Assert.AreEqual("Head 3", TextureArrayRecipeValidation.MakeUniqueSliceName("Head", slices));
        }

        [Test]
        public void MakeUniqueSliceName_TakenNameDiffersOnlyByCase_StillCountsAsTaken()
        {
            List<TextureArraySliceRecipe> slices = new List<TextureArraySliceRecipe> { TextureArraySliceRecipe.Create("head") };

            Assert.AreEqual("Head 2", TextureArrayRecipeValidation.MakeUniqueSliceName("Head", slices));
        }

        [Test]
        public void MakeUniqueSliceName_SlashInPreferredName_IsReplaced()
        {
            Assert.AreEqual("Left_Arm", TextureArrayRecipeValidation.MakeUniqueSliceName("Left/Arm", new List<TextureArraySliceRecipe>()));
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase("   ")]
        public void MakeUniqueSliceName_NullOrBlankPreferredName_FallsBackToSlice(string preferredName)
        {
            Assert.AreEqual("Slice", TextureArrayRecipeValidation.MakeUniqueSliceName(preferredName, new List<TextureArraySliceRecipe>()));
        }

        [Test]
        public void FlipbookAssetPathFor_ArrayPngPath_PutsTheFlipbookBesideItWithTheSuffix()
        {
            // Not under the host project root folder: PackagingConformanceTests.Conformance_D rejects host asset paths in package files.
            Assert.AreEqual("Art/Arrays/T_Foo_Array_Flipbook.asset", TextureArrayRecipeBaker.FlipbookAssetPathFor("Art/Arrays/T_Foo_Array.png"));
        }

        private TextureArrayRecipeAsset CreateRecipe()
        {
            TextureArrayRecipeAsset recipe = ScriptableObject.CreateInstance<TextureArrayRecipeAsset>();
            createdObjects.Add(recipe);
            return recipe;
        }

        private static PackSourcePixels MakeSource()
        {
            return new PackSourcePixels
            {
                width = 2,
                height = 2,
                pixels = new Color32[]
                {
                    new Color32(10, 20, 30, 40),
                    new Color32(50, 60, 70, 80),
                    new Color32(90, 100, 110, 120),
                    new Color32(50, 60, 60, 200)
                }
            };
        }

        private static Dictionary<string, PackSourcePixels> MakeSourcesByPath(PackSourcePixels source)
        {
            return new Dictionary<string, PackSourcePixels> { { SliceSourceKey, source } };
        }

        private static PackRequest MakeRequestFromSlice(TextureArraySliceRecipe slice)
        {
            PackChannelBinding[] bindings = new PackChannelBinding[PackChannelIndex.Count];
            for (int channelIndex = 0; channelIndex < PackChannelIndex.Count; channelIndex++)
            {
                PackChannel channel = slice.channels[channelIndex];
                bindings[channelIndex] = new PackChannelBinding
                {
                    sourceAssetPath = channel.IsWired ? SliceSourceKey : null,
                    sourceChannel = channel.sourceChannel,
                    invert = channel.invert,
                    defaultValue = channel.defaultValue
                };
            }

            return new PackRequest { resolution = new Vector2Int(2, 2), channels = bindings };
        }

        private static Color32[] MakeSolidLayer(Color32 colour)
        {
            return new Color32[] { colour, colour, colour, colour };
        }

        // Cell origin pixel of a 2x2 grid of 2x2 layers; rowFromTop 0 is the top row, but pixels are bottom-up.
        private static Color32 ReadCell(Color32[] gridPixels, int column, int rowFromTop)
        {
            const int GridWidth = 4;
            const int LayerSize = 2;
            const int Rows = 2;
            int originY = (Rows - 1 - rowFromTop) * LayerSize;
            return gridPixels[originY * GridWidth + column * LayerSize];
        }
    }
}
