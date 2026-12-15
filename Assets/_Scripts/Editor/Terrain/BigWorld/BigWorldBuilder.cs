#if UNITY_EDITOR
using Unity.Scenes;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Builds the git-ignored 11 x 11 big world with a coast falloff on three sides and a horizon ridge on the fourth, then adds the sea and backdrop objects, then the travelling caravans.
public static class BigWorldBuilder
{
    public const int TilesPerSide = 11;
    public const int DefaultSeed = 20261206;
    public const float CoastFalloffWidthMetres = 150f;
    public const float SeaFloorDepthMetres = 8f;
    public const float BeachHalfHeightMetres = 1.5f;
    public const float SeaLevelMarginBelowLandMetres = 3f;
    public const float RidgeHeightMetres = 70f;
    public const int RidgeDepthTiles = 2;
    public const float RidgeWallWidthMetres = 40f;
    public const float BackdropDistanceMetres = 300f;
    public const string WorldEdgeObjectName = "WorldEdge";
    // This assembly cannot reference the caravan setup, so it is run through its menu item.
    public const string TravellingCaravansMenuPath = "Stitch Punk/Content/Add Travelling Caravans To Open World";

    const float TileSizeMetres = 100f;
    const float SeaLevelSampleSpacingMetres = 10f;
    // Only sizes the placeholder cards of the backdrop; the real ridge height comes from the ridge itself.
    const float TypicalLandAboveSeaMetres = SeaLevelMarginBelowLandMetres + 10f;

    public static readonly TerrainTestWorldBuilder.TerrainWorldBuildTarget BigWorldTarget = new TerrainTestWorldBuilder.TerrainWorldBuildTarget
    {
        scenePath = "Assets/Scenes/Sandbox/_BigWorld.unity",
        tileFolder = "Assets/Terrain/_BigWorld",
        subSceneName = "_BigWorld_Sub",
        subScenePath = "Assets/Scenes/SubScenes/_BigWorld_Sub.unity",
        progressTitle = "Build Big World"
    };

    static float? lastSeaLevelMetres;

    public static float? LastSeaLevelMetres => lastSeaLevelMetres;

    [MenuItem("Stitch Punk/Terrain/Dev/Build Big World (11 x 11, sea and ridge)")]
    static void BuildBigWorldFromMenu()
    {
        bool confirmed = EditorUtility.DisplayDialog("Build Big World",
            "This builds the 11 x 11 big world with a sea and a ridge. It takes about 40 minutes, blocks the Editor and replaces " + BigWorldTarget.tileFolder + ".",
            "Build", "Cancel");
        if (!confirmed) return;
        Debug.Log("[Terrain] " + BuildBigWorld(DefaultSeed));
    }

    [MenuItem("Stitch Punk/Terrain/Dev/Add World Edge To Open Big World")]
    static void AddWorldEdgeFromMenu()
    {
        Debug.Log("[Terrain] " + AddWorldEdgeToOpenBigWorld(null));
    }

    public static string BuildBigWorld(int seed)
    {
        string report;
        TerrainRandomWorldBuilder.ShapeProfileBeforeRecipe = ShapeBigWorldEdges;
        try
        {
            report = TerrainRandomWorldBuilder.BuildWorldOfBiomes(BigWorldTarget, TilesPerSide, seed, null);
        }
        finally
        {
            TerrainRandomWorldBuilder.ShapeProfileBeforeRecipe = null;
        }
        if (report != null && report.StartsWith("World built"))
        {
            string edgeReport = AddWorldEdgeToOpenBigWorld();
            report += " | " + edgeReport;
            if (edgeReport.StartsWith("World edge added"))
            {
                bool ranCaravanSetup = EditorApplication.ExecuteMenuItem(TravellingCaravansMenuPath);
                report += ranCaravanSetup ? " | travelling caravans: see the [TravellingCaravans] log line"
                    : " | travelling caravans NOT added: menu " + TravellingCaravansMenuPath + " not found";
            }
        }
        return report;
    }

    public static void ShapeBigWorldEdges(TerrainGenerationProfile profile, int tilesPerSide)
    {
        float half = tilesPerSide / 2 * TileSizeMetres + TileSizeMetres * 0.5f;
        profile.landMinWorld = new Vector2(-half, -half);
        profile.landMaxWorld = new Vector2(half, half);

        profile.coastFalloff.enabled = false;
        profile.horizonRidge.enabled = false;

        // The sea sheet runs under the whole world, so inland ground below sea level would show as sea.
        float lowestGround = float.MaxValue;
        float innerLimit = half - CoastFalloffWidthMetres;
        for (float worldX = -innerLimit; worldX <= innerLimit; worldX += SeaLevelSampleSpacingMetres)
        {
            for (float worldZ = -innerLimit; worldZ <= innerLimit; worldZ += SeaLevelSampleSpacingMetres)
            {
                float ground = TerrainProceduralGenerator.AnalyticHeightAt(profile, worldX, worldZ);
                if (ground < lowestGround) lowestGround = ground;
            }
        }
        float seaLevel = lowestGround - SeaLevelMarginBelowLandMetres;
        lastSeaLevelMetres = seaLevel;

        TerrainCoastFalloff coast = profile.coastFalloff;
        coast.enabled = true;
        coast.seaLevelMetres = seaLevel;
        coast.falloffWidthMetres = CoastFalloffWidthMetres;
        coast.seaFloorDepthMetres = SeaFloorDepthMetres;
        coast.beachHalfHeightMetres = BeachHalfHeightMetres;
        coast.seaOnSouthEdge = true;
        coast.seaOnEastEdge = true;
        coast.seaOnWestEdge = true;
        coast.seaOnNorthEdge = false;
        profile.coastFalloff = coast;

        TerrainHorizonRidge ridge = profile.horizonRidge;
        ridge.enabled = true;
        ridge.edge = TerrainWorldEdgeSide.North;
        ridge.heightMetres = RidgeHeightMetres;
        ridge.depthTiles = RidgeDepthTiles;
        ridge.wallWidthMetres = RidgeWallWidthMetres;
        profile.horizonRidge = ridge;
    }

    public static string AddWorldEdgeToOpenBigWorld(float? seaLevelOverrideMetres = null)
    {
        Scene worldScene = EditorSceneManager.GetActiveScene();
        if (worldScene.path != BigWorldTarget.scenePath)
            return "Refused: open " + BigWorldTarget.scenePath + " first (active scene is '" + worldScene.path + "').";

        float? seaLevel = seaLevelOverrideMetres ?? lastSeaLevelMetres;
        if (!seaLevel.HasValue) return "Refused: no sea level known; pass seaLevelOverrideMetres or build the world in this session.";

        SubScene subScene = null;
        foreach (SubScene candidate in Object.FindObjectsByType<SubScene>(FindObjectsInactive.Include))
        {
            if (candidate.gameObject.name == BigWorldTarget.subSceneName) { subScene = candidate; break; }
        }
        if (subScene == null) return "Refused: no SubScene named '" + BigWorldTarget.subSceneName + "' in the open scene.";

        Unity.Scenes.Editor.SubSceneUtility.EditScene(subScene);
        Scene editingScene = subScene.EditingScene;
        if (!editingScene.IsValid() || !editingScene.isLoaded) return "Refused: the sub-scene could not be opened for editing.";

        TerrainWorldAuthoring authoring = null;
        foreach (GameObject rootObject in editingScene.GetRootGameObjects())
        {
            authoring = rootObject.GetComponentInChildren<TerrainWorldAuthoring>(true);
            if (authoring != null) break;
        }
        if (authoring == null) return "Refused: no TerrainWorldAuthoring in the sub-scene.";

        authoring.bakesWorldEdge = true;
        authoring.seaLevelMetres = seaLevel.Value;
        authoring.seaOnSouthEdge = true;
        authoring.seaOnEastEdge = true;
        authoring.seaOnWestEdge = true;
        authoring.seaOnNorthEdge = false;
        authoring.horizonOnNorthEdge = true;
        authoring.horizonRidgeHeightMetres = RidgeHeightMetres + TypicalLandAboveSeaMetres;
        authoring.horizonBackdropDistanceMetres = BackdropDistanceMetres;
        EditorUtility.SetDirty(authoring);
        EditorSceneManager.SaveScene(editingScene);

        foreach (GameObject rootObject in worldScene.GetRootGameObjects())
        {
            if (rootObject.name == WorldEdgeObjectName) Object.DestroyImmediate(rootObject);
        }
        GameObject worldEdge = new GameObject(WorldEdgeObjectName);
        worldEdge.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        worldEdge.transform.localScale = Vector3.one;
        worldEdge.AddComponent<TerrainSeaSurface>();
        worldEdge.AddComponent<TerrainHorizonBackdrop>();
        SceneManager.MoveGameObjectToScene(worldEdge, worldScene);
        EditorSceneManager.MarkSceneDirty(worldScene);
        EditorSceneManager.SaveScene(worldScene);

        return "World edge added, sea level " + seaLevel.Value.ToString("F2") + " m.";
    }
}
#endif
