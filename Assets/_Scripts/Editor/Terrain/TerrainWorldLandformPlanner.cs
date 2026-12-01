#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEngine;

public enum TerrainRecipePlateauKind
{
    Mesa,
    Tier,
    LowPlateau,
    Shelf,
}

public sealed class TerrainRecipePlateau
{
    public TerrainRecipePlateauKind kind;
    public List<Vector2> outlineWorld = new List<Vector2>();
    public Vector2 centreWorld;
    public float boundingRadiusMetres;
    // Above the parent's top for a Tier, above the ground otherwise.
    public float heightMetres;
    public int parentIndex = -1;
    public bool hasRamp;
    public int rampControlEdgeIndex;
    public float rampRunMetres;
    public bool rampRunsClockwise;
    public bool paintsTop;
    public TerrainSplatLayer topLayer;
}

public sealed class TerrainRecipePond
{
    public List<Vector2> outlineWorld = new List<Vector2>();
    public Vector2 centreWorld;
    public float boundingRadiusMetres;
    public float hollowDepthMetres;
    public float waterLevelMetres;
}

// Where plateaus, their ramps and ponds go, clear of the camp, roads, river and each other. Each pond adds a flat area to the profile.
// Nothing here touches the scene; TerrainRandomWorldBuilder turns the result into editable objects.
public static class TerrainWorldLandformPlanner
{
    // A ramp reads as a way up, not a wedge, at about 1 in 2.5 (owner, World Look round 42).
    public const float RampRunPerMetreOfRise = 2.5f;
    public const float RampWidthMetres = 6f;
    // Owner, 2026-11-30: every generated way up is a footpath along the wall; the wide outward ramp is added by hand.
    public const float AlongWallRampWidthMetres = 3f;
    public const float PondHollowDepthMetres = 0.8f;
    public const float PondWaterBelowRimMetres = 0.3f;

    private const float PlateausPerTile = 0.55f;
    private const float PondsPerTile = 0.2f;
    private const int AttemptsPerLandform = 80;
    private const float CampKeepClearMetres = 70f;
    private const float RoadKeepClearMetres = 9f;
    private const float RiverKeepClearMetres = 14f;
    private const float LocationKeepClearMetres = 18f;
    private const float LandformSpacingMetres = 8f;
    private const float WorldEdgeMarginMetres = 12f;
    private const float MaximumSiteSlopeDegrees = 9f;
    private const float PondLevelGroundBeyondRimMetres = 5f;
    private const float PondLevelBlendMetres = 14f;
    private const float MinimumHeightForRampMetres = 1.5f;
    private const float TierChance = 0.45f;
    private const float TierMinimumParentRadiusMetres = 15f;
    private const float RampFootprintSampleSpacingMetres = 4f;

    private struct OccupiedDisc
    {
        public Vector2 centre;
        public float radiusMetres;
    }

    public static void Plan(TerrainGenerationProfile profile, TerrainWorldRecipe recipe)
    {
        recipe.plateaus.Clear();
        recipe.ponds.Clear();
        // Its own stream, so adding landforms never changes the mountains, roads or river a seed already gives.
        Unity.Mathematics.Random random = new Unity.Mathematics.Random(((uint)recipe.seed * 2654435761u + 40503u) | 1u);
        List<OccupiedDisc> occupied = new List<OccupiedDisc>();
        int tileCount = recipe.tilesPerSide * recipe.tilesPerSide;

        int plateauCount = Mathf.Max(2, Mathf.RoundToInt(tileCount * PlateausPerTile));
        int plateauAttemptsLeft = plateauCount * AttemptsPerLandform;
        int placedGroundPlateaus = 0;
        while (placedGroundPlateaus < plateauCount && plateauAttemptsLeft > 0)
        {
            plateauAttemptsLeft--;
            if (TryPlacePlateau(ref random, profile, recipe, occupied, placedGroundPlateaus)) placedGroundPlateaus++;
        }

        int pondCount = Mathf.Max(1, Mathf.RoundToInt(tileCount * PondsPerTile));
        int pondAttemptsLeft = pondCount * AttemptsPerLandform;
        while (recipe.ponds.Count < pondCount && pondAttemptsLeft > 0)
        {
            pondAttemptsLeft--;
            TryPlacePond(ref random, profile, recipe, occupied);
        }
    }

    private static bool TryPlacePlateau(ref Unity.Mathematics.Random random, TerrainGenerationProfile profile, TerrainWorldRecipe recipe,
        List<OccupiedDisc> occupied, int placedSoFar)
    {
        // The first two are always a mesa and a low plateau, so even a 3 x 3 world shows a tall cliff with a ramp.
        float kindRoll = placedSoFar == 0 ? 0f : placedSoFar == 1 ? 0.5f : random.NextFloat();
        TerrainRecipePlateau plateau = new TerrainRecipePlateau();
        float radiusAlong;
        float radiusAcross;
        float outlineJitterFraction;
        if (kindRoll < 0.4f)
        {
            plateau.kind = TerrainRecipePlateauKind.Mesa;
            radiusAlong = random.NextFloat(14f, 22f);
            radiusAcross = radiusAlong * random.NextFloat(0.7f, 1f);
            plateau.heightMetres = random.NextFloat(5f, 9f);
            outlineJitterFraction = 0.18f;
        }
        else if (kindRoll < 0.75f)
        {
            plateau.kind = TerrainRecipePlateauKind.LowPlateau;
            radiusAlong = random.NextFloat(8f, 13f);
            radiusAcross = radiusAlong * random.NextFloat(0.7f, 1f);
            plateau.heightMetres = random.NextFloat(1.6f, 3f);
            outlineJitterFraction = 0.2f;
        }
        else
        {
            plateau.kind = TerrainRecipePlateauKind.Shelf;
            radiusAlong = random.NextFloat(12f, 18f);
            radiusAcross = random.NextFloat(3.5f, 5.5f);
            plateau.heightMetres = random.NextFloat(1f, 1.4f);
            outlineJitterFraction = 0.15f;
        }

        float yawRadians = random.NextFloat(0f, Mathf.PI * 2f);
        float boundingRadius = Mathf.Max(radiusAlong, radiusAcross) * (1f + outlineJitterFraction);
        float limit = recipe.worldHalfExtentMetres - WorldEdgeMarginMetres - boundingRadius;
        if (limit <= 0f) return false;
        Vector2 centre = new Vector2(random.NextFloat(-limit, limit), random.NextFloat(-limit, limit));
        int controlPointCount = Mathf.Clamp(Mathf.RoundToInt((radiusAlong + radiusAcross) * Mathf.PI / 9f), 8, 12);
        // Drawn before the site test so a rejected site consumes the same random numbers as an accepted one.
        List<Vector2> outline = BuildLobedOutline(ref random, centre, radiusAlong, radiusAcross, yawRadians, controlPointCount, outlineJitterFraction);
        float tierRoll = random.NextFloat();
        float tierHeight = random.NextFloat(2.5f, 4f);
        Vector2 tierOffset = new Vector2(random.NextFloat(-1f, 1f), random.NextFloat(-1f, 1f)) * (radiusAcross * 0.12f);
        List<Vector2> tierOutline = BuildLobedOutline(ref random, centre + tierOffset, radiusAlong * 0.45f, radiusAcross * 0.45f, yawRadians, 8, 0.15f);

        if (!IsSiteFree(profile, recipe, occupied, centre, boundingRadius, 0f)) return false;

        plateau.centreWorld = centre;
        plateau.boundingRadiusMetres = boundingRadius;
        plateau.outlineWorld = outline;
        // Mesa tops are the darker Forest ground (the palette's Stone is paving); lower shapes keep whatever ground they were lifted out of.
        plateau.paintsTop = plateau.kind == TerrainRecipePlateauKind.Mesa;
        plateau.topLayer = TerrainSplatLayer.Forest;
        occupied.Add(new OccupiedDisc { centre = centre, radiusMetres = boundingRadius });
        if (plateau.heightMetres >= MinimumHeightForRampMetres)
            ChooseRamp(profile, recipe, occupied, plateau);
        int plateauIndex = recipe.plateaus.Count;
        recipe.plateaus.Add(plateau);

        bool wantsTier = plateau.kind == TerrainRecipePlateauKind.Mesa && radiusAlong >= TierMinimumParentRadiusMetres && tierRoll < TierChance;
        if (wantsTier)
        {
            TerrainRecipePlateau tier = new TerrainRecipePlateau
            {
                kind = TerrainRecipePlateauKind.Tier,
                outlineWorld = tierOutline,
                centreWorld = centre + tierOffset,
                boundingRadiusMetres = radiusAlong * 0.45f * 1.15f,
                heightMetres = tierHeight,
                parentIndex = plateauIndex,
                paintsTop = true,
                topLayer = TerrainSplatLayer.Forest,
            };
            recipe.plateaus.Add(tier);
        }
        return true;
    }

    private static void TryPlacePond(ref Unity.Mathematics.Random random, TerrainGenerationProfile profile, TerrainWorldRecipe recipe, List<OccupiedDisc> occupied)
    {
        float radius = random.NextFloat(7f, 11f);
        float boundingRadius = radius * 1.1f;
        float limit = recipe.worldHalfExtentMetres - WorldEdgeMarginMetres - boundingRadius;
        if (limit <= 0f) return;
        Vector2 centre = new Vector2(random.NextFloat(-limit, limit), random.NextFloat(-limit, limit));
        List<Vector2> outline = BuildLobedOutline(ref random, centre, radius, radius * random.NextFloat(0.75f, 1f), random.NextFloat(0f, Mathf.PI * 2f), 8, 0.1f);

        // A pond levels the ground round itself; keep that level ground clear of the river's valley, which would tip it toward the river.
        if (!IsSiteFree(profile, recipe, occupied, centre, boundingRadius, PondLevelGroundBeyondRimMetres + TerrainWorldRecipeBuilder.RiverValleyHalfWidthMetres)) return;

        // The water is one flat sheet, so the ground it sits in is levelled, out past the rim, and blended back into the hills.
        float levelHeight = TerrainProceduralGenerator.AnalyticHeightAt(profile, centre.x, centre.y);
        profile.flatAreas.Add(new TerrainFlatArea
        {
            centreWorld = centre,
            flatRadiusMetres = boundingRadius + PondLevelGroundBeyondRimMetres,
            blendEndRadiusMetres = boundingRadius + PondLevelGroundBeyondRimMetres + PondLevelBlendMetres,
            heightMetres = levelHeight,
        });

        recipe.ponds.Add(new TerrainRecipePond
        {
            outlineWorld = outline,
            centreWorld = centre,
            boundingRadiusMetres = boundingRadius,
            hollowDepthMetres = PondHollowDepthMetres,
            waterLevelMetres = levelHeight - PondWaterBelowRimMetres,
        });
        occupied.Add(new OccupiedDisc { centre = centre, radiusMetres = boundingRadius });
    }

    // Long lobes, never a ruled line: control points on a jittered ellipse, smoothed into a curve by the plateau's own outline pass.
    public static List<Vector2> BuildLobedOutline(ref Unity.Mathematics.Random random, Vector2 centre, float radiusAlong, float radiusAcross,
        float yawRadians, int controlPointCount, float jitterFraction)
    {
        float yawCosine = Mathf.Cos(yawRadians);
        float yawSine = Mathf.Sin(yawRadians);
        List<Vector2> points = new List<Vector2>(controlPointCount);
        for (int pointIndex = 0; pointIndex < controlPointCount; pointIndex++)
        {
            float angleRadians = pointIndex / (float)controlPointCount * Mathf.PI * 2f;
            float radiusScale = 1f + random.NextFloat(-1f, 1f) * jitterFraction;
            float alongOffset = Mathf.Cos(angleRadians) * radiusAlong * radiusScale;
            float acrossOffset = Mathf.Sin(angleRadians) * radiusAcross * radiusScale;
            points.Add(new Vector2(
                centre.x + alongOffset * yawCosine - acrossOffset * yawSine,
                centre.y + alongOffset * yawSine + acrossOffset * yawCosine));
        }
        return points;
    }

    private static bool IsSiteFree(TerrainGenerationProfile profile, TerrainWorldRecipe recipe, List<OccupiedDisc> occupied, Vector2 centre, float radius, float extraRiverClearanceMetres)
    {
        if (centre.magnitude < CampKeepClearMetres + radius) return false;
        if (IsWithinOfAnyPolyline(recipe.roads, centre, radius + RoadKeepClearMetres)) return false;
        if (IsWithinOfPolyline(recipe.river, centre, radius + RiverKeepClearMetres + extraRiverClearanceMetres)) return false;
        for (int locationIndex = 0; locationIndex < recipe.locations.Count; locationIndex++)
            if (Vector2.Distance(recipe.locations[locationIndex], centre) < radius + LocationKeepClearMetres) return false;
        if (OverlapsOccupied(occupied, centre, radius, -1)) return false;

        // Slope alone keeps landforms off the mountains: a mountain's radius reaches far past its steep part, and in a small world covers most of the map.
        const int RimSampleCount = 6;
        if (SlopeDegreesAt(profile, centre) > MaximumSiteSlopeDegrees) return false;
        for (int sampleIndex = 0; sampleIndex < RimSampleCount; sampleIndex++)
        {
            float angleRadians = sampleIndex / (float)RimSampleCount * Mathf.PI * 2f;
            Vector2 rimPoint = centre + new Vector2(Mathf.Cos(angleRadians), Mathf.Sin(angleRadians)) * radius;
            if (SlopeDegreesAt(profile, rimPoint) > MaximumSiteSlopeDegrees) return false;
        }
        return true;
    }

    // The footpath starts on the control edge whose middle is nearest a road (or the camp) and climbs round the wall in whichever
    // direction keeps its whole length on free, gentle ground.
    private static void ChooseRamp(TerrainGenerationProfile profile, TerrainWorldRecipe recipe, List<OccupiedDisc> occupied, TerrainRecipePlateau plateau)
    {
        float runMetres = plateau.heightMetres * RampRunPerMetreOfRise;
        float pathLengthMetres = runMetres + TerrainSurfaceField.AlongWallLandingMetres;
        Vector2 wayInTarget = NearestPointOnAnyPolyline(recipe.roads, plateau.centreWorld, Vector2.zero);
        int ownDiscIndex = occupied.Count - 1;
        int bestEdgeIndex = -1;
        bool bestRunsClockwise = false;
        float bestFootDistance = float.MaxValue;
        List<Vector2> bestCentreLine = null;

        for (int edgeIndex = 0; edgeIndex < plateau.outlineWorld.Count; edgeIndex++)
        {
            for (int directionIndex = 0; directionIndex < 2; directionIndex++)
            {
                bool runsClockwise = directionIndex == 1;
                List<Vector2> centreLine = AlongWallPathCentreLine(plateau.outlineWorld, edgeIndex, runsClockwise, pathLengthMetres, AlongWallRampWidthMetres);
                if (!IsAlongWallPathFree(profile, recipe, occupied, ownDiscIndex, centreLine)) continue;

                float footDistance = Vector2.Distance(centreLine[0], wayInTarget);
                if (footDistance >= bestFootDistance) continue;
                bestFootDistance = footDistance;
                bestEdgeIndex = edgeIndex;
                bestRunsClockwise = runsClockwise;
                bestCentreLine = centreLine;
            }
        }

        if (bestEdgeIndex < 0) return;
        plateau.hasRamp = true;
        plateau.rampControlEdgeIndex = bestEdgeIndex;
        plateau.rampRunsClockwise = bestRunsClockwise;
        plateau.rampRunMetres = runMetres;
        foreach (Vector2 pathPoint in bestCentreLine)
            occupied.Add(new OccupiedDisc { centre = pathPoint, radiusMetres = AlongWallRampWidthMetres * 0.5f });
    }

    // Points down the middle of an along-wall path every RampFootprintSampleSpacingMetres: from the middle of control edge edgeIndex,
    // round the outline for lengthMetres, half the path's width away from the wall. The first point is the foot.
    public static List<Vector2> AlongWallPathCentreLine(List<Vector2> outline, int edgeIndex, bool runsClockwise, float lengthMetres, float widthMetres)
    {
        List<Vector2> centreLine = new List<Vector2>();
        int pointCount = outline.Count;
        bool counterClockwise = SignedArea(outline) >= 0f;
        int indexStep = runsClockwise == counterClockwise ? -1 : 1;
        Vector2 position = (outline[edgeIndex] + outline[(edgeIndex + 1) % pointCount]) * 0.5f;
        int targetIndex = indexStep > 0 ? (edgeIndex + 1) % pointCount : edgeIndex;
        float untilNextSample = 0f;
        float remaining = lengthMetres;
        for (int guard = 0; guard < pointCount * 2 && remaining > 0f; guard++)
        {
            Vector2 toTarget = outline[targetIndex] - position;
            float segmentLength = toTarget.magnitude;
            if (segmentLength > 1e-4f)
            {
                Vector2 travel = toTarget / segmentLength;
                // Right of increasing-index travel is outside a counter-clockwise outline.
                Vector2 awayFromWall = new Vector2(travel.y, -travel.x) * (indexStep * (counterClockwise ? 1f : -1f));
                float walked = 0f;
                while (untilNextSample <= segmentLength - walked && remaining >= untilNextSample)
                {
                    walked += untilNextSample;
                    remaining -= untilNextSample;
                    centreLine.Add(position + travel * walked + awayFromWall * (widthMetres * 0.5f));
                    untilNextSample = RampFootprintSampleSpacingMetres;
                }
                float leftOnSegment = segmentLength - walked;
                untilNextSample -= leftOnSegment;
                remaining -= leftOnSegment;
            }
            position = outline[targetIndex];
            targetIndex = ((targetIndex + indexStep) % pointCount + pointCount) % pointCount;
        }
        return centreLine;
    }

    private static bool IsAlongWallPathFree(TerrainGenerationProfile profile, TerrainWorldRecipe recipe, List<OccupiedDisc> occupied, int ownDiscIndex, List<Vector2> centreLine)
    {
        if (centreLine.Count < 2) return false;
        float halfWidth = AlongWallRampWidthMetres * 0.5f;
        float edgeLimit = recipe.worldHalfExtentMetres - WorldEdgeMarginMetres;
        foreach (Vector2 samplePoint in centreLine)
        {
            if (Mathf.Abs(samplePoint.x) > edgeLimit || Mathf.Abs(samplePoint.y) > edgeLimit) return false;
            if (IsWithinOfPolyline(recipe.river, samplePoint, halfWidth + RiverKeepClearMetres)) return false;
            if (OverlapsOccupied(occupied, samplePoint, halfWidth, ownDiscIndex)) return false;
            if (SlopeDegreesAt(profile, samplePoint) > MaximumSiteSlopeDegrees) return false;
        }
        return true;
    }

    private static bool OverlapsOccupied(List<OccupiedDisc> occupied, Vector2 centre, float radius, int ignoredDiscIndex)
    {
        for (int discIndex = 0; discIndex < occupied.Count; discIndex++)
        {
            if (discIndex == ignoredDiscIndex) continue;
            if (Vector2.Distance(occupied[discIndex].centre, centre) < occupied[discIndex].radiusMetres + radius + LandformSpacingMetres) return true;
        }
        return false;
    }

    private static bool IsWithinOfAnyPolyline(List<List<Vector3>> polylines, Vector2 point, float distanceMetres)
    {
        for (int polylineIndex = 0; polylineIndex < polylines.Count; polylineIndex++)
            if (IsWithinOfPolyline(polylines[polylineIndex], point, distanceMetres)) return true;
        return false;
    }

    public static bool IsWithinOfPolyline(List<Vector3> polyline, Vector2 point, float distanceMetres)
    {
        if (polyline == null) return false;
        if (polyline.Count == 1) return Vector2.Distance(point, new Vector2(polyline[0].x, polyline[0].z)) < distanceMetres;
        for (int pointIndex = 0; pointIndex + 1 < polyline.Count; pointIndex++)
        {
            Vector2 segmentStart = new Vector2(polyline[pointIndex].x, polyline[pointIndex].z);
            Vector2 segmentEnd = new Vector2(polyline[pointIndex + 1].x, polyline[pointIndex + 1].z);
            if (TerrainWorldRecipeBuilder.DistanceToSegment(point, segmentStart, segmentEnd) < distanceMetres) return true;
        }
        return false;
    }

    private static Vector2 NearestPointOnAnyPolyline(List<List<Vector3>> polylines, Vector2 point, Vector2 fallback)
    {
        Vector2 nearest = fallback;
        float nearestDistance = Vector2.Distance(point, fallback);
        for (int polylineIndex = 0; polylineIndex < polylines.Count; polylineIndex++)
        {
            List<Vector3> polyline = polylines[polylineIndex];
            for (int pointIndex = 0; pointIndex + 1 < polyline.Count; pointIndex++)
            {
                Vector2 segmentStart = new Vector2(polyline[pointIndex].x, polyline[pointIndex].z);
                Vector2 segmentEnd = new Vector2(polyline[pointIndex + 1].x, polyline[pointIndex + 1].z);
                Vector2 segment = segmentEnd - segmentStart;
                float lengthSquared = segment.sqrMagnitude;
                float along = lengthSquared < 0.0001f ? 0f : Mathf.Clamp01(Vector2.Dot(point - segmentStart, segment) / lengthSquared);
                Vector2 candidate = segmentStart + segment * along;
                float distance = Vector2.Distance(point, candidate);
                if (distance < nearestDistance)
                {
                    nearestDistance = distance;
                    nearest = candidate;
                }
            }
        }
        return nearest;
    }

    private static float SlopeDegreesAt(TerrainGenerationProfile profile, Vector2 point)
    {
        const float Delta = 3f;
        float gradientX = (TerrainProceduralGenerator.AnalyticHeightAt(profile, point.x + Delta, point.y) - TerrainProceduralGenerator.AnalyticHeightAt(profile, point.x - Delta, point.y)) / (2f * Delta);
        float gradientZ = (TerrainProceduralGenerator.AnalyticHeightAt(profile, point.x, point.y + Delta) - TerrainProceduralGenerator.AnalyticHeightAt(profile, point.x, point.y - Delta)) / (2f * Delta);
        return Mathf.Atan(Mathf.Sqrt(gradientX * gradientX + gradientZ * gradientZ)) * Mathf.Rad2Deg;
    }

    private static float SignedArea(List<Vector2> polygon)
    {
        float area = 0f;
        for (int pointIndex = 0; pointIndex < polygon.Count; pointIndex++)
        {
            Vector2 current = polygon[pointIndex];
            Vector2 next = polygon[(pointIndex + 1) % polygon.Count];
            area += current.x * next.y - next.x * current.y;
        }
        return area * 0.5f;
    }
}
#endif
