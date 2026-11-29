using System;
using NUnit.Framework;
using UnityEngine;

namespace StitchPunk.Tests
{
    // OnValidate fires on every load with nothing changed; the gate must raise only on a real serialized change.
    [TestFixture]
    public sealed class TerrainRebakeGateTests
    {
        private GameObject plateauObject;
        private TerrainPlateau plateau;

        [SetUp]
        public void CreatePlateau()
        {
            if (TerrainRebakeGate.AutoRebakeKillSwitchEngaged)
            {
                Assert.Ignore("UserSettings/TerrainAutoRebake.off exists; the kill switch suppresses every event.");
            }

            plateauObject = new GameObject("TerrainRebakeGateTestsPlateau");
            plateau = plateauObject.AddComponent<TerrainPlateau>();
            TerrainRebakeGate.EndSettleForTests();
        }

        [TearDown]
        public void DestroyPlateau()
        {
            if (plateauObject != null) UnityEngine.Object.DestroyImmediate(plateauObject);
        }

        [Test]
        public void RaisesOnlyWhenSerializedStateChanges()
        {
            Assert.IsFalse(TerrainRebakeGate.ShouldRaiseForValidate(plateau), "first sight must not raise");
            Assert.IsFalse(TerrainRebakeGate.ShouldRaiseForValidate(plateau), "unchanged must not raise");

            plateau.heightMetres += 1f;
            Assert.IsTrue(TerrainRebakeGate.ShouldRaiseForValidate(plateau), "a changed field must raise");
            Assert.IsFalse(TerrainRebakeGate.ShouldRaiseForValidate(plateau), "the change is raised once");
        }

        [Test]
        public void ChangeMadeUnderSuppressionIsNotRaisedLater()
        {
            TerrainRebakeGate.ShouldRaiseForValidate(plateau);

            using (IDisposable suppression = TerrainRebakeGate.Suppress())
            {
                plateau.heightMetres += 1f;
                Assert.IsFalse(TerrainRebakeGate.ShouldRaiseForValidate(plateau));
            }

            TerrainRebakeGate.EndSettleForTests();
            Assert.IsFalse(TerrainRebakeGate.ShouldRaiseForValidate(plateau));
        }
    }
}
