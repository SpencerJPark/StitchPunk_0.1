#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using System.Text;
using Unity.Scenes;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Builds Assets/Scenes/GrassSandbox.unity additively: a 3x3 tile world with meadow, plateau + ramp, wheat field, road,
// twenty units, camera, light and the grass carpet. Never touches any scene it did not create.
public static class GrassSandboxSceneBuilder
{
    const string SandboxFolder = "Assets/Terrain/GrassSandbox";
    const string TileFolder = SandboxFolder + "/Tiles";
    const string ScenePath = "Assets/Scenes/GrassSandbox.unity";
    const string SourcePalettePath = "Assets/Terrain/Palettes/Palette_Grassland.asset";
    const string CliffStylePath = "Assets/ScriptableObjects/Terrain/CliffStyles/CliffStyle_Rock.asset";
    const string FollowCameraPrefabPath = "Assets/Prefabs/SetUp/FollowCamera.prefab";
    const string GrassLeafPath = "Assets/Textures/Terrain/Grass/Placeholder/grassleaf.png";
    const string AccentLeafPath = "Assets/Textures/Terrain/Grass/Placeholder/accentleaf.png";
    const float PlateauHeightMetres = 3f;
    const int UnitCount = 20;

    [MenuItem("Stitch Punk/Terrain/Grass Sandbox/Build GrassSandbox")]
    static void BuildFromMenu()
    {
        Debug.Log("[GrassSandbox] " + BuildAndReport());
    }

    public static string BuildAndReport()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return "REFUSED: Editor is in or entering play mode.";

        Scene originalActiveScene = SceneManager.GetActiveScene();
        string refusal = CloseOrRefuseExistingSandboxScene();
        if (refusal != null) return refusal;

        StringBuilder report = new StringBuilder();
        string previousRootFolderOverride = TerrainTileAssets.RootFolderOverride;
        try
        {
            if (AssetDatabase.IsValidFolder(SandboxFolder)) AssetDatabase.DeleteAsset(SandboxFolder);
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) != null) AssetDatabase.DeleteAsset(ScenePath);
            EnsureFolder(TileFolder);

            Scene sandboxScene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            SceneManager.SetActiveScene(sandboxScene);
            EditorSceneManager.SaveScene(sandboxScene, ScenePath);
            TerrainTileAssets.RootFolderOverride = TileFolder;

            TerrainPalette palette = CreatePalette(report);
            List<TerrainTile> tiles = CreateTiles(palette);
            report.AppendLine("tiles=" + tiles.Count + " under " + TileFolder);

            foreach (TerrainTile tile in tiles) TerrainTileBuilder.Rebuild(tile);
            CreatePlateauWithRamp(sandboxScene, report);
            Transform roadsRoot = CreateRoad(sandboxScene, report);
            foreach (TerrainTile tile in tiles) TerrainTileBuilder.Rebuild(tile);

            PaintWheatField(FindTile(tiles, Vector2Int.zero), report);
            EditorSceneManager.SaveScene(sandboxScene, ScenePath);
            BakeRoads(tiles, roadsRoot, report);
            foreach (TerrainTile tile in tiles) TerrainTileBuilder.Rebuild(tile);

            PlaceUnitMarker(FindTile(tiles, Vector2Int.zero), report);
            CreateSceneFurniture(sandboxScene, palette, tiles, report);

            foreach (TerrainTile tile in tiles) GrassCoverGridBaker.BakeTile(tile);
            report.AppendLine("grass cover grid baked on " + tiles.Count + " tiles");

            int convertedCount = 0;
            foreach (TerrainTile tile in tiles)
                if (TerrainTileCreator.ConvertToTileScene(tile, true) != null) convertedCount++;
            report.AppendLine("tiles converted to subscenes=" + convertedCount + " (SubScene objects live under TerrainWorld in the sandbox scene)");

            EditorSceneManager.SaveScene(sandboxScene, ScenePath);
            report.AppendLine("saved " + ScenePath + " (left loaded additively)");
            report.AppendLine("reused: TerrainTileCreator.CreateTile/ConvertToTileScene, TerrainTileAssets, TerrainTileBuilder.Rebuild, EdgeRecreationScenes.CreatePlateau, TerrainTestWorldContent.CreateRoad, TerrainRoadBaker.BakeTile, TerrainCompositor.Composite, GrassCardShapeSetBuilder.Rebuild, GrassCoverGridBaker.BakeTile");
            report.AppendLine("MISSING: wheat is hand paint (paintOverlay), not a TerrainArea recipe; units are one persistent spawn marker (spawns only at runtime once the tile subscene bakes). Director: open Assets/Scenes/GrassSandbox.unity, make sure Tile_* subscenes are loaded, enter Play.");
        }
        catch (System.Exception exception)
        {
            report.AppendLine("ERROR: " + exception.Message + "\n" + exception.StackTrace);
        }
        finally
        {
            TerrainTileAssets.RootFolderOverride = previousRootFolderOverride;
            if (originalActiveScene.IsValid() && originalActiveScene.isLoaded) SceneManager.SetActiveScene(originalActiveScene);
        }
        return report.ToString();
    }

    // Only a clean, already-loaded sandbox scene is closed; anything else of ours that is dirty stops the build.
    static string CloseOrRefuseExistingSandboxScene()
    {
        for (int sceneIndex = 0; sceneIndex < SceneManager.sceneCount; sceneIndex++)
        {
            Scene loadedScene = SceneManager.GetSceneAt(sceneIndex);
            if (loadedScene.path != ScenePath) continue;
            if (loadedScene.isDirty) return "REFUSED: " + ScenePath + " is loaded with unsaved changes; save or close it first.";
            if (SceneManager.sceneCount == 1) return "REFUSED: the sandbox is the only open scene, cannot close it.";
            if (SceneManager.GetActiveScene() == loadedScene) return "REFUSED: the sandbox is the active scene; make another scene active first.";
            EditorSceneManager.CloseScene(loadedScene, true);
            break;
        }
        return null;
    }

    static void EnsureFolder(string folderPath)
    {
        if (AssetDatabase.IsValidFolder(folderPath)) return;
        int lastSlash = folderPath.LastIndexOf('/');
        string parentFolder = folderPath.Substring(0, lastSlash);
        EnsureFolder(parentFolder);
        AssetDatabase.CreateFolder(parentFolder, folderPath.Substring(lastSlash + 1));
    }

    static Color ColourFromHtml(string htmlColour)
    {
        Color parsed;
        ColorUtility.TryParseHtmlString(htmlColour, out parsed);
        return parsed;
    }

    static GrassCoverSettings CreateCoverSettings(string assetName, GrassCardShapeSet shapeSet, bool wheat)
    {
        GrassCoverSettings settings = ScriptableObject.CreateInstance<GrassCoverSettings>();
        settings.shapeSet = shapeSet;
        if (wheat)
        {
            settings.cardsPerSquareMetre = 8f;
            settings.cardWidthMetres = 0.5f;
            settings.cardHeightMetres = 1.1f;
            settings.maxBendDegrees = 35f;
            settings.pressChannel = GrassPressChannel.SlowA;
            settings.recoverySeconds = 90f;
            settings.accentChance = 0f;
            settings.plantKind = GrassPlantKind.Wheat;
            settings.toneDark = ColourFromHtml("#a8812a");
            settings.toneBase = ColourFromHtml("#c9a23a");
            settings.toneLight = ColourFromHtml("#e3c25a");
        }
        else
        {
            settings.cardsPerSquareMetre = 6f;
            settings.cardWidthMetres = 0.7f;
            settings.cardHeightMetres = 0.55f;
            settings.maxBendDegrees = 60f;
            settings.pressChannel = GrassPressChannel.FastB;
            settings.recoverySeconds = 1.5f;
            settings.accentChance = 1f / 60f;
            settings.plantKind = GrassPlantKind.Grass;
            settings.toneDark = ColourFromHtml("#3f7a1c");
            settings.toneBase = ColourFromHtml("#5a9a22");
            settings.toneLight = ColourFromHtml("#7fb62e");
        }
        settings.windFramesPerSecond = 3f;
        AssetDatabase.CreateAsset(settings, SandboxFolder + "/" + assetName + ".asset");
        AssetDatabase.SaveAssetIfDirty(settings);
        return settings;
    }

    static Texture2D CreateWheatGroundTexture()
    {
        const int Resolution = 64;
        Color32[] pixels = new Color32[Resolution * Resolution];
        System.Random random = new System.Random(7);
        for (int pixelIndex = 0; pixelIndex < pixels.Length; pixelIndex++)
        {
            float shade = 0.85f + (float)random.NextDouble() * 0.15f;
            pixels[pixelIndex] = new Color32((byte)(200 * shade), (byte)(165 * shade), (byte)(70 * shade), 255);
        }
        string texturePath = SandboxFolder + "/T_WheatGround.png";
        TerrainSplatCodec.WritePng(texturePath, pixels, Resolution, false);
        return AssetDatabase.LoadAssetAtPath<Texture2D>(texturePath);
    }

    static TerrainPalette CreatePalette(StringBuilder report)
    {
        GrassCardShapeSet shapeSet = ScriptableObject.CreateInstance<GrassCardShapeSet>();
        AssetDatabase.CreateAsset(shapeSet, SandboxFolder + "/GrassCardShapeSet_Sandbox.asset");
        Sprite grassLeaf = AssetDatabase.LoadAssetAtPath<Sprite>(GrassLeafPath);
        Sprite accentLeaf = AssetDatabase.LoadAssetAtPath<Sprite>(AccentLeafPath);
        if (grassLeaf == null || accentLeaf == null) report.AppendLine("WARNING: grassleaf/accentleaf PNG is not imported as a Sprite; shape set is empty.");
        shapeSet.shapeSprites = grassLeaf != null ? new Sprite[] { grassLeaf } : new Sprite[0];
        shapeSet.accentSprites = accentLeaf != null ? new Sprite[] { accentLeaf } : new Sprite[0];
        EditorUtility.SetDirty(shapeSet);
        bool shapeSetBuilt = GrassCardShapeSetBuilder.Rebuild(shapeSet);
        report.AppendLine("shape set built=" + shapeSetBuilt);

        GrassCoverSettings grassSettings = CreateCoverSettings("GrassCover_Meadow", shapeSet, false);
        GrassCoverSettings wheatSettings = CreateCoverSettings("GrassCover_Wheat", shapeSet, true);

        string palettePath = SandboxFolder + "/Palette_GrassSandbox.asset";
        AssetDatabase.CopyAsset(SourcePalettePath, palettePath);
        TerrainPalette palette = AssetDatabase.LoadAssetAtPath<TerrainPalette>(palettePath);
        palette.grass.grassCover = grassSettings;
        palette.special1.layerTexture = CreateWheatGroundTexture();
        palette.special1.tileSizeMetres = 6f;
        palette.special1.grassCover = wheatSettings;
        EditorUtility.SetDirty(palette);
        AssetDatabase.SaveAssetIfDirty(palette);
        report.AppendLine("assets: " + palettePath + ", GrassCover_Meadow, GrassCover_Wheat, GrassCardShapeSet_Sandbox, T_WheatGround.png");
        return palette;
    }

    static List<TerrainTile> CreateTiles(TerrainPalette palette)
    {
        List<TerrainTile> tiles = new List<TerrainTile>();
        for (int coordinateZ = -1; coordinateZ <= 1; coordinateZ++)
        {
            for (int coordinateX = -1; coordinateX <= 1; coordinateX++)
            {
                TerrainTile tile = TerrainTileCreator.CreateTile(new Vector2Int(coordinateX, coordinateZ), TerrainSplatLayer.Grass);
                tile.palette = palette;
                MeshRenderer tileRenderer = tile.GetComponent<MeshRenderer>();
                if (tileRenderer != null && tileRenderer.sharedMaterial != null)
                {
                    palette.ApplyToMaterial(tileRenderer.sharedMaterial);
                    EditorUtility.SetDirty(tileRenderer.sharedMaterial);
                }
                EditorUtility.SetDirty(tile);
                tiles.Add(tile);
            }
        }
        return tiles;
    }

    static TerrainTile FindTile(List<TerrainTile> tiles, Vector2Int coordinate)
    {
        foreach (TerrainTile tile in tiles) if (tile.tileCoordinate == coordinate) return tile;
        return null;
    }

    static void CreatePlateauWithRamp(Scene sandboxScene, StringBuilder report)
    {
        GameObject plateausRoot = new GameObject("Plateaus");
        SceneManager.MoveGameObjectToScene(plateausRoot, sandboxScene);
        TerrainCliffStyle cliffStyle = AssetDatabase.LoadAssetAtPath<TerrainCliffStyle>(CliffStylePath);
        List<Vector2> corners = new List<Vector2>
        {
            new Vector2(-34f, 15f), new Vector2(-8f, 15f), new Vector2(-8f, 38f), new Vector2(-34f, 38f)
        };
        TerrainPlateau plateau = EdgeRecreationScenes.CreatePlateau("SandboxPlateau", plateausRoot.transform, corners, PlateauHeightMetres, cliffStyle);

        GameObject rampObject = new GameObject("Ramp");
        rampObject.transform.SetParent(plateau.transform, false);
        TerrainRamp ramp = rampObject.AddComponent<TerrainRamp>();
        ramp.controlEdgeIndex = 0;
        ramp.alongEdge01 = 0.5f;
        ramp.widthMetres = 6f;
        ramp.runMetres = PlateauHeightMetres * 3f;
        ramp.protrudes = true;
        report.AppendLine("plateau h=" + PlateauHeightMetres + " m with ramp on edge 0; cliffStyle " + (cliffStyle != null ? cliffStyle.name : "MISSING"));
    }

    static Transform CreateRoad(Scene sandboxScene, StringBuilder report)
    {
        TerrainRoadProfile roadProfile = AssetDatabase.LoadAssetAtPath<TerrainRoadProfile>(TerrainTestWorldContent.RoadProfilePath);
        if (roadProfile == null)
        {
            report.AppendLine("MISSING: road profile at " + TerrainTestWorldContent.RoadProfilePath);
            return null;
        }
        GameObject roadsRoot = new GameObject("Roads");
        SceneManager.MoveGameObjectToScene(roadsRoot, sandboxScene);
        List<Vector3> polyline = new List<Vector3>();
        for (int pointIndex = 0; pointIndex <= 8; pointIndex++)
        {
            float worldX = Mathf.Lerp(-45f, 45f, pointIndex / 8f);
            polyline.Add(new Vector3(worldX, 0f, -3f + 4f * Mathf.Sin(worldX * 0.08f)));
        }
        TerrainTestWorldContent.CreateRoad("SandboxRoad", roadsRoot.transform, roadProfile, polyline);
        return roadsRoot.transform;
    }

    static void BakeRoads(List<TerrainTile> tiles, Transform roadsRoot, StringBuilder report)
    {
        if (roadsRoot == null) return;
        // Stamps come only from this scene's roads: RebakeAllRoads would also re-bake and save tiles of other open scenes.
        List<TerrainRoadStamp> stamps = new List<TerrainRoadStamp>();
        foreach (TerrainRoad road in roadsRoot.GetComponentsInChildren<TerrainRoad>()) stamps.Add(TerrainRoadBaker.StampFromRoad(road));
        foreach (TerrainTile tile in tiles)
        {
            TerrainRoadBaker.BakeTile(tile, stamps);
            TerrainRoadRibbonBaker.BakeTileRibbons(tile);
        }
        report.AppendLine("road baked with " + stamps.Count + " stamp(s)");
    }

    static void PaintWheatField(TerrainTile tile, StringBuilder report)
    {
        int resolution = TerrainTileAssets.MaskResolutionFor(tile);
        Color32[] overlay = new Color32[resolution * resolution];
        Color32 wheatColour = TerrainSplatCodec.ColourOfLayer(TerrainSplatLayer.Special1);
        wheatColour.a = 255;
        float texelSizeMetres = TerrainTile.TileSizeMetres / resolution;
        float tileMinX = tile.tileCoordinate.x * TerrainTile.TileSizeMetres - TerrainTile.TileSizeMetres * 0.5f;
        float tileMinZ = tile.tileCoordinate.y * TerrainTile.TileSizeMetres - TerrainTile.TileSizeMetres * 0.5f;
        for (int texelY = 0; texelY < resolution; texelY++)
        {
            for (int texelX = 0; texelX < resolution; texelX++)
            {
                float worldX = tileMinX + (texelX + 0.5f) * texelSizeMetres;
                float worldZ = tileMinZ + (texelY + 0.5f) * texelSizeMetres;
                bool insideField = worldX >= 12f && worldX <= 44f && worldZ >= -40f && worldZ <= -12f;
                if (insideField) overlay[texelY * resolution + texelX] = wheatColour;
            }
        }
        string overlayPath = TerrainTileAssets.PaintOverlayPath(tile.tileCoordinate);
        TerrainSplatCodec.WritePng(overlayPath, overlay, resolution, false);
        tile.tileData.paintOverlay = AssetDatabase.LoadAssetAtPath<Texture2D>(overlayPath);
        TerrainCompositor.Composite(tile);
        EditorUtility.SetDirty(tile.tileData);
        report.AppendLine("wheat field painted as Special1 on tile (0,0), x 12..44 z -40..-12");
    }

    static void PlaceUnitMarker(TerrainTile tile, StringBuilder report)
    {
        Vector3 position = new Vector3(-5f, 0f, -22f);
        float groundHeight = tile.tileData.SampleBilinear(position.x, position.z) + TerrainTileCreator.GroundTopHeight;
        GameObject markerObject = new GameObject("SandboxUnits");
        markerObject.transform.SetParent(tile.transform, false);
        markerObject.transform.position = new Vector3(position.x, groundHeight, position.z);
        TerrainSpawnMarkerAuthoring marker = markerObject.AddComponent<TerrainSpawnMarkerAuthoring>();
        marker.unitType = UnitType.MaleCitizen;
        marker.count = UnitCount;
        marker.radiusMetres = 14f;
        marker.persistent = true;
        marker.respawnAfterGameDays = 0f;
        report.AppendLine("units: 1 persistent spawn marker, " + UnitCount + " MaleCitizen, radius 14 m at (-5,-22), child of tile (0,0)");
    }

    static void CreateSceneFurniture(Scene sandboxScene, TerrainPalette palette, List<TerrainTile> tiles, StringBuilder report)
    {
        GameObject cameraPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(FollowCameraPrefabPath);
        if (cameraPrefab != null) PrefabUtility.InstantiatePrefab(cameraPrefab, sandboxScene);
        else report.AppendLine("MISSING: " + FollowCameraPrefabPath);

        GameObject lightObject = new GameObject("Directional Light");
        SceneManager.MoveGameObjectToScene(lightObject, sandboxScene);
        Light sunLight = lightObject.AddComponent<Light>();
        sunLight.type = LightType.Directional;
        sunLight.color = new Color(1f, 0.96f, 0.86f, 1f);
        lightObject.transform.rotation = Quaternion.Euler(50f, -30f, 0f);
        RenderSettings.sun = sunLight;

        GameObject gradeObject = new GameObject("TerrainGrade");
        SceneManager.MoveGameObjectToScene(gradeObject, sandboxScene);
        gradeObject.AddComponent<TerrainGradeApplier>();

        GameObject weatherObject = new GameObject("WeatherShaderBridge");
        SceneManager.MoveGameObjectToScene(weatherObject, sandboxScene);
        weatherObject.AddComponent<WeatherShaderBridge>();

        GameObject carpetObject = new GameObject("GrassCarpetRenderer");
        SceneManager.MoveGameObjectToScene(carpetObject, sandboxScene);
        GrassCarpetRenderer carpet = carpetObject.AddComponent<GrassCarpetRenderer>();
        carpet.palette = palette;
        List<TerrainTileData> coverTileData = new List<TerrainTileData>();
        foreach (TerrainTile tile in tiles) coverTileData.Add(tile.tileData);
        carpet.coverTileData = coverTileData.ToArray();
        report.AppendLine("scene objects: FollowCamera, Directional Light, TerrainGrade, WeatherShaderBridge, GrassCarpetRenderer (" + coverTileData.Count + " cover tiles)");
    }
}
#endif
