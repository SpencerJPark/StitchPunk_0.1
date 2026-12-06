using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

[TestFixture]
public sealed class TerrainLookPlantLogicTests
{
    private readonly List<GrassCoverSettings> createdCovers = new List<GrassCoverSettings>();

    [TearDown]
    public void DestroyCreatedCovers()
    {
        foreach (GrassCoverSettings cover in createdCovers)
        {
            Object.DestroyImmediate(cover);
        }

        createdCovers.Clear();
    }

    private GrassCoverSettings CreateCover()
    {
        GrassCoverSettings cover = ScriptableObject.CreateInstance<GrassCoverSettings>();
        createdCovers.Add(cover);
        return cover;
    }

    [Test]
    public void DescribeLayersGrowingPlant_JoinsEveryLayerUsingThePlant()
    {
        GrassCoverSettings plant = CreateCover();
        GrassCoverSettings other = CreateCover();
        string[] layerNames = { "Grass", "Dirt", "Forest" };
        GrassCoverSettings[] coverPerLayer = { plant, other, plant };

        Assert.AreEqual("Grass, Forest", TerrainLookPlantLogic.DescribeLayersGrowingPlant(layerNames, coverPerLayer, plant));
    }

    [Test]
    public void DescribeLayersGrowingPlant_SaysNotUsedForNoLayersOrNullPlant()
    {
        GrassCoverSettings plant = CreateCover();
        GrassCoverSettings other = CreateCover();
        string[] layerNames = { "Grass" };
        GrassCoverSettings[] coverPerLayer = { other };

        Assert.AreEqual("not used", TerrainLookPlantLogic.DescribeLayersGrowingPlant(layerNames, coverPerLayer, plant));
        Assert.AreEqual("not used", TerrainLookPlantLogic.DescribeLayersGrowingPlant(layerNames, coverPerLayer, null));
    }

    [Test]
    public void MakeUniquePlantName_AppendsFirstFreeNumberIgnoringCase()
    {
        string[] existing = { "Fern", "fern 2" };

        Assert.AreEqual("FERN 3", TerrainLookPlantLogic.MakeUniquePlantName("  FERN ", existing));
        Assert.AreEqual("Moss", TerrainLookPlantLogic.MakeUniquePlantName("Moss", existing));
    }

    [Test]
    public void MakeUniquePlantName_FallsBackToPlantForBlankInput()
    {
        Assert.AreEqual("Plant", TerrainLookPlantLogic.MakeUniquePlantName("   ", new string[0]));
        Assert.AreEqual("Plant 2", TerrainLookPlantLogic.MakeUniquePlantName("", new string[] { "Plant" }));
    }

    [Test]
    public void CanAddPlant_StopsAtTheSetCapacity()
    {
        Assert.IsTrue(TerrainLookPlantLogic.CanAddPlant(GroundPlantSet.MaxPlantCount - 1));
        Assert.IsNull(TerrainLookPlantLogic.AddPlantDisabledReason(GroundPlantSet.MaxPlantCount - 1));
        Assert.IsFalse(TerrainLookPlantLogic.CanAddPlant(GroundPlantSet.MaxPlantCount));
        StringAssert.Contains("remove one", TerrainLookPlantLogic.AddPlantDisabledReason(GroundPlantSet.MaxPlantCount));
    }

    [Test]
    public void MoveItem_KeepsTheOthersInOrderAndClampsIndices()
    {
        int[] items = { 10, 20, 30, 40 };

        CollectionAssert.AreEqual(new int[] { 20, 30, 10, 40 }, TerrainLookPlantLogic.MoveItem(items, 0, 2));
        CollectionAssert.AreEqual(new int[] { 40, 10, 20, 30 }, TerrainLookPlantLogic.MoveItem(items, 3, 0));
        CollectionAssert.AreEqual(new int[] { 20, 30, 40, 10 }, TerrainLookPlantLogic.MoveItem(items, 0, 99));
        CollectionAssert.AreEqual(new int[] { 10, 20, 30, 40 }, items);
    }

    [Test]
    public void RemoveItemAt_DropsOnlyThatItemAndIgnoresOutOfRange()
    {
        int[] items = { 10, 20, 30 };

        CollectionAssert.AreEqual(new int[] { 10, 30 }, TerrainLookPlantLogic.RemoveItemAt(items, 1));
        CollectionAssert.AreEqual(new int[] { 10, 20, 30 }, TerrainLookPlantLogic.RemoveItemAt(items, 3));
        CollectionAssert.AreEqual(new int[] { 10, 20, 30 }, TerrainLookPlantLogic.RemoveItemAt(items, -1));
    }

    [Test]
    public void InsertItem_PlacesAtIndexAndClampsToTheEnds()
    {
        int[] items = { 10, 20 };

        CollectionAssert.AreEqual(new int[] { 10, 99, 20 }, TerrainLookPlantLogic.InsertItem(items, 1, 99));
        CollectionAssert.AreEqual(new int[] { 99, 10, 20 }, TerrainLookPlantLogic.InsertItem(items, -5, 99));
        CollectionAssert.AreEqual(new int[] { 10, 20, 99 }, TerrainLookPlantLogic.InsertItem(items, 50, 99));
    }

    [Test]
    public void FindCoversMissingFromSet_ReturnsDistinctNonNullInFirstSeenOrder()
    {
        GrassCoverSettings inSet = CreateCover();
        GrassCoverSettings missingFirst = CreateCover();
        GrassCoverSettings missingSecond = CreateCover();
        GrassCoverSettings[] coverPerLayer = { missingSecond, null, inSet, missingFirst, missingSecond };
        GrassCoverSettings[] setCovers = { inSet };

        List<GrassCoverSettings> missing = TerrainLookPlantLogic.FindCoversMissingFromSet(coverPerLayer, setCovers);

        CollectionAssert.AreEqual(new GrassCoverSettings[] { missingSecond, missingFirst }, missing);
    }

    [Test]
    public void BuildFriendlyPlantNames_CollidingNamesGainParentFolder()
    {
        string[] names = { "GrassCover_Meadow", "GrassCover_Meadow", "GrassCover_Fern" };
        string[] paths =
        {
            "Assets/Terrain/GrassSandbox/GrassCover_Meadow.asset",
            "Assets/Terrain/Other/GrassCover_Meadow.asset",
            "Assets/Terrain/Other/GrassCover_Fern.asset"
        };

        CollectionAssert.AreEqual(new string[] { "Meadow (GrassSandbox)", "Meadow (Other)", "Fern" }, TerrainLookPlantLogic.BuildFriendlyPlantNames(names, paths));
    }

    [Test]
    public void BuildFriendlyPlantNames_NoCollisionAndPrefixlessStayPlain()
    {
        string[] names = { "GrassCover_Meadow", "Clover" };
        string[] paths = { "Assets/A/GrassCover_Meadow.asset", "Assets/B/Clover.asset" };

        CollectionAssert.AreEqual(new string[] { "Meadow", "Clover" }, TerrainLookPlantLogic.BuildFriendlyPlantNames(names, paths));
    }

    [Test]
    public void FriendlyWeatherName_StripsPrefixAndHandlesNull()
    {
        Assert.AreEqual("Rain", TerrainLookPlantLogic.FriendlyWeatherName("Weather_Rain"));
        Assert.AreEqual("Rain", TerrainLookPlantLogic.FriendlyWeatherName("Rain"));
        Assert.AreEqual("", TerrainLookPlantLogic.FriendlyWeatherName(null));
    }
}
