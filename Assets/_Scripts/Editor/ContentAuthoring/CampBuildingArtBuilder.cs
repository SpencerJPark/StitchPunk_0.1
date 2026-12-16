using System.Collections.Generic;
using DotsAnimationToolkit.Authoring;
using DotsAnimationToolkit.Editor;
using UnityEditor;
using UnityEngine;

// Every placeable building as cards fused into one shape set, so all of them are one draw (OS-D21, Array Shapes AS7).
// New art: replace CampBuildings.png (packed masks, black = ink) and run Rebuild; hand-posed assemblies are kept.
public static class CampBuildingArtBuilder
{
    private const string ArtFolder = "Assets/Art/Buildings";
    private const string SourceSheetPath = ArtFolder + "/CampBuildings.png";
    private const string CutoutPath = ArtFolder + "/CampBuildings_Cutout.asset";
    private const string ShapeSetPath = ArtFolder + "/CampBuildingSet.asset";
    private const string PrefabFolder = "Assets/Prefabs/Buildings";
    private const string LitShaderPath = "Packages/com.dotsanimationtoolkit/Shaders/ToolkitShapeSetLit.shadergraph";
    private const string ArtChildName = "Art";

    private const int SheetColumns = 3;
    private const int SheetRows = 3;
    private const int SourcePixelsPerOutputPixel = 2;

    // Every slice is drawn at one scale, so a line is as thick on a crate as on the smelter.
    private const float SliceMetres = 2f;

    private static readonly string[] SliceNames =
        { "Boards", "Logs", "LogTop", "OreTop", "ScrapTop", "Lumps", "FurnaceFront", "FurnaceSide", "FurnaceTop" };

    private struct CardPlacement
    {
        public string partName;
        public string cutAddress;
        public Vector3 position;
        public Vector3 eulerDegrees;
        public Vector2 stretch;
    }

    private sealed class BuildingArt
    {
        public string buildingName;
        public Color baseColour;
        public Color secondColour;
        public Color thirdColour;
        public List<CardPlacement> cards;
    }

    [MenuItem("Stitch Punk/Content Authoring/Camp Buildings/Rebuild Art")]
    private static void RebuildFromMenu()
    {
        Rebuild(false);
    }

    [MenuItem("Stitch Punk/Content Authoring/Camp Buildings/Rebuild Art And Reset Poses")]
    private static void RebuildAndResetFromMenu()
    {
        if (EditorUtility.DisplayDialog("Reset camp building poses",
            "This puts every cut and card of the camp buildings back to the placeholder layout. Poses you changed are lost.", "Reset", "Cancel"))
        {
            Rebuild(true);
        }
    }

    public static bool Rebuild(bool resetCutsAndPoses)
    {
        FlipbookAsset flipbook = BakeDistanceFieldSheet();
        if (flipbook == null) return false;

        CutoutAsset cutout = LoadOrBuildCutout(flipbook, resetCutsAndPoses);
        ShapeSetAsset shapeSet = AssetDatabase.LoadAssetAtPath<ShapeSetAsset>(ShapeSetPath);
        if (shapeSet == null) shapeSet = ShapeSetEditing.CreateShapeSetAsset(ShapeSetPath);

        List<BuildingArt> buildings = DescribeBuildings();
        for (int buildingIndex = 0; buildingIndex < buildings.Count; buildingIndex++)
        {
            SheetAssemblyAsset assembly = LoadOrBuildAssembly(buildings[buildingIndex], cutout, flipbook, resetCutsAndPoses);
            if (!ShapeSetEditing.TryAddOrUpdateAssemblyShape(shapeSet, assembly, 0, buildings[buildingIndex].buildingName,
                out int shapeIndex, out string refusal))
            {
                Debug.LogError("[CampBuildingArt] " + buildings[buildingIndex].buildingName + ": " + refusal);
                return false;
            }
        }

        if (!ShapeSetBakeBuilder.TryBake(shapeSet, out string bakeProblem))
        {
            Debug.LogError("[CampBuildingArt] " + bakeProblem);
            return false;
        }

        Shader litShader = AssetDatabase.LoadAssetAtPath<Shader>(LitShaderPath);
        if (shapeSet.material.shader != litShader)
        {
            shapeSet.material.shader = litShader;
            ShapeSetMaterialBuilder.WriteBakedProperties(shapeSet);
            AssetDatabase.SaveAssetIfDirty(shapeSet.material);
        }

        for (int buildingIndex = 0; buildingIndex < buildings.Count; buildingIndex++)
        {
            PutArtOnPrefab(buildings[buildingIndex], shapeSet);
        }

        return true;
    }

    private static FlipbookAsset BakeDistanceFieldSheet()
    {
        TextureImporter importer = AssetImporter.GetAtPath(SourceSheetPath) as TextureImporter;
        if (importer == null)
        {
            Debug.LogError("[CampBuildingArt] No sheet at " + SourceSheetPath + ".");
            return null;
        }

        TextureImporterSettings settings = new TextureImporterSettings();
        importer.ReadTextureSettings(settings);
        if (settings.textureShape != TextureImporterShape.Texture2DArray || settings.flipbookColumns != SheetColumns
            || settings.flipbookRows != SheetRows || settings.sRGBTexture || settings.npotScale != TextureImporterNPOTScale.None)
        {
            settings.textureShape = TextureImporterShape.Texture2DArray;
            settings.flipbookColumns = SheetColumns;
            settings.flipbookRows = SheetRows;
            settings.sRGBTexture = false;
            settings.mipmapEnabled = true;
            settings.npotScale = TextureImporterNPOTScale.None;
            importer.SetTextureSettings(settings);
            importer.maxTextureSize = 4096;
            importer.SaveAndReimport();
        }

        string bakedPath = FlipbookDistanceFieldBuilder.Bake(SourceSheetPath, SourcePixelsPerOutputPixel, true, out string bakeError);
        if (bakedPath == null)
        {
            Debug.LogError("[CampBuildingArt] " + bakeError);
            return null;
        }

        FlipbookAsset flipbook = FlipbookDistanceFieldBuilder.ConfigureFlipbookForBakedGrid(bakedPath, null);
        for (int sliceIndex = 0; sliceIndex < SliceNames.Length; sliceIndex++)
        {
            flipbook.frames[sliceIndex].name = SliceNames[sliceIndex];
        }

        EditorUtility.SetDirty(flipbook);
        AssetDatabase.SaveAssetIfDirty(flipbook);
        return flipbook;
    }

    private static CutoutAsset LoadOrBuildCutout(FlipbookAsset flipbook, bool reset)
    {
        CutoutAsset cutout = AssetDatabase.LoadAssetAtPath<CutoutAsset>(CutoutPath);
        if (cutout != null && !reset) return cutout;

        if (cutout == null)
        {
            cutout = ScriptableObject.CreateInstance<CutoutAsset>();
            AssetDatabase.CreateAsset(cutout, CutoutPath);
        }

        cutout.flipbook = flipbook;
        cutout.arrayMode = CutoutArrayMode.Cuts;
        cutout.pixelsPerUnit = cutout.FrameSize.x / SliceMetres;
        cutout.cuts.Clear();

        AddRectangleCut(cutout, "Boards", "BinWall", 0f, 1.25f, 2f, 1.95f);
        AddRectangleCut(cutout, "Boards", "CrateSide", 0.05f, 0.1f, 0.95f, 1f);
        AddRectangleCut(cutout, "Boards", "CrateTop", 1.05f, 0.1f, 1.95f, 1f);
        AddRectangleCut(cutout, "Logs", "Ends", 0.1f, 1.01f, 1.9f, 1.99f);
        AddRectangleCut(cutout, "Logs", "EndsTopRow", 0.46f, 1.01f, 1.54f, 1.335f);
        AddRectangleCut(cutout, "Logs", "Side", 0.1f, 0.01f, 1.9f, 0.99f);
        AddRectangleCut(cutout, "Logs", "SideTopRow", 0.1f, 0.01f, 1.9f, 0.335f);
        AddRectangleCut(cutout, "LogTop", "Top", 0.1f, 0.1f, 1.9f, 1.9f);
        AddRectangleCut(cutout, "LogTop", "TopRow", 0.46f, 0.1f, 1.54f, 1.9f);
        AddMoundCuts(cutout, "OreTop");
        AddMoundCuts(cutout, "ScrapTop");
        AddCut(cutout, "Lumps", "BigRock", new Vector2(0.49f, 0.05f), new Vector2(0.06f, 0.04f), new Vector2(0.84f, 0.04f),
            new Vector2(0.93f, 0.3f), new Vector2(0.74f, 0.62f), new Vector2(0.42f, 0.71f), new Vector2(0.14f, 0.52f));
        AddCut(cutout, "Lumps", "SmallRock", new Vector2(1.46f, 0.05f), new Vector2(1.06f, 0.04f), new Vector2(1.74f, 0.04f),
            new Vector2(1.87f, 0.26f), new Vector2(1.68f, 0.52f), new Vector2(1.29f, 0.57f), new Vector2(1.08f, 0.34f));
        AddCut(cutout, "Lumps", "Gear", new Vector2(0.5f, 1.02f), RegularPolygon(new Vector2(0.5f, 1.42f), 0.47f, 8));
        AddRectangleCut(cutout, "Lumps", "Pipe", 1.06f, 0.93f, 1.36f, 1.86f);
        AddCut(cutout, "Lumps", "Plate", new Vector2(1.7f, 0.94f), new Vector2(1.44f, 0.93f), new Vector2(1.96f, 0.93f),
            new Vector2(1.96f, 1.51f), new Vector2(1.8f, 1.64f), new Vector2(1.44f, 1.58f));
        AddCut(cutout, "FurnaceFront", "Wall", new Vector2(1f, 0f), new Vector2(0f, 0f), new Vector2(2f, 0f),
            new Vector2(1.85f, 1.507f), new Vector2(0.15f, 1.507f));
        AddCut(cutout, "FurnaceSide", "Wall", new Vector2(1f, 0f), new Vector2(0f, 0f), new Vector2(2f, 0f),
            new Vector2(1.85f, 1.507f), new Vector2(0.15f, 1.507f));
        // Drawn lying down to share the slice; its pivot is the foot.
        AddCut(cutout, "FurnaceFront", "Chimney", new Vector2(0.05f, 1.76f), new Vector2(0.05f, 1.56f), new Vector2(1.14f, 1.56f),
            new Vector2(1.14f, 1.96f), new Vector2(0.05f, 1.96f));
        AddCut(cutout, "FurnaceFront", "ChimneyTop", new Vector2(1.5f, 1.76f), new Vector2(1.3f, 1.56f), new Vector2(1.7f, 1.56f),
            new Vector2(1.7f, 1.96f), new Vector2(1.3f, 1.96f));
        AddRectangleCut(cutout, "FurnaceTop", "Top", 0.15f, 0.15f, 1.85f, 1.85f);

        EditorUtility.SetDirty(cutout);
        AssetDatabase.SaveAssetIfDirty(cutout);
        return cutout;
    }

    // The pile seen from above, cut into the four slopes of a low pyramid: the drawing runs on across the ridges.
    private static void AddMoundCuts(CutoutAsset cutout, string sliceName)
    {
        Vector2 peak = new Vector2(1f, 1f);
        AddCut(cutout, sliceName, "SlopeFront", new Vector2(1f, 0.05f), new Vector2(0.05f, 0.05f), new Vector2(1.95f, 0.05f), peak);
        AddCut(cutout, sliceName, "SlopeRight", new Vector2(1.95f, 1f), new Vector2(1.95f, 0.05f), new Vector2(1.95f, 1.95f), peak);
        AddCut(cutout, sliceName, "SlopeBack", new Vector2(1f, 1.95f), new Vector2(1.95f, 1.95f), new Vector2(0.05f, 1.95f), peak);
        AddCut(cutout, sliceName, "SlopeLeft", new Vector2(0.05f, 1f), new Vector2(0.05f, 1.95f), new Vector2(0.05f, 0.05f), peak);
    }

    private static void AddRectangleCut(CutoutAsset cutout, string sliceName, string cutName, float minX, float minY, float maxX, float maxY)
    {
        AddCut(cutout, sliceName, cutName, new Vector2((minX + maxX) * 0.5f, minY),
            new Vector2(minX, minY), new Vector2(maxX, minY), new Vector2(maxX, maxY), new Vector2(minX, maxY));
    }

    private static void AddCut(CutoutAsset cutout, string sliceName, string cutName, Vector2 pivotMetres, params Vector2[] outlineMetres)
    {
        float pixelsPerMetre = cutout.pixelsPerUnit;
        List<Vector2> outlinePixels = new List<Vector2>(outlineMetres.Length);
        for (int pointIndex = 0; pointIndex < outlineMetres.Length; pointIndex++)
        {
            outlinePixels.Add(outlineMetres[pointIndex] * pixelsPerMetre);
        }

        CutoutCut cut = CutoutCutEditing.MakePolygonCut(cutout.cuts, sliceName, outlinePixels, cutout.FrameSize);
        cut.name = cutName;
        cut.pivotPixels = pivotMetres * pixelsPerMetre;
        cutout.cuts.Add(cut);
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

    private static SheetAssemblyAsset LoadOrBuildAssembly(BuildingArt building, CutoutAsset cutout, FlipbookAsset flipbook, bool reset)
    {
        string assemblyPath = ArtFolder + "/" + building.buildingName + "_Assembly.asset";
        SheetAssemblyAsset assembly = AssetDatabase.LoadAssetAtPath<SheetAssemblyAsset>(assemblyPath);
        if (assembly != null && !reset) return assembly;

        if (assembly == null)
        {
            assembly = ScriptableObject.CreateInstance<SheetAssemblyAsset>();
            AssetDatabase.CreateAsset(assembly, assemblyPath);
        }

        assembly.parts.Clear();
        assembly.views.Clear();
        assembly.facings = new SheetAssemblyFacing[] { new SheetAssemblyFacing { viewIndex = -1 } };
        for (int cardIndex = 0; cardIndex < building.cards.Count; cardIndex++)
        {
            assembly.AddPart(flipbook, building.cards[cardIndex].partName, cutout);
            assembly.parts[cardIndex].cutAddress = building.cards[cardIndex].cutAddress;
        }

        SheetAssemblyView view = assembly.CreateViewForFacing(0, null, false);
        for (int cardIndex = 0; cardIndex < building.cards.Count; cardIndex++)
        {
            CardPlacement card = building.cards[cardIndex];
            SheetAssemblyPose pose = view.poses[cardIndex];
            pose.centre = new Vector2(card.position.x, card.position.y);
            pose.depth = 0f;
            pose.forward = -card.position.z;
            pose.pitchDegrees = card.eulerDegrees.x;
            pose.yawDegrees = card.eulerDegrees.y;
            pose.rotationDegrees = card.eulerDegrees.z;
            pose.size = card.stretch * SliceMetres;
        }

        EditorUtility.SetDirty(assembly);
        AssetDatabase.SaveAssetIfDirty(assembly);
        return assembly;
    }

    private static List<BuildingArt> DescribeBuildings()
    {
        List<CardPlacement> crate = new List<CardPlacement>();
        AddFourWalls(crate, "Side", "Boards/CrateSide", "Boards/CrateSide", 0.45f, 0f, 0f);
        AddLid(crate, "Lid", "Boards/CrateTop", 0.45f, 0.9f);

        List<CardPlacement> woodStore = new List<CardPlacement>();
        AddFourWalls(woodStore, "Stack", "Logs/Ends", "Logs/Side", 0.9f, 0f, 0f);
        AddLid(woodStore, "Stack top", "LogTop/Top", 0.9f, 0.98f);
        AddCard(woodStore, "Top logs front", "Logs/EndsTopRow", new Vector3(0f, 0.98f, -0.9f), Vector3.zero);
        AddCard(woodStore, "Top logs back", "Logs/EndsTopRow", new Vector3(0f, 0.98f, 0.9f), new Vector3(0f, 180f, 0f));
        AddCard(woodStore, "Top logs left", "Logs/SideTopRow", new Vector3(-0.54f, 0.98f, 0f), new Vector3(0f, 90f, 0f));
        AddCard(woodStore, "Top logs right", "Logs/SideTopRow", new Vector3(0.54f, 0.98f, 0f), new Vector3(0f, -90f, 0f));
        AddLid(woodStore, "Top logs top", "LogTop/TopRow", 0.9f, 1.305f);

        List<CardPlacement> oreStore = new List<CardPlacement>();
        AddFourWalls(oreStore, "Bin", "Boards/BinWall", "Boards/BinWall", 1f, 0f, 0f);
        AddMound(oreStore, "OreTop", 0.5f, 0.5f);
        // Loose pieces lie back against the pile: a card that stands up is a spike when seen from its side.
        AddCard(oreStore, "Rock left", "Lumps/BigRock", new Vector3(-0.35f, 0.72f, -0.45f), new Vector3(48f, 15f, 4f));
        AddCard(oreStore, "Rock right", "Lumps/SmallRock", new Vector3(0.55f, 0.7f, 0.05f), new Vector3(48f, -75f, -6f));
        AddCard(oreStore, "Rock back", "Lumps/BigRock", new Vector3(-0.1f, 0.72f, 0.55f), new Vector3(48f, 170f, 0f));

        List<CardPlacement> scrapStore = new List<CardPlacement>();
        AddFourWalls(scrapStore, "Bin", "Boards/BinWall", "Boards/BinWall", 1f, 0f, 0f);
        AddMound(scrapStore, "ScrapTop", 0.5f, 0.45f);
        AddCard(scrapStore, "Gear", "Lumps/Gear", new Vector3(-0.35f, 0.72f, -0.45f), new Vector3(48f, 20f, 10f));
        AddCard(scrapStore, "Pipe", "Lumps/Pipe", new Vector3(0.5f, 0.72f, -0.1f), new Vector3(42f, -70f, -18f));
        AddCard(scrapStore, "Pipe across", "Lumps/Pipe", new Vector3(0.45f, 0.68f, -0.6f), new Vector3(48f, -15f, 35f));
        AddCard(scrapStore, "Plate", "Lumps/Plate", new Vector3(0f, 0.72f, 0.5f), new Vector3(48f, 165f, -8f));

        // The walls lean in 0.15 m over 1.5 m; their cut narrows by the same, so the corners meet.
        float wallLeanDegrees = Mathf.Atan2(0.15f, 1.5f) * Mathf.Rad2Deg;
        List<CardPlacement> smelter = new List<CardPlacement>();
        AddFourWalls(smelter, "Wall", "FurnaceFront/Wall", "FurnaceSide/Wall", 1f, 0f, wallLeanDegrees);
        smelter[1] = WithCut(smelter[1], "FurnaceSide/Wall");
        AddLid(smelter, "Top", "FurnaceTop/Top", 0.85f, 1.5f);
        Vector3 chimneyFoot = new Vector3(0.6f, 1.5f, 0.6f);
        for (int sideIndex = 0; sideIndex < 4; sideIndex++)
        {
            float yawDegrees = sideIndex * 90f;
            Vector3 outward = Quaternion.Euler(0f, yawDegrees, 0f) * Vector3.back;
            AddCard(smelter, "Chimney " + (sideIndex + 1), "FurnaceFront/Chimney", chimneyFoot + outward * 0.2f, new Vector3(0f, yawDegrees, 90f));
        }

        AddCard(smelter, "Chimney top", "FurnaceFront/ChimneyTop", chimneyFoot + Vector3.up * 1.08f, new Vector3(90f, 0f, 0f));

        return new List<BuildingArt>
        {
            MakeBuilding("CampCrate", crate, new Color32(150, 105, 62, 255), new Color32(196, 146, 92, 255), new Color32(92, 92, 98, 255)),
            MakeBuilding("Smelter", smelter, new Color32(122, 116, 112, 255), new Color32(72, 72, 80, 255), new Color32(255, 140, 40, 255)),
            MakeBuilding("WoodStore", woodStore, new Color32(118, 78, 44, 255), new Color32(206, 160, 104, 255), new Color32(84, 56, 36, 255)),
            MakeBuilding("OreStore", oreStore, new Color32(84, 94, 115, 255), new Color32(128, 140, 160, 255), new Color32(214, 190, 110, 255)),
            MakeBuilding("ScrapStore", scrapStore, new Color32(158, 92, 51, 255), new Color32(186, 98, 48, 255), new Color32(140, 146, 150, 255)),
        };
    }

    private static BuildingArt MakeBuilding(string buildingName, List<CardPlacement> cards, Color baseColour, Color secondColour, Color thirdColour)
    {
        return new BuildingArt
        {
            buildingName = buildingName, cards = cards, baseColour = baseColour, secondColour = secondColour, thirdColour = thirdColour,
        };
    }

    private static CardPlacement WithCut(CardPlacement card, string cutAddress)
    {
        card.cutAddress = cutAddress;
        return card;
    }

    private static void AddCard(List<CardPlacement> cards, string partName, string cutAddress, Vector3 position, Vector3 eulerDegrees)
    {
        cards.Add(new CardPlacement
        {
            partName = partName, cutAddress = cutAddress, position = position, eulerDegrees = eulerDegrees, stretch = Vector2.one,
        });
    }

    // Front, back, left, right; the front faces -z, as an assembly's viewer side does.
    private static void AddFourWalls(List<CardPlacement> cards, string partName, string frontCut, string sideCut, float halfWidth, float footHeight, float leanDegrees)
    {
        AddCard(cards, partName + " front", frontCut, new Vector3(0f, footHeight, -halfWidth), new Vector3(leanDegrees, 0f, 0f));
        AddCard(cards, partName + " back", frontCut, new Vector3(0f, footHeight, halfWidth), new Vector3(leanDegrees, 180f, 0f));
        AddCard(cards, partName + " left", sideCut, new Vector3(-halfWidth, footHeight, 0f), new Vector3(leanDegrees, 90f, 0f));
        AddCard(cards, partName + " right", sideCut, new Vector3(halfWidth, footHeight, 0f), new Vector3(leanDegrees, -90f, 0f));
    }

    private static void AddLid(List<CardPlacement> cards, string partName, string cutAddress, float halfWidth, float height)
    {
        AddCard(cards, partName, cutAddress, new Vector3(0f, height, -halfWidth), new Vector3(90f, 0f, 0f));
    }

    private static void AddMound(List<CardPlacement> cards, string sliceName, float footHeight, float peakHeight)
    {
        const float HalfWidth = 0.95f;
        float slopeStretch = Mathf.Sqrt(HalfWidth * HalfWidth + peakHeight * peakHeight) / HalfWidth;
        float leanDegrees = Mathf.Atan2(HalfWidth, peakHeight) * Mathf.Rad2Deg;
        AddSlope(cards, "Pile front", sliceName + "/SlopeFront", new Vector3(0f, footHeight, -HalfWidth), new Vector3(leanDegrees, 0f, 0f), new Vector2(1f, slopeStretch));
        AddSlope(cards, "Pile right", sliceName + "/SlopeRight", new Vector3(HalfWidth, footHeight, 0f), new Vector3(leanDegrees, -90f, -90f), new Vector2(slopeStretch, 1f));
        AddSlope(cards, "Pile back", sliceName + "/SlopeBack", new Vector3(0f, footHeight, HalfWidth), new Vector3(leanDegrees, 180f, 180f), new Vector2(1f, slopeStretch));
        AddSlope(cards, "Pile left", sliceName + "/SlopeLeft", new Vector3(-HalfWidth, footHeight, 0f), new Vector3(leanDegrees, 90f, 90f), new Vector2(slopeStretch, 1f));
    }

    private static void AddSlope(List<CardPlacement> cards, string partName, string cutAddress, Vector3 position, Vector3 eulerDegrees, Vector2 stretch)
    {
        cards.Add(new CardPlacement
        {
            partName = partName, cutAddress = cutAddress, position = position, eulerDegrees = eulerDegrees, stretch = stretch,
        });
    }

    // Only the picture changes: scripts, colliders and the root stay. The Art child carries nothing else, because extra
    // components would put a building in a draw of its own.
    private static void PutArtOnPrefab(BuildingArt building, ShapeSetAsset shapeSet)
    {
        string prefabPath = PrefabFolder + "/" + building.buildingName + ".prefab";
        GameObject prefabRoot = PrefabUtility.LoadPrefabContents(prefabPath);
        try
        {
            MeshRenderer[] oldRenderers = prefabRoot.GetComponentsInChildren<MeshRenderer>(true);
            for (int rendererIndex = 0; rendererIndex < oldRenderers.Length; rendererIndex++)
            {
                GameObject oldArt = oldRenderers[rendererIndex].gameObject;
                Object.DestroyImmediate(oldRenderers[rendererIndex]);
                MeshFilter oldFilter = oldArt.GetComponent<MeshFilter>();
                if (oldFilter != null) Object.DestroyImmediate(oldFilter);

                bool isEmpty = oldArt != prefabRoot && oldArt.transform.childCount == 0 && oldArt.GetComponents<Component>().Length == 1;
                if (isEmpty) Object.DestroyImmediate(oldArt);
            }

            Transform artTransform = prefabRoot.transform.Find(ArtChildName);
            bool isNewArt = artTransform == null;
            if (isNewArt)
            {
                artTransform = new GameObject(ArtChildName).transform;
                artTransform.SetParent(prefabRoot.transform, false);
            }

            ShapeSetRendererAuthoring shapeRenderer = artTransform.GetComponent<ShapeSetRendererAuthoring>();
            if (shapeRenderer == null) shapeRenderer = artTransform.gameObject.AddComponent<ShapeSetRendererAuthoring>();
            shapeRenderer.shapeSet = shapeSet;
            shapeRenderer.shapeName = building.buildingName;
            if (isNewArt)
            {
                shapeRenderer.ownColours = true;
                shapeRenderer.baseColour = building.baseColour;
                shapeRenderer.secondColour = building.secondColour;
                shapeRenderer.thirdColour = building.thirdColour;
            }

            PrefabUtility.SaveAsPrefabAsset(prefabRoot, prefabPath);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(prefabRoot);
        }
    }
}
