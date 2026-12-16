using System.Collections.Generic;
using UnityEngine;

public struct WorldCardCut
{
    public string sliceName;
    public string cutName;
    public Vector2 pivotMetres;
    public Vector2[] outlineMetres;
}

public struct WorldCardPlacement
{
    public string partName;
    public string cutAddress;
    public Vector3 position;
    public Quaternion rotation;
    public Vector2 stretch;
}

public sealed class WorldCardShape
{
    public string shapeName;
    public List<WorldCardPlacement> cards;
}

public struct WorldCardPrefab
{
    public string prefabPath;
    public string artObjectName;
    public string shapeName;
    public Color baseColour;
    public Color secondColour;
    public Color thirdColour;
}

// The placeholder look of every building and ground prop: which cut goes where. Front is -z, up is y, units are metres.
// Cards that stand alone lean back against something: one that stands up is a spike when seen from its side.
public static class WorldCardArtLayouts
{
    // Every slice is drawn at one scale, so a line is as thick on a crate as on the smelter.
    public const float SliceMetres = 2f;

    public static readonly string[] SliceNames =
    {
        "Boards", "Logs", "LogTop", "OreTop", "ScrapTop", "Lumps", "FurnaceFront", "FurnaceSide", "FurnaceTop",
        "Stone", "Cart", "Chest", "Grave", "Battery", "Sack", "Spare2",
    };

    private const string BuildingFolder = "Assets/Prefabs/Buildings/";
    private const string PropFolder = "Assets/Prefabs/ResourceNodes/";
    public const string TownFolder = "Assets/Prefabs/Town/";

    // PowerGeneratorAuthoring turns this child about its own z axis, so its shape is drawn round its middle.
    public const string TurningPartName = "Turning Part";

    // The pile cuts cover a square this far out from their peak.
    private const float PileCutHalfWidth = 0.95f;

    public static List<WorldCardCut> DescribeCuts()
    {
        List<WorldCardCut> cuts = new List<WorldCardCut>();
        AddRectangleCut(cuts, "Boards", "BinWall", 0f, 1.25f, 2f, 1.95f);
        AddCut(cuts, "Boards", "Gable", new Vector2(1f, 1.25f), new Vector2(0f, 1.25f), new Vector2(2f, 1.25f), new Vector2(1f, 1.95f));
        AddRectangleCut(cuts, "Boards", "CrateSide", 0.05f, 0.1f, 0.95f, 1f);
        AddRectangleCut(cuts, "Boards", "CrateTop", 1.05f, 0.1f, 1.95f, 1f);
        AddRectangleCut(cuts, "Logs", "Ends", 0.1f, 1.01f, 1.9f, 1.99f);
        AddRectangleCut(cuts, "Logs", "EndsTopRow", 0.46f, 1.01f, 1.54f, 1.335f);
        AddRectangleCut(cuts, "Logs", "EndsTwoRows", 0.1f, 1.01f, 1.9f, 1.65f);
        AddRectangleCut(cuts, "Logs", "Side", 0.1f, 0.01f, 1.9f, 0.99f);
        AddRectangleCut(cuts, "Logs", "SideTopRow", 0.1f, 0.01f, 1.9f, 0.335f);
        AddRectangleCut(cuts, "Logs", "SideTwoRows", 0.1f, 0.01f, 1.9f, 0.65f);
        AddRectangleCut(cuts, "Logs", "Bark", 0.1f, 0.33f, 1.9f, 0.61f);
        AddCut(cuts, "Logs", "End", new Vector2(0.28f, 1.19f), RegularPolygon(new Vector2(0.28f, 1.19f), 0.185f, 6));
        AddRectangleCut(cuts, "Logs", "BeamEnd", 0.18f, 1.09f, 0.38f, 1.29f);
        AddRectangleCut(cuts, "LogTop", "Top", 0.1f, 0.1f, 1.9f, 1.9f);
        AddRectangleCut(cuts, "LogTop", "TopRow", 0.46f, 0.1f, 1.54f, 1.9f);
        AddPileCuts(cuts, "OreTop");
        AddPileCuts(cuts, "ScrapTop");
        AddCut(cuts, "Lumps", "BigRock", new Vector2(0.49f, 0.05f), new Vector2(0.06f, 0.04f), new Vector2(0.84f, 0.04f),
            new Vector2(0.93f, 0.3f), new Vector2(0.74f, 0.62f), new Vector2(0.42f, 0.71f), new Vector2(0.14f, 0.52f));
        AddCut(cuts, "Lumps", "SmallRock", new Vector2(1.46f, 0.05f), new Vector2(1.06f, 0.04f), new Vector2(1.74f, 0.04f),
            new Vector2(1.87f, 0.26f), new Vector2(1.68f, 0.52f), new Vector2(1.29f, 0.57f), new Vector2(1.08f, 0.34f));
        AddCut(cuts, "Lumps", "Gear", new Vector2(0.5f, 1.02f), RegularPolygon(new Vector2(0.5f, 1.42f), 0.47f, 8));
        AddRectangleCut(cuts, "Lumps", "Pipe", 1.06f, 0.93f, 1.36f, 1.86f);
        AddCut(cuts, "Lumps", "Plate", new Vector2(1.7f, 0.94f), new Vector2(1.44f, 0.93f), new Vector2(1.96f, 0.93f),
            new Vector2(1.96f, 1.51f), new Vector2(1.8f, 1.64f), new Vector2(1.44f, 1.58f));
        AddCut(cuts, "FurnaceFront", "Wall", new Vector2(1f, 0f), new Vector2(0f, 0f), new Vector2(2f, 0f),
            new Vector2(1.85f, 1.507f), new Vector2(0.15f, 1.507f));
        AddCut(cuts, "FurnaceSide", "Wall", new Vector2(1f, 0f), new Vector2(0f, 0f), new Vector2(2f, 0f),
            new Vector2(1.85f, 1.507f), new Vector2(0.15f, 1.507f));
        // Drawn lying down to share the slice; its pivot is the foot.
        AddCut(cuts, "FurnaceFront", "Chimney", new Vector2(0.05f, 1.76f), new Vector2(0.05f, 1.56f), new Vector2(1.14f, 1.56f),
            new Vector2(1.14f, 1.96f), new Vector2(0.05f, 1.96f));
        AddCut(cuts, "FurnaceFront", "ChimneyTop", new Vector2(1.5f, 1.76f), new Vector2(1.3f, 1.56f), new Vector2(1.7f, 1.56f),
            new Vector2(1.7f, 1.96f), new Vector2(1.3f, 1.96f));
        AddRectangleCut(cuts, "FurnaceTop", "Top", 0.15f, 0.15f, 1.85f, 1.85f);
        AddCut(cuts, "Stone", "BoulderSide", new Vector2(0.7f, 0f), new Vector2(0f, 0f), new Vector2(1.4f, 0f),
            new Vector2(1.1f, 0.81f), new Vector2(0.3f, 0.81f));
        AddRectangleCut(cuts, "Stone", "BoulderTop", 1.16f, 1.15f, 1.96f, 1.95f);
        AddCut(cuts, "Stone", "Headstone", new Vector2(0.395f, 0.87f), new Vector2(0.02f, 0.87f), new Vector2(0.77f, 0.87f),
            new Vector2(0.77f, 1.72f), new Vector2(0.57f, 1.97f), new Vector2(0.22f, 1.97f), new Vector2(0.02f, 1.72f));
        AddRectangleCut(cuts, "Stone", "HeadstoneEdge", 0.85f, 0.87f, 1.05f, 1.72f);
        AddRectangleCut(cuts, "Stone", "HeadstoneCorner", 0.85f, 0.87f, 1.05f, 1.19f);
        AddRectangleCut(cuts, "Cart", "Side", 0f, 0f, 2f, 0.4f);
        AddRectangleCut(cuts, "Cart", "End", 0.02f, 0.42f, 1.12f, 0.82f);
        AddRectangleCut(cuts, "Cart", "Floor", 0f, 0.86f, 2f, 1.96f);
        AddRectangleCut(cuts, "Cart", "WholePlanks", 0f, 0.86f, 2f, 1.52f);
        AddCut(cuts, "Cart", "Pole", new Vector2(1.25f, 0.56f), new Vector2(1.24f, 0.49f), new Vector2(1.98f, 0.49f),
            new Vector2(1.98f, 0.63f), new Vector2(1.24f, 0.63f));
        AddRectangleCut(cuts, "Chest", "Front", 0.02f, 0.02f, 1.02f, 0.72f);
        AddRectangleCut(cuts, "Chest", "Side", 1.1f, 0.02f, 1.8f, 0.72f);
        AddRectangleCut(cuts, "Chest", "Top", 0.02f, 0.78f, 1.02f, 1.48f);
        AddCut(cuts, "Chest", "Wheel", new Vector2(1.52f, 0.83f), RegularPolygon(new Vector2(1.52f, 1.24f), 0.44f, 8));
        AddCut(cuts, "Grave", "MoundFront", new Vector2(0.42f, 0.05f), new Vector2(0.02f, 0.05f), new Vector2(0.82f, 0.05f),
            new Vector2(0.42f, 0.45f));
        AddCut(cuts, "Grave", "MoundRight", new Vector2(0.82f, 0.75f), new Vector2(0.82f, 0.05f), new Vector2(0.82f, 1.45f),
            new Vector2(0.42f, 1.05f), new Vector2(0.42f, 0.45f));
        AddCut(cuts, "Grave", "MoundBack", new Vector2(0.42f, 1.45f), new Vector2(0.82f, 1.45f), new Vector2(0.02f, 1.45f),
            new Vector2(0.42f, 1.05f));
        AddCut(cuts, "Grave", "MoundLeft", new Vector2(0.02f, 0.75f), new Vector2(0.02f, 1.45f), new Vector2(0.02f, 0.05f),
            new Vector2(0.42f, 0.45f), new Vector2(0.42f, 1.05f));
        AddRectangleCut(cuts, "Grave", "Hole", 0.95f, 0.03f, 1.89f, 1.57f);
        AddRectangleCut(cuts, "Battery", "Side", 0.02f, 0.02f, 0.92f, 1.22f);
        AddRectangleCut(cuts, "Battery", "Top", 1f, 0.02f, 1.9f, 0.92f);
        AddRectangleCut(cuts, "Battery", "Terminal", 0.99f, 1.01f, 1.21f, 1.33f);
        AddSackCuts(cuts);
        return cuts;
    }

    public static List<WorldCardShape> DescribeShapes()
    {
        List<WorldCardShape> shapes = new List<WorldCardShape>();

        List<WorldCardPlacement> crate = AddShape(shapes, "CampCrate");
        AddFourWalls(crate, "Side", "Boards/CrateSide", "Boards/CrateSide", 0.45f, 0.45f, 0f, 0f, Vector2.one, Vector2.one);
        AddLid(crate, "Lid", "Boards/CrateTop", 0.45f, 0.9f, Vector2.one);

        // The walls lean in 0.15 m over 1.5 m; their cut narrows by the same, so the corners meet.
        List<WorldCardPlacement> smelter = AddShape(shapes, "Smelter");
        float wallLeanDegrees = Mathf.Atan2(0.15f, 1.5f) * Mathf.Rad2Deg;
        AddFourWalls(smelter, "Wall", "FurnaceFront/Wall", "FurnaceSide/Wall", 1f, 1f, 0f, wallLeanDegrees, Vector2.one, Vector2.one);
        smelter[1] = WithCut(smelter[1], "FurnaceSide/Wall");
        AddLid(smelter, "Top", "FurnaceTop/Top", 0.85f, 1.5f, Vector2.one);
        Vector3 chimneyFoot = new Vector3(0.6f, 1.5f, 0.6f);
        AddCard(smelter, "Chimney 1", "FurnaceFront/Chimney", chimneyFoot + Vector3.back * 0.2f, new Vector3(0f, 0f, 90f));
        AddCard(smelter, "Chimney 2", "FurnaceFront/Chimney", chimneyFoot + Vector3.left * 0.2f, new Vector3(0f, 90f, 90f));
        AddCard(smelter, "Chimney 3", "FurnaceFront/Chimney", chimneyFoot + Vector3.forward * 0.2f, new Vector3(0f, 180f, 90f));
        AddCard(smelter, "Chimney 4", "FurnaceFront/Chimney", chimneyFoot + Vector3.right * 0.2f, new Vector3(0f, 270f, 90f));
        AddCard(smelter, "Chimney top", "FurnaceFront/ChimneyTop", chimneyFoot + Vector3.up * 1.08f, new Vector3(90f, 0f, 0f));

        List<WorldCardPlacement> woodStore = AddShape(shapes, "WoodStore");
        AddFourWalls(woodStore, "Stack", "Logs/Ends", "Logs/Side", 0.9f, 0.9f, 0f, 0f, Vector2.one, Vector2.one);
        AddLid(woodStore, "Stack top", "LogTop/Top", 0.9f, 0.98f, Vector2.one);
        AddCard(woodStore, "Top logs front", "Logs/EndsTopRow", new Vector3(0f, 0.98f, -0.9f), Vector3.zero);
        AddCard(woodStore, "Top logs back", "Logs/EndsTopRow", new Vector3(0f, 0.98f, 0.9f), new Vector3(0f, 180f, 0f));
        AddCard(woodStore, "Top logs left", "Logs/SideTopRow", new Vector3(-0.54f, 0.98f, 0f), new Vector3(0f, 90f, 0f));
        AddCard(woodStore, "Top logs right", "Logs/SideTopRow", new Vector3(0.54f, 0.98f, 0f), new Vector3(0f, -90f, 0f));
        AddLid(woodStore, "Top logs top", "LogTop/TopRow", 0.9f, 1.305f, Vector2.one);

        List<WorldCardPlacement> oreStore = AddShape(shapes, "OreStore");
        AddFourWalls(oreStore, "Bin", "Boards/BinWall", "Boards/BinWall", 1f, 1f, 0f, 0f, Vector2.one, Vector2.one);
        AddPile(oreStore, "OreTop", 0.95f, 0.95f, 0.5f, 0.5f);
        AddCard(oreStore, "Rock left", "Lumps/BigRock", new Vector3(-0.35f, 0.72f, -0.45f), new Vector3(48f, 15f, 4f));
        AddCard(oreStore, "Rock right", "Lumps/SmallRock", new Vector3(0.55f, 0.7f, 0.05f), new Vector3(48f, -75f, -6f));
        AddCard(oreStore, "Rock back", "Lumps/BigRock", new Vector3(-0.1f, 0.72f, 0.55f), new Vector3(48f, 170f, 0f));

        List<WorldCardPlacement> scrapStore = AddShape(shapes, "ScrapStore");
        AddFourWalls(scrapStore, "Bin", "Boards/BinWall", "Boards/BinWall", 1f, 1f, 0f, 0f, Vector2.one, Vector2.one);
        AddPile(scrapStore, "ScrapTop", 0.95f, 0.95f, 0.5f, 0.45f);
        AddCard(scrapStore, "Gear", "Lumps/Gear", new Vector3(-0.35f, 0.72f, -0.45f), new Vector3(48f, 20f, 10f));
        AddCard(scrapStore, "Pipe", "Lumps/Pipe", new Vector3(0.5f, 0.72f, -0.1f), new Vector3(42f, -70f, -18f));
        AddCard(scrapStore, "Pipe across", "Lumps/Pipe", new Vector3(0.45f, 0.68f, -0.6f), new Vector3(48f, -15f, 35f));
        AddCard(scrapStore, "Plate", "Lumps/Plate", new Vector3(0f, 0.72f, 0.5f), new Vector3(48f, 165f, -8f));

        List<WorldCardPlacement> woodStorePartFull = AddShape(shapes, "WoodStorePartFull");
        AddFourWalls(woodStorePartFull, "Stack", "Logs/EndsTwoRows", "Logs/SideTwoRows", 0.9f, 0.9f, 0f, 0f, Vector2.one, Vector2.one);
        AddLid(woodStorePartFull, "Stack top", "LogTop/Top", 0.9f, 0.64f, Vector2.one);

        // A pallet, so an empty store still shows where the wood goes.
        List<WorldCardPlacement> woodStoreEmpty = AddShape(shapes, "WoodStoreEmpty");
        AddFourWalls(woodStoreEmpty, "Pallet", "Cart/Side", "Cart/Side", 0.9f, 0.9f, 0f, 0f, new Vector2(0.9f, 0.4f), new Vector2(0.9f, 0.4f));
        AddLid(woodStoreEmpty, "Pallet top", "Cart/WholePlanks", 0.9f, 0.16f, new Vector2(0.9f, 2.727f));

        List<WorldCardPlacement> oreStorePartFull = AddShape(shapes, "OreStorePartFull");
        AddFourWalls(oreStorePartFull, "Bin", "Boards/BinWall", "Boards/BinWall", 1f, 1f, 0f, 0f, Vector2.one, Vector2.one);
        AddPile(oreStorePartFull, "OreTop", 0.95f, 0.95f, 0.12f, 0.4f);

        List<WorldCardPlacement> scrapStorePartFull = AddShape(shapes, "ScrapStorePartFull");
        AddFourWalls(scrapStorePartFull, "Bin", "Boards/BinWall", "Boards/BinWall", 1f, 1f, 0f, 0f, Vector2.one, Vector2.one);
        AddPile(scrapStorePartFull, "ScrapTop", 0.95f, 0.95f, 0.12f, 0.4f);

        // Ore and scrap share one empty bin; each store's own colours tell them apart.
        List<WorldCardPlacement> binEmpty = AddShape(shapes, "BinEmpty");
        AddFourWalls(binEmpty, "Bin", "Boards/BinWall", "Boards/BinWall", 1f, 1f, 0f, 0f, Vector2.one, Vector2.one);
        AddLid(binEmpty, "Bin floor", "Cart/WholePlanks", 1f, 0.06f, new Vector2(1f, 3.03f));

        AddTownShapes(shapes);

        List<WorldCardPlacement> rock = AddShape(shapes, "Rock");
        AddBoulder(rock, "Big", new Vector3(-0.14f, 0f, 0.05f), 18f, 0.82f, 1.15f);
        AddBoulder(rock, "Small", new Vector3(0.42f, 0f, -0.3f), -28f, 0.46f, 1f);

        List<WorldCardPlacement> salvagePile = AddShape(shapes, "SalvagePile");
        AddPile(salvagePile, "ScrapTop", 0.72f, 0.5f, 0f, 0.42f);
        AddCard(salvagePile, "Gear", "Lumps/Gear", new Vector3(-0.3f, 0.1f, -0.32f), new Vector3(42f, 14f, 8f), new Vector2(0.6f, 0.6f));
        AddCard(salvagePile, "Plate", "Lumps/Plate", new Vector3(0.36f, 0.08f, -0.34f), new Vector3(46f, -18f, -10f), new Vector2(0.7f, 0.7f));
        AddCard(salvagePile, "Pipe", "Lumps/Pipe", new Vector3(0.1f, 0.12f, 0.36f), new Vector3(58f, 165f, 40f), new Vector2(0.75f, 0.75f));

        List<WorldCardPlacement> scrapPile = AddShape(shapes, "ScrapPile");
        AddPile(scrapPile, "ScrapTop", 0.95f, 0.65f, 0f, 0.62f);
        AddCard(scrapPile, "Gear", "Lumps/Gear", new Vector3(-0.42f, 0.14f, -0.44f), new Vector3(40f, 12f, 10f), new Vector2(0.85f, 0.85f));
        AddCard(scrapPile, "Plate", "Lumps/Plate", new Vector3(0.42f, 0.12f, -0.46f), new Vector3(42f, -16f, -8f));
        AddCard(scrapPile, "Pipe", "Lumps/Pipe", new Vector3(0.05f, 0.35f, -0.25f), new Vector3(38f, 4f, -32f));
        AddCard(scrapPile, "Plate back", "Lumps/Plate", new Vector3(-0.2f, 0.16f, 0.5f), new Vector3(52f, 170f, 12f));

        // The bed has dropped onto its front left corner, where the wheel came off.
        List<WorldCardPlacement> wreckedCart = AddShape(shapes, "WreckedCart");
        AddFourWalls(wreckedCart, "Bed", "Cart/Side", "Cart/End", 0.95f, 0.5f, 0f, 0f, new Vector2(0.95f, 1f), new Vector2(0.909f, 1f));
        AddLid(wreckedCart, "Bed floor", "Cart/Floor", 0.5f, 0.1f, new Vector2(0.95f, 0.909f));
        TurnAndMove(wreckedCart, 0, new Vector3(-5f, 6f, 9f), new Vector3(0.05f, 0.3f, 0.12f));
        AddCard(wreckedCart, "Wheel on the cart", "Chest/Wheel", new Vector3(0.55f, 0f, -0.48f), new Vector3(4f, 6f, 0f));
        AddCard(wreckedCart, "Fallen wheel", "Chest/Wheel", new Vector3(-0.72f, 0.03f, -0.92f), new Vector3(82f, 20f, 0f));
        AddCard(wreckedCart, "Broken pole", "Cart/Pole", new Vector3(-0.85f, 0.3f, -0.1f), new Vector3(60f, 25f, 195f));

        List<WorldCardPlacement> graveMound = AddShape(shapes, "GraveMound");
        AddGraveMound(graveMound, 0.28f);

        List<WorldCardPlacement> graveHole = AddShape(shapes, "GraveHole");
        AddCard(graveHole, "Hole", "Grave/Hole", new Vector3(0f, 0.04f, -0.77f), new Vector3(90f, 0f, 0f));

        List<WorldCardPlacement> headstone = AddShape(shapes, "Headstone");
        AddCard(headstone, "Front", "Stone/Headstone", new Vector3(0f, 0f, -0.1f), Vector3.zero);
        AddCard(headstone, "Back", "Stone/Headstone", new Vector3(0f, 0f, 0.1f), new Vector3(0f, 180f, 0f));
        AddCard(headstone, "Left edge", "Stone/HeadstoneEdge", new Vector3(-0.375f, 0f, 0f), new Vector3(0f, 90f, 0f));
        AddCard(headstone, "Right edge", "Stone/HeadstoneEdge", new Vector3(0.375f, 0f, 0f), new Vector3(0f, -90f, 0f));
        AddCard(headstone, "Left corner", "Stone/HeadstoneCorner", new Vector3(-0.375f, 0.85f, 0f), new Vector3(38.66f, 90f, 0f));
        AddCard(headstone, "Right corner", "Stone/HeadstoneCorner", new Vector3(0.375f, 0.85f, 0f), new Vector3(38.66f, -90f, 0f));
        AddCard(headstone, "Top edge", "Stone/HeadstoneCorner", new Vector3(-0.175f, 1.1f, 0f), new Vector3(90f, 90f, 0f), new Vector2(1f, 1.094f));

        List<WorldCardPlacement> lootCrate = AddShape(shapes, "BanditLootCrate");
        AddFourWalls(lootCrate, "Side", "Boards/CrateSide", "Boards/CrateSide", 0.5f, 0.35f, 0f, 0f, new Vector2(1.111f, 0.778f), new Vector2(0.778f, 0.778f));
        AddLid(lootCrate, "Lid", "Boards/CrateTop", 0.35f, 0.7f, new Vector2(1.111f, 0.778f));

        List<WorldCardPlacement> strongbox = AddShape(shapes, "BanditStrongbox");
        AddFourWalls(strongbox, "Side", "Chest/Front", "Chest/Side", 0.5f, 0.35f, 0f, 0f, Vector2.one, Vector2.one);
        AddLid(strongbox, "Lid", "Chest/Top", 0.35f, 0.7f, Vector2.one);

        List<WorldCardPlacement> log = AddShape(shapes, "Log");
        AddLog(log, 0.25f, 0.825f);

        AddBodySack(AddShape(shapes, "BodySack"));

        List<WorldCardPlacement> battery = AddShape(shapes, "Battery");
        AddFourWalls(battery, "Side", "Battery/Side", "Battery/Side", 0.45f, 0.45f, 0f, 0f, Vector2.one, Vector2.one);
        AddLid(battery, "Lid", "Battery/Top", 0.45f, 1.2f, Vector2.one);
        AddCard(battery, "Left terminal", "Battery/Terminal", new Vector3(-0.22f, 1.2f, 0f), Vector3.zero);
        AddCard(battery, "Left terminal across", "Battery/Terminal", new Vector3(-0.22f, 1.2f, 0f), new Vector3(0f, 90f, 0f));
        AddCard(battery, "Right terminal", "Battery/Terminal", new Vector3(0.22f, 1.2f, 0f), Vector3.zero);
        AddCard(battery, "Right terminal across", "Battery/Terminal", new Vector3(0.22f, 1.2f, 0f), new Vector3(0f, 90f, 0f));

        AddPowerShapes(shapes);

        // Ash and rubble with the burnt beams fallen across it, low enough to walk past and wide enough for a 2 by 2 building.
        List<WorldCardPlacement> burntRuin = AddShape(shapes, "BurntRuin");
        AddPile(burntRuin, "OreTop", 0.9f, 0.8f, 0f, 0.3f);
        AddBeam(burntRuin, "Long beam", new Vector3(-0.05f, 0.2f, -0.15f), new Vector3(0f, 24f, 9f), 1f);
        AddBeamEnd(burntRuin, "Long beam right end", new Vector3(-0.05f, 0.2f, -0.15f), new Vector3(0f, 24f, 9f), 0.9f, -90f);
        AddBeamEnd(burntRuin, "Long beam left end", new Vector3(-0.05f, 0.2f, -0.15f), new Vector3(0f, 24f, 9f), -0.9f, 90f);
        AddBeam(burntRuin, "Short beam", new Vector3(0.2f, 0.16f, 0.3f), new Vector3(0f, -48f, -12f), 0.75f);
        AddBeamEnd(burntRuin, "Short beam left end", new Vector3(0.2f, 0.16f, 0.3f), new Vector3(0f, -48f, -12f), -0.675f, 90f);
        AddCard(burntRuin, "Burnt planks", "Boards/BinWall", new Vector3(-0.3f, 0.05f, 0.5f), new Vector3(38f, 14f, -5f), new Vector2(0.55f, 0.8f));
        return shapes;
    }

    public static List<WorldCardPrefab> DescribePrefabs()
    {
        return new List<WorldCardPrefab>
        {
            MakePrefab(BuildingFolder + "CampCrate", "Art", "CampCrate", new Color32(150, 105, 62, 255), new Color32(196, 146, 92, 255), new Color32(92, 92, 98, 255)),
            MakePrefab(BuildingFolder + "Smelter", "Art", "Smelter", new Color32(122, 116, 112, 255), new Color32(72, 72, 80, 255), new Color32(255, 140, 40, 255)),
            MakePrefab(BuildingFolder + "WoodStore", "Art", "WoodStore", new Color32(118, 78, 44, 255), new Color32(206, 160, 104, 255), new Color32(84, 56, 36, 255)),
            MakePrefab(BuildingFolder + "OreStore", "Art", "OreStore", new Color32(84, 94, 115, 255), new Color32(128, 140, 160, 255), new Color32(214, 190, 110, 255)),
            MakePrefab(BuildingFolder + "ScrapStore", "Art", "ScrapStore", new Color32(158, 92, 51, 255), new Color32(186, 98, 48, 255), new Color32(140, 146, 150, 255)),
            MakePrefab(BuildingFolder + "Battery", "Art", "Battery", new Color32(44, 70, 82, 255), new Color32(176, 122, 62, 255), new Color32(120, 220, 255, 255)),
            MakePrefab(BuildingFolder + "WoodGenerator", "Art", "WoodGenerator", new Color32(96, 88, 86, 255), new Color32(150, 104, 60, 255), new Color32(255, 140, 40, 255)),
            MakePrefab(BuildingFolder + "WoodGenerator", TurningPartName, "Flywheel", new Color32(150, 104, 60, 255), new Color32(58, 60, 66, 255), new Color32(58, 60, 66, 255)),
            MakePrefab(BuildingFolder + "WindTurbine", "Art", "WindTurbineMast", new Color32(118, 84, 54, 255), new Color32(160, 120, 80, 255), new Color32(84, 80, 84, 255)),
            MakePrefab(BuildingFolder + "WindTurbine", TurningPartName, "WindTurbineBlades", new Color32(206, 192, 164, 255), new Color32(150, 104, 60, 255), new Color32(92, 92, 98, 255)),
            MakePrefab(BuildingFolder + "WaterWheel", "Art", "WaterWheelHouse", new Color32(118, 84, 54, 255), new Color32(160, 120, 80, 255), new Color32(84, 80, 84, 255)),
            MakePrefab(BuildingFolder + "WaterWheel", TurningPartName, "WaterWheelWheel", new Color32(134, 96, 60, 255), new Color32(96, 68, 46, 255), new Color32(84, 80, 84, 255)),
            MakePrefab(BuildingFolder + "PowerPole", "Art", "PowerPole", new Color32(110, 78, 50, 255), new Color32(160, 120, 80, 255), new Color32(200, 224, 230, 255)),
            MakePrefab(BuildingFolder + "BodyCooler", "Art", "BodyCooler", new Color32(150, 186, 200, 255), new Color32(70, 92, 108, 255), new Color32(120, 220, 255, 255)),
            MakePrefab(BuildingFolder + "BuildingRuin_Placeholder", "Art", "BurntRuin", new Color32(52, 46, 46, 255), new Color32(92, 86, 84, 255), new Color32(128, 62, 38, 255)),
            MakePrefab(TownFolder + "ShopStall", "Art", "ShopStall", new Color32(138, 102, 66, 255), new Color32(184, 142, 94, 255), new Color32(92, 92, 98, 255)),
            MakePrefab(TownFolder + "TownHouse", "Art", "TownHouse", new Color32(134, 108, 86, 255), new Color32(172, 144, 114, 255), new Color32(84, 80, 84, 255)),
            MakePrefab(TownFolder + "TownBench", "Art", "TownBench", new Color32(118, 84, 54, 255), new Color32(160, 120, 80, 255), new Color32(84, 80, 84, 255)),
            MakePrefab(TownFolder + "TownTable", "Art", "TownTable", new Color32(118, 84, 54, 255), new Color32(160, 120, 80, 255), new Color32(84, 80, 84, 255)),
            MakePrefab(PropFolder + "Rock", "Art", "Rock", new Color32(112, 114, 120, 255), new Color32(142, 144, 150, 255), new Color32(96, 116, 78, 255)),
            MakePrefab(PropFolder + "SalvagePile", "Art", "SalvagePile", new Color32(120, 92, 70, 255), new Color32(150, 112, 72, 255), new Color32(122, 130, 128, 255)),
            MakePrefab(PropFolder + "ScrapPile", "Art", "ScrapPile", new Color32(120, 92, 70, 255), new Color32(168, 92, 52, 255), new Color32(132, 138, 142, 255)),
            MakePrefab(PropFolder + "WreckedCart", "Art", "WreckedCart", new Color32(112, 80, 52, 255), new Color32(146, 108, 72, 255), new Color32(92, 92, 98, 255)),
            MakePrefab(PropFolder + "Grave", "Mound", "GraveMound", new Color32(84, 62, 44, 255), new Color32(112, 86, 60, 255), new Color32(122, 120, 116, 255)),
            MakePrefab(PropFolder + "Grave", "Hole", "GraveHole", new Color32(84, 62, 44, 255), new Color32(112, 86, 60, 255), new Color32(122, 120, 116, 255)),
            MakePrefab(PropFolder + "GraveHeadstone", "Art", "Headstone", new Color32(112, 114, 120, 255), new Color32(142, 144, 150, 255), new Color32(96, 116, 78, 255)),
            MakePrefab(PropFolder + "BanditLootCrate", "Art", "BanditLootCrate", new Color32(96, 66, 46, 255), new Color32(150, 52, 44, 255), new Color32(60, 58, 62, 255)),
            MakePrefab(PropFolder + "BanditStrongbox", "Art", "BanditStrongbox", new Color32(92, 98, 110, 255), new Color32(58, 62, 72, 255), new Color32(214, 176, 84, 255)),
            MakePrefab(PropFolder + "Log", "Art", "Log", new Color32(118, 78, 44, 255), new Color32(206, 160, 104, 255), new Color32(84, 56, 36, 255)),
            MakePrefab(PropFolder + "BodySack", "Art", "BodySack", new Color32(178, 146, 98, 255), new Color32(128, 88, 62, 255), new Color32(220, 200, 156, 255)),
        };
    }

    private static WorldCardPrefab MakePrefab(string prefabPath, string artObjectName, string shapeName, Color baseColour, Color secondColour, Color thirdColour)
    {
        return new WorldCardPrefab
        {
            prefabPath = prefabPath + ".prefab", artObjectName = artObjectName, shapeName = shapeName,
            baseColour = baseColour, secondColour = secondColour, thirdColour = thirdColour,
        };
    }

    private static void AddRectangleCut(List<WorldCardCut> cuts, string sliceName, string cutName, float minX, float minY, float maxX, float maxY)
    {
        AddCut(cuts, sliceName, cutName, new Vector2((minX + maxX) * 0.5f, minY),
            new Vector2(minX, minY), new Vector2(maxX, minY), new Vector2(maxX, maxY), new Vector2(minX, maxY));
    }

    private static void AddCut(List<WorldCardCut> cuts, string sliceName, string cutName, Vector2 pivotMetres, params Vector2[] outlineMetres)
    {
        cuts.Add(new WorldCardCut { sliceName = sliceName, cutName = cutName, pivotMetres = pivotMetres, outlineMetres = outlineMetres });
    }

    // The pile seen from above, cut into the four slopes of a low pyramid: the drawing runs on across the ridges.
    private static void AddPileCuts(List<WorldCardCut> cuts, string sliceName)
    {
        Vector2 peak = new Vector2(1f, 1f);
        AddCut(cuts, sliceName, "SlopeFront", new Vector2(1f, 0.05f), new Vector2(0.05f, 0.05f), new Vector2(1.95f, 0.05f), peak);
        AddCut(cuts, sliceName, "SlopeRight", new Vector2(1.95f, 1f), new Vector2(1.95f, 0.05f), new Vector2(1.95f, 1.95f), peak);
        AddCut(cuts, sliceName, "SlopeBack", new Vector2(1f, 1.95f), new Vector2(1.95f, 1.95f), new Vector2(0.05f, 1.95f), peak);
        AddCut(cuts, sliceName, "SlopeLeft", new Vector2(0.05f, 1f), new Vector2(0.05f, 1.95f), new Vector2(0.05f, 0.05f), peak);
    }

    private static Vector2[] RegularPolygon(Vector2 centre, float radius, int sideCount)
    {
        Vector2[] points = new Vector2[sideCount];
        for (int pointIndex = 0; pointIndex < sideCount; pointIndex++)
        {
            float angle = (pointIndex + 0.5f) * 2f * Mathf.PI / sideCount;
            points[pointIndex] = centre + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
        }

        return points;
    }

    private static List<WorldCardPlacement> AddShape(List<WorldCardShape> shapes, string shapeName)
    {
        WorldCardShape shape = new WorldCardShape { shapeName = shapeName, cards = new List<WorldCardPlacement>() };
        shapes.Add(shape);
        return shape.cards;
    }

    private static WorldCardPlacement WithCut(WorldCardPlacement card, string cutAddress)
    {
        card.cutAddress = cutAddress;
        return card;
    }

    private static void AddCard(List<WorldCardPlacement> cards, string partName, string cutAddress, Vector3 position, Vector3 eulerDegrees)
    {
        AddCard(cards, partName, cutAddress, position, eulerDegrees, Vector2.one);
    }

    private static void AddCard(List<WorldCardPlacement> cards, string partName, string cutAddress, Vector3 position, Vector3 eulerDegrees, Vector2 stretch)
    {
        cards.Add(new WorldCardPlacement
        {
            partName = partName, cutAddress = cutAddress, position = position, rotation = Quaternion.Euler(eulerDegrees), stretch = stretch,
        });
    }

    // Turns and then moves every card from firstCardIndex on, as one piece.
    private static void TurnAndMove(List<WorldCardPlacement> cards, int firstCardIndex, Vector3 eulerDegrees, Vector3 offset)
    {
        Quaternion turn = Quaternion.Euler(eulerDegrees);
        for (int cardIndex = firstCardIndex; cardIndex < cards.Count; cardIndex++)
        {
            WorldCardPlacement card = cards[cardIndex];
            card.position = offset + turn * card.position;
            card.rotation = turn * card.rotation;
            cards[cardIndex] = card;
        }
    }

    // Front, back, left, right.
    private static void AddFourWalls(List<WorldCardPlacement> cards, string partName, string frontCut, string sideCut,
        float halfWidth, float halfDepth, float footHeight, float leanDegrees, Vector2 frontStretch, Vector2 sideStretch)
    {
        AddCard(cards, partName + " front", frontCut, new Vector3(0f, footHeight, -halfDepth), new Vector3(leanDegrees, 0f, 0f), frontStretch);
        AddCard(cards, partName + " back", frontCut, new Vector3(0f, footHeight, halfDepth), new Vector3(leanDegrees, 180f, 0f), frontStretch);
        AddCard(cards, partName + " left", sideCut, new Vector3(-halfWidth, footHeight, 0f), new Vector3(leanDegrees, 90f, 0f), sideStretch);
        AddCard(cards, partName + " right", sideCut, new Vector3(halfWidth, footHeight, 0f), new Vector3(leanDegrees, -90f, 0f), sideStretch);
    }

    private static void AddLid(List<WorldCardPlacement> cards, string partName, string cutAddress, float halfDepth, float height, Vector2 stretch)
    {
        AddCard(cards, partName, cutAddress, new Vector3(0f, height, -halfDepth), new Vector3(90f, 0f, 0f), stretch);
    }

    private static void AddPile(List<WorldCardPlacement> cards, string sliceName, float halfWidth, float halfDepth, float footHeight, float peakHeight)
    {
        float widthStretch = halfWidth / PileCutHalfWidth;
        float depthStretch = halfDepth / PileCutHalfWidth;
        float frontSlopeStretch = Mathf.Sqrt(halfDepth * halfDepth + peakHeight * peakHeight) / PileCutHalfWidth;
        float sideSlopeStretch = Mathf.Sqrt(halfWidth * halfWidth + peakHeight * peakHeight) / PileCutHalfWidth;
        float frontLeanDegrees = Mathf.Atan2(halfDepth, peakHeight) * Mathf.Rad2Deg;
        float sideLeanDegrees = Mathf.Atan2(halfWidth, peakHeight) * Mathf.Rad2Deg;
        AddCard(cards, "Pile front", sliceName + "/SlopeFront", new Vector3(0f, footHeight, -halfDepth), new Vector3(frontLeanDegrees, 0f, 0f), new Vector2(widthStretch, frontSlopeStretch));
        AddCard(cards, "Pile right", sliceName + "/SlopeRight", new Vector3(halfWidth, footHeight, 0f), new Vector3(sideLeanDegrees, -90f, -90f), new Vector2(sideSlopeStretch, depthStretch));
        AddCard(cards, "Pile back", sliceName + "/SlopeBack", new Vector3(0f, footHeight, halfDepth), new Vector3(frontLeanDegrees, 180f, 180f), new Vector2(widthStretch, frontSlopeStretch));
        AddCard(cards, "Pile left", sliceName + "/SlopeLeft", new Vector3(-halfWidth, footHeight, 0f), new Vector3(sideLeanDegrees, 90f, 90f), new Vector2(sideSlopeStretch, depthStretch));
    }

    // A low hipped roof of earth, 0.8 m by 1.4 m.
    private static void AddGraveMound(List<WorldCardPlacement> cards, float peakHeight)
    {
        const float HipRun = 0.4f;
        float slopeStretch = Mathf.Sqrt(HipRun * HipRun + peakHeight * peakHeight) / HipRun;
        float leanDegrees = Mathf.Atan2(HipRun, peakHeight) * Mathf.Rad2Deg;
        AddCard(cards, "Front", "Grave/MoundFront", new Vector3(0f, 0f, -0.7f), new Vector3(leanDegrees, 0f, 0f), new Vector2(1f, slopeStretch));
        AddCard(cards, "Right", "Grave/MoundRight", new Vector3(0.4f, 0f, 0f), new Vector3(leanDegrees, -90f, -90f), new Vector2(slopeStretch, 1f));
        AddCard(cards, "Back", "Grave/MoundBack", new Vector3(0f, 0f, 0.7f), new Vector3(leanDegrees, 180f, 180f), new Vector2(1f, slopeStretch));
        AddCard(cards, "Left", "Grave/MoundLeft", new Vector3(-0.4f, 0f, 0f), new Vector3(leanDegrees, 90f, 90f), new Vector2(slopeStretch, 1f));
    }

    // Four leaning faces and a flat top. The drawn face is 1.4 m wide at the foot, 0.8 m at the top and 0.81 m along the slope.
    private static void AddBoulder(List<WorldCardPlacement> cards, string partName, Vector3 foot, float yawDegrees, float size, float tallness)
    {
        int firstCardIndex = cards.Count;
        float slopeLength = 0.81f * size * tallness;
        float inset = 0.3f * size;
        float leanDegrees = Mathf.Asin(inset / slopeLength) * Mathf.Rad2Deg;
        float height = Mathf.Sqrt(slopeLength * slopeLength - inset * inset);
        Vector2 faceStretch = new Vector2(size, size * tallness);
        AddFourWalls(cards, partName, "Stone/BoulderSide", "Stone/BoulderSide", 0.7f * size, 0.7f * size, 0f, leanDegrees, faceStretch, faceStretch);
        AddLid(cards, partName + " top", "Stone/BoulderTop", 0.4f * size, height, new Vector2(size, size));
        TurnAndMove(cards, firstCardIndex, new Vector3(0f, yawDegrees, 0f), foot);
    }

    private static void AddPowerShapes(List<WorldCardShape> shapes)
    {
        // A firebox on the left driving a dynamo cabinet on the right; the flywheel turns in front of the cabinet.
        List<WorldCardPlacement> woodGenerator = AddShape(shapes, "WoodGenerator");
        float fireboxLeanDegrees = Mathf.Atan2(0.075f, 1.05f) * Mathf.Rad2Deg;
        Vector2 fireboxStretch = new Vector2(0.5f, 0.7f);
        AddFourWalls(woodGenerator, "Firebox", "FurnaceFront/Wall", "FurnaceSide/Wall", 0.5f, 0.5f, 0f, fireboxLeanDegrees, fireboxStretch, fireboxStretch);
        woodGenerator[1] = WithCut(woodGenerator[1], "FurnaceSide/Wall");
        AddLid(woodGenerator, "Firebox top", "FurnaceTop/Top", 0.425f, 1.05f, new Vector2(0.5f, 0.5f));
        Vector2 stackStretch = new Vector2(0.9f, 0.55f);
        Vector3 stackFoot = new Vector3(0.18f, 1.05f, 0.2f);
        AddCard(woodGenerator, "Stack 1", "FurnaceFront/Chimney", stackFoot + Vector3.back * 0.11f, new Vector3(0f, 0f, 90f), stackStretch);
        AddCard(woodGenerator, "Stack 2", "FurnaceFront/Chimney", stackFoot + Vector3.left * 0.11f, new Vector3(0f, 90f, 90f), stackStretch);
        AddCard(woodGenerator, "Stack 3", "FurnaceFront/Chimney", stackFoot + Vector3.forward * 0.11f, new Vector3(0f, 180f, 90f), stackStretch);
        AddCard(woodGenerator, "Stack 4", "FurnaceFront/Chimney", stackFoot + Vector3.right * 0.11f, new Vector3(0f, 270f, 90f), stackStretch);
        TurnAndMove(woodGenerator, 0, Vector3.zero, Vector3.left * 0.48f);
        int firstCabinetCard = woodGenerator.Count;
        Vector2 cabinetStretch = new Vector2(0.95f, 0.75f);
        AddFourWalls(woodGenerator, "Cabinet", "Battery/Side", "Battery/Side", 0.4275f, 0.4275f, 0f, 0f, cabinetStretch, cabinetStretch);
        AddLid(woodGenerator, "Cabinet top", "Battery/Top", 0.4275f, 0.9f, new Vector2(0.95f, 0.95f));
        TurnAndMove(woodGenerator, firstCabinetCard, Vector3.zero, Vector3.right * 0.5f);

        List<WorldCardPlacement> flywheel = AddShape(shapes, "Flywheel");
        AddWheel(flywheel, "Wheel", 0.42f, 0f);

        List<WorldCardPlacement> mast = AddShape(shapes, "WindTurbineMast");
        const float MastHeight = 3.3f;
        AddPost(mast, "Mast", Vector3.zero, MastHeight, 1f);
        AddFourWalls(mast, "Gearbox", "Battery/Top", "Battery/Top", 0.2f, 0.3f, MastHeight - 0.2f, 0f, new Vector2(0.444f, 0.444f), new Vector2(0.667f, 0.444f));
        AddLid(mast, "Gearbox top", "Boards/CrateTop", 0.3f, MastHeight + 0.2f, new Vector2(0.444f, 0.667f));
        AddFourWalls(mast, "Foot", "Boards/CrateSide", "Boards/CrateSide", 0.3f, 0.3f, 0f, 0f, new Vector2(0.667f, 0.45f), new Vector2(0.667f, 0.45f));
        AddLid(mast, "Foot top", "Boards/CrateTop", 0.3f, 0.405f, new Vector2(0.667f, 0.667f));

        List<WorldCardPlacement> blades = AddShape(shapes, "WindTurbineBlades");
        for (int bladeIndex = 0; bladeIndex < 4; bladeIndex++)
        {
            float bladeAngle = bladeIndex * 90f;
            Vector3 bladeFoot = Quaternion.Euler(0f, 0f, bladeAngle) * new Vector3(0.85f, 0f, 0f);
            AddCard(blades, "Blade " + (bladeIndex + 1), "Cart/End", bladeFoot, new Vector3(0f, 0f, bladeAngle), new Vector2(1.2f, 1.1f));
            // The same blade seen from behind.
            Vector3 backFoot = Quaternion.Euler(0f, 0f, bladeAngle) * new Vector3(0.85f, 0.44f, 0.02f);
            AddCard(blades, "Blade back " + (bladeIndex + 1), "Cart/End", backFoot, new Vector3(0f, 180f, 180f - bladeAngle), new Vector2(1.2f, 1.1f));
        }
        AddCard(blades, "Hub", "Lumps/Gear", new Vector3(0f, -0.2f, -0.06f), Vector3.zero, new Vector2(0.5f, 0.5f));

        List<WorldCardPlacement> wheelHouse = AddShape(shapes, "WaterWheelHouse");
        AddFourWalls(wheelHouse, "House", "Boards/BinWall", "Boards/BinWall", 0.85f, 0.7f, 0f, 0f, new Vector2(0.85f, 1.7f), new Vector2(0.7f, 1.7f));
        AddLid(wheelHouse, "House top", "Boards/CrateTop", 0.7f, 1.19f, new Vector2(1.889f, 1.556f));
        AddFourWalls(wheelHouse, "Dynamo", "Battery/Side", "Battery/Side", 0.27f, 0.27f, 1.19f, 0f, new Vector2(0.6f, 0.4f), new Vector2(0.6f, 0.4f));
        AddLid(wheelHouse, "Dynamo top", "Battery/Top", 0.27f, 1.67f, new Vector2(0.6f, 0.6f));
        AddBeam(wheelHouse, "Axle", new Vector3(0f, 0.86f, -1.1f), new Vector3(0f, 90f, 0f), 0.5f);

        List<WorldCardPlacement> wheel = AddShape(shapes, "WaterWheelWheel");
        const float WheelRadius = 1.05f;
        const float WheelHalfDepth = 0.28f;
        AddWheel(wheel, "Rim front", WheelRadius, -WheelHalfDepth);
        AddWheel(wheel, "Rim back", WheelRadius, WheelHalfDepth);
        for (int paddleIndex = 0; paddleIndex < 8; paddleIndex++)
        {
            Quaternion outward = Quaternion.Euler(0f, 0f, paddleIndex * 45f);
            Vector3 paddleFoot = outward * new Vector3(0f, WheelRadius - 0.35f, 0f);
            AddCard(wheel, "Paddle " + (paddleIndex + 1), "Cart/End", paddleFoot, (outward * Quaternion.Euler(0f, 90f, 0f)).eulerAngles, new Vector2(0.6f, 1.1f));
            AddCard(wheel, "Paddle back " + (paddleIndex + 1), "Cart/End", paddleFoot, (outward * Quaternion.Euler(0f, -90f, 0f)).eulerAngles, new Vector2(0.6f, 1.1f));
        }

        List<WorldCardPlacement> powerPole = AddShape(shapes, "PowerPole");
        const float PoleHeight = 2.5f;
        AddPost(powerPole, "Pole", Vector3.zero, PoleHeight, 0.7f);
        AddBeam(powerPole, "Crossbar", new Vector3(0f, PoleHeight - 0.35f, 0f), Vector3.zero, 0.75f);
        AddBeamEnd(powerPole, "Crossbar left end", new Vector3(0f, PoleHeight - 0.35f, 0f), Vector3.zero, -0.675f, 90f);
        AddBeamEnd(powerPole, "Crossbar right end", new Vector3(0f, PoleHeight - 0.35f, 0f), Vector3.zero, 0.675f, -90f);
        for (int side = -1; side <= 1; side += 2)
        {
            Vector3 insulatorFoot = new Vector3(side * 0.5f, PoleHeight - 0.07f, 0f);
            AddCard(powerPole, "Insulator " + (side < 0 ? "left" : "right"), "Battery/Terminal", insulatorFoot, Vector3.zero);
            AddCard(powerPole, "Insulator across " + (side < 0 ? "left" : "right"), "Battery/Terminal", insulatorFoot, new Vector3(0f, 90f, 0f));
        }

        // An ice chest big enough to lie down in, with the machine that keeps it cold on its lid.
        List<WorldCardPlacement> bodyCooler = AddShape(shapes, "BodyCooler");
        AddFourWalls(bodyCooler, "Side", "Chest/Front", "Chest/Side", 0.95f, 0.45f, 0f, 0f, new Vector2(1.9f, 1.15f), new Vector2(1.286f, 1.15f));
        AddLid(bodyCooler, "Lid", "Chest/Top", 0.45f, 0.805f, new Vector2(1.9f, 1.286f));
        int firstMachineCard = bodyCooler.Count;
        AddFourWalls(bodyCooler, "Machine", "Battery/Side", "Battery/Side", 0.25f, 0.25f, 0f, 0f, new Vector2(0.556f, 0.4f), new Vector2(0.556f, 0.4f));
        AddLid(bodyCooler, "Machine top", "Battery/Top", 0.25f, 0.48f, new Vector2(0.556f, 0.556f));
        TurnAndMove(bodyCooler, firstMachineCard, Vector3.zero, new Vector3(0.6f, 0.805f, 0.05f));
    }

    // Round its own middle, facing both ways.
    private static void AddWheel(List<WorldCardPlacement> cards, string partName, float radius, float depth)
    {
        const float DrawnRadius = 0.41f;
        Vector2 stretch = Vector2.one * (radius / DrawnRadius);
        AddCard(cards, partName, "Chest/Wheel", new Vector3(0f, -radius, depth - 0.01f), Vector3.zero, stretch);
        AddCard(cards, partName + " behind", "Chest/Wheel", new Vector3(0f, -radius, depth + 0.01f), new Vector3(0f, 180f, 0f), stretch);
    }

    // Four sides of bark standing up.
    private static void AddPost(List<WorldCardPlacement> cards, string partName, Vector3 foot, float height, float thickness)
    {
        const float BarkWidth = 0.28f;
        const float BarkLength = 1.8f;
        float halfWidth = BarkWidth * thickness * 0.5f;
        Vector2 stretch = new Vector2(height / BarkLength, thickness);
        for (int sideIndex = 0; sideIndex < 4; sideIndex++)
        {
            // The bark is drawn lying down and stands on its long edge, so the card starts half a width to the side.
            Quaternion turn = Quaternion.Euler(0f, sideIndex * 90f, 0f);
            Vector3 edge = turn * new Vector3(halfWidth, height * 0.5f, -halfWidth);
            AddCard(cards, partName + " " + (sideIndex + 1), "Logs/Bark", foot + edge, (turn * Quaternion.Euler(0f, 0f, 90f)).eulerAngles, stretch);
        }
        AddCard(cards, partName + " top", "Logs/BeamEnd", foot + new Vector3(0f, height, -halfWidth), new Vector3(90f, 0f, 0f), Vector2.one * (BarkWidth * thickness / 0.2f));
    }

    private static void AddTownShapes(List<WorldCardShape> shapes)
    {
        // Whoever serves stands at the middle or 1.2 m behind it, so the counter is in front of them and the sign behind both, over their heads.
        List<WorldCardPlacement> shopStall = AddShape(shapes, "ShopStall");
        AddFourWalls(shopStall, "Counter", "Boards/BinWall", "Boards/CrateSide", 1.1f, 0.25f, 0f, 0f, new Vector2(1.1f, 1.357f), new Vector2(0.556f, 1.056f));
        AddLid(shopStall, "Counter top", "Cart/WholePlanks", 0.32f, 0.95f, new Vector2(1.2f, 0.97f));
        TurnAndMove(shopStall, 0, Vector3.zero, Vector3.back * 0.75f);
        int firstCrateCard = shopStall.Count;
        AddFourWalls(shopStall, "Goods", "Boards/CrateSide", "Boards/CrateSide", 0.18f, 0.18f, 0f, 0f, Vector2.one * 0.4f, Vector2.one * 0.4f);
        AddLid(shopStall, "Goods top", "Boards/CrateTop", 0.18f, 0.36f, Vector2.one * 0.4f);
        TurnAndMove(shopStall, firstCrateCard, new Vector3(0f, 18f, 0f), new Vector3(-0.75f, 0.95f, -0.75f));
        const float SignDepth = 1.6f;
        const float PostHeight = 2.7f;
        AddBeam(shopStall, "Post left", new Vector3(-1.15f, PostHeight * 0.5f, SignDepth), new Vector3(0f, 0f, 90f), PostHeight / 1.8f);
        AddBeam(shopStall, "Post right", new Vector3(1.15f, PostHeight * 0.5f, SignDepth), new Vector3(0f, 0f, -90f), PostHeight / 1.8f);
        AddCard(shopStall, "Sign front", "Boards/BinWall", new Vector3(0f, 2.05f, SignDepth - 0.16f), Vector3.zero, new Vector2(1.35f, 1f));
        AddCard(shopStall, "Sign back", "Boards/BinWall", new Vector3(0f, 2.05f, SignDepth + 0.16f), new Vector3(0f, 180f, 0f), new Vector2(1.35f, 1f));
        AddCard(shopStall, "Sign top", "Logs/Bark", new Vector3(0f, 2.75f, SignDepth - 0.16f), new Vector3(90f, 0f, 0f), new Vector2(1.5f, 1.143f));

        List<WorldCardPlacement> townHouse = AddShape(shapes, "TownHouse");
        const float HalfWidth = 2f;
        const float HalfDepth = 1.5f;
        const float WallHeight = 2.4f;
        const float GableHeight = 1.3f;
        const float EavesDepth = 0.35f;
        AddPlanks(townHouse, "Wall front", "Cart/Floor", 1.1f, new Vector3(0f, 0f, -HalfDepth), Vector3.zero, HalfWidth * 2f, WallHeight);
        AddPlanks(townHouse, "Wall back", "Cart/Floor", 1.1f, new Vector3(0f, 0f, HalfDepth), new Vector3(0f, 180f, 0f), HalfWidth * 2f, WallHeight);
        AddPlanks(townHouse, "Wall left", "Cart/Floor", 1.1f, new Vector3(-HalfWidth, 0f, 0f), new Vector3(0f, 90f, 0f), HalfDepth * 2f, WallHeight);
        AddPlanks(townHouse, "Wall right", "Cart/Floor", 1.1f, new Vector3(HalfWidth, 0f, 0f), new Vector3(0f, -90f, 0f), HalfDepth * 2f, WallHeight);
        Vector2 gableStretch = new Vector2(HalfDepth, GableHeight / 0.7f);
        AddCard(townHouse, "Gable left", "Boards/Gable", new Vector3(-HalfWidth, WallHeight, 0f), new Vector3(0f, 90f, 0f), gableStretch);
        AddCard(townHouse, "Gable right", "Boards/Gable", new Vector3(HalfWidth, WallHeight, 0f), new Vector3(0f, -90f, 0f), gableStretch);
        float roofRun = HalfDepth + EavesDepth;
        float roofRise = roofRun * GableHeight / HalfDepth;
        float roofFootHeight = WallHeight + GableHeight - roofRise;
        float roofLeanDegrees = Mathf.Atan2(roofRun, roofRise) * Mathf.Rad2Deg;
        float roofLength = Mathf.Sqrt(roofRun * roofRun + roofRise * roofRise);
        AddPlanks(townHouse, "Roof front", "Boards/BinWall", 0.7f, new Vector3(0f, roofFootHeight, -roofRun), new Vector3(roofLeanDegrees, 0f, 0f), HalfWidth * 2f + 0.5f, roofLength);
        AddPlanks(townHouse, "Roof back", "Boards/BinWall", 0.7f, new Vector3(0f, roofFootHeight, roofRun), new Vector3(roofLeanDegrees, 180f, 0f), HalfWidth * 2f + 0.5f, roofLength);
        AddCard(townHouse, "Door", "Boards/CrateSide", new Vector3(0f, 0f, -HalfDepth - 0.04f), Vector3.zero, new Vector2(1.1f, 2.1f));

        List<WorldCardPlacement> townBench = AddShape(shapes, "TownBench");
        AddFourWalls(townBench, "Side", "Cart/Side", "Cart/Side", 0.8f, 0.2f, 0f, 0f, new Vector2(0.8f, 1.1f), new Vector2(0.2f, 1.1f));
        AddLid(townBench, "Seat", "Cart/WholePlanks", 0.24f, 0.44f, new Vector2(0.88f, 0.727f));

        List<WorldCardPlacement> townTable = AddShape(shapes, "TownTable");
        AddFourWalls(townTable, "Side", "Boards/BinWall", "Boards/BinWall", 0.6f, 0.35f, 0f, 0f, new Vector2(0.6f, 1.1f), new Vector2(0.35f, 1.1f));
        AddLid(townTable, "Top", "Cart/Floor", 0.55f, 0.77f, new Vector2(0.85f, 1f));
    }

    // Two cards by two over a flat face that faces -z before it is turned, so the boards are not drawn far bigger than elsewhere.
    private static void AddPlanks(List<WorldCardPlacement> cards, string partName, string cutAddress, float cutHeight, Vector3 foot, Vector3 eulerDegrees, float width, float height)
    {
        const float CutWidth = 2f;
        int firstCardIndex = cards.Count;
        Vector2 stretch = new Vector2(width * 0.5f / CutWidth, height * 0.5f / cutHeight);
        for (int cardIndex = 0; cardIndex < 4; cardIndex++)
        {
            float sideways = (cardIndex % 2 == 0 ? -0.25f : 0.25f) * width;
            float upwards = cardIndex < 2 ? 0f : height * 0.5f;
            AddCard(cards, partName + " " + (cardIndex + 1), cutAddress, new Vector3(sideways, upwards, 0f), Vector3.zero, stretch);
        }
        TurnAndMove(cards, firstCardIndex, eulerDegrees, foot);
    }

    // A square beam lying along x, with the ends and the underside left out: AddBeamEnd closes the ends that show.
    private static void AddBeam(List<WorldCardPlacement> cards, string partName, Vector3 foot, Vector3 eulerDegrees, float lengthStretch)
    {
        const float BeamWidth = 0.28f;
        int firstCardIndex = cards.Count;
        Vector2 stretch = new Vector2(lengthStretch, 1f);
        AddCard(cards, partName + " front", "Logs/Bark", new Vector3(0f, 0f, -BeamWidth * 0.5f), Vector3.zero, stretch);
        AddCard(cards, partName + " back", "Logs/Bark", new Vector3(0f, 0f, BeamWidth * 0.5f), new Vector3(0f, 180f, 0f), stretch);
        AddLid(cards, partName + " top", "Logs/Bark", BeamWidth * 0.5f, BeamWidth, stretch);
        TurnAndMove(cards, firstCardIndex, eulerDegrees, foot);
    }

    private static void AddBeamEnd(List<WorldCardPlacement> cards, string partName, Vector3 foot, Vector3 eulerDegrees, float distanceAlongBeam, float facingDegrees)
    {
        int firstCardIndex = cards.Count;
        AddCard(cards, partName, "Logs/BeamEnd", new Vector3(distanceAlongBeam, 0f, 0f), new Vector3(0f, facingDegrees, 0f), new Vector2(1.4f, 1.4f));
        TurnAndMove(cards, firstCardIndex, eulerDegrees, foot);
    }

    // A six-sided trunk lying along z, flat side down, with the bottom side left out.
    private static void AddLog(List<WorldCardPlacement> cards, float radius, float halfLength)
    {
        const float DrawnRadius = 0.185f;
        const float DrawnBarkWidth = 0.28f;
        const float DrawnBarkLength = 1.8f;
        float centreHeight = radius * Mathf.Cos(Mathf.PI / 6f);
        Vector2 barkStretch = new Vector2(halfLength * 2f / DrawnBarkLength, radius / DrawnBarkWidth);
        for (int sideIndex = 1; sideIndex < 6; sideIndex++)
        {
            // The card stands on the side's lower edge and climbs round the trunk from there.
            float edgeAngle = (-120f + sideIndex * 60f) * Mathf.Deg2Rad;
            Vector3 edge = new Vector3(Mathf.Cos(edgeAngle) * radius, centreHeight + Mathf.Sin(edgeAngle) * radius, 0f);
            AddCard(cards, "Bark " + sideIndex, "Logs/Bark", edge, new Vector3(sideIndex * 60f - 90f, -90f, 0f), barkStretch);
        }

        Vector2 endStretch = Vector2.one * (radius / DrawnRadius);
        AddCard(cards, "End front", "Logs/End", new Vector3(0f, centreHeight, -halfLength), new Vector3(0f, 0f, 30f), endStretch);
        AddCard(cards, "End back", "Logs/End", new Vector3(0f, centreHeight, halfLength), new Vector3(0f, 180f, 30f), endStretch);
    }

    // The sack from its foot to the frayed end past the rope: how far along z each ring is, and how wide. Drawn by Tools/world_card_art/draw_body_sack.py.
    private static readonly string[] SackSectionNames = { "Foot", "Body", "Shoulder", "Ruffle" };
    private static readonly float[] SackRingDepths = { -0.85f, -0.6f, 0.4f, 0.7f, 0.85f };
    private static readonly float[] SackRingRadii = { 0.17f, 0.29f, 0.29f, 0.07f, 0.16f };
    private const int SackStripCount = 3;
    private const float SackStripSpacing = 0.5f;
    private const float SackStripFoot = 0.05f;
    // A six-sided ring's flat side is this much closer to the middle than its corners.
    private const float SixSidedFlatness = 0.8660254f;

    private static float SackSectionLength(int sectionIndex)
    {
        return new Vector2(
            SackRingDepths[sectionIndex + 1] - SackRingDepths[sectionIndex],
            (SackRingRadii[sectionIndex + 1] - SackRingRadii[sectionIndex]) * SixSidedFlatness).magnitude;
    }

    private static void AddSackCuts(List<WorldCardCut> cuts)
    {
        for (int stripIndex = 0; stripIndex < SackStripCount; stripIndex++)
        {
            float centre = (stripIndex + 0.5f) * SackStripSpacing;
            float foot = SackStripFoot;
            for (int sectionIndex = 0; sectionIndex < SackSectionNames.Length; sectionIndex++)
            {
                float top = foot + SackSectionLength(sectionIndex);
                float halfFootWidth = SackRingRadii[sectionIndex] * 0.5f;
                float halfTopWidth = SackRingRadii[sectionIndex + 1] * 0.5f;
                AddCut(cuts, "Sack", SackSectionNames[sectionIndex] + (stripIndex + 1), new Vector2(centre, foot),
                    new Vector2(centre - halfFootWidth, foot), new Vector2(centre + halfFootWidth, foot),
                    new Vector2(centre + halfTopWidth, top), new Vector2(centre - halfTopWidth, top));
                foot = top;
            }
        }

        AddCut(cuts, "Sack", "End", new Vector2(1.71f, 0.3f), RegularPolygon(new Vector2(1.71f, 0.3f), SackRingRadii[0], 6));
    }

    // Lying along z, flat side down, with the bottom side left out.
    private static void AddBodySack(List<WorldCardPlacement> cards)
    {
        float centreHeight = SackRingRadii[1] * SixSidedFlatness;
        for (int sideIndex = 1; sideIndex < 6; sideIndex++)
        {
            float sideAngle = (-90f + sideIndex * 60f) * Mathf.Deg2Rad;
            Vector3 outward = new Vector3(Mathf.Cos(sideAngle), Mathf.Sin(sideAngle), 0f);
            // The patched strip is the middle one, so it lands on both upper sides.
            string stripName = (sideIndex % SackStripCount + 1).ToString();
            for (int sectionIndex = 0; sectionIndex < SackSectionNames.Length; sectionIndex++)
            {
                Vector3 foot = SackSidePoint(outward, centreHeight, sectionIndex);
                Vector3 along = (SackSidePoint(outward, centreHeight, sectionIndex + 1) - foot).normalized;
                Vector3 across = Vector3.Cross(Vector3.forward, outward);
                Vector3 faceOut = Vector3.Cross(across, along);
                if (Vector3.Dot(faceOut, outward) < 0f) faceOut = -faceOut;
                AddCard(cards, SackSectionNames[sectionIndex] + " " + sideIndex, "Sack/" + SackSectionNames[sectionIndex] + stripName,
                    foot, Quaternion.LookRotation(-faceOut, along).eulerAngles);
            }
        }

        AddCard(cards, "End", "Sack/End", new Vector3(0f, centreHeight, SackRingDepths[0]), new Vector3(0f, 0f, 30f));
    }

    private static Vector3 SackSidePoint(Vector3 outward, float centreHeight, int ringIndex)
    {
        return new Vector3(0f, centreHeight, SackRingDepths[ringIndex]) + outward * (SackRingRadii[ringIndex] * SixSidedFlatness);
    }
}
