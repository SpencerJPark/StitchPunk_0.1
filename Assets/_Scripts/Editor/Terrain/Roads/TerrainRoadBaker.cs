#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Turns TerrainRoad splines into per-tile road masks and height deltas; TerrainRail beds ride the same pass as extra stamps. Decal scattering along roads is phase P6.
[InitializeOnLoad]
public static class TerrainRoadBaker
{
    private const double DebounceSeconds = 0.25;
    private const float SampleSpacingMetres = 0.5f;
    private const float HeightChangeEpsilon = 1e-5f;
    private const int ProgressBarTileThreshold = 2;

    private static readonly Dictionary<TerrainRoad, Bounds> lastBounds = new Dictionary<TerrainRoad, Bounds>();
    private static readonly Dictionary<TerrainRail, Bounds> lastRailBounds = new Dictionary<TerrainRail, Bounds>();
    private static readonly List<Bounds> pendingAffectedBounds = new List<Bounds>();
    private static readonly HashSet<Vector2Int> staleTiles = new HashSet<Vector2Int>();
    private static readonly Dictionary<Vector2Int, TerrainTileData> tileDataCache = new Dictionary<Vector2Int, TerrainTileData>();
    private static readonly Dictionary<Vector2Int, Color32[]> surfaceOverlayCache = new Dictionary<Vector2Int, Color32[]>();
    private static readonly Dictionary<Vector2Int, int> surfaceOverlayResolutionCache = new Dictionary<Vector2Int, int>();
    private const byte WaterChannelThreshold = 127;
    private static double lastEventTime;
    private static bool updateHooked;

    public static IReadOnlyCollection<Vector2Int> StaleTiles => staleTiles;

    public static event Action BakeFinished;

    static TerrainRoadBaker()
    {
        TerrainRoadEvents.RoadChanged -= OnRoadChanged;
        TerrainRoadEvents.RoadChanged += OnRoadChanged;
        TerrainRailEvents.RailChanged -= OnRailChanged;
        TerrainRailEvents.RailChanged += OnRailChanged;
    }

    private static void OnRoadChanged(TerrainRoad road)
    {
        if (TerrainRebakeGate.SecondsSinceLastLoadEvent < 30.0) Debug.Log("[TerrainRebake] startup event: road " + (road != null ? road.name : "destroyed"));
        Bounds previousBounds;
        if (lastBounds.TryGetValue(road, out previousBounds))
        {
            pendingAffectedBounds.Add(previousBounds);
        }

        if (road == null)
        {
            lastBounds.Remove(road);
        }
        else
        {
            Bounds newBounds = road.WorldBounds();
            pendingAffectedBounds.Add(newBounds);
            lastBounds[road] = newBounds;
        }

        ScheduleDebouncedBake();
    }

    private static void OnRailChanged(TerrainRail rail)
    {
        if (TerrainRebakeGate.SecondsSinceLastLoadEvent < 30.0) Debug.Log("[TerrainRebake] startup event: rail " + (rail != null ? rail.name : "destroyed"));
        Bounds previousBounds;
        if (lastRailBounds.TryGetValue(rail, out previousBounds))
        {
            pendingAffectedBounds.Add(previousBounds);
        }

        if (rail == null)
        {
            lastRailBounds.Remove(rail);
        }
        else
        {
            Bounds newBounds = rail.WorldBounds();
            pendingAffectedBounds.Add(newBounds);
            lastRailBounds[rail] = newBounds;
        }

        ScheduleDebouncedBake();
    }

    private static void ScheduleDebouncedBake()
    {
        lastEventTime = EditorApplication.timeSinceStartup;
        if (!updateHooked)
        {
            updateHooked = true;
            EditorApplication.update += TickDebounce;
        }
    }

    private static void TickDebounce()
    {
        if (EditorApplication.timeSinceStartup - lastEventTime < DebounceSeconds)
        {
            return;
        }

        if (Application.isPlaying || EditorApplication.isCompiling)
        {
            return;
        }

        if (TerrainRoadTool.IsDraggingRoad)
        {
            return;
        }

        EditorApplication.update -= TickDebounce;
        updateHooked = false;

        HashSet<Vector2Int> affectedTiles = new HashSet<Vector2Int>();
        foreach (Bounds affectedBounds in pendingAffectedBounds)
        {
            AddTilesOverlapping(affectedBounds, affectedTiles);
        }
        pendingAffectedBounds.Clear();

        BakeTiles(affectedTiles, false);
    }

    public static void RebakeAllRoads(bool openMissingTiles)
    {
        HashSet<Vector2Int> affectedTiles = new HashSet<Vector2Int>();
        foreach (TerrainRoad road in FindAllRoads())
        {
            AddTilesOverlapping(road.WorldBounds(), affectedTiles);
        }
        foreach (TerrainRail rail in FindAllRails())
        {
            AddTilesOverlapping(rail.WorldBounds(), affectedTiles);
        }

        // A tile that already has a road mask must be re-baked so a deleted road clears it
        foreach (string guid in AssetDatabase.FindAssets("_RoadMask t:Texture2D", new string[] { "Assets" }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            Vector2Int coordinate;
            if (TryCoordinateOfRoadMaskPath(path, out coordinate))
            {
                affectedTiles.Add(coordinate);
            }
        }

        BakeTiles(affectedTiles, openMissingTiles);
    }

    // Re-bakes every road and rail over one open tile's current heights; the strokes themselves do not move.
    public static void RebakeOneOpenTile(Vector2Int coordinate)
    {
        BakeTiles(new HashSet<Vector2Int> { coordinate }, false);
    }

    public static List<Vector2Int> MissingTilesUnderRoads()
    {
        HashSet<Vector2Int> coveredTiles = new HashSet<Vector2Int>();
        foreach (TerrainRoad road in FindAllRoads())
        {
            AddTilesOverlapping(road.WorldBounds(), coveredTiles);
        }
        foreach (TerrainRail rail in FindAllRails())
        {
            AddTilesOverlapping(rail.WorldBounds(), coveredTiles);
        }

        List<Vector2Int> missingTiles = new List<Vector2Int>();
        foreach (Vector2Int coordinate in coveredTiles)
        {
            if (!TileSceneExists(coordinate))
            {
                missingTiles.Add(coordinate);
            }
        }
        return missingTiles;
    }

    public static TerrainRoadStamp StampFromRoad(TerrainRoad road)
    {
        TerrainRoadProfile profile = road.profile;
        Vector3[] pointArray = SampleSmoothedPoints(road.Container, profile.heightSmoothingMetres);

        TerrainRoadStamp stamp = new TerrainRoadStamp();
        stamp.points = pointArray;
        stamp.widthMetres = road.EffectiveWidthMetres;
        stamp.shoulderMetres = profile.shoulderMetres;
        stamp.edgeNoiseMetres = profile.edgeNoiseMetres;
        stamp.edgeWobbleMetres = profile.edgeWobbleMetres;
        stamp.carveShoulderMetres = profile.carveShoulderMetres;
        stamp.carveHeight = profile.carveHeight;
        stamp.carveBlendCurve = profile.carveBlendCurve;
        stamp.surfaceLayer = profile.surfaceLayer;
        stamp.priority = road.priority;
        return stamp;
    }

    public static List<TerrainRoadStamp> StampsFromRail(TerrainRail rail)
    {
        TerrainRailProfile profile = rail.profile;
        TerrainRoadStamp stamp = new TerrainRoadStamp();
        stamp.points = SampleSmoothedPoints(rail.Container, profile.heightSmoothingMetres);
        stamp.isRail = true;
        stamp.paintsBallastGround = profile.paintsBallastGround;
        stamp.widthMetres = rail.EffectiveWidthMetres;
        stamp.shoulderMetres = profile.shoulderMetres;
        stamp.edgeNoiseMetres = 0.2f;
        stamp.edgeWobbleMetres = 0f;
        stamp.carveShoulderMetres = profile.carveShoulderMetres;
        stamp.carveHeight = true;
        stamp.carveBlendCurve = profile.carveBlendCurve;
        stamp.surfaceLayer = profile.bedLayer;
        stamp.priority = rail.priority;

        List<TerrainRoadStamp> stamps = new List<TerrainRoadStamp>();
        List<TerrainViaductSpan> spans = TerrainRailViaductPlanner.Plan(
            stamp.points, HeightWithoutRoadAt, profile.viaductWhenDropExceedsMetres, profile.viaductPierSpacingMetres,
            FlagPointsOverWater(stamp.points), TerrainRailViaductPlanner.WaterSpanPadMetres);
        List<Vector3[]> runs = spans == null || spans.Count == 0
            ? new List<Vector3[]> { stamp.points }
            : TerrainRailStampMath.SplitPointsOutsideSpans(stamp.points, spans);

        // A rail meeting a plateau wall is refused on the Rail card; the bake leaves the wall uncut instead of carving through it.
        List<TerrainRailWallLoop> wallLoops = BuildWallLoopsFromLoadedPlateaus();
        for (int runIndex = 0; runIndex < runs.Count; runIndex++)
        {
            List<Vector3[]> wallFreeRuns = TerrainRailConstraints.SplitPointsAtWalls(runs[runIndex], wallLoops);
            for (int wallFreeIndex = 0; wallFreeIndex < wallFreeRuns.Count; wallFreeIndex++)
            {
                TerrainRoadStamp runStamp = stamp;
                runStamp.points = wallFreeRuns[wallFreeIndex];
                stamps.Add(runStamp);
            }
        }
        return stamps;
    }

    public static List<TerrainRailWallLoop> BuildWallLoopsFromLoadedPlateaus()
    {
        List<TerrainRailWallLoop> loops = new List<TerrainRailWallLoop>();
        List<TerrainPlateau> plateaus = TerrainSurfaceTileAssembly.FindLoadedPlateaus();
        for (int plateauIndex = 0; plateauIndex < plateaus.Count; plateauIndex++)
        {
            List<Unity.Mathematics.float2> outline = plateaus[plateauIndex].BuildDetailedOutlineWorld();
            if (outline.Count < 3)
            {
                continue;
            }
            TerrainRailWallLoop loop = new TerrainRailWallLoop();
            loop.heightMetres = plateaus[plateauIndex].heightMetres;
            loop.outlineWorldXZ = new Vector2[outline.Count];
            for (int pointIndex = 0; pointIndex < outline.Count; pointIndex++)
            {
                loop.outlineWorldXZ[pointIndex] = new Vector2(outline[pointIndex].x, outline[pointIndex].y);
            }
            loops.Add(loop);
        }
        return loops;
    }

    public static List<TerrainViaductSpan> PlanRailViaductSpans(TerrainRail rail)
    {
        if (rail == null || rail.profile == null || rail.Container == null)
        {
            return new List<TerrainViaductSpan>();
        }

        tileDataCache.Clear();
        surfaceOverlayCache.Clear();
        Vector3[] points = SampleSmoothedPoints(rail.Container, rail.profile.heightSmoothingMetres);
        List<TerrainViaductSpan> spans = TerrainRailViaductPlanner.Plan(
            points, HeightWithoutRoadAt, rail.profile.viaductWhenDropExceedsMetres, rail.profile.viaductPierSpacingMetres,
            FlagPointsOverWater(points), TerrainRailViaductPlanner.WaterSpanPadMetres);
        tileDataCache.Clear();
        surfaceOverlayCache.Clear();
        return spans ?? new List<TerrainViaductSpan>();
    }

    // The tile cache is only valid during a bake, so it is cleared on both sides of an overlay sample.
    public static Vector3[] SampleRailDeckPoints(TerrainRail rail)
    {
        if (rail == null || rail.profile == null || rail.Container == null)
        {
            return new Vector3[0];
        }

        tileDataCache.Clear();
        surfaceOverlayCache.Clear();
        Vector3[] deckPoints = SampleSmoothedPoints(rail.Container, rail.profile.heightSmoothingMetres);
        tileDataCache.Clear();
        surfaceOverlayCache.Clear();
        MakeDeckHeightsLinearAcrossSpans(deckPoints, PlanRailViaductSpans(rail));
        return deckPoints;
    }

    // Inside a viaduct span the deck runs straight between its two end heights instead of following the smoothed ground.
    public static void MakeDeckHeightsLinearAcrossSpans(Vector3[] deckPoints, List<TerrainViaductSpan> spans)
    {
        if (deckPoints == null || spans == null || deckPoints.Length < 2)
        {
            return;
        }

        float[] arcAtDeckPoint = new float[deckPoints.Length];
        for (int pointIndex = 1; pointIndex < deckPoints.Length; pointIndex++)
        {
            float deltaX = deckPoints[pointIndex].x - deckPoints[pointIndex - 1].x;
            float deltaZ = deckPoints[pointIndex].z - deckPoints[pointIndex - 1].z;
            arcAtDeckPoint[pointIndex] = arcAtDeckPoint[pointIndex - 1] + Mathf.Sqrt(deltaX * deltaX + deltaZ * deltaZ);
        }

        foreach (TerrainViaductSpan span in spans)
        {
            int firstIndex = -1;
            int lastIndex = -1;
            for (int pointIndex = 0; pointIndex < deckPoints.Length; pointIndex++)
            {
                if (arcAtDeckPoint[pointIndex] >= span.startArcMetres - 0.0001f && firstIndex < 0)
                {
                    firstIndex = pointIndex;
                }
                if (arcAtDeckPoint[pointIndex] <= span.endArcMetres + 0.0001f)
                {
                    lastIndex = pointIndex;
                }
            }

            if (firstIndex < 0 || lastIndex - firstIndex < 2)
            {
                continue;
            }

            float startHeight = deckPoints[firstIndex].y;
            float endHeight = deckPoints[lastIndex].y;
            float lengthMetres = arcAtDeckPoint[lastIndex] - arcAtDeckPoint[firstIndex];
            for (int pointIndex = firstIndex + 1; pointIndex < lastIndex; pointIndex++)
            {
                float blend = lengthMetres > 0f ? (arcAtDeckPoint[pointIndex] - arcAtDeckPoint[firstIndex]) / lengthMetres : 0f;
                deckPoints[pointIndex].y = Mathf.Lerp(startHeight, endHeight, blend);
            }
        }
    }

    private static Vector3[] SampleSmoothedPoints(UnityEngine.Splines.SplineContainer container, float smoothingMetres)
    {
        List<Vector3> points = new List<Vector3>();
        for (int splineIndex = 0; splineIndex < container.Splines.Count; splineIndex++)
        {
            float length = container.CalculateLength(splineIndex);
            int steps = Mathf.Max(2, Mathf.CeilToInt(length / SampleSpacingMetres));
            for (int step = 0; step <= steps; step++)
            {
                // EvaluatePosition on the container already returns world space
                Unity.Mathematics.float3 position = container.EvaluatePosition(splineIndex, step / (float)steps);
                points.Add(new Vector3(position.x, HeightWithoutRoadAt(position.x, position.z), position.z));
            }
        }

        Vector3[] pointArray = points.ToArray();
        TerrainRoadRasterizer.SmoothPointHeights(pointArray, smoothingMetres);
        return pointArray;
    }

    private static bool[] FlagPointsOverWater(Vector3[] points)
    {
        bool[] overWater = new bool[points.Length];
        for (int pointIndex = 0; pointIndex < points.Length; pointIndex++)
        {
            overWater[pointIndex] = IsOnWaterSurfaceOverlay(points[pointIndex].x, points[pointIndex].z);
        }
        return overWater;
    }

    // Reads the baked R/G water channels of the surface overlay, the same test the grass cover bake uses (TerrainTileSampler.IsOnWaterSurfaceOverlay).
    private static bool IsOnWaterSurfaceOverlay(float worldX, float worldZ)
    {
        Vector2Int coordinate = TerrainTile.CoordinateContaining(new Vector3(worldX, 0f, worldZ));
        Color32[] overlay;
        int resolution = 0;
        if (!surfaceOverlayCache.TryGetValue(coordinate, out overlay))
        {
            string path = TerrainTileAssets.SurfaceOverlayPath(coordinate);
            overlay = File.Exists(path) ? TerrainSplatCodec.ReadPng(path, out resolution) : null;
            surfaceOverlayCache[coordinate] = overlay;
            surfaceOverlayResolutionCache[coordinate] = resolution;
        }
        if (overlay == null)
        {
            return false;
        }

        resolution = surfaceOverlayResolutionCache[coordinate];
        float tileMinX = coordinate.x * TerrainTile.TileSizeMetres - 50f;
        float tileMinZ = coordinate.y * TerrainTile.TileSizeMetres - 50f;
        int texelX = Mathf.Clamp((int)((worldX - tileMinX) / TerrainTile.TileSizeMetres * resolution), 0, resolution - 1);
        int texelY = Mathf.Clamp((int)((worldZ - tileMinZ) / TerrainTile.TileSizeMetres * resolution), 0, resolution - 1);
        Color32 surface = overlay[texelY * resolution + texelX];
        return surface.r > WaterChannelThreshold || surface.g > WaterChannelThreshold;
    }

    private static float HeightWithoutRoadAt(float worldX, float worldZ)
    {
        Vector2Int coordinate = TerrainTile.CoordinateContaining(new Vector3(worldX, 0f, worldZ));
        TerrainTileData tileData;
        if (!tileDataCache.TryGetValue(coordinate, out tileData))
        {
            TerrainTile openTile = TerrainTileCreator.FindTileAt(coordinate);
            tileData = openTile != null && openTile.tileData != null
                ? openTile.tileData
                : AssetDatabase.LoadAssetAtPath<TerrainTileData>(TerrainTileAssets.TileDataPath(coordinate));
            tileDataCache[coordinate] = tileData;
        }

        return tileData == null ? 0f : tileData.SampleBilinearExcludingRoad(worldX, worldZ);
    }

    public static void BakeTile(TerrainTile tile, IReadOnlyList<TerrainRoadStamp> stamps)
    {
        TerrainTileData tileData = tile.tileData;
        if (tileData == null)
        {
            return;
        }

        Vector2Int coordinate = tile.tileCoordinate;
        int resolution = tileData.maskResolution > 0 ? tileData.maskResolution : TerrainSplatCodec.FallbackMaskResolution;

        List<TerrainRoadStamp> touchingStamps = new List<TerrainRoadStamp>();
        float tileMinX = coordinate.x * TerrainTileData.TileSizeMetres - 50f;
        float tileMinZ = coordinate.y * TerrainTileData.TileSizeMetres - 50f;
        float tileMaxX = tileMinX + TerrainTileData.TileSizeMetres;
        float tileMaxZ = tileMinZ + TerrainTileData.TileSizeMetres;
        foreach (TerrainRoadStamp stamp in stamps)
        {
            Bounds stampBounds = TerrainRoadRasterizer.BoundsOf(stamp);
            bool overlapsTile = stampBounds.max.x >= tileMinX && stampBounds.min.x <= tileMaxX
                && stampBounds.max.z >= tileMinZ && stampBounds.min.z <= tileMaxZ;
            if (overlapsTile)
            {
                touchingStamps.Add(stamp);
            }
        }

        byte[] coverage = new byte[resolution * resolution];
        byte[] owner = new byte[resolution * resolution];
        // A rail bed without ballast ground stays out of the road mask; with no such stamp the list is touchingStamps itself.
        List<TerrainRoadStamp> maskStamps = touchingStamps;
        List<TerrainRoadStamp> railOnlyStamps = new List<TerrainRoadStamp>();
        List<TerrainRoadStamp> roadOnlyStamps = new List<TerrainRoadStamp>();
        bool anyMaskExcluded = false;
        foreach (TerrainRoadStamp touching in touchingStamps)
        {
            if (touching.isRail)
            {
                railOnlyStamps.Add(touching);
                anyMaskExcluded |= !touching.paintsBallastGround;
            }
            else
            {
                roadOnlyStamps.Add(touching);
            }
        }
        if (anyMaskExcluded)
        {
            maskStamps = new List<TerrainRoadStamp>();
            foreach (TerrainRoadStamp touching in touchingStamps)
            {
                if (!touching.isRail || touching.paintsBallastGround)
                {
                    maskStamps.Add(touching);
                }
            }
        }

        TerrainRoadRasterizer.RasteriseRoadMask(maskStamps, coordinate, resolution, coverage, owner);

        Color32[] pixels = new Color32[resolution * resolution];
        bool anyTexelCovered = false;
        for (int pixelIndex = 0; pixelIndex < pixels.Length; pixelIndex++)
        {
            if (owner[pixelIndex] != 255)
            {
                pixels[pixelIndex] = TerrainSplatCodec.ColourOfLayer(maskStamps[owner[pixelIndex]].surfaceLayer);
                anyTexelCovered = true;
            }
        }

        string roadMaskPath = TerrainTileAssets.RoadMaskPath(coordinate);
        if (anyTexelCovered || File.Exists(roadMaskPath))
        {
            TerrainSplatCodec.WritePng(roadMaskPath, pixels, resolution, false);
            tileData.roadMask = AssetDatabase.LoadAssetAtPath<Texture2D>(roadMaskPath);
        }

        string railMaskPath = TerrainTileAssets.RailMaskPath(coordinate);
        bool railMaskExists = File.Exists(railMaskPath);
        if (railOnlyStamps.Count > 0)
        {
            byte[] railCoverage = new byte[resolution * resolution];
            byte[] railOwner = new byte[resolution * resolution];
            byte[] roadCoverage = new byte[resolution * resolution];
            byte[] roadOwner = new byte[resolution * resolution];
            TerrainRoadRasterizer.RasteriseRoadMask(railOnlyStamps, coordinate, resolution, railCoverage, railOwner);
            TerrainRoadRasterizer.RasteriseRoadMask(roadOnlyStamps, coordinate, resolution, roadCoverage, roadOwner);

            Color32[] railPixels = new Color32[resolution * resolution];
            bool anyRailTexelCovered = false;
            for (int railPixelIndex = 0; railPixelIndex < railPixels.Length; railPixelIndex++)
            {
                bool railCovers = railOwner[railPixelIndex] != 255;
                anyRailTexelCovered |= railCovers;
                railPixels[railPixelIndex] = TerrainRailMaskCodec.Encode(railCovers, roadOwner[railPixelIndex] != 255);
            }

            if (anyRailTexelCovered || railMaskExists)
            {
                TerrainSplatCodec.WritePng(railMaskPath, railPixels, resolution, false);
            }
        }
        else if (railMaskExists)
        {
            TerrainSplatCodec.WritePng(railMaskPath, new Color32[resolution * resolution], resolution, false);
        }

        tileData.EnsureHeightArrays();
        float[] terrainWithoutRoad = new float[TerrainTileData.HeightSampleCount];
        for (int sampleZ = 0; sampleZ < TerrainTileData.HeightSamplesPerSide; sampleZ++)
        {
            for (int sampleX = 0; sampleX < TerrainTileData.HeightSamplesPerSide; sampleX++)
            {
                terrainWithoutRoad[sampleZ * TerrainTileData.HeightSamplesPerSide + sampleX] = tileData.HeightExcludingRoadAt(sampleX, sampleZ);
            }
        }

        float[] newDelta = new float[TerrainTileData.HeightSampleCount];
        TerrainRoadRasterizer.ApplyHeightCarve(touchingStamps, coordinate, terrainWithoutRoad, newDelta);

        bool heightsChanged = false;
        for (int sampleIndex = 0; sampleIndex < newDelta.Length; sampleIndex++)
        {
            if (Mathf.Abs(newDelta[sampleIndex] - tileData.roadHeightDelta[sampleIndex]) > HeightChangeEpsilon)
            {
                heightsChanged = true;
                break;
            }
        }

        if (heightsChanged)
        {
            Array.Copy(newDelta, tileData.roadHeightDelta, newDelta.Length);
        }

        tileData.BumpRevision();
        EditorUtility.SetDirty(tileData);
        TerrainCompositor.Composite(tile);
        if (heightsChanged)
        {
            TerrainTileBuilder.Rebuild(tile);
        }

        if (tileData.HasGrassCoverGrid)
        {
            GrassCoverGridBaker.BakeTile(tile);
            EditorUtility.SetDirty(tileData);
        }

        EditorSceneManager.SaveScene(tile.gameObject.scene);
    }

    // Road stamps share their points array, so flattening in place reaches the stamps already in the list.
    private static void ResolveRailLevelCrossings(List<TerrainRoadStamp> stamps)
    {
        foreach (TerrainRail rail in FindAllRails())
        {
            if (rail.profile == null)
            {
                continue;
            }

            Vector3[] railPoints = SampleSmoothedPoints(rail.Container, rail.profile.heightSmoothingMetres);
            List<Vector3> crossings = new List<Vector3>();
            for (int stampIndex = 0; stampIndex < stamps.Count; stampIndex++)
            {
                if (stamps[stampIndex].isRail)
                {
                    continue;
                }

                List<Vector3> found = TerrainRailStampMath.FindLevelCrossings(railPoints, stamps[stampIndex].points, 2f);
                if (found != null && found.Count > 0)
                {
                    crossings.AddRange(found);
                    TerrainRailStampMath.FlattenRoadPointsToRailGrade(stamps[stampIndex].points, found, rail.EffectiveHalfWidthMetres);
                }
            }

            bool changed = rail.levelCrossings == null || rail.levelCrossings.Count != crossings.Count;
            for (int crossingIndex = 0; !changed && crossingIndex < crossings.Count; crossingIndex++)
            {
                changed = (rail.levelCrossings[crossingIndex] - crossings[crossingIndex]).sqrMagnitude > 0.01f * 0.01f;
            }

            if (changed)
            {
                rail.levelCrossings = crossings;
                EditorUtility.SetDirty(rail);
            }
        }
    }

    private static void BakeTiles(HashSet<Vector2Int> affectedTiles, bool openMissingTiles)
    {
        List<Vector2Int> tilesToBake = new List<Vector2Int>();
        foreach (Vector2Int coordinate in affectedTiles)
        {
            if (!TileSceneExists(coordinate))
            {
                continue;
            }

            if (TerrainTileCreator.FindTileAt(coordinate) == null && openMissingTiles)
            {
                TerrainTilesPanel.OpenTileForEdit(coordinate);
            }

            if (TerrainTileCreator.FindTileAt(coordinate) != null)
            {
                tilesToBake.Add(coordinate);
            }
            else
            {
                staleTiles.Add(coordinate);
            }
        }

        if (tilesToBake.Count > 0)
        {
            tileDataCache.Clear();
            surfaceOverlayCache.Clear();
            List<TerrainRoadStamp> stamps = new List<TerrainRoadStamp>();
            foreach (TerrainRoad road in FindAllRoads())
            {
                if (road.profile != null)
                {
                    stamps.Add(StampFromRoad(road));
                }
            }
            foreach (TerrainRail rail in FindAllRails())
            {
                if (rail.profile != null)
                {
                    stamps.AddRange(StampsFromRail(rail));
                }
            }
            ResolveRailLevelCrossings(stamps);

            bool showProgress = tilesToBake.Count > ProgressBarTileThreshold;
            try
            {
                for (int tileIndex = 0; tileIndex < tilesToBake.Count; tileIndex++)
                {
                    if (showProgress)
                    {
                        EditorUtility.DisplayProgressBar("Baking roads", "Tile " + tilesToBake[tileIndex], tileIndex / (float)tilesToBake.Count);
                    }

                    TerrainTile tile = TerrainTileCreator.FindTileAt(tilesToBake[tileIndex]);
                    if (tile != null)
                    {
                        BakeTile(tile, stamps);
                        staleTiles.Remove(tilesToBake[tileIndex]);
                    }
                }

                // Second pass: ribbon heights sample neighbour tiles, whose roadHeightDelta is stale until they are baked.
                foreach (Vector2Int bakedCoordinate in tilesToBake)
                {
                    TerrainTile bakedTile = TerrainTileCreator.FindTileAt(bakedCoordinate);
                    if (bakedTile != null)
                    {
                        TerrainRoadRibbonBaker.BakeTileRibbons(bakedTile);
                    }
                }
            }
            finally
            {
                if (showProgress)
                {
                    EditorUtility.ClearProgressBar();
                }
                tileDataCache.Clear();
                surfaceOverlayCache.Clear();
            }
        }

        BakeFinished?.Invoke();
    }

    private static List<TerrainRail> FindAllRails()
    {
        return new List<TerrainRail>(UnityEngine.Object.FindObjectsByType<TerrainRail>(FindObjectsInactive.Exclude));
    }

    private static List<TerrainRoad> FindAllRoads()
    {
        return new List<TerrainRoad>(UnityEngine.Object.FindObjectsByType<TerrainRoad>(FindObjectsInactive.Exclude));
    }

    private static bool TileSceneExists(Vector2Int coordinate)
    {
        return AssetDatabase.LoadAssetAtPath<SceneAsset>(TerrainTileAssets.TileScenePath(coordinate)) != null;
    }

    private static void AddTilesOverlapping(Bounds worldBounds, HashSet<Vector2Int> tilesOut)
    {
        int minTileX = Mathf.FloorToInt((worldBounds.min.x + 50f) / TerrainTileData.TileSizeMetres);
        int maxTileX = Mathf.FloorToInt((worldBounds.max.x + 50f) / TerrainTileData.TileSizeMetres);
        int minTileZ = Mathf.FloorToInt((worldBounds.min.z + 50f) / TerrainTileData.TileSizeMetres);
        int maxTileZ = Mathf.FloorToInt((worldBounds.max.z + 50f) / TerrainTileData.TileSizeMetres);
        for (int tileZ = minTileZ; tileZ <= maxTileZ; tileZ++)
        {
            for (int tileX = minTileX; tileX <= maxTileX; tileX++)
            {
                tilesOut.Add(new Vector2Int(tileX, tileZ));
            }
        }
    }

    private static bool TryCoordinateOfRoadMaskPath(string assetPath, out Vector2Int coordinate)
    {
        coordinate = Vector2Int.zero;
        string fileName = Path.GetFileNameWithoutExtension(assetPath);
        string[] parts = fileName.Split('_');
        // Tile_{x}_{y}_RoadMask
        if (parts.Length != 4 || parts[0] != "Tile" || parts[3] != "RoadMask")
        {
            return false;
        }

        int coordinateX;
        int coordinateY;
        if (!int.TryParse(parts[1], out coordinateX) || !int.TryParse(parts[2], out coordinateY))
        {
            return false;
        }

        coordinate = new Vector2Int(coordinateX, coordinateY);
        return assetPath == TerrainTileAssets.RoadMaskPath(coordinate);
    }
}
#endif
