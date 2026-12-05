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
    const string EdgeMockPalettePath = "Assets/Terrain/Palettes/TP_EdgeMock.asset";
    const string WaterProfileName = "RandomWorldWater.asset";
    const string RoadsRootName = "RandomWorldRoads";
    const string WaterRootName = "RandomWorldWater";
    const string PlateausRootName = "Plateaus";
    const string LandformSourceFeatureId = "RandomWorldLandforms";
    const string RockCliffStylePath = "Assets/ScriptableObjects/Terrain/CliffStyles/CliffStyle_Rock.asset";
    const float RiverChannelDepthMetres = 1f;
    const float RiverWaterBelowGroundMetres = 0.5f;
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
        return TerrainTestWorldBuilder.BuildWorld(TerrainTestWorldBuilder.RandomWorldTarget, tilesPerSide, size => PopulateRandomWorld(size, seed, null));
    }

    // A second target for trying generation changes: a build deletes its target's folder, and RandomWorld holds the owner's hand edits.
    public static readonly TerrainTestWorldBuilder.TerrainWorldBuildTarget BiomeWorldTarget = new TerrainTestWorldBuilder.TerrainWorldBuildTarget
    {
        scenePath = "Assets/Scenes/BiomeWorld.unity",
        tileFolder = "Assets/Terrain/BiomeWorld",
        subSceneName = "BiomeWorld_Sub",
        subScenePath = "Assets/Scenes/SubScenes/BiomeWorld_Sub.unity",
        progressTitle = "Create Biome World"
    };

    public static string BuildBiomeWorld(int tilesPerSide, int seed)
    {
        return TerrainTestWorldBuilder.BuildWorld(BiomeWorldTarget, tilesPerSide, size => PopulateRandomWorld(size, seed, null));
    }

    // Same generator and steps as a real world, but into another target and with only the given biomes (the Look tab's biome test).
    public static string BuildWorldOfBiomes(TerrainTestWorldBuilder.TerrainWorldBuildTarget target, int tilesPerSide, int seed, List<TerrainBiome> biomes)
    {
        return TerrainTestWorldBuilder.BuildWorld(target, tilesPerSide, size => PopulateRandomWorld(size, seed, biomes));
    }

    static void ReportStep(string label, float progress01)
    {
        EditorUtility.DisplayProgressBar("Create Random World", label, progress01);
    }

    static void PopulateRandomWorld(int tilesPerSide, int seed, List<TerrainBiome> biomesOverride)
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
            // Before the recipe: the landform planner reads each biome's share of plateaus and ponds. No biome assets = one biome everywhere, as before.
            profile.biomes = biomesOverride != null ? new List<TerrainBiome>(biomesOverride) : TerrainBiomeAssets.LoadAllBiomes();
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
                CreateRiverWithRockBanks(recipe, waterRoot.transform, waterProfile);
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
            if (profile.biomes.Count > 0)
            {
                foreach (TerrainTile tile in UnityEngine.Object.FindObjectsByType<TerrainTile>(FindObjectsInactive.Include))
                    TerrainBiomeScatter.Generate(tile, profile, seed * 31 + 7);
            }
            else
            {
                TerrainTestWorldContent.ScatterProps(seed * 31 + 7);
            }
            TerrainTestWorldContent.ScatterDecals(seed * 17 + 3);
            ReportStep("Walling the farm fields", 0.76f);
            CreateFarmFieldWalls(profile, worldScene, tilesPerSide);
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

    const string FarmWallsRootName = "FarmWalls";
    const string StoneWallRecipePath = "Assets/ScriptableObjects/Terrain/Features/StoneWall.asset";
    const float FarmWallChance01 = 0.55f;
    const float FarmWallGatewayMetres = 7f;
    const float FarmWallCheckStepMetres = 2f;
    const float ShortestFarmWallMetres = 14f;
    const float FarmWallClearOfLandformMetres = 3f;

    // A drystone wall along some of the lines where two blocks of fields meet (Tasks/References/Farm.png), stopping short of one corner for a gateway.
    static void CreateFarmFieldWalls(TerrainGenerationProfile profile, Scene worldScene, int tilesPerSide)
    {
        TerrainFeatureRecipe wallRecipe = AssetDatabase.LoadAssetAtPath<TerrainFeatureRecipe>(StoneWallRecipePath);
        if (wallRecipe == null || profile.biomes == null) return;

        Unity.Mathematics.float2 seedOffset = TerrainProceduralGenerator.CreateSeedOffset(profile.seed);
        float worldHalfMetres = (tilesPerSide / 2) * TerrainTile.TileSizeMetres + TerrainTile.TileSizeMetres * 0.5f - 2f;
        Transform wallsRoot = null;

        // Ponds, river channels and plateaus are all plateau outlines: a wall never crosses one.
        List<List<Unity.Mathematics.float2>> landformOutlines = new List<List<Unity.Mathematics.float2>>();
        foreach (TerrainPlateau plateau in Object.FindObjectsByType<TerrainPlateau>(FindObjectsInactive.Exclude))
            landformOutlines.Add(plateau.BuildDetailedOutlineWorld());

        foreach (TerrainBiome biome in profile.biomes)
        {
            float stripWidthMetres = biome != null ? biome.groundMix.special1FieldWidthMetres : 0f;
            if (stripWidthMetres <= 0f || biome.exactGroundRules.Count > 0) continue;

            float blockSizeMetres = TerrainFieldPattern.BlockSizeMetres(stripWidthMetres);
            int firstBlock = Mathf.FloorToInt(-worldHalfMetres / blockSizeMetres);
            int lastBlock = Mathf.FloorToInt(worldHalfMetres / blockSizeMetres);
            for (int blockZ = firstBlock; blockZ <= lastBlock; blockZ++)
            {
                for (int blockX = firstBlock; blockX <= lastBlock; blockX++)
                {
                    Unity.Mathematics.int2 block = new Unity.Mathematics.int2(blockX, blockZ);
                    uint blockHash = TerrainFieldPattern.BlockHash(block, seedOffset);
                    Vector2 blockCorner = new Vector2(blockX, blockZ) * blockSizeMetres;
                    for (int edgeIndex = 0; edgeIndex < 2; edgeIndex++)
                    {
                        float chance01 = ((blockHash >> (edgeIndex == 0 ? 12 : 22)) & 0x3FFu) / 1023f;
                        if (chance01 > FarmWallChance01) continue;

                        Vector2 edgeDirection = edgeIndex == 0 ? Vector2.right : Vector2.up;
                        string wallName = "FarmWall_" + blockX + "_" + blockZ + (edgeIndex == 0 ? "_AlongX" : "_AlongZ");

                        // A biome patch is about as big as a block, so a whole edge seldom fits: wall each stretch of it that lies in this biome.
                        float runStartMetres = -1f;
                        for (float alongMetres = FarmWallGatewayMetres; alongMetres <= blockSizeMetres + FarmWallCheckStepMetres; alongMetres += FarmWallCheckStepMetres)
                        {
                            Vector2 point = blockCorner + edgeDirection * alongMetres;
                            bool isWallable = alongMetres <= blockSizeMetres
                                && Mathf.Abs(point.x) <= worldHalfMetres && Mathf.Abs(point.y) <= worldHalfMetres
                                && ReferenceEquals(TerrainBiomeLookup.BiomeAt(profile.biomes, profile.seed, point).biome, biome)
                                && !IsOnOrBesideALandform(point, landformOutlines);
                            if (isWallable && runStartMetres < 0f) runStartMetres = alongMetres;
                            if (isWallable || runStartMetres < 0f) continue;

                            float runEndMetres = alongMetres - FarmWallCheckStepMetres;
                            if (runEndMetres - runStartMetres >= ShortestFarmWallMetres)
                            {
                                if (wallsRoot == null)
                                {
                                    GameObject rootObject = new GameObject(FarmWallsRootName);
                                    SceneManager.MoveGameObjectToScene(rootObject, worldScene);
                                    wallsRoot = rootObject.transform;
                                }
                                CreateFarmWall(wallName + "_" + Mathf.RoundToInt(runStartMetres), wallsRoot, wallRecipe,
                                    blockCorner + edgeDirection * runStartMetres, blockCorner + edgeDirection * runEndMetres, (int)(blockHash & 0x7FFFFFFFu));
                            }
                            runStartMetres = -1f;
                        }
                    }
                }
            }
        }

        if (wallsRoot == null) return;
        TerrainPath[] allPaths = Object.FindObjectsByType<TerrainPath>(FindObjectsInactive.Exclude);
        foreach (TerrainTile tile in Object.FindObjectsByType<TerrainTile>(FindObjectsInactive.Exclude))
            TerrainPathBaker.BakeTile(tile, allPaths);
    }

    static bool IsOnOrBesideALandform(Vector2 point, List<List<Unity.Mathematics.float2>> landformOutlines)
    {
        Unity.Mathematics.float2 pointXZ = new Unity.Mathematics.float2(point.x, point.y);
        foreach (List<Unity.Mathematics.float2> outline in landformOutlines)
        {
            bool isInside = false;
            for (int pointIndex = 0, previousIndex = outline.Count - 1; pointIndex < outline.Count; previousIndex = pointIndex++)
            {
                Unity.Mathematics.float2 edgeStart = outline[previousIndex];
                Unity.Mathematics.float2 edgeEnd = outline[pointIndex];
                Unity.Mathematics.float2 edge = edgeEnd - edgeStart;
                float edgeLengthSquared = Unity.Mathematics.math.lengthsq(edge);
                float alongEdge01 = edgeLengthSquared > 0f ? Unity.Mathematics.math.saturate(Unity.Mathematics.math.dot(pointXZ - edgeStart, edge) / edgeLengthSquared) : 0f;
                if (Unity.Mathematics.math.distance(pointXZ, edgeStart + edge * alongEdge01) < FarmWallClearOfLandformMetres) return true;

                bool edgeStraddlesPointZ = (edgeEnd.y > pointXZ.y) != (edgeStart.y > pointXZ.y);
                if (edgeStraddlesPointZ && pointXZ.x < edgeStart.x + (pointXZ.y - edgeStart.y) / (edgeEnd.y - edgeStart.y) * edge.x) isInside = !isInside;
            }
            if (isInside) return true;
        }
        return false;
    }

    static void CreateFarmWall(string wallName, Transform wallsRoot, TerrainFeatureRecipe wallRecipe, Vector2 wallStart, Vector2 wallEnd, int wallSeed)
    {
        GameObject wallObject = new GameObject(wallName);
        wallObject.transform.SetParent(wallsRoot, false);
        SplineContainer container = wallObject.AddComponent<SplineContainer>();
        container.Spline.Clear();
        container.Spline.Add(new BezierKnot(new Unity.Mathematics.float3(wallStart.x, 0f, wallStart.y)), TangentMode.Linear);
        container.Spline.Add(new BezierKnot(new Unity.Mathematics.float3(wallEnd.x, 0f, wallEnd.y)), TangentMode.Linear);
        TerrainPath wallPath = wallObject.AddComponent<TerrainPath>();
        wallPath.featureId = wallName;
        wallPath.recipe = wallRecipe;
        wallPath.seed = wallSeed;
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
                ramp.kind = TerrainRampKind.AlongWall;
                ramp.runsClockwise = planned.rampRunsClockwise;
                ramp.widthMetres = TerrainWorldLandformPlanner.AlongWallRampWidthMetres;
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

    static TerrainWaterProfile CreateWaterProfile()
    {
        TerrainWaterProfile waterProfile = ScriptableObject.CreateInstance<TerrainWaterProfile>();
        ConfigureRockBankedWaterProfile(waterProfile);
        waterProfile.waterMaterial = AssetDatabase.LoadAssetAtPath<Material>(TerrainTestWorldContent.WaterMaterialPath);
        if (waterProfile.waterMaterial == null) Debug.LogWarning("[Terrain] Water material missing at " + TerrainTestWorldContent.WaterMaterialPath + "; the water has no material.");
        return TerrainTestWorldContent.CreateAssetInTestFolder(waterProfile, WaterProfileName);
    }

    // A rock-banked river digs no bed of its own (that carve leaves a 4 m earth slope no rock bank can stand on):
    // its channel plateau gives the depth and the walls, and the water sits below the ground between them.
    public static void ConfigureRockBankedWaterProfile(TerrainWaterProfile waterProfile)
    {
        // The recipe ends roads at the banks from these same widths.
        waterProfile.widthAlongSpline = AnimationCurve.Linear(0f, TerrainWorldRecipeBuilder.RiverSourceWidthMetres, 1f, TerrainWorldRecipeBuilder.RiverMouthWidthMetres);
        waterProfile.leavesTerrainUncarved = true;
        waterProfile.bankSlopeMetres = 0f;
        waterProfile.waterBelowTerrainMetres = RiverWaterBelowGroundMetres;
    }

    // The channel runs from the source to the world's edge: a stretch without it has the water under uncut ground (a dry channel on the mountain).
    public static TerrainRiver CreateRiverWithRockBanks(TerrainWorldRecipe recipe, Transform waterRoot, TerrainWaterProfile waterProfile)
    {
        if (recipe.river == null || recipe.river.Count < 2 || waterProfile == null) return null;

        GameObject riverObject = new GameObject("RandomWorldRiver");
        riverObject.transform.SetParent(waterRoot, false);
        SplineContainer container = riverObject.AddComponent<SplineContainer>();
        TerrainRiver river = riverObject.AddComponent<TerrainRiver>();
        river.profile = waterProfile;
        List<Vector3> riverPoints = recipe.river;
        TerrainTestWorldContent.FillSpline(container.Spline, riverPoints.Count, false, knotIndex => new Vector3(riverPoints[knotIndex].x, 0f, riverPoints[knotIndex].z));

        TerrainCliffStyle rockStyle = AssetDatabase.LoadAssetAtPath<TerrainCliffStyle>(RockCliffStylePath);
        TerrainRiverBankChannelBuilder.CreateChannel(river, 0f, 1f, RiverChannelDepthMetres, TerrainWorldRecipeBuilder.RiverBankMarginMetres, rockStyle);
        return river;
    }
}
#endif
