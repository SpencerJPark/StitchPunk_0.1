#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

public struct TerrainAreaFillResult
{
    public int interactableCount;
    public int cardCount;
    public int demotedCount;
}

// Fills forest-style areas with real props near the edge and billboard cards deeper inside.
public static class TerrainAreaFiller
{
    public const string CardsRootName = "Cards";
    public const string CardMeshPrefix = "Cards_";
    // camera yaw the cards face; WF-S1 confirms the value
    public const float CardCameraYawDegrees = 0f;

    public const string CardCollidersRootName = "CardColliders";
    // trunk only, so units can walk between trees
    private const float CardTrunkColliderRadiusMetres = 0.4f;

    private const string ScatterChildName = "Scatter";
    private const string NavigationWallLayerName = "PathfindingWalls";
    private static readonly Vector2 FallbackCardSizeMetres = new Vector2(3f, 5f);

    private struct EdgeSortEntry
    {
        public int placementIndex;
        public float edgeDistanceMetres;
    }

    public static void SplitTiers(
        IReadOnlyList<TerrainScatterPlacement> placements,
        IReadOnlyList<float> edgeDistanceMetres,
        IReadOnlyList<TerrainScatterTier> ruleTiers,
        float interiorDemotionMetres,
        int interactableCapRemaining,
        List<int> interactableIndicesOut,
        List<int> cardIndicesOut,
        out int demotedCount)
    {
        interactableIndicesOut.Clear();
        cardIndicesOut.Clear();
        demotedCount = 0;
        int cap = Mathf.Max(0, interactableCapRemaining);

        List<EdgeSortEntry> interactableCandidates = new List<EdgeSortEntry>();
        for (int placementIndex = 0; placementIndex < placements.Count; placementIndex++)
        {
            if (ruleTiers[placements[placementIndex].ruleIndex] == TerrainScatterTier.Dressing)
            {
                cardIndicesOut.Add(placementIndex);
                continue;
            }
            EdgeSortEntry entry = new EdgeSortEntry();
            entry.placementIndex = placementIndex;
            entry.edgeDistanceMetres = edgeDistanceMetres[placementIndex];
            interactableCandidates.Add(entry);
        }

        interactableCandidates.Sort((EdgeSortEntry left, EdgeSortEntry right) =>
        {
            int byDistance = left.edgeDistanceMetres.CompareTo(right.edgeDistanceMetres);
            return byDistance != 0 ? byDistance : left.placementIndex.CompareTo(right.placementIndex);
        });

        for (int candidateIndex = 0; candidateIndex < interactableCandidates.Count; candidateIndex++)
        {
            EdgeSortEntry candidate = interactableCandidates[candidateIndex];
            bool tooDeep = candidate.edgeDistanceMetres > interiorDemotionMetres;
            if (tooDeep || interactableIndicesOut.Count >= cap)
            {
                cardIndicesOut.Add(candidate.placementIndex);
                demotedCount++;
            }
            else
            {
                interactableIndicesOut.Add(candidate.placementIndex);
            }
        }
    }

    public static TerrainAreaFillResult FillTile(TerrainTile tile, IReadOnlyList<TerrainAreaStamp> areas)
    {
        TerrainAreaFillResult result = new TerrainAreaFillResult();
        TerrainTileData tileData = tile.tileData;
        if (tileData == null)
        {
            return result;
        }

        Vector2Int coordinate = tile.tileCoordinate;
        List<TerrainCardAtlas> atlasOrder = new List<TerrainCardAtlas>();
        Dictionary<TerrainCardAtlas, List<TerrainCard>> cardsByAtlas = new Dictionary<TerrainCardAtlas, List<TerrainCard>>();

        using (TerrainGeneratedLockWatcher.SuppressLocking())
        {
            Transform scatterParent = GetOrCreateScatterParent(tile);
            List<GameObject> doomed = new List<GameObject>();
            for (int childIndex = 0; childIndex < scatterParent.childCount; childIndex++)
            {
                Transform child = scatterParent.GetChild(childIndex);
                TerrainScatterMarker marker = child.GetComponent<TerrainScatterMarker>();
                if (marker != null && !string.IsNullOrEmpty(marker.sourceFeatureId) && !marker.locked)
                {
                    doomed.Add(child.gameObject);
                }
            }
            for (int doomedIndex = 0; doomedIndex < doomed.Count; doomedIndex++)
            {
                Object.DestroyImmediate(doomed[doomedIndex]);
            }

            Transform oldCardColliders = tile.transform.Find(CardCollidersRootName);
            if (oldCardColliders != null)
            {
                Object.DestroyImmediate(oldCardColliders.gameObject);
            }
            List<Vector3> blockingCardBases = new List<Vector3>();
            List<float> blockingCardHeights = new List<float>();

            int interactableUsed = 0;
            List<TerrainScatterObstacle> obstacles = new List<TerrainScatterObstacle>();
            for (int childIndex = 0; childIndex < scatterParent.childCount; childIndex++)
            {
                Transform child = scatterParent.GetChild(childIndex);
                TerrainScatterMarker marker = child.GetComponent<TerrainScatterMarker>();
                if (marker == null)
                {
                    continue;
                }
                interactableUsed++;
                if (marker.locked)
                {
                    TerrainScatterObstacle obstacle = new TerrainScatterObstacle();
                    obstacle.position = child.position;
                    obstacle.radius = marker.footprintRadiusMetres;
                    obstacles.Add(obstacle);
                }
            }
            int capRemaining = TerrainPlatformProfile.Active.maxInteractablePropsPerTile - interactableUsed;

            int resolution = tileData.maskResolution > 0 ? tileData.maskResolution : TerrainSplatCodec.FallbackMaskResolution;
            byte[] ownerAreaIndex = new byte[resolution * resolution];
            byte[] edgeDistanceTexels = new byte[resolution * resolution];
            TerrainAreaRasterizer.RasteriseAreaMask(areas, coordinate, resolution, ownerAreaIndex, edgeDistanceTexels);

            List<int> stampOrder = new List<int>();
            for (int stampIndex = 0; stampIndex < areas.Count; stampIndex++)
            {
                stampOrder.Add(stampIndex);
            }
            stampOrder.Sort((int left, int right) => areas[left].areaIndex.CompareTo(areas[right].areaIndex));

            bool warnedAboutRowsDressing = false;
            int navigationLayer = -1;
            bool navigationLayerResolved = false;
            for (int orderIndex = 0; orderIndex < stampOrder.Count; orderIndex++)
            {
                TerrainAreaStamp stamp = areas[stampOrder[orderIndex]];
                int entryIndex = stamp.areaIndex - 1;
                if (tileData.areaEntries == null || entryIndex < 0 || entryIndex >= tileData.areaEntries.Count)
                {
                    continue;
                }
                TerrainTileAreaEntry entry = tileData.areaEntries[entryIndex];
                if (stamp.isLive)
                {
                    continue;
                }
                TerrainTileSampler tileSampler = new TerrainTileSampler(tile, true);
                TerrainFeatureRecipe featureRecipe = entry.recipe as TerrainFeatureRecipe;
                TerrainScatterSet scatterSet = null;
                TerrainScatterSet transientScatterSet = null;
                TerrainCardAtlas cardAtlas = null;
                float interiorDemotionMetres = 0f;
                float clearingNoiseScaleMetres = 0f;
                float clearingThreshold01 = 0f;
                if (featureRecipe != null)
                {
                    TerrainRowsPlacer rowsPlacer = featureRecipe.placer as TerrainRowsPlacer;
                    TerrainFillPlacer fillPlacer = featureRecipe.placer as TerrainFillPlacer;
                    if (rowsPlacer != null)
                    {
                        bool skippedDressing;
                        TerrainAreaFillResult rowsResult = PlaceRowsArea(
                            tileData, tileSampler.WorldRect, resolution, ownerAreaIndex, stamp, entry, featureRecipe, rowsPlacer,
                            scatterParent, capRemaining, out skippedDressing);
                        result.interactableCount += rowsResult.interactableCount;
                        capRemaining -= rowsResult.interactableCount;
                        if (skippedDressing && !warnedAboutRowsDressing)
                        {
                            warnedAboutRowsDressing = true;
                            Debug.LogWarning("TerrainAreaFiller: Rows placers have no card atlas, so Dressing placeables were skipped on tile " + coordinate);
                        }
                        continue;
                    }
                    if (fillPlacer != null)
                    {
                        transientScatterSet = ScatterSetFromFillRecipe(featureRecipe, fillPlacer);
                        scatterSet = transientScatterSet;
                        cardAtlas = fillPlacer.cardAtlas;
                        interiorDemotionMetres = fillPlacer.interiorDemotionMetres;
                        clearingNoiseScaleMetres = fillPlacer.clearingNoiseScaleMetres;
                        clearingThreshold01 = fillPlacer.clearingThreshold01;
                    }
                }
                if (scatterSet == null)
                {
                    continue;
                }

                try
                {
                    List<TerrainScatterRule> rules = TerrainScatterGenerator.RulesFrom(scatterSet);
                    // Minimum spacing is untouched, so spacing still caps how dense the multiplier can get.
                    float multiplier = entry.densityMultiplier > 0f ? entry.densityMultiplier : 1f;
                    for (int scaleRuleIndex = 0; scaleRuleIndex < rules.Count; scaleRuleIndex++)
                    {
                        TerrainScatterRule scaledRule = rules[scaleRuleIndex];
                        scaledRule.densityPer100SquareMetres *= multiplier;
                        rules[scaleRuleIndex] = scaledRule;
                    }
                    Rect tileRect = tileSampler.WorldRect;
                    List<TerrainScatterPlacement> owned = new List<TerrainScatterPlacement>();
                    List<float> edgeDistances = new List<float>();
                    List<uint> ownedPlacementIds = null;
                    TerrainFillPlacer featureLocalFillPlacer = featureRecipe != null ? featureRecipe.placer as TerrainFillPlacer : null;
                    if (stamp.outlineLocalXZ != null && featureLocalFillPlacer != null)
                    {
                        ownedPlacementIds = new List<uint>();
                        PlanFeatureLocalFillForTile(
                            tileData, tileSampler, resolution, ownerAreaIndex, stamp, entry, featureRecipe, featureLocalFillPlacer,
                            obstacles, owned, edgeDistances, ownedPlacementIds);
                    }
                    else
                    {
                        TerrainAreaRestrictedSampler sampler = new TerrainAreaRestrictedSampler(tileSampler, stamp, clearingNoiseScaleMetres, clearingThreshold01);
                        List<TerrainScatterPlacement> planned = TerrainScatterPlanner.Plan(rules, sampler, tileSampler.WorldRect, TerrainDecalScatterer.SeedFor(entry.seed, coordinate), obstacles);
                        for (int plannedIndex = 0; plannedIndex < planned.Count; plannedIndex++)
                        {
                            TerrainScatterPlacement placement = planned[plannedIndex];
                            int texelX = Mathf.Clamp(Mathf.FloorToInt((placement.position.x - tileRect.xMin) / tileRect.width * resolution), 0, resolution - 1);
                            int texelZ = Mathf.Clamp(Mathf.FloorToInt((placement.position.z - tileRect.yMin) / tileRect.height * resolution), 0, resolution - 1);
                            if (ownerAreaIndex[texelZ * resolution + texelX] != stamp.areaIndex)
                            {
                                continue;
                            }
                            owned.Add(placement);
                            edgeDistances.Add(sampler.EdgeDistanceMetresAt(placement.position.x, placement.position.z));
                        }
                    }

                    List<TerrainScatterTier> ruleTiers = new List<TerrainScatterTier>();
                    for (int ruleIndex = 0; ruleIndex < scatterSet.rules.Count; ruleIndex++)
                    {
                        ruleTiers.Add(scatterSet.rules[ruleIndex].tier);
                    }

                    List<int> interactableIndices = new List<int>();
                    List<int> cardIndices = new List<int>();
                    int demoted;
                    SplitTiers(owned, edgeDistances, ruleTiers, interiorDemotionMetres, capRemaining, interactableIndices, cardIndices, out demoted);
                    result.demotedCount += demoted;

                    for (int listIndex = 0; listIndex < interactableIndices.Count; listIndex++)
                    {
                        int placementIndex = interactableIndices[listIndex];
                        TerrainScatterPlacement placement = owned[placementIndex];
                        int pickSalt = ownedPlacementIds != null ? (int)ownedPlacementIds[placementIndex] : placementIndex * 19349663;
                        System.Random pickRandom = new System.Random(unchecked(entry.seed * 73856093) ^ pickSalt);
                        GameObject prefab = scatterSet.PickPrefab(placement.ruleIndex, (float)pickRandom.NextDouble());
                        if (prefab == null)
                        {
                            continue;
                        }
                        TerrainScatterRuleData ruleData = scatterSet.rules[placement.ruleIndex];
                        GameObject instance = InstantiateScatterInstance(scatterParent, prefab, placement, ruleData);
                        if (instance == null)
                        {
                            continue;
                        }
                        TerrainScatterMarker scatterMarker = instance.GetComponent<TerrainScatterMarker>();
                        scatterMarker.sourceFeatureId = entry.featureId;
                        if (ownedPlacementIds != null)
                        {
                            scatterMarker.placementId = ownedPlacementIds[placementIndex];
                        }
                        if (ruleData.blocksNavigation)
                        {
                            if (!navigationLayerResolved)
                            {
                                navigationLayerResolved = true;
                                navigationLayer = LayerMask.NameToLayer(NavigationWallLayerName);
                            }
                            if (navigationLayer >= 0)
                            {
                                SetLayerOnColliderObjects(instance, navigationLayer);
                            }
                        }
                        result.interactableCount++;
                        capRemaining--;
                    }

                    TerrainCardAtlas atlas = cardAtlas;
                    if (atlas == null || atlas.spriteUvRects == null || atlas.spriteUvRects.Count == 0)
                    {
                        continue;
                    }
                    List<TerrainCard> atlasCards;
                    if (!cardsByAtlas.TryGetValue(atlas, out atlasCards))
                    {
                        atlasCards = new List<TerrainCard>();
                        cardsByAtlas[atlas] = atlasCards;
                        atlasOrder.Add(atlas);
                    }
                    for (int listIndex = 0; listIndex < cardIndices.Count; listIndex++)
                    {
                        TerrainScatterPlacement placement = owned[cardIndices[listIndex]];
                        TerrainScatterRuleData ruleData = scatterSet.rules[placement.ruleIndex];
                        Vector2 baseSize = ruleData.cardSizeMetres;
                        if (baseSize.x <= 0f || baseSize.y <= 0f)
                        {
                            baseSize = FallbackCardSizeMetres;
                        }
                        TerrainCard card = new TerrainCard();
                        card.basePosition = new Vector3(
                            placement.position.x,
                            tileData.SampleBilinear(placement.position.x, placement.position.z) + TerrainTileData.GroundTopHeightMetres,
                            placement.position.z);
                        card.sizeMetres = baseSize * placement.scale;
                        int uvIndex = ((ruleData.cardAtlasEntry % atlas.spriteUvRects.Count) + atlas.spriteUvRects.Count) % atlas.spriteUvRects.Count;
                        card.uvRect = atlas.spriteUvRects[uvIndex];
                        card.tint01 = TintFromPosition(placement.position);
                        atlasCards.Add(card);
                        result.cardCount++;
                        if (ruleData.blocksNavigation)
                        {
                            blockingCardBases.Add(card.basePosition);
                            blockingCardHeights.Add(card.sizeMetres.y);
                        }
                    }
                }
                finally
                {
                    if (transientScatterSet != null)
                    {
                        Object.DestroyImmediate(transientScatterSet);
                    }
                }
            }

            BuildCardColliders(tile, blockingCardBases, blockingCardHeights);
            BakeCardMeshes(tile, tileData, atlasOrder, cardsByAtlas);
        }
        return result;
    }

    public static TerrainScatterSet ScatterSetFromFillRecipe(TerrainFeatureRecipe recipe, TerrainFillPlacer fill)
    {
        TerrainScatterSet scatterSet = ScriptableObject.CreateInstance<TerrainScatterSet>();
        scatterSet.hideFlags = HideFlags.HideAndDontSave;
        float totalWeight = 0f;
        for (int placeableIndex = 0; placeableIndex < recipe.placeables.Count; placeableIndex++)
        {
            totalWeight += Mathf.Max(0f, recipe.placeables[placeableIndex].weight);
        }
        if (totalWeight <= 0f)
        {
            return scatterSet;
        }
        for (int placeableIndex = 0; placeableIndex < recipe.placeables.Count; placeableIndex++)
        {
            TerrainPlaceable placeable = recipe.placeables[placeableIndex];
            if (placeable.weight <= 0f)
            {
                continue;
            }
            TerrainScatterRuleData rule = TerrainScatterSet.CreateRule(placeable.prefab != null ? placeable.prefab.name : "Dressing");
            rule.prefabs = new List<TerrainScatterPrefab>();
            if (placeable.prefab != null)
            {
                TerrainScatterPrefab scatterPrefab = new TerrainScatterPrefab();
                scatterPrefab.prefab = placeable.prefab;
                scatterPrefab.weight = 1f;
                rule.prefabs.Add(scatterPrefab);
            }
            // The area paints its own ground layer, so every surface is allowed.
            rule.onDirt = 1f;
            rule.onGrass = 1f;
            rule.onForest = 1f;
            rule.onStone = 1f;
            rule.slopeRangeDegrees = new Vector2(0f, fill.maxSlopeDegrees);
            rule.heightRange = new Vector2(-1000f, 5000f);
            rule.minSpacingMetres = fill.minSpacingMetres;
            rule.scaleRange = fill.scaleRange;
            rule.yawJitterDegrees = 360f;
            rule.densityPer100SquareMetres = fill.densityPer100SquareMetres * placeable.weight / totalWeight;
            rule.tier = placeable.tier;
            rule.cardAtlasEntry = placeable.cardAtlasEntry;
            rule.cardSizeMetres = placeable.cardSizeMetres;
            rule.blocksNavigation = placeable.blocksNavigation;
            scatterSet.rules.Add(rule);
        }
        return scatterSet;
    }

    private static Vector2 FeatureLocalToWorldXZ(TerrainAreaStamp stamp, Vector2 localXZ)
    {
        Vector3 world = stamp.localToWorld.MultiplyPoint3x4(new Vector3(localXZ.x, 0f, localXZ.y));
        return new Vector2(world.x, world.z);
    }

    // Added points and moved points were placed by the owner on purpose, so mask ownership and slope must not veto them (FP-D26).
    private static bool IsPlacementOwnerExempt(TerrainAreaStamp stamp, uint placementId)
    {
        if ((placementId & 0x80000000u) != 0u)
        {
            return true;
        }
        if (stamp.edits == null || stamp.edits.moved == null)
        {
            return false;
        }
        for (int movedIndex = 0; movedIndex < stamp.edits.moved.Count; movedIndex++)
        {
            if (stamp.edits.moved[movedIndex].placementId == placementId)
            {
                return true;
            }
        }
        return false;
    }

    // Plans the whole feature once in local space (NOT per tile seed), then keeps only the points this tile owns.
    private static void PlanFeatureLocalFillForTile(
        TerrainTileData tileData,
        TerrainTileSampler tileSampler,
        int resolution,
        byte[] ownerAreaIndex,
        TerrainAreaStamp stamp,
        TerrainTileAreaEntry entry,
        TerrainFeatureRecipe recipe,
        TerrainFillPlacer fillPlacer,
        List<TerrainScatterObstacle> obstacles,
        List<TerrainScatterPlacement> owned,
        List<float> edgeDistances,
        List<uint> ownedPlacementIds)
    {
        List<float> placeableWeights = new List<float>();
        List<int> ruleIndexByPlaceableIndex = new List<int>();
        int nextRuleIndex = 0;
        for (int placeableIndex = 0; placeableIndex < recipe.placeables.Count; placeableIndex++)
        {
            float weight = Mathf.Max(0f, recipe.placeables[placeableIndex].weight);
            placeableWeights.Add(weight);
            ruleIndexByPlaceableIndex.Add(weight > 0f ? nextRuleIndex++ : -1);
        }

        float multiplier = entry.densityMultiplier > 0f ? entry.densityMultiplier : 1f;
        TerrainFillPlacer scaledPlacer = new TerrainFillPlacer();
        scaledPlacer.densityPer100SquareMetres = fillPlacer.densityPer100SquareMetres * multiplier;
        scaledPlacer.minSpacingMetres = fillPlacer.minSpacingMetres;
        scaledPlacer.scaleRange = fillPlacer.scaleRange;
        scaledPlacer.maxSlopeDegrees = fillPlacer.maxSlopeDegrees;
        scaledPlacer.cardAtlas = fillPlacer.cardAtlas;
        scaledPlacer.interiorDemotionMetres = fillPlacer.interiorDemotionMetres;
        scaledPlacer.clearingNoiseScaleMetres = fillPlacer.clearingNoiseScaleMetres;
        scaledPlacer.clearingThreshold01 = fillPlacer.clearingThreshold01;

        List<TerrainPlacementResult> plan = TerrainFeaturePlacement.PlanFill(stamp.outlineLocalXZ, scaledPlacer, placeableWeights, entry.seed);
        plan = TerrainFeatureEditApplier.Apply(plan, stamp.edits);

        TerrainAreaRestrictedSampler edgeSampler = new TerrainAreaRestrictedSampler(tileSampler, stamp, 0f, 0f);
        Rect tileRect = tileSampler.WorldRect;
        float featureYawDegrees = stamp.localToWorld.rotation.eulerAngles.y;
        for (int planIndex = 0; planIndex < plan.Count; planIndex++)
        {
            TerrainPlacementResult planResult = plan[planIndex];
            if (planResult.placeableIndex < 0 || planResult.placeableIndex >= ruleIndexByPlaceableIndex.Count
                || ruleIndexByPlaceableIndex[planResult.placeableIndex] < 0)
            {
                continue;
            }
            Vector2 worldXZ = FeatureLocalToWorldXZ(stamp, planResult.localXZ);
            if (!TerrainFeaturePlacement.IsOwnedByTile(worldXZ, tileRect))
            {
                continue;
            }
            bool ownerExempt = IsPlacementOwnerExempt(stamp, planResult.placementId);
            int texelX = Mathf.Clamp(Mathf.FloorToInt((worldXZ.x - tileRect.xMin) / tileRect.width * resolution), 0, resolution - 1);
            int texelZ = Mathf.Clamp(Mathf.FloorToInt((worldXZ.y - tileRect.yMin) / tileRect.height * resolution), 0, resolution - 1);
            if (!ownerExempt && ownerAreaIndex[texelZ * resolution + texelX] != stamp.areaIndex)
            {
                continue;
            }
            float dirt;
            float grass;
            float forest;
            float stone;
            if (!tileSampler.TryGetBiome(worldXZ.x, worldXZ.y, out dirt, out grass, out forest, out stone))
            {
                continue;
            }
            Vector3 normal = tileSampler.NormalAt(worldXZ.x, worldXZ.y);
            if (!ownerExempt && Vector3.Angle(Vector3.up, normal) > fillPlacer.maxSlopeDegrees)
            {
                continue;
            }
            if (IsInsideAnyObstacle(obstacles, worldXZ))
            {
                continue;
            }
            TerrainScatterPlacement placement = new TerrainScatterPlacement();
            placement.ruleIndex = ruleIndexByPlaceableIndex[planResult.placeableIndex];
            placement.position = new Vector3(
                worldXZ.x,
                tileData.SampleBilinear(worldXZ.x, worldXZ.y) + TerrainTileData.GroundTopHeightMetres,
                worldXZ.y);
            placement.normal = normal;
            placement.yawDegrees = planResult.yawDegrees + featureYawDegrees;
            placement.scale = planResult.scale;
            owned.Add(placement);
            edgeDistances.Add(edgeSampler.EdgeDistanceMetresAt(worldXZ.x, worldXZ.y));
            ownedPlacementIds.Add(planResult.placementId);
        }
    }

    private static bool IsInsideAnyObstacle(List<TerrainScatterObstacle> obstacles, Vector2 worldXZ)
    {
        for (int obstacleIndex = 0; obstacleIndex < obstacles.Count; obstacleIndex++)
        {
            TerrainScatterObstacle obstacle = obstacles[obstacleIndex];
            float deltaX = worldXZ.x - obstacle.position.x;
            float deltaZ = worldXZ.y - obstacle.position.z;
            if (deltaX * deltaX + deltaZ * deltaZ < obstacle.radius * obstacle.radius)
            {
                return true;
            }
        }
        return false;
    }

    // Plans from entry.seed alone so every tile that touches the area agrees on the same layout.
    private static TerrainAreaFillResult PlaceRowsArea(
        TerrainTileData tileData,
        Rect tileRect,
        int resolution,
        byte[] ownerAreaIndex,
        TerrainAreaStamp stamp,
        TerrainTileAreaEntry entry,
        TerrainFeatureRecipe recipe,
        TerrainRowsPlacer rowsPlacer,
        Transform scatterParent,
        int capRemaining,
        out bool skippedDressing)
    {
        TerrainAreaFillResult rowsResult = new TerrainAreaFillResult();
        skippedDressing = false;
        bool featureLocalPlan = stamp.outlineLocalXZ != null;
        List<TerrainPlacementResult> planned;
        if (featureLocalPlan)
        {
            planned = TerrainFeaturePlacement.PlanRows(stamp.outlineLocalXZ, rowsPlacer, recipe.placeables.Count, entry.seed);
            planned = TerrainFeatureEditApplier.Apply(planned, stamp.edits);
        }
        else
        {
            planned = TerrainFeaturePlacement.PlanRows(stamp.outlineXZ, rowsPlacer, recipe.placeables.Count, entry.seed);
        }
        int navigationLayer = LayerMask.NameToLayer(NavigationWallLayerName);
        for (int plannedIndex = 0; plannedIndex < planned.Count; plannedIndex++)
        {
            TerrainPlacementResult planResult = planned[plannedIndex];
            Vector2 worldXZ = featureLocalPlan ? FeatureLocalToWorldXZ(stamp, planResult.localXZ) : planResult.localXZ;
            if (!TerrainFeaturePlacement.IsOwnedByTile(worldXZ, tileRect))
            {
                continue;
            }
            int texelX = Mathf.Clamp(Mathf.FloorToInt((worldXZ.x - tileRect.xMin) / tileRect.width * resolution), 0, resolution - 1);
            int texelZ = Mathf.Clamp(Mathf.FloorToInt((worldXZ.y - tileRect.yMin) / tileRect.height * resolution), 0, resolution - 1);
            bool ownerExempt = featureLocalPlan && IsPlacementOwnerExempt(stamp, planResult.placementId);
            if (!ownerExempt && ownerAreaIndex[texelZ * resolution + texelX] != stamp.areaIndex)
            {
                continue;
            }
            if (planResult.placeableIndex < 0 || planResult.placeableIndex >= recipe.placeables.Count)
            {
                continue;
            }
            TerrainPlaceable placeable = recipe.placeables[planResult.placeableIndex];
            if (placeable.tier == TerrainScatterTier.Dressing)
            {
                skippedDressing = true;
                continue;
            }
            if (placeable.prefab == null || rowsResult.interactableCount >= capRemaining)
            {
                continue;
            }
            TerrainScatterPlacement placement = new TerrainScatterPlacement();
            placement.ruleIndex = planResult.placeableIndex;
            placement.position = new Vector3(
                worldXZ.x,
                tileData.SampleBilinear(worldXZ.x, worldXZ.y) + TerrainTileData.GroundTopHeightMetres,
                worldXZ.y);
            placement.normal = Vector3.up;
            placement.yawDegrees = featureLocalPlan ? planResult.yawDegrees + stamp.localToWorld.rotation.eulerAngles.y : planResult.yawDegrees;
            placement.scale = planResult.scale;
            GameObject instance = InstantiateScatterInstance(scatterParent, placeable.prefab, placement, new TerrainScatterRuleData());
            if (instance == null)
            {
                continue;
            }
            TerrainScatterMarker rowsMarker = instance.GetComponent<TerrainScatterMarker>();
            rowsMarker.sourceFeatureId = entry.featureId;
            rowsMarker.placementId = planResult.placementId;
            if (placeable.blocksNavigation && navigationLayer >= 0)
            {
                SetLayerOnColliderObjects(instance, navigationLayer);
            }
            rowsResult.interactableCount++;
        }
        return rowsResult;
    }

    // One GameObject with a capsule per card bakes to a single compound collider.
    private static void BuildCardColliders(TerrainTile tile, List<Vector3> basePositions, List<float> heights)
    {
        if (basePositions.Count == 0)
        {
            return;
        }
        Vector2Int coordinate = tile.tileCoordinate;
        Vector3 rootPosition = new Vector3(coordinate.x * TerrainTileData.TileSizeMetres, 0f, coordinate.y * TerrainTileData.TileSizeMetres);
        GameObject rootObject = new GameObject(CardCollidersRootName);
        rootObject.transform.SetParent(tile.transform, false);
        rootObject.transform.position = rootPosition;
        int wallLayer = LayerMask.NameToLayer(NavigationWallLayerName);
        if (wallLayer >= 0)
        {
            rootObject.layer = wallLayer;
        }
        else
        {
            Debug.LogWarning("TerrainAreaFiller: layer '" + NavigationWallLayerName + "' not found; card colliders keep the default layer.");
        }
        rootObject.isStatic = true;
        for (int cardIndex = 0; cardIndex < basePositions.Count; cardIndex++)
        {
            CapsuleCollider capsule = rootObject.AddComponent<CapsuleCollider>();
            capsule.direction = 1;
            capsule.radius = CardTrunkColliderRadiusMetres;
            capsule.height = heights[cardIndex];
            capsule.center = (basePositions[cardIndex] - rootPosition) + Vector3.up * heights[cardIndex] * 0.5f;
        }
        Debug.Log("TerrainAreaFiller: " + basePositions.Count + " card trunk colliders on tile " + coordinate);
    }

    private static void BakeCardMeshes(TerrainTile tile, TerrainTileData tileData, List<TerrainCardAtlas> atlasOrder, Dictionary<TerrainCardAtlas, List<TerrainCard>> cardsByAtlas)
    {
        Vector2Int coordinate = tile.tileCoordinate;
        Vector3 meshOrigin = new Vector3(coordinate.x * TerrainTileData.TileSizeMetres, 0f, coordinate.y * TerrainTileData.TileSizeMetres);

        string dataPath = TerrainTileAssets.TileDataPath(coordinate);
        Dictionary<string, Mesh> existingMeshes = new Dictionary<string, Mesh>();
        foreach (Object subAsset in AssetDatabase.LoadAllAssetsAtPath(dataPath))
        {
            Mesh existingMesh = subAsset as Mesh;
            if (existingMesh != null && existingMesh.name.StartsWith(CardMeshPrefix))
            {
                existingMeshes[existingMesh.name] = existingMesh;
            }
        }

        Transform cardsRoot = tile.transform.Find(CardsRootName);
        bool anythingChanged = false;
        HashSet<string> usedNames = new HashSet<string>();
        int meshNumber = 0;

        for (int atlasIndex = 0; atlasIndex < atlasOrder.Count; atlasIndex++)
        {
            TerrainCardAtlas atlas = atlasOrder[atlasIndex];
            List<TerrainCard> allCards = cardsByAtlas[atlas];
            for (int chunkStart = 0; chunkStart < allCards.Count; chunkStart += TerrainCardBatchMeshBuilder.MaxCardsPerMesh)
            {
                int chunkCount = Mathf.Min(TerrainCardBatchMeshBuilder.MaxCardsPerMesh, allCards.Count - chunkStart);
                List<TerrainCard> chunk = allCards.GetRange(chunkStart, chunkCount);
                int vertexCount;
                Mesh mesh = TerrainCardBatchMeshBuilder.Build(chunk, meshOrigin, CardCameraYawDegrees, out vertexCount);
                if (mesh == null)
                {
                    continue;
                }

                string meshName = CardMeshPrefix + meshNumber;
                meshNumber++;
                usedNames.Add(meshName);
                anythingChanged = true;

                Mesh persistedMesh;
                if (existingMeshes.TryGetValue(meshName, out persistedMesh))
                {
                    EditorUtility.CopySerialized(mesh, persistedMesh);
                    persistedMesh.name = meshName;
                    Object.DestroyImmediate(mesh);
                }
                else
                {
                    persistedMesh = mesh;
                    persistedMesh.name = meshName;
                    AssetDatabase.AddObjectToAsset(persistedMesh, tileData);
                }

                if (cardsRoot == null)
                {
                    GameObject cardsRootObject = new GameObject(CardsRootName);
                    cardsRootObject.transform.SetParent(tile.transform, false);
                    cardsRoot = cardsRootObject.transform;
                }

                Transform child = cardsRoot.Find(meshName);
                if (child == null)
                {
                    GameObject childObject = new GameObject(meshName, typeof(MeshFilter), typeof(MeshRenderer));
                    childObject.transform.SetParent(cardsRoot, false);
                    child = childObject.transform;
                }
                child.position = meshOrigin;
                child.GetComponent<MeshFilter>().sharedMesh = persistedMesh;
                MeshRenderer meshRenderer = child.GetComponent<MeshRenderer>();
                meshRenderer.sharedMaterial = atlas.material;
                meshRenderer.shadowCastingMode = ShadowCastingMode.On;
                meshRenderer.receiveShadows = true;
            }
        }

        foreach (KeyValuePair<string, Mesh> existing in existingMeshes)
        {
            if (!usedNames.Contains(existing.Key) && existing.Value.vertexCount > 0)
            {
                existing.Value.Clear();
                anythingChanged = true;
            }
        }

        if (cardsRoot != null)
        {
            List<GameObject> obsoleteChildren = new List<GameObject>();
            foreach (Transform child in cardsRoot)
            {
                if (!usedNames.Contains(child.name))
                {
                    obsoleteChildren.Add(child.gameObject);
                }
            }
            foreach (GameObject obsoleteChild in obsoleteChildren)
            {
                Object.DestroyImmediate(obsoleteChild);
                anythingChanged = true;
            }

            if (cardsRoot.childCount == 0)
            {
                Object.DestroyImmediate(cardsRoot.gameObject);
            }
        }

        if (anythingChanged)
        {
            EditorUtility.SetDirty(tileData);
        }
    }

    private static float TintFromPosition(Vector3 position)
    {
        uint hash = unchecked((uint)(Mathf.RoundToInt(position.x * 100f) * 73856093) ^ (uint)(Mathf.RoundToInt(position.z * 100f) * 19349663));
        hash ^= hash >> 13;
        hash = unchecked(hash * 1274126177u);
        hash ^= hash >> 16;
        return (hash & 0xFFFFu) / 65535f;
    }

    // Same construction as TerrainScatterGenerator's private helper so area props match hand-scattered ones.
    private static GameObject InstantiateScatterInstance(Transform scatterParent, GameObject prefab, TerrainScatterPlacement placement, TerrainScatterRuleData ruleData)
    {
        GameObject instance = PrefabUtility.InstantiatePrefab(prefab, scatterParent.gameObject.scene) as GameObject;
        if (instance == null)
        {
            return null;
        }
        Vector3 prefabScale = prefab.transform.localScale;
        instance.transform.SetParent(scatterParent, true);
        Quaternion yaw = Quaternion.Euler(0f, placement.yawDegrees, 0f);
        Quaternion rotation = ruleData.alignToNormal ? Quaternion.FromToRotation(Vector3.up, placement.normal) * yaw : yaw;
        instance.transform.SetPositionAndRotation(placement.position, rotation);
        instance.transform.localScale = prefabScale * placement.scale;
        instance.name = prefab.name;

        TerrainScatterMarker marker = instance.AddComponent<TerrainScatterMarker>();
        marker.locked = false;
        marker.ruleIndex = placement.ruleIndex;
        marker.footprintRadiusMetres = ruleData.minSpacingMetres * 0.5f;
        return instance;
    }

    private static Transform GetOrCreateScatterParent(TerrainTile tile)
    {
        Transform existing = tile.transform.Find(ScatterChildName);
        if (existing != null)
        {
            return existing;
        }
        GameObject created = new GameObject(ScatterChildName);
        created.transform.SetParent(tile.transform, false);
        return created.transform;
    }

    // Renderers stay off the navigation layer so the outline mask (layers 7 to 10) skips them; the nav baker only needs colliders.
    private static void SetLayerOnColliderObjects(GameObject root, int layer)
    {
        if (root.GetComponent<Collider>() != null)
        {
            root.layer = layer;
        }
        for (int childIndex = 0; childIndex < root.transform.childCount; childIndex++)
        {
            SetLayerOnColliderObjects(root.transform.GetChild(childIndex).gameObject, layer);
        }
    }

    // One-off repair for instances placed before SetLayerOnColliderObjects replaced SetLayerRecursively.
    public static int MoveTreeRenderersOffNavigationLayer(UnityEngine.SceneManagement.Scene scene)
    {
        int navigationLayer = LayerMask.NameToLayer(NavigationWallLayerName);
        int movedCount = 0;
        TerrainScatterMarker[] markers = Object.FindObjectsByType<TerrainScatterMarker>(FindObjectsInactive.Include);
        for (int markerIndex = 0; markerIndex < markers.Length; markerIndex++)
        {
            if (markers[markerIndex].gameObject.scene != scene)
            {
                continue;
            }
            Transform[] descendants = markers[markerIndex].GetComponentsInChildren<Transform>(true);
            for (int descendantIndex = 0; descendantIndex < descendants.Length; descendantIndex++)
            {
                GameObject descendant = descendants[descendantIndex].gameObject;
                if (descendant.layer == navigationLayer
                    && descendant.GetComponent<Renderer>() != null
                    && descendant.GetComponent<Collider>() == null)
                {
                    descendant.layer = 0;
                    movedCount++;
                }
            }
        }
        return movedCount;
    }
}
#endif
