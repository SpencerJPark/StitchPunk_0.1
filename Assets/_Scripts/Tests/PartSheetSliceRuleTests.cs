using NUnit.Framework;
using UnityEngine;

namespace StitchPunk.Tests
{
    // Pins the slice rule of UnitPartSheets_System.md section 4.2 against the sheets as they are laid out,
    // and the one validation that guards a sheet too short for its variant count.
    [TestFixture]
    public sealed class PartSheetSliceRuleTests
    {
        [Test]
        public void StillPart_LastVariantLastDrawing_IsTheSheetsLastLayer()
        {
            // Hair: 16 variants of 4 drawings in 64 layers.
            Assert.AreEqual(63, PartSheetSet.SliceFor(15, 0, 3, 1, 4));
        }

        [Test]
        public void AnimatedPart_VariantThenStateThenDrawing()
        {
            // Eyes: a look is 6 states of 2 drawings. Red look (1), squint (2), near eye (1).
            Assert.AreEqual(12 + 4 + 1, PartSheetSet.SliceFor(1, 2, 1, 6, 2));
        }

        [Test]
        public void Validation_RefusesASheetTooShortForItsVariants()
        {
            Texture2DArray shortSheet = new Texture2DArray(4, 4, 16, TextureFormat.RGBA32, false) { name = "ShortSheet" };
            PartSheetSet set = ScriptableObject.CreateInstance<PartSheetSet>();
            try
            {
                set.sheets = new[] { new PartSheetSheet { texture = shortSheet } };
                set.slots = new[] { new PartSheetSlot { name = "Ear", sheetIndex = 0, variantCount = 9, drawingsPerVariant = 2, statesPerVariant = 1 } };
                set.views = new[] { new PartSheetView { name = "Front", poses = new PartSheetSlotPose[1] } };

                StringAssert.Contains("'Ear' needs 18 layers", set.FindFirstProblem());

                set.slots[0].variantCount = 8;
                Assert.IsNull(set.FindFirstProblem());
            }
            finally
            {
                Object.DestroyImmediate(set);
                Object.DestroyImmediate(shortSheet);
            }
        }
    }
}
