using NUnit.Framework;
using UnityEngine;

namespace StitchPunk.Tests
{
    // UnitPartId and PartVariant are serialized by integer in every UnitPartSO and prefab, so their
    // values are data. These pin the values the existing assets rely on.
    [TestFixture]
    public sealed class PartIdentityTests
    {
        [Test]
        public void UnitPartId_KeepsSerializedIntegerValues()
        {
            Assert.AreEqual(0, (int)UnitPartId.None);
            Assert.AreEqual(1, (int)UnitPartId.Head);
            Assert.AreEqual(2, (int)UnitPartId.Torso);
            Assert.AreEqual(3, (int)UnitPartId.ArmUpper);
            Assert.AreEqual(10, (int)UnitPartId.Mustache);
            Assert.AreEqual(17, (int)UnitPartId.Ear);
        }

        [Test]
        public void NewUnitPartSO_DefaultsToMaleVariant()
        {
            UnitPartSO part = ScriptableObject.CreateInstance<UnitPartSO>();
            try
            {
                Assert.AreEqual(PartVariant.Male, part.variant);
                Assert.AreEqual(0, (int)part.variant);
            }
            finally
            {
                Object.DestroyImmediate(part);
            }
        }
    }
}
