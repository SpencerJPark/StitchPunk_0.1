#if UNITY_EDITOR
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Splines;

// Stitch Punk > Terrain > Edge Recreations > Build WideWorld: one seeded ~80 x 45 m scene (tiers, low plateau, river, shelf, pond, two ground regions).
public static class WideWorldRecreationScene
{
    public const string SceneName = "WideWorld";
    public const string ScenePath = "Assets/Scenes/Sandbox/EdgeRecreations/WideWorld.unity";

    const int ContentSeed = 20261129;
    const string TileFolder = "Assets/Terrain/EdgeRecreations/WideWorld";
    const string SubScenePath = "Assets/Scenes/Sandbox/EdgeRecreations/WideWorld_Sub.unity";
    const string WaterRootName = "WideWorldWater";
    const string WaterProfilePath = "Assets/Terrain/EdgeRecreations/Edges3/WaterProfile_Edges3.asset";
    const string TileSubSceneNamePrefix = "Tile_";
    const float CameraDistanceMetres = 95f;
    const float BigPlateauHeightMetres = 8f;
    const float TierPlateauHeightMetres = 11f;
    const float LowPlateauHeightMetres = 2.5f;
    const float ShelfHeightMetres = 1.3f;
    const float HollowHeightMetres = -0.8f;
    const float PondWaterLevelMetres = -0.3f;
    // The water body's box must cover the whole hollow: water only draws inside the box, so a smaller one shows as a square sheet.
    const float PondHalfExtentMetres = 12f;
    const float RiverChannelDepthMetres = 1.0f;
    const float RiverWaterBelowGroundMetres = 0.5f;
    // Negative: the channel is narrower than the water ribbon, so the water runs under both banks and meets the rock.
    // A channel wider than the ribbon leaves the ribbon standing proud of a dry channel floor.
    const float RiverBankMarginMetres = -0.8f;
    // A ramp reads as a way up, not a wedge, at about 1 in 2.5.
    const float RampRunPerMetreOfRise = 2.5f;
    const string RiverChannelPlateauName = "WideWorld_F_RiverChannel";

    const string BigPlateauName = "WideWorld_A_Big";
    const string TierPlateauName = "WideWorld_B_Tier";
    const string LowPlateauName = "WideWorld_C_Low";
    const string ShelfPlateauName = "WideWorld_D_Shelf";
    const string HollowPlateauName = "WideWorld_E_Hollow";

    [MenuItem("Stitch Punk/Terrain/Dev/Edge Recreations/Build WideWorld")]
    static void BuildFromMenu()
    {
        UnityEngine.Debug.Log("[EdgeRecreations] " + Build());
    }

    public static string Build()
    {
        try
        {
            if (EditorApplication.isPlaying) return "ERROR: cannot build while playing.";
            if (!AssetDatabase.IsValidFolder("Assets/Scenes/Sandbox/EdgeRecreations")) AssetDatabase.CreateFolder("Assets/Scenes/Sandbox", "EdgeRecreations");
            TerrainTestWorldBuilder.TerrainWorldBuildTarget target = new TerrainTestWorldBuilder.TerrainWorldBuildTarget
            {
                scenePath = ScenePath,
                tileFolder = TileFolder,
                subSceneName = SceneName + "_Sub",
                subScenePath = SubScenePath,
                progressTitle = "WideWorld recreation"
            };
            StringBuilder report = new StringBuilder();
            string worldReport = TerrainTestWorldBuilder.BuildWorld(target, 3, delegate(int tilesPerSide)
            {
                EdgeRecreationScenes.CreateRecreationCamera(CameraDistanceMetres);
                report.Append(CreateContent(EditorSceneManager.GetActiveScene())).Append(' ');
                EditTileSubScenes();
                int rebuiltTiles = RebuildEveryLoadedTile();
                TerrainWaterBaker.RebakeAllWater(false);
                EdgeRecreationScenes.KeepSingleDirectionalLight();
                report.Append("tilesRebuilt=" + rebuiltTiles);
            });
            return worldReport + " | " + report;
        }
        catch (System.Exception exception)
        {
            return "ERROR: " + exception.Message;
        }
    }

    public static string Open()
    {
        try
        {
            if (EditorApplication.isPlaying) return "ERROR: cannot open a recreation scene while playing.";
            if (!File.Exists(ScenePath)) return "ERROR: scene not found at " + ScenePath;
            EditorSceneManager.SaveOpenScenes();
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            int tileSubSceneCount = EditTileSubScenes();
            return "Opened " + ScenePath + " with " + tileSubSceneCount + " tile subscenes in edit mode.";
        }
        catch (System.Exception exception)
        {
            return "ERROR: " + exception.Message;
        }
    }

    public static string RelayoutOpenScene()
    {
        try
        {
            Scene activeScene = EditorSceneManager.GetActiveScene();
            if (activeScene.name != SceneName) return "ERROR: active scene is " + activeScene.name + ", expected " + SceneName;
            DestroyRootIfPresent(EdgeRecreationScenes.PlateausRootName);
            DestroyRootIfPresent(WaterRootName);
            RemoveTemplateFeatures();
            string contentReport = CreateContent(activeScene);
            EditorSceneManager.MarkSceneDirty(activeScene);
            EditorSceneManager.SaveScene(activeScene);
            return contentReport;
        }
        catch (System.Exception exception)
        {
            return "ERROR: " + exception.Message;
        }
    }

    public static string RebuildAndPaint()
    {
        try
        {
            string activeSceneName = SceneManager.GetActiveScene().name;
            if (activeSceneName != SceneName) return "ERROR: active scene is " + activeSceneName + ", expected " + SceneName;
            Stopwatch stopwatch = Stopwatch.StartNew();
            int tileCount = RebuildEveryLoadedTile();
            TerrainWaterBaker.RebakeAllWater(false);
            string paintReport = PaintGround();
            RebuildEveryLoadedTile();
            stopwatch.Stop();
            return "Rebuilt " + tileCount + " tiles twice, painted (" + paintReport + ") in " + stopwatch.Elapsed.TotalSeconds.ToString("F1") + " s.";
        }
        catch (System.Exception exception)
        {
            return "ERROR: " + exception.Message;
        }
    }

    static void DestroyRootIfPresent(string rootName)
    {
        GameObject existing = GameObject.Find(rootName);
        if (existing != null) Object.DestroyImmediate(existing);
    }

    // The test-world template brings its own river and a rectangular forest area; neither belongs in this scene.
    static void RemoveTemplateFeatures()
    {
        foreach (TerrainRiver river in Object.FindObjectsByType<TerrainRiver>(FindObjectsInactive.Include))
            if (river.name == "TestWorldRiver") Object.DestroyImmediate(river.gameObject);
        foreach (TerrainArea area in Object.FindObjectsByType<TerrainArea>(FindObjectsInactive.Include))
            Object.DestroyImmediate(area.gameObject);
    }

    static int EditTileSubScenes()
    {
        List<Unity.Scenes.SubScene> tileSubScenes = new List<Unity.Scenes.SubScene>();
        foreach (Unity.Scenes.SubScene subScene in Object.FindObjectsByType<Unity.Scenes.SubScene>(FindObjectsInactive.Include))
            if (subScene.name.StartsWith(TileSubSceneNamePrefix)) tileSubScenes.Add(subScene);
        Unity.Scenes.Editor.SubSceneUtility.EditScene(tileSubScenes.ToArray());
        return tileSubScenes.Count;
    }

    static int RebuildEveryLoadedTile()
    {
        TerrainTile[] tiles = Object.FindObjectsByType<TerrainTile>(FindObjectsInactive.Exclude);
        foreach (TerrainTile tile in tiles) TerrainTileBuilder.Rebuild(tile);
        return tiles.Length;
    }

    // Lower ground is Grass west of this seeded x and Dirt east of it.
    static float ComputeGroundSplitWorldX()
    {
        System.Random splitRandom = new System.Random(ContentSeed);
        return EdgeRecreationScenes.FrameCentre.x + Mathf.Lerp(-6f, 12f, (float)splitRandom.NextDouble());
    }

    // The boundary between the two ground types swings in long lobes, never a ruled line.
    static float GroundSplitWorldXAt(float groundSplitWorldX, float worldZ)
    {
        return groundSplitWorldX + 7f * Mathf.Sin(worldZ / 13f + 0.7f) + 3f * Mathf.Sin(worldZ / 5.3f + 2.1f);
    }

    static List<Vector2> BuildLobedOutline(System.Random random, Vector2 centre, float radiusX, float radiusZ, int controlPointCount, float jitterFraction)
    {
        List<Vector2> points = new List<Vector2>(controlPointCount);
        for (int pointIndex = 0; pointIndex < controlPointCount; pointIndex++)
        {
            float angleRadians = pointIndex / (float)controlPointCount * Mathf.PI * 2f;
            float radiusScale = 1f + ((float)random.NextDouble() * 2f - 1f) * jitterFraction;
            points.Add(new Vector2(centre.x + Mathf.Cos(angleRadians) * radiusX * radiusScale, centre.y + Mathf.Sin(angleRadians) * radiusZ * radiusScale));
        }
        return points;
    }

    static string CreateContent(Scene targetScene)
    {
        System.Random random = new System.Random(ContentSeed);
        random.NextDouble();
        Vector2 frameCentre = new Vector2(EdgeRecreationScenes.FrameCentre.x, EdgeRecreationScenes.FrameCentre.z);
        TerrainCliffStyle rockStyle = EdgeRecreationScenes.LoadOrCreateStyleCopy(EdgeRecreationScenes.Edges1SnowRockStyleName, "Rock");

        GameObject plateausRoot = new GameObject(EdgeRecreationScenes.PlateausRootName);
        SceneManager.MoveGameObjectToScene(plateausRoot, targetScene);
        Transform root = plateausRoot.transform;

        Vector2 bigCentre = frameCentre + new Vector2(-18f, 22f);
        TerrainPlateau bigPlateau = EdgeRecreationScenes.CreatePlateau(BigPlateauName, root,
            BuildLobedOutline(random, bigCentre, 17f, 13f, 11, 0.18f), BigPlateauHeightMetres, rockStyle);
        EdgeRecreationScenes.CreatePlateau(TierPlateauName, root,
            BuildLobedOutline(random, bigCentre + new Vector2(-1.5f, 1f), 8f, 6.5f, 9, 0.15f), TierPlateauHeightMetres, rockStyle);
        EdgeRecreationScenes.CreatePlateau(LowPlateauName, root,
            BuildLobedOutline(random, frameCentre + new Vector2(26f, 21f), 10f, 8f, 9, 0.2f), LowPlateauHeightMetres, rockStyle);
        EdgeRecreationScenes.CreatePlateau(ShelfPlateauName, root,
            BuildLobedOutline(random, frameCentre + new Vector2(8f, -17f), 15f, 4f, 10, 0.15f), ShelfHeightMetres, rockStyle);
        Vector2 hollowCentre = frameCentre + new Vector2(-26f, -22f);
        EdgeRecreationScenes.CreatePlateau(HollowPlateauName, root,
            BuildLobedOutline(random, hollowCentre, 9f, 9f, 8, 0.1f), HollowHeightMetres, rockStyle);
        AddRampToPlateau(bigPlateau);

        TerrainWaterProfile waterProfile = AssetDatabase.LoadAssetAtPath<TerrainWaterProfile>(WaterProfilePath);
        GameObject waterRoot = new GameObject(WaterRootName);
        SceneManager.MoveGameObjectToScene(waterRoot, targetScene);
        TerrainRiver river = CreateRiver(waterRoot.transform, GetOrCreateRockBankRiverProfile(waterProfile), random, frameCentre);
        // Banks: a shallow channel along the river, so both sides get low rock walls and the rim cap instead of water lying flat on the ground.
        List<Vector2> riverChannelOutline = TerrainRiverBankOutline.Build(river, RiverBankMarginMetres);
        if (riverChannelOutline != null)
            EdgeRecreationScenes.CreatePlateau(RiverChannelPlateauName, root, riverChannelOutline, -RiverChannelDepthMetres, rockStyle);
        CreatePond(waterRoot.transform, waterProfile, hollowCentre);

        string profileNote = waterProfile == null ? " WARNING: water profile missing at " + WaterProfilePath : "";
        return "plateaus=" + root.childCount + " groundSplitX=" + ComputeGroundSplitWorldX().ToString("F1") + profileNote;
    }

    static void AddRampToPlateau(TerrainPlateau plateau)
    {
        GameObject rampObject = new GameObject("Ramp");
        rampObject.transform.SetParent(plateau.transform, false);
        TerrainRamp ramp = rampObject.AddComponent<TerrainRamp>();
        ramp.controlEdgeIndex = 0;
        ramp.alongEdge01 = 0.5f;
        ramp.widthMetres = 6f;
        ramp.runMetres = BigPlateauHeightMetres * RampRunPerMetreOfRise;
        ramp.protrudes = true;
    }

    // A river's own carve digs a flat bed with a 4 m earth slope outside the water, which leaves nothing for a rock bank to stand on.
    // This profile carves nothing (its bed sits above the water level): the channel plateau gives the depth, with walls.
    static TerrainWaterProfile GetOrCreateRockBankRiverProfile(TerrainWaterProfile sourceProfile)
    {
        if (sourceProfile == null) return null;
        string profilePath = TileFolder + "/WaterProfile_WideWorld_RockBankRiver.asset";
        TerrainWaterProfile profile = AssetDatabase.LoadAssetAtPath<TerrainWaterProfile>(profilePath);
        if (profile == null)
        {
            profile = Object.Instantiate(sourceProfile);
            AssetDatabase.CreateAsset(profile, profilePath);
        }
        profile.waterMaterial = sourceProfile.waterMaterial;
        profile.bedDepthMetres = -0.6f;
        profile.bankSlopeMetres = 0f;
        EditorUtility.SetDirty(profile);
        return profile;
    }

    static TerrainRiver CreateRiver(Transform parent, TerrainWaterProfile waterProfile, System.Random random, Vector2 frameCentre)
    {
        if (waterProfile == null) return null;
        GameObject riverObject = new GameObject("WideWorld_River");
        riverObject.transform.SetParent(parent, false);
        SplineContainer container = riverObject.AddComponent<SplineContainer>();
        TerrainRiver river = riverObject.AddComponent<TerrainRiver>();
        river.profile = waterProfile;
        river.startWaterLevelMetres = -RiverWaterBelowGroundMetres;
        const int KnotCount = 7;
        float[] zOffsets = new float[KnotCount];
        for (int knotIndex = 0; knotIndex < KnotCount; knotIndex++) zOffsets[knotIndex] = ((float)random.NextDouble() * 2f - 1f) * 4f;
        TerrainTestWorldContent.FillSpline(container.Spline, KnotCount, false, delegate(int knotIndex)
        {
            float worldX = frameCentre.x - 60f + knotIndex / (float)(KnotCount - 1) * 120f;
            return new Vector3(worldX, 0f, frameCentre.y - 2f + zOffsets[knotIndex]);
        });
        return river;
    }

    static void CreatePond(Transform parent, TerrainWaterProfile waterProfile, Vector2 hollowCentre)
    {
        GameObject pondObject = new GameObject("WideWorld_Pond");
        pondObject.transform.SetParent(parent, false);
        TerrainWaterBody pond = pondObject.AddComponent<TerrainWaterBody>();
        pond.waterLevelMetres = PondWaterLevelMetres;
        pond.boundsMin = new Vector3(hollowCentre.x - PondHalfExtentMetres, -50f, hollowCentre.y - PondHalfExtentMetres);
        pond.boundsMax = new Vector3(hollowCentre.x + PondHalfExtentMetres, 50f, hollowCentre.y + PondHalfExtentMetres);
        pond.profile = waterProfile;
    }

    static TerrainSplatLayer PlateauTopLayer(string plateauName)
    {
        if (plateauName == LowPlateauName) return TerrainSplatLayer.Grass;
        if (plateauName == ShelfPlateauName || plateauName == HollowPlateauName || plateauName == RiverChannelPlateauName) return TerrainSplatLayer.Dirt;
        return TerrainSplatLayer.Stone;
    }

    static string PaintGround()
    {
        // Edges2's land palette (forest floor greens); Edges3's paints the Grass layer as sea floor.
        TerrainPalette palette = EdgeRecreationScenes.CreateOrUpdatePalette(2, TileFolder + "/Palette_WideWorld.asset");
        float groundSplitWorldX = ComputeGroundSplitWorldX();
        Color32 westColour = TerrainSplatCodec.ColourOfLayer(TerrainSplatLayer.Grass);
        Color32 eastColour = TerrainSplatCodec.ColourOfLayer(TerrainSplatLayer.Dirt);
        Color32 rampColour = TerrainSplatCodec.ColourOfLayer(TerrainSplatLayer.Grass);

        // Same list and order the field is built from, so topPlateauIndex indexes it directly.
        List<TerrainPlateau> plateaus = TerrainSurfaceTileAssembly.FindLoadedPlateaus();
        Color32[] plateauTopColours = new Color32[plateaus.Count];
        for (int plateauIndex = 0; plateauIndex < plateaus.Count; plateauIndex++)
            plateauTopColours[plateauIndex] = TerrainSplatCodec.ColourOfLayer(PlateauTopLayer(plateaus[plateauIndex].name));

        StringBuilder report = new StringBuilder();
        foreach (TerrainTile tile in Object.FindObjectsByType<TerrainTile>(FindObjectsInactive.Exclude))
        {
            tile.palette = palette;
            MeshRenderer tileRenderer = tile.GetComponent<MeshRenderer>();
            if (tileRenderer != null && tileRenderer.sharedMaterial != null) palette.ApplyToMaterial(tileRenderer.sharedMaterial);
            if (tile.tileData == null) TerrainTileAssets.EnsureTileData(tile);

            int resolution = TerrainTileAssets.MaskResolutionFor(tile);
            Color32[] overlay = new Color32[resolution * resolution];
            float texelSizeMetres = TerrainTile.TileSizeMetres / resolution;
            float tileMinX = tile.tileCoordinate.x * TerrainTile.TileSizeMetres - TerrainTile.TileSizeMetres * 0.5f;
            float tileMinZ = tile.tileCoordinate.y * TerrainTile.TileSizeMetres - TerrainTile.TileSizeMetres * 0.5f;
            bool hasField = TerrainSurfaceTileAssembly.TryBuildFieldForTile(tile, out TerrainSurfaceField field);
            for (int texelY = 0; texelY < resolution; texelY++)
            {
                for (int texelX = 0; texelX < resolution; texelX++)
                {
                    float worldX = tileMinX + (texelX + 0.5f) * texelSizeMetres;
                    float worldZ = tileMinZ + (texelY + 0.5f) * texelSizeMetres;
                    Color32 texelColour = worldX < GroundSplitWorldXAt(groundSplitWorldX, worldZ) ? westColour : eastColour;
                    if (hasField)
                    {
                        TerrainSurfaceSample surfaceSample = field.Sample(new Unity.Mathematics.float2(worldX, worldZ));
                        if (surfaceSample.topPlateauIndex >= 0 && surfaceSample.topPlateauIndex < plateauTopColours.Length) texelColour = plateauTopColours[surfaceSample.topPlateauIndex];
                        // A ramp is a way up from the lower ground, so it wears the lower ground's fill, whatever the plateau's top is.
                        if (surfaceSample.onRamp) texelColour = rampColour;
                    }
                    overlay[texelY * resolution + texelX] = texelColour;
                }
            }

            string overlayPath = TerrainTileAssets.PaintOverlayPath(tile.tileCoordinate);
            TerrainSplatCodec.WritePng(overlayPath, overlay, resolution, false);
            tile.tileData.paintOverlay = AssetDatabase.LoadAssetAtPath<Texture2D>(overlayPath);
            TerrainCompositor.Composite(tile);
            EditorUtility.SetDirty(tile);
            EditorUtility.SetDirty(tile.tileData);
            if (tile.gameObject.scene.IsValid()) EditorSceneManager.MarkSceneDirty(tile.gameObject.scene);
            report.Append(tile.name + " ");
        }
        EdgeRecreationScenes.ApplyRecreationMaterialValues(2);
        AssetDatabase.SaveAssets();
        return report.ToString().TrimEnd();
    }
}
#endif
