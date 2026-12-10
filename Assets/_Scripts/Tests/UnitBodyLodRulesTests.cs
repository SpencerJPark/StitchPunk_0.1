using NUnit.Framework;

public sealed class UnitBodyLodRulesTests
{
    [TestCase(10f, 0f, 0)]
    [TestCase(30f, 0f, 1)]
    [TestCase(60f, 0f, 2)]
    [TestCase(120f, 0f, 3)]
    // A unit beside the player still drops detail as the view zooms out.
    [TestCase(10f, 0.3f, 1)]
    [TestCase(10f, 0.6f, 2)]
    [TestCase(10f, 1f, 3)]
    // Zooming out never gives a far unit more detail than its distance allows.
    [TestCase(120f, 0.3f, 3)]
    public void TheLessDetailedOfDistanceAndZoomWins(float metresFromFocus, float strategicMix01, int expectedLevel)
    {
        byte level = UnitBodyLodRules.Level(metresFromFocus * metresFromFocus,
            UnitBodyLodRules.LevelFromStrategicMix(strategicMix01));

        Assert.AreEqual(expectedLevel, level);
    }

    [Test]
    public void GroundProbesHalveWithEachLevelDownToEveryEighth()
    {
        Assert.AreEqual(2, UnitBodyLodRules.GroundProbeEveryNthUpdate(0));
        Assert.AreEqual(4, UnitBodyLodRules.GroundProbeEveryNthUpdate(1));
        Assert.AreEqual(8, UnitBodyLodRules.GroundProbeEveryNthUpdate(2));
        Assert.AreEqual(8, UnitBodyLodRules.GroundProbeEveryNthUpdate(3));
    }
}
