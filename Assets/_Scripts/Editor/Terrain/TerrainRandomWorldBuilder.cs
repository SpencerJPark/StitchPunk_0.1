#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Splines;

// Seed in, explorable world out: recipe -> terrain -> roads, river, crossings -> bakes, props, markers, nav
public static class TerrainRandomWorldBuilder
{
    const string GenerationProfileName = "RandomWorldGeneration.asset";
    const string EdgeMockPalettePath = "Assets/PaintedGround/Palettes/TP_EdgeMock.asset";
    const string WaterProfileName = "RandomWorldWater.asset";
    const string RoadsRootName = "RandomWorldRoads";
    const string WaterRootName = "RandomWorldWater";
    const string PlateausRootName = "Plateaus";
    const string LandformSourceFeatureId = "RandomWorldLandforms";
    const string RockCliffStylePath = "Assets/ScriptableObjects/Terrain/CliffStyles/CliffStyle_Rock.asset";
    const float RiverChannelDepthMetres = 1f;
    const float RiverBanksMaximumBedSlope = 0.12f;
    const float RiverWaterBelowGroundMetres = 0.5f;
    // Negative: the water ribbon runs under both banks (TerrainRiverBankChannel.bankMarginMetres).
    const float RiverBankMarginMetres = -0.8f;
    // The channel stops this far either side of a road, so the road crosses on level ground.
    const float RiverCrossingGapHalfLengthMetres = TerrainTestWorldContent.RoadWidthMetres * 0.5f + 4f;
    // The water body's box must cover the whole hollow: water only draws inside the box, so a smaller one shows as a square sheet.
    const float PondWaterBoxMarginMetres = 2f;
    const int PersistentMarkerCount = 2;

    [MenuItem("Stitch Punk/Terrain/Create Random World (7 x 7)")]
    static void CreateSevenBySevenFromMenu()
    {
        BuildFromMenu(7);
    }

    [MenuItem("Stitch Punk/Terrain/Create Random World (11 x 11)")]
    static void CreateElevenByElevenFromMenu()
    {
        BuildFromMenu(11);
    }

    static void BuildFromMenu(int tilesPerSide)
    {
        int seed = (int)(System.DateTime.Now.Ticks & 0x7FFFFFFF);
        string message = "This builds a NEW " + tilesPerSide + " x " + tilesPerSide + " random world (seed " + seed + ") at "
            + TerrainTestWorldBuilder.RandomWorldTarget.scenePath + ".\n\nThe folder " + TerrainTestWorldBuilder.RandomWorldTarget.tileFolder
            + " will be deleted and replaced. CampLoop is never touched.";
        if (!EditorUtility.DisplayDialog("Create Random World", message, "Create", "Cancel")) return;
        string report = BuildRandomWorld(tilesPerSide, seed);
        Debug.Log("[Terrain] " + report + " (seed " + seed + ")");
    }

    public static string BuildRandomWorld(int tilesPerSide, int seed)
    {
        return TerrainTestWorldBuilder.BuildWorld(TerrainTestWorldBuilder.RandomWorldTarget, tilesPerSide, size => PopulateRandomWorld(size, seed));
    }

    static void ReportStep(string label, float progress01)
    {
        EditorUtility.DisplayProgressBar("Create Random World", label, progress01);
    }

    static void PopulateRandomWorld(int tilesPerSide, int seed)
    {
        Vector2Int tileRange = TerrainTestWorldBuilder.TileRangeForSide(tilesPerSide);
        Scene worldScene = EditorSceneManager.GetSceneByPath(TerrainTestWorldBuilder.ActiveTarget.scenePath);
        if (!worldScene.IsValid()) worldScene = EditorSceneManager.GetActiveScene();

        try
        {
            ReportStep("Planning the world", 0.02f);
            TerrainGenerationProfile profile = ScriptableObject.CreateInstance<TerrainGenerationProfile>();
            profile.heightLayers = new List<TerrainHeightLayer>
            {
                new TerrainHeightLayer { frequencyPerMetre = 0.006f, amplitudeMetres = 7f, octaves = 3, lacunarity = 2f, gain = 0.45f },
                new TerrainHeightLayer { frequencyPerMetre = 0.02f, amplitudeMetres = 1.2f, octaves = 2, lacunarity = 2f, gain = 0.5f }
            };
            profile.heightRemap = new AnimationCurve(new Keyframe(0f, 0f), new Keyframe(0.45f, 0.1f), new Keyframe(1f, 1f));
            profile.biomeNoiseWarpMetres = 11f;
            profile.biomeNoiseWarpFrequency = 0.035f;
            profile.biomeNoiseRotationDegrees = 27f;
            TerrainWorldRecipe recipe = TerrainWorldRecipeBuilder.Build(seed, tilesPerSide, profile);
            profile = TerrainTestWorldContent.CreateAssetInTestFolder(profile, GenerationProfileName);
            if (profile == null) return;

            // Before the terrain, so each tile's first build already has its walls, ramps and plateau paint.
            ReportStep("Placing plateaus, ponds and the river", 0.04f);
            TerrainWaterProfile waterProfile = CreateWaterProfile();
            using (TerrainRebakeGate.Suppress())
            using (TerrainGeneratedLockWatcher.SuppressLocking())
            {
                Transform plateausRoot = CreatePlateaus(recipe, worldScene);
                GameObject waterRoot = new GameObject(WaterRootName);
                SceneManager.MoveGameObjectToScene(waterRoot, worldScene);
                CreatePonds(recipe, plateausRoot, waterRoot.transform, waterProfile);
                CreateRiverWithCrossings(recipe, waterRoot.transform, waterProfile);
            }

            ReportStep("Generating terrain", 0.05f);
            GameObject regionObject = new GameObject("RandomWorldRegion");
            SceneManager.MoveGameObjectToScene(regionObject, worldScene);
            TerrainRegion region = regionObject.AddComponent<TerrainRegion>();
            float boundsHalf = (tilesPerSide / 2) * TerrainTile.TileSizeMetres + 49f;
            region.boundsMin = new Vector3(-boundsHalf, -50f, -boundsHalf);
            region.boundsMax = new Vector3(boundsHalf, 600f, boundsHalf);
            region.mode = TerrainRegionMode.Procedural;
            region.profile = profile;
            // Mock-up ground textures that match the edge-tile sets; generation still works with the material defaults if it is missing.
            region.paletteOverride = AssetDatabase.LoadAssetAtPath<TerrainPalette>(EdgeMockPalettePath);
            TerrainGenerateTool.Generate(region, true, (progress, label) => ReportStep("Generating: " + label, 0.05f + progress * 0.25f));

            ReportStep("Opening tiles", 0.32f);
            for (int coordinateZ = tileRange.x; coordinateZ <= tileRange.y; coordinateZ++)
            {
                for (int coordinateX = tileRange.x; coordinateX <= tileRange.y; coordinateX++)
                    TerrainTilesPanel.OpenTileForEdit(new Vector2Int(coordinateX, coordinateZ));
            }

            ReportStep("Building roads", 0.36f);
            Transform roadsRoot = CreateRoads(recipe, worldScene);

            ReportStep("Baking water", 0.45f);
            TerrainWaterBaker.RebakeAllWater(true);
            ReportStep("Baking roads", 0.55f);
            TerrainRoadBaker.RebakeAllRoads(true);
            // Roads and water changed the ground layers after the walls were built, and the edge tufts are picked from those layers.
            ReportStep("Rebuilding cliff edges", 0.65f);
            RebuildTilesThatHavePlateaus();
            ReportStep("Scattering props", 0.7f);
            TerrainTestWorldContent.ScatterProps(seed * 31 + 7);
            TerrainTestWorldContent.ScatterDecals(seed * 17 + 3);
            ReportStep("Placing spawn markers", 0.8f);
            for (int index = 0; index < recipe.locations.Count; index++)
            {
                Vector2 location = recipe.locations[index];
                TerrainTestWorldContent.PlaceOneMarker(new Vector3(location.x, 0f, location.y), index < PersistentMarkerCount, index);
            }
            ReportStep("Baking nav", 0.88f);
            TerrainNavBaker.BakeAllOpenTiles();

            ReportStep("Saving", 0.94f);
            EditorSceneManager.MarkSceneDirty(worldScene);
            EditorSceneManager.SaveOpenScenes();
            AssetDatabase.SaveAssets();

            ReportStep("Closing tiles", 0.97f);
            for (int coordinateZ = tileRange.x; coordinateZ <= tileRange.y; coordinateZ++)
            {
                for (int coordinateX = tileRange.x; coordinateX <= tileRange.y; coordinateX++)
                    TerrainTilesPanel.SaveAndCloseTile(new Vector2Int(coordinateX, coordinateZ));
            }
        }
        finally
        {
            EditorUtility.ClearProgressBar();
        }
    }

    static Transform CreateRoads(TerrainWorldRecipe recipe, Scene worldScene)
    {
        TerrainRoadProfile roadProfile = AssetDatabase.LoadAssetAtPath<TerrainRoadProfile>(TerrainTestWorldContent.RoadProfilePath);
        if (roadProfile == null)
        {
            Debug.LogWarning("[Terrain] Road profile missing at " + TerrainTestWorldContent.RoadProfilePath + "; roads skipped.");
            return null;
        }

        GameObject rootObject = new GameObject(RoadsRootName);
        SceneManager.MoveGameObjectToScene(rootObject, worldScene);
        for (int roadIndex = 0; roadIndex < recipe.roads.Count; roadIndex++)
        {
            if (recipe.roads[roadIndex].Count < 2) continue;
            TerrainTestWorldContent.CreateRoad("RandomRoad_" + roadIndex, rootObject.transform, roadProfile, recipe.roads[roadIndex]);
        }
        return rootObject.transform;
    }

    static void RebuildTilesThatHavePlateaus()
    {
        foreach (TerrainTile tile in Object.FindObjectsByType<TerrainTile>(FindObjectsInactive.Exclude))
        {
            if (!TerrainSurfaceTileAssembly.TryBuildFieldForTile(tile, out TerrainSurfaceField unusedField)) continue;
            TerrainTileBuilder.Rebuild(tile);
            EditorSceneManager.SaveScene(tile.gameObject.scene);
        }
    }

    static Transform CreatePlateaus(TerrainWorldRecipe recipe, Scene worldScene)
    {
        GameObject rootObject = new GameObject(PlateausRootName);
        SceneManager.MoveGameObjectToScene(rootObject, worldScene);
        TerrainCliffStyle rockStyle = AssetDatabase.LoadAssetAtPath<TerrainCliffStyle>(RockCliffStylePath);
        if (rockStyle == null) Debug.LogWarning("[Terrain] Cliff style missing at " + RockCliffStylePath + "; plateaus take the default rock skin.");

        List<TerrainPlateau> created = new List<TerrainPlateau>(recipe.plateaus.Count);
        for (int plateauIndex = 0; plateauIndex < recipe.plateaus.Count; plateauIndex++)
        {
            TerrainRecipePlateau planned = recipe.plateaus[plateauIndex];
            TerrainPlateau plateau = CreatePlateauObject(planned.kind + "_" + plateauIndex, rootObject.transform, planned.outlineWorld, planned.heightMetres,
                rockStyle, LandformSeed(recipe.seed, plateauIndex));
            plateau.paintsTop = planned.paintsTop;
            plateau.topLayer = planned.topLayer;
            if (planned.parentIndex >= 0 && planned.parentIndex < created.Count) plateau.parent = created[planned.parentIndex];
            if (planned.hasRamp)
            {
                GameObject rampObject = new GameObject("Ramp");
                rampObject.transform.SetParent(plateau.transform, false);
                TerrainRamp ramp = rampObject.AddComponent<TerrainRamp>();
                ramp.controlEdgeIndex = planned.rampControlEdgeIndex;
                ramp.alongEdge01 = 0.5f;
                ramp.widthMetres = TerrainWorldLandformPlanner.RampWidthMetres;
                ramp.runMetres = planned.rampRunMetres;
                ramp.protrudes = true;
            }
            created.Add(plateau);
        }
        return rootObject.transform;
    }

    static uint LandformSeed(int worldSeed, int landformIndex)
    {
        return ((uint)worldSeed * 2246822519u + (uint)(landformIndex + 1) * 3266489917u) | 1u;
    }

    // Control points keep the planned order: a TerrainRamp's controlEdgeIndex counts edges in that order.
    static TerrainPlateau CreatePlateauObject(string plateauName, Transform parentTransform, List<Vector2> outlineWorld, float heightMetres, TerrainCliffStyle cliffStyle, uint detailSeed)
    {
        Vector2 centroid = Vector2.zero;
        for (int pointIndex = 0; pointIndex < outlineWorld.Count; pointIndex++) centroid += outlineWorld[pointIndex];
        centroid /= outlineWorld.Count;

        GameObject plateauObject = new GameObject(plateauName);
        plateauObject.transform.SetParent(parentTransform, false);
        plateauObject.transform.position = new Vector3(centroid.x, 0f, centroid.y);
        TerrainPlateau plateau = plateauObject.AddComponent<TerrainPlateau>();
        plateau.controlPointsLocal = new List<Vector2>(outlineWorld.Count);
        for (int pointIndex = 0; pointIndex < outlineWorld.Count; pointIndex++) plateau.controlPointsLocal.Add(outlineWorld[pointIndex] - centroid);
        plateau.heightMetres = heightMetres;
        plateau.cliffStyle = cliffStyle;
        plateau.detailSeed = detailSeed;
        TerrainGeneratedMarker marker = plateauObject.AddComponent<TerrainGeneratedMarker>();
        marker.sourceFeatureId = LandformSourceFeatureId;
        return plateau;
    }

    // A pond is a hollow plateau (rock banks all round) with a water body whose box covers the whole hollow.
    static void CreatePonds(TerrainWorldRecipe recipe, Transform plateausRoot, Transform waterRoot, TerrainWaterProfile waterProfile)
    {
        TerrainCliffStyle rockStyle = AssetDatabase.LoadAssetAtPath<TerrainCliffStyle>(RockCliffStylePath);
        for (int pondIndex = 0; pondIndex < recipe.ponds.Count; pondIndex++)
        {
            TerrainRecipePond planned = recipe.ponds[pondIndex];
            TerrainPlateau hollow = CreatePlateauObject("PondHollow_" + pondIndex, plateausRoot, planned.outlineWorld, -planned.hollowDepthMetres,
                rockStyle, LandformSeed(recipe.seed, 1000 + pondIndex));
            hollow.paintsTop = true;
            hollow.topLayer = TerrainSplatLayer.Dirt;

            Vector2 outlineMinimum = planned.outlineWorld[0];
            Vector2 outlineMaximum = planned.outlineWorld[0];
            for (int pointIndex = 1; pointIndex < planned.outlineWorld.Count; pointIndex++)
            {
                outlineMinimum = Vector2.Min(outlineMinimum, planned.outlineWorld[pointIndex]);
                outlineMaximum = Vector2.Max(outlineMaximum, planned.outlineWorld[pointIndex]);
            }

            GameObject pondObject = new GameObject("Pond_" + pondIndex);
            pondObject.transform.SetParent(waterRoot, false);
            TerrainWaterBody pond = pondObject.AddComponent<TerrainWaterBody>();
            pond.waterLevelMetres = planned.waterLevelMetres;
            pond.boundsMin = new Vector3(outlineMinimum.x - PondWaterBoxMarginMetres, planned.waterLevelMetres - 50f, outlineMinimum.y - PondWaterBoxMarginMetres);
            pond.boundsMax = new Vector3(outlineMaximum.x + PondWaterBoxMarginMetres, planned.waterLevelMetres + 50f, outlineMaximum.y + PondWaterBoxMarginMetres);
            pond.profile = waterProfile;
            pond.fitsHollow = hollow;
            pond.waterBelowRimMetres = TerrainWorldLandformPlanner.PondWaterBelowRimMetres;
            TerrainGeneratedMarker marker = pondObject.AddComponent<TerrainGeneratedMarker>();
            marker.sourceFeatureId = LandformSourceFeatureId;
        }
    }

    // A rock-banked river digs no bed of its own (that carve leaves a 4 m earth slope no rock bank can stand on):
    // its channel plateaus give the depth and the walls, and the water sits below the ground between them.
    static TerrainWaterProfile CreateWaterProfile()
    {
        TerrainWaterProfile waterProfile = ScriptableObject.CreateInstance<TerrainWaterProfile>();
        waterProfile.waterMaterial = AssetDatabase.LoadAssetAtPath<Material>(TerrainTestWorldContent.WaterMaterialPath);
        if (waterProfile.waterMaterial == null) Debug.LogWarning("[Terrain] Water material missing at " + TerrainTestWorldContent.WaterMaterialPath + "; the water has no material.");
        waterProfile.leavesTerrainUncarved = true;
        waterProfile.bankSlopeMetres = 0f;
        waterProfile.waterBelowTerrainMetres = RiverWaterBelowGroundMetres;
        return TerrainTestWorldContent.CreateAssetInTestFolder(waterProfile, WaterProfileName);
    }

    static void CreateRiverWithCrossings(TerrainWorldRecipe recipe, Transform waterRoot, TerrainWaterProfile waterProfile)
    {
        if (recipe.river == null || recipe.river.Count < 2 || waterProfile == null) return;

        GameObject riverObject = new GameObject("RandomWorldRiver");
        riverObject.transform.SetParent(waterRoot, false);
        SplineContainer container = riverObject.AddComponent<SplineContainer>();
        TerrainRiver river = riverObject.AddComponent<TerrainRiver>();
        river.profile = waterProfile;
        List<Vector3> riverPoints = recipe.river;
        TerrainTestWorldContent.FillSpline(container.Spline, riverPoints.Count, false, knotIndex => new Vector3(riverPoints[knotIndex].x, 0f, riverPoints[knotIndex].z));

        // Where a road meets the river the rock-banked channel stops either side and the road goes over on level ground,
        // so no bridge or ford object is needed.
        List<float> crossingFractionsOfRiver = new List<float>();
        foreach (List<Vector3> roadPolyline in recipe.roads)
        {
            for (int roadSegment = 0; roadSegment + 1 < roadPolyline.Count; roadSegment++)
            {
                for (int riverSegment = 0; riverSegment + 1 < riverPoints.Count; riverSegment++)
                {
                    Vector3 crossingPoint;
                    if (!TryIntersectInGroundPlane(roadPolyline[roadSegment], roadPolyline[roadSegment + 1], riverPoints[riverSegment], riverPoints[riverSegment + 1], out crossingPoint)) continue;
                    Unity.Mathematics.float3 nearestOnSpline;
                    float crossingFraction;
                    SplineUtility.GetNearestPoint(container.Spline, new Unity.Mathematics.float3(crossingPoint.x, 0f, crossingPoint.z), out nearestOnSpline, out crossingFraction);
                    crossingFractionsOfRiver.Add(crossingFraction);
                }
            }
        }

        // On the mountainside the river is a fall of water over the slope; the rock-banked channel begins where the bed levels out.
        Vector3 firstGentlePoint = riverPoints[TerrainWorldRecipeBuilder.FirstGentleRiverPointIndex(riverPoints, RiverBanksMaximumBedSlope)];
        Unity.Mathematics.float3 nearestToGentlePoint;
        float banksStartFraction;
        SplineUtility.GetNearestPoint(container.Spline, new Unity.Mathematics.float3(firstGentlePoint.x, 0f, firstGentlePoint.z), out nearestToGentlePoint, out banksStartFraction);

        TerrainCliffStyle rockStyle = AssetDatabase.LoadAssetAtPath<TerrainCliffStyle>(RockCliffStylePath);
        TerrainRiverBankChannelBuilder.CreateChannels(river, banksStartFraction, crossingFractionsOfRiver, RiverCrossingGapHalfLengthMetres, RiverChannelDepthMetres, RiverBankMarginMetres, rockStyle);
    }

    static bool TryIntersectInGroundPlane(Vector3 firstStart, Vector3 firstEnd, Vector3 secondStart, Vector3 secondEnd, out Vector3 intersection)
    {
        intersection = Vector3.zero;
        float firstDeltaX = firstEnd.x - firstStart.x;
        float firstDeltaZ = firstEnd.z - firstStart.z;
        float secondDeltaX = secondEnd.x - secondStart.x;
        float secondDeltaZ = secondEnd.z - secondStart.z;
        float denominator = firstDeltaX * secondDeltaZ - firstDeltaZ * secondDeltaX;
        if (Mathf.Abs(denominator) < 1e-5f) return false;

        float offsetX = secondStart.x - firstStart.x;
        float offsetZ = secondStart.z - firstStart.z;
        float alongFirst = (offsetX * secondDeltaZ - offsetZ * secondDeltaX) / denominator;
        float alongSecond = (offsetX * firstDeltaZ - offsetZ * firstDeltaX) / denominator;
        if (alongFirst < 0f || alongFirst > 1f || alongSecond < 0f || alongSecond > 1f) return false;

        intersection = new Vector3(firstStart.x + firstDeltaX * alongFirst, 0f, firstStart.z + firstDeltaZ * alongFirst);
        return true;
    }
}
#endif
