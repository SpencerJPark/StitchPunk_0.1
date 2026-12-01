#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Splines;

// Where a road met the river. The road stops at both banks; a bridge is placed here by hand.
public struct TerrainRecipeRiverCrossing
{
    public Vector2 pointWorld;
    public Vector2 roadDirection;
}

public sealed class TerrainWorldRecipe
{
    public int seed;
    public int tilesPerSide;
    public float worldHalfExtentMetres;
    public List<TerrainMountainFeature> mountains = new List<TerrainMountainFeature>();
    public TerrainFlatArea campFlatArea;
    public List<Vector2> locations = new List<Vector2>();
    public List<List<Vector3>> roads = new List<List<Vector3>>();
    public List<Vector3> river = new List<Vector3>();
    // The river as the scene draws it (the spline through its points), one point per metre.
    public List<Vector2> riverCentreLineWorld = new List<Vector2>();
    public List<TerrainRecipeRiverCrossing> riverCrossings = new List<TerrainRecipeRiverCrossing>();
    public List<TerrainRecipePlateau> plateaus = new List<TerrainRecipePlateau>();
    public List<TerrainRecipePond> ponds = new List<TerrainRecipePond>();
}

public static class TerrainWorldRecipeBuilder
{
    private const float TileSizeMetres = 100f;
    private const float CampFlatRadiusMetres = 45f;
    private const float CampBlendEndRadiusMetres = 110f;
    private const float LandLiftMetres = 15f;
    private const float MountainMinimumDistanceFromOriginMetres = 200f;
    private const float LocationMinimumSpacingMetres = 150f;
    private const float LocationEdgeMarginMetres = 60f;
    private const float LocationMaximumSlopeDegrees = 12f;
    private const float RoadGridCellMetres = 20f;
    private const float RoadKnotSpacingMetres = 40f;
    private const float RoadImpassableSlopeDegrees = 35f;
    private const float RiverStepMetres = 10f;
    private const int RiverMaximumSteps = 600;
    private const int RiverKeepEveryNthPoint = 4;
    private const float RiverMinimumLengthMetres = 150f;
    private const float RiverMinimumDistanceFromOriginMetres = 80f;
    private const int RiverSourceAttempts = 24;
    private const float RiverExitPullShare = 0.35f;
    private const float RiverMaximumTurnRadiansPerStep = 0.3f;
    private const float RiverMaximumWanderRatio = 1.8f;
    private const float RiverFullDownhillPullGradient = 0.05f;
    private const float RiverDownhillPullShare = 0.6f;
    private const float RiverMeanderTurnRadiansPerStep = 0.12f;
    private const float RiverMeanderStepFrequency = 0.35f;
    private const float RiverKeepOffCampMetres = 140f;
    private const float RiverCampPushBandMetres = 50f;
    public const float RiverValleyFloorHalfWidthMetres = 9f;
    public const float RiverValleyHalfWidthMetres = 34f;
    public const float RiverSourceWidthMetres = 6f;
    public const float RiverMouthWidthMetres = 10f;
    // Negative: the water ribbon runs under both banks (TerrainRiverBankChannel.bankMarginMetres).
    public const float RiverBankMarginMetres = -0.8f;
    public const float RoadEndClearanceMetres = 3f;
    private const float CurveSampleSpacingMetres = 1f;
    private const float RoadPieceMinimumLengthMetres = 12f;
    private const float RoadCrossingMaximumMissMetres = 1f;

    public static TerrainWorldRecipe Build(int seed, int tilesPerSide, TerrainGenerationProfile profile)
    {
        Unity.Mathematics.Random random = new Unity.Mathematics.Random(((uint)seed * 747796405u + 2891336453u) | 1u);
        float halfExtent = tilesPerSide * TileSizeMetres * 0.5f;

        TerrainWorldRecipe recipe = new TerrainWorldRecipe();
        recipe.seed = seed;
        recipe.tilesPerSide = tilesPerSide;
        recipe.worldHalfExtentMetres = halfExtent;
        recipe.campFlatArea = new TerrainFlatArea
        {
            centreWorld = Vector2.zero,
            flatRadiusMetres = CampFlatRadiusMetres,
            blendEndRadiusMetres = CampBlendEndRadiusMetres,
            heightMetres = 0f,
        };

        int mountainCount = 1 + tilesPerSide / 4;
        for (int mountainIndex = 0; mountainIndex < mountainCount; mountainIndex++)
        {
            recipe.mountains.Add(PlaceMountain(ref random, halfExtent));
        }

        profile.seed = seed;
        profile.landLiftMetres = LandLiftMetres;
        profile.mountains = new List<TerrainMountainFeature>(recipe.mountains);
        profile.flatAreas = new List<TerrainFlatArea> { recipe.campFlatArea };
        // A reused profile must not route this world's roads through the last world's valley.
        profile.riverValleys = new List<TerrainRiverValley>();

        int locationCount = 3 + tilesPerSide / 4;
        PlaceLocations(ref random, profile, recipe, halfExtent, locationCount);
        BuildRoads(profile, recipe, halfExtent);
        recipe.river = BuildRiver(ref random, profile, recipe, halfExtent);
        AddRiverValleyToProfile(profile, recipe.river);
        StopRoadsAtTheRiverBanks(recipe);
        TerrainWorldLandformPlanner.Plan(profile, recipe);
        return recipe;
    }

    private static TerrainMountainFeature PlaceMountain(ref Unity.Mathematics.Random random, float halfExtent)
    {
        float radius = random.NextFloat(110f, 180f);
        float height = random.NextFloat(90f, 200f);
        bool isRidge = random.NextBool();
        float inset = Mathf.Min(radius, halfExtent * 0.5f);
        float limit = halfExtent - inset;

        for (int attemptIndex = 0; attemptIndex < 60; attemptIndex++)
        {
            Vector2 centre = new Vector2(random.NextFloat(-limit, limit), random.NextFloat(-limit, limit));
            Vector2 start = centre;
            Vector2 end = centre;
            if (isRidge)
            {
                float angle = random.NextFloat(0f, Mathf.PI * 2f);
                Vector2 halfRidge = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * (random.NextFloat(150f, 300f) * 0.5f);
                start = ClampToSquare(centre - halfRidge, limit);
                end = ClampToSquare(centre + halfRidge, limit);
            }
            if (DistanceToSegment(Vector2.zero, start, end) >= MountainMinimumDistanceFromOriginMetres)
            {
                return new TerrainMountainFeature { startWorld = start, endWorld = end, radiusMetres = radius, heightMetres = height };
            }
        }

        Vector2 corner = new Vector2(limit, limit);
        return new TerrainMountainFeature { startWorld = corner, endWorld = corner, radiusMetres = radius, heightMetres = height };
    }

    private static void PlaceLocations(ref Unity.Mathematics.Random random, TerrainGenerationProfile profile, TerrainWorldRecipe recipe, float halfExtent, int locationCount)
    {
        float limit = halfExtent - LocationEdgeMarginMetres;
        int triesLeft = locationCount * 60;
        while (recipe.locations.Count < locationCount && triesLeft > 0)
        {
            triesLeft--;
            Vector2 candidate = new Vector2(random.NextFloat(-limit, limit), random.NextFloat(-limit, limit));
            if (candidate.magnitude < LocationMinimumSpacingMetres) continue;
            if (IsNearAnyLocation(recipe.locations, candidate)) continue;
            if (IsInsideAnyMountain(recipe.mountains, candidate)) continue;
            if (SlopeDegreesAt(profile, candidate.x, candidate.y) >= LocationMaximumSlopeDegrees) continue;
            recipe.locations.Add(candidate);
        }
    }

    private static void BuildRoads(TerrainGenerationProfile profile, TerrainWorldRecipe recipe, float halfExtent)
    {
        List<Vector2> nodes = new List<Vector2> { Vector2.zero };
        nodes.AddRange(recipe.locations);

        bool[] inTree = new bool[nodes.Count];
        float[] bestDistance = new float[nodes.Count];
        int[] bestParent = new int[nodes.Count];
        for (int nodeIndex = 0; nodeIndex < nodes.Count; nodeIndex++)
        {
            bestDistance[nodeIndex] = Vector2.Distance(nodes[0], nodes[nodeIndex]);
            bestParent[nodeIndex] = 0;
        }
        inTree[0] = true;

        for (int addedCount = 1; addedCount < nodes.Count; addedCount++)
        {
            int nextNode = -1;
            for (int nodeIndex = 1; nodeIndex < nodes.Count; nodeIndex++)
            {
                if (inTree[nodeIndex]) continue;
                if (nextNode < 0 || bestDistance[nodeIndex] < bestDistance[nextNode]) nextNode = nodeIndex;
            }
            inTree[nextNode] = true;
            recipe.roads.Add(RouteRoad(profile, nodes[bestParent[nextNode]], nodes[nextNode], halfExtent));
            for (int nodeIndex = 1; nodeIndex < nodes.Count; nodeIndex++)
            {
                if (inTree[nodeIndex]) continue;
                float distance = Vector2.Distance(nodes[nextNode], nodes[nodeIndex]);
                if (distance < bestDistance[nodeIndex])
                {
                    bestDistance[nodeIndex] = distance;
                    bestParent[nodeIndex] = nextNode;
                }
            }
        }
    }

    private static List<Vector3> BuildRiver(ref Unity.Mathematics.Random random, TerrainGenerationProfile profile, TerrainWorldRecipe recipe, float halfExtent)
    {
        if (recipe.mountains.Count == 0) return new List<Vector3>();

        TerrainMountainFeature highest = recipe.mountains[0];
        for (int mountainIndex = 1; mountainIndex < recipe.mountains.Count; mountainIndex++)
        {
            if (recipe.mountains[mountainIndex].heightMetres > highest.heightMetres) highest = recipe.mountains[mountainIndex];
        }

        for (int attemptIndex = 0; attemptIndex < RiverSourceAttempts; attemptIndex++)
        {
            Vector2 onCentreLine = Vector2.Lerp(highest.startWorld, highest.endWorld, random.NextFloat(0f, 1f));
            float angle = random.NextFloat(0f, Mathf.PI * 2f);
            Vector2 awayFromMountain = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
            Vector2 source = ClampToSquare(onCentreLine + awayFromMountain * (highest.radiusMetres * 0.6f), halfExtent);
            Vector2 exitPoint = WhereRayLeavesSquare(source, awayFromMountain, halfExtent);
            List<Vector3> river = TraceRiverToTheWorldEdge(profile, source, exitPoint, halfExtent, random.NextFloat(0f, Mathf.PI * 2f));
            if (IsAcceptableRiver(river, halfExtent)) return river;
        }
        return new List<Vector3>();
    }

    private static Vector2 WhereRayLeavesSquare(Vector2 origin, Vector2 direction, float halfExtent)
    {
        float distanceToLeave = float.MaxValue;
        if (Mathf.Abs(direction.x) > 1e-5f) distanceToLeave = Mathf.Min(distanceToLeave, ((direction.x > 0f ? halfExtent : -halfExtent) - origin.x) / direction.x);
        if (Mathf.Abs(direction.y) > 1e-5f) distanceToLeave = Mathf.Min(distanceToLeave, ((direction.y > 0f ? halfExtent : -halfExtent) - origin.y) / direction.y);
        if (distanceToLeave == float.MaxValue || distanceToLeave < 0f) distanceToLeave = 0f;
        return origin + direction * distanceToLeave;
    }

    // A river must reach the edge of the world without circling back on itself.
    private static bool IsAcceptableRiver(List<Vector3> river, float halfExtent)
    {
        if (river.Count < 2) return false;
        Vector3 mouth = river[river.Count - 1];
        if (Mathf.Max(Mathf.Abs(mouth.x), Mathf.Abs(mouth.z)) < halfExtent - RiverStepMetres * 1.5f) return false;
        for (int firstIndex = 0; firstIndex + 1 < river.Count; firstIndex++)
            for (int secondIndex = firstIndex + 2; secondIndex + 1 < river.Count; secondIndex++)
                if (SegmentsCross(river[firstIndex], river[firstIndex + 1], river[secondIndex], river[secondIndex + 1])) return false;
        float straightLength = Vector2.Distance(new Vector2(river[0].x, river[0].z), new Vector2(mouth.x, mouth.z));
        float wanderedLength = 0f;
        for (int pointIndex = 1; pointIndex < river.Count; pointIndex++)
            wanderedLength += Vector2.Distance(new Vector2(river[pointIndex - 1].x, river[pointIndex - 1].z), new Vector2(river[pointIndex].x, river[pointIndex].z));
        if (wanderedLength > straightLength * RiverMaximumWanderRatio) return false;
        return IsLongEnoughAndOffTheCamp(river);
    }

    private static bool SegmentsCross(Vector3 firstStart, Vector3 firstEnd, Vector3 secondStart, Vector3 secondEnd)
    {
        float firstDeltaX = firstEnd.x - firstStart.x;
        float firstDeltaZ = firstEnd.z - firstStart.z;
        float secondDeltaX = secondEnd.x - secondStart.x;
        float secondDeltaZ = secondEnd.z - secondStart.z;
        float denominator = firstDeltaX * secondDeltaZ - firstDeltaZ * secondDeltaX;
        if (Mathf.Abs(denominator) < 1e-6f) return false;
        float offsetX = secondStart.x - firstStart.x;
        float offsetZ = secondStart.z - firstStart.z;
        float alongFirst = (offsetX * secondDeltaZ - offsetZ * secondDeltaX) / denominator;
        float alongSecond = (offsetX * firstDeltaZ - offsetZ * firstDeltaX) / denominator;
        return alongFirst >= 0f && alongFirst <= 1f && alongSecond >= 0f && alongSecond <= 1f;
    }

    private static bool IsLongEnoughAndOffTheCamp(List<Vector3> river)
    {
        if (river.Count < 2) return false;
        float length = 0f;
        for (int pointIndex = 1; pointIndex < river.Count; pointIndex++)
        {
            Vector2 previous = new Vector2(river[pointIndex - 1].x, river[pointIndex - 1].z);
            Vector2 current = new Vector2(river[pointIndex].x, river[pointIndex].z);
            length += Vector2.Distance(previous, current);
            if (DistanceToSegment(Vector2.zero, previous, current) < RiverMinimumDistanceFromOriginMetres) return false;
        }
        return length >= RiverMinimumLengthMetres;
    }

    // Downhill while there is a slope to follow, then on across the plain in slow meanders toward exitPoint on the world's edge, steering round the camp.
    // Y is the bed: the ground along the way, never allowed to rise again. AddRiverValleyToProfile cuts the ground down to it.
    public static List<Vector3> TraceRiverToTheWorldEdge(TerrainGenerationProfile profile, Vector2 source, Vector2 exitPoint, float worldHalfExtentMetres, float meanderPhaseRadians)
    {
        List<Vector3> traced = new List<Vector3>();
        Vector2 position = source;
        Vector2 direction = Vector2.zero;
        float bedHeight = TerrainProceduralGenerator.AnalyticHeightAt(profile, position.x, position.y);
        traced.Add(new Vector3(position.x, bedHeight, position.y));

        for (int stepIndex = 0; stepIndex < RiverMaximumSteps; stepIndex++)
        {
            Vector2 gradient = HeightGradientAt(profile, position.x, position.y);
            float gradientMagnitude = gradient.magnitude;
            Vector2 downhill = gradientMagnitude > 1e-5f ? -gradient / gradientMagnitude : Vector2.zero;
            float downhillPull = Mathf.Clamp01(gradientMagnitude / RiverFullDownhillPullGradient) * RiverDownhillPullShare;

            Vector2 heading = direction;
            if (heading == Vector2.zero) heading = downhill != Vector2.zero ? downhill : (position.sqrMagnitude > 1f ? position.normalized : Vector2.right);
            float turnRadians = Mathf.Sin(stepIndex * RiverMeanderStepFrequency + meanderPhaseRadians) * RiverMeanderTurnRadiansPerStep;
            float turnCosine = Mathf.Cos(turnRadians);
            float turnSine = Mathf.Sin(turnRadians);
            Vector2 meandered = new Vector2(heading.x * turnCosine - heading.y * turnSine, heading.x * turnSine + heading.y * turnCosine);

            float campPush = Mathf.Clamp01((RiverKeepOffCampMetres - position.magnitude) / RiverCampPushBandMetres);
            Vector2 awayFromCamp = position.sqrMagnitude > 1f ? position.normalized : Vector2.right;
            Vector2 towardExit = exitPoint - position;
            towardExit = towardExit.sqrMagnitude > 1f ? towardExit.normalized : meandered;
            Vector2 blended = meandered * (1f - downhillPull) + downhill * downhillPull + towardExit * RiverExitPullShare + awayFromCamp * (campPush * 1.5f);
            if (blended.sqrMagnitude < 0.0001f) break;
            direction = TurnToward(heading, blended.normalized, RiverMaximumTurnRadiansPerStep);

            Vector2 next = position + direction * RiverStepMetres;
            bool leavesTheWorld = Mathf.Abs(next.x) > worldHalfExtentMetres || Mathf.Abs(next.y) > worldHalfExtentMetres;
            if (leavesTheWorld) next = ClampToSquare(next, worldHalfExtentMetres);

            position = next;
            bedHeight = Mathf.Min(bedHeight, TerrainProceduralGenerator.AnalyticHeightAt(profile, position.x, position.y));
            traced.Add(new Vector3(position.x, bedHeight, position.y));
            if (leavesTheWorld) break;
        }

        List<Vector3> kept = new List<Vector3>();
        for (int pointIndex = 0; pointIndex < traced.Count; pointIndex++)
        {
            if (pointIndex % RiverKeepEveryNthPoint == 0 || pointIndex == traced.Count - 1) kept.Add(traced[pointIndex]);
        }
        return kept;
    }

    // A river bends, it does not kink: each step may turn only so far from the last.
    private static Vector2 TurnToward(Vector2 heading, Vector2 wanted, float maximumTurnRadians)
    {
        float signedAngleRadians = Mathf.Atan2(heading.x * wanted.y - heading.y * wanted.x, Vector2.Dot(heading, wanted));
        float turnRadians = Mathf.Clamp(signedAngleRadians, -maximumTurnRadians, maximumTurnRadians);
        float turnCosine = Mathf.Cos(turnRadians);
        float turnSine = Mathf.Sin(turnRadians);
        return new Vector2(heading.x * turnCosine - heading.y * turnSine, heading.x * turnSine + heading.y * turnCosine);
    }

    // The curve a road or river takes in the scene: the same auto-smooth spline through the knots, sampled every spacingMetres.
    public static List<Vector2> SampleSplineThroughKnots(List<Vector3> knots, float spacingMetres)
    {
        List<Vector2> samples = new List<Vector2>();
        if (knots == null || knots.Count < 2) return samples;

        Spline spline = new Spline();
        TerrainTestWorldContent.FillSpline(spline, knots.Count, false, knotIndex => new Vector3(knots[knotIndex].x, 0f, knots[knotIndex].z));
        int stepCount = Mathf.Max(2, Mathf.CeilToInt(spline.GetLength() / spacingMetres));
        for (int stepIndex = 0; stepIndex <= stepCount; stepIndex++)
        {
            Unity.Mathematics.float3 position = spline.EvaluatePosition(stepIndex / (float)stepCount);
            samples.Add(new Vector2(position.x, position.z));
        }
        return samples;
    }

    // Metres from point to the nearest rock bank rim (negative inside the channel). The rim is where TerrainRiverBankOutline can put it at its widest.
    public static float DistanceToRiverBankRim(TerrainWorldRecipe recipe, Vector2 point)
    {
        List<Vector2> centreLine = recipe.riverCentreLineWorld;
        float nearest = float.MaxValue;
        for (int sampleIndex = 0; sampleIndex < centreLine.Count; sampleIndex++)
        {
            float fractionOfRiver = sampleIndex / (float)(centreLine.Count - 1);
            float rimFromCentre = Mathf.Lerp(RiverSourceWidthMetres, RiverMouthWidthMetres, fractionOfRiver) * 0.5f + RiverBankMarginMetres + TerrainRiverBankOutline.BankWobbleMetres;
            float distance = Vector2.Distance(centreLine[sampleIndex], point) - rimFromCentre;
            if (distance < nearest) nearest = distance;
        }
        return nearest;
    }

    // Owner rule: a road ends RoadEndClearanceMetres short of the rim on each bank; no bridge is made, only the crossing is recorded.
    private static void StopRoadsAtTheRiverBanks(TerrainWorldRecipe recipe)
    {
        recipe.riverCentreLineWorld = SampleSplineThroughKnots(recipe.river, CurveSampleSpacingMetres);
        if (recipe.riverCentreLineWorld.Count < 2) return;

        List<List<Vector3>> roadPieces = new List<List<Vector3>>();
        foreach (List<Vector3> road in recipe.roads)
        {
            List<Vector2> roadCurve = SampleSplineThroughKnots(road, CurveSampleSpacingMetres);
            if (roadCurve.Count < 2)
            {
                roadPieces.Add(road);
                continue;
            }

            float[] rimDistances = new float[roadCurve.Count];
            bool touchesTheRiver = false;
            for (int sampleIndex = 0; sampleIndex < roadCurve.Count; sampleIndex++)
            {
                rimDistances[sampleIndex] = DistanceToRiverBankRim(recipe, roadCurve[sampleIndex]);
                if (rimDistances[sampleIndex] < RoadEndClearanceMetres) touchesTheRiver = true;
            }
            if (!touchesTheRiver)
            {
                roadPieces.Add(road);
                continue;
            }

            int[] knotSampleIndices = new int[road.Count];
            for (int knotIndex = 0; knotIndex < road.Count; knotIndex++)
                knotSampleIndices[knotIndex] = NearestSampleIndex(roadCurve, new Vector2(road[knotIndex].x, road[knotIndex].z));

            int runStart = -1;
            for (int sampleIndex = 0; sampleIndex <= roadCurve.Count; sampleIndex++)
            {
                bool isClear = sampleIndex < roadCurve.Count && rimDistances[sampleIndex] >= RoadEndClearanceMetres;
                if (isClear && runStart < 0) runStart = sampleIndex;
                if (isClear || runStart < 0) continue;

                List<Vector3> piece = RoadPieceBetweenSamples(road, roadCurve, knotSampleIndices, runStart, sampleIndex - 1);
                if (piece != null) roadPieces.Add(piece);
                runStart = -1;
            }
            RecordCrossingsOfRoad(recipe, roadCurve, rimDistances);
        }
        recipe.roads = roadPieces;
    }

    private static List<Vector3> RoadPieceBetweenSamples(List<Vector3> road, List<Vector2> roadCurve, int[] knotSampleIndices, int firstSample, int lastSample)
    {
        if ((lastSample - firstSample) * CurveSampleSpacingMetres < RoadPieceMinimumLengthMetres) return null;

        bool startsAtACut = firstSample > 0;
        bool endsAtACut = lastSample < roadCurve.Count - 1;
        // A knot close to a cut end kinks the auto-smooth spline, and the kink can swing back toward the bank.
        int knotFreeSamples = Mathf.CeilToInt(RoadKnotSpacingMetres * 0.4f / CurveSampleSpacingMetres);
        List<Vector3> piece = new List<Vector3>();
        piece.Add(startsAtACut ? new Vector3(roadCurve[firstSample].x, 0f, roadCurve[firstSample].y) : road[0]);
        for (int knotIndex = 1; knotIndex < road.Count - 1; knotIndex++)
        {
            int knotSample = knotSampleIndices[knotIndex];
            if (knotSample <= firstSample || knotSample >= lastSample) continue;
            if (startsAtACut && knotSample - firstSample < knotFreeSamples) continue;
            if (endsAtACut && lastSample - knotSample < knotFreeSamples) continue;
            piece.Add(road[knotIndex]);
        }
        piece.Add(endsAtACut ? new Vector3(roadCurve[lastSample].x, 0f, roadCurve[lastSample].y) : road[road.Count - 1]);
        return piece;
    }

    // One crossing per stretch of road inside the clearance, at the sample nearest the water's centre line, when the road really reaches it.
    private static void RecordCrossingsOfRoad(TerrainWorldRecipe recipe, List<Vector2> roadCurve, float[] rimDistances)
    {
        int nearestSampleOfStretch = -1;
        for (int sampleIndex = 0; sampleIndex <= roadCurve.Count; sampleIndex++)
        {
            bool insideClearance = sampleIndex < roadCurve.Count && rimDistances[sampleIndex] < RoadEndClearanceMetres;
            if (insideClearance)
            {
                if (nearestSampleOfStretch < 0 || rimDistances[sampleIndex] < rimDistances[nearestSampleOfStretch]) nearestSampleOfStretch = sampleIndex;
                continue;
            }
            if (nearestSampleOfStretch < 0) continue;

            Vector2 nearestOnRoad = roadCurve[nearestSampleOfStretch];
            float missMetres = Vector2.Distance(nearestOnRoad, recipe.riverCentreLineWorld[NearestSampleIndex(recipe.riverCentreLineWorld, nearestOnRoad)]);
            if (missMetres <= RoadCrossingMaximumMissMetres)
            {
                Vector2 before = roadCurve[Mathf.Max(0, nearestSampleOfStretch - 1)];
                Vector2 after = roadCurve[Mathf.Min(roadCurve.Count - 1, nearestSampleOfStretch + 1)];
                recipe.riverCrossings.Add(new TerrainRecipeRiverCrossing { pointWorld = nearestOnRoad, roadDirection = (after - before).normalized });
            }
            nearestSampleOfStretch = -1;
        }
    }

    private static int NearestSampleIndex(List<Vector2> samples, Vector2 point)
    {
        int nearestIndex = 0;
        float nearestSquared = float.MaxValue;
        for (int sampleIndex = 0; sampleIndex < samples.Count; sampleIndex++)
        {
            float distanceSquared = (samples[sampleIndex] - point).sqrMagnitude;
            if (distanceSquared >= nearestSquared) continue;
            nearestSquared = distanceSquared;
            nearestIndex = sampleIndex;
        }
        return nearestIndex;
    }

    public static void AddRiverValleyToProfile(TerrainGenerationProfile profile, List<Vector3> riverBedPoints)
    {
        profile.riverValleys = new List<TerrainRiverValley>();
        if (riverBedPoints == null || riverBedPoints.Count < 2) return;

        Vector2 boundsMinimum = new Vector2(riverBedPoints[0].x, riverBedPoints[0].z);
        Vector2 boundsMaximum = boundsMinimum;
        for (int pointIndex = 1; pointIndex < riverBedPoints.Count; pointIndex++)
        {
            Vector2 point = new Vector2(riverBedPoints[pointIndex].x, riverBedPoints[pointIndex].z);
            boundsMinimum = Vector2.Min(boundsMinimum, point);
            boundsMaximum = Vector2.Max(boundsMaximum, point);
        }
        Vector2 reach = new Vector2(RiverValleyHalfWidthMetres, RiverValleyHalfWidthMetres);
        profile.riverValleys.Add(new TerrainRiverValley
        {
            bedPointsWorld = new List<Vector3>(riverBedPoints),
            floorHalfWidthMetres = RiverValleyFloorHalfWidthMetres,
            valleyHalfWidthMetres = RiverValleyHalfWidthMetres,
            boundsMinWorld = boundsMinimum - reach,
            boundsMaxWorld = boundsMaximum + reach,
        });
    }

    public static List<Vector3> RouteRoad(TerrainGenerationProfile profile, Vector2 from, Vector2 to, float worldHalfExtentMetres)
    {
        int cellsPerSide = Mathf.RoundToInt(2f * worldHalfExtentMetres / RoadGridCellMetres) + 1;
        float[] heights = new float[cellsPerSide * cellsPerSide];
        for (int cellZ = 0; cellZ < cellsPerSide; cellZ++)
        {
            for (int cellX = 0; cellX < cellsPerSide; cellX++)
            {
                Vector2 cellCentre = CellCentre(cellX, cellZ, worldHalfExtentMetres);
                heights[cellZ * cellsPerSide + cellX] = TerrainProceduralGenerator.AnalyticHeightAt(profile, cellCentre.x, cellCentre.y);
            }
        }

        int startCell = CellIndexAt(from, cellsPerSide, worldHalfExtentMetres);
        int goalCell = CellIndexAt(to, cellsPerSide, worldHalfExtentMetres);
        List<int> cellPath = FindCellPath(heights, cellsPerSide, startCell, goalCell);
        if (cellPath == null) return StraightRoad(from, to);

        List<Vector3> road = new List<Vector3> { new Vector3(from.x, 0f, from.y) };
        float sinceLastKnot = 0f;
        Vector2 previousPoint = from;
        for (int pathIndex = 1; pathIndex < cellPath.Count - 1; pathIndex++)
        {
            Vector2 cellPoint = CellCentre(cellPath[pathIndex] % cellsPerSide, cellPath[pathIndex] / cellsPerSide, worldHalfExtentMetres);
            sinceLastKnot += Vector2.Distance(previousPoint, cellPoint);
            previousPoint = cellPoint;
            if (sinceLastKnot < RoadKnotSpacingMetres) continue;
            if (Vector2.Distance(cellPoint, to) < RoadKnotSpacingMetres * 0.4f) continue;
            road.Add(new Vector3(cellPoint.x, 0f, cellPoint.y));
            sinceLastKnot = 0f;
        }
        road.Add(new Vector3(to.x, 0f, to.y));
        return road;
    }

    private static List<int> FindCellPath(float[] heights, int cellsPerSide, int startCell, int goalCell)
    {
        int cellTotal = cellsPerSide * cellsPerSide;
        float[] costSoFar = new float[cellTotal];
        int[] cameFrom = new int[cellTotal];
        for (int cellIndex = 0; cellIndex < cellTotal; cellIndex++)
        {
            costSoFar[cellIndex] = float.MaxValue;
            cameFrom[cellIndex] = -1;
        }

        SortedSet<(float, int)> open = new SortedSet<(float, int)>();
        costSoFar[startCell] = 0f;
        open.Add((CellHeuristic(startCell, goalCell, cellsPerSide), startCell));

        while (open.Count > 0)
        {
            (float, int) best = open.Min;
            open.Remove(best);
            int current = best.Item2;
            if (current == goalCell) break;

            int currentX = current % cellsPerSide;
            int currentZ = current / cellsPerSide;
            for (int offsetZ = -1; offsetZ <= 1; offsetZ++)
            {
                for (int offsetX = -1; offsetX <= 1; offsetX++)
                {
                    if (offsetX == 0 && offsetZ == 0) continue;
                    int neighbourX = currentX + offsetX;
                    int neighbourZ = currentZ + offsetZ;
                    if (neighbourX < 0 || neighbourZ < 0 || neighbourX >= cellsPerSide || neighbourZ >= cellsPerSide) continue;

                    int neighbour = neighbourZ * cellsPerSide + neighbourX;
                    float horizontal = RoadGridCellMetres * (offsetX != 0 && offsetZ != 0 ? 1.41421356f : 1f);
                    float slopeDegrees = Mathf.Atan(Mathf.Abs(heights[neighbour] - heights[current]) / horizontal) * Mathf.Rad2Deg;
                    if (slopeDegrees > RoadImpassableSlopeDegrees) continue;

                    float stepCost = horizontal * (1f + SlopePenalty(slopeDegrees));
                    float newCost = costSoFar[current] + stepCost;
                    if (newCost >= costSoFar[neighbour]) continue;

                    if (costSoFar[neighbour] != float.MaxValue) open.Remove((costSoFar[neighbour] + CellHeuristic(neighbour, goalCell, cellsPerSide), neighbour));
                    costSoFar[neighbour] = newCost;
                    cameFrom[neighbour] = current;
                    open.Add((newCost + CellHeuristic(neighbour, goalCell, cellsPerSide), neighbour));
                }
            }
        }

        if (cameFrom[goalCell] < 0 && goalCell != startCell) return null;

        List<int> path = new List<int>();
        for (int cell = goalCell; cell >= 0; cell = cameFrom[cell])
        {
            path.Add(cell);
        }
        path.Reverse();
        return path;
    }

    private static float SlopePenalty(float slopeDegrees)
    {
        if (slopeDegrees <= 15f) return slopeDegrees / 15f * 0.5f;
        float overshoot = (slopeDegrees - 15f) / 5f;
        return 0.5f + overshoot * overshoot;
    }

    private static float CellHeuristic(int cell, int goalCell, int cellsPerSide)
    {
        float deltaX = Mathf.Abs(cell % cellsPerSide - goalCell % cellsPerSide);
        float deltaZ = Mathf.Abs(cell / cellsPerSide - goalCell / cellsPerSide);
        return RoadGridCellMetres * Mathf.Sqrt(deltaX * deltaX + deltaZ * deltaZ);
    }

    private static List<Vector3> StraightRoad(Vector2 from, Vector2 to)
    {
        int segmentCount = Mathf.Max(1, Mathf.RoundToInt(Vector2.Distance(from, to) / RoadKnotSpacingMetres));
        List<Vector3> road = new List<Vector3>();
        for (int segmentIndex = 0; segmentIndex <= segmentCount; segmentIndex++)
        {
            Vector2 point = segmentIndex == segmentCount ? to : Vector2.Lerp(from, to, (float)segmentIndex / segmentCount);
            road.Add(new Vector3(point.x, 0f, point.y));
        }
        return road;
    }

    private static Vector2 CellCentre(int cellX, int cellZ, float halfExtent)
    {
        return new Vector2(-halfExtent + cellX * RoadGridCellMetres, -halfExtent + cellZ * RoadGridCellMetres);
    }

    private static int CellIndexAt(Vector2 world, int cellsPerSide, float halfExtent)
    {
        int cellX = Mathf.Clamp(Mathf.RoundToInt((world.x + halfExtent) / RoadGridCellMetres), 0, cellsPerSide - 1);
        int cellZ = Mathf.Clamp(Mathf.RoundToInt((world.y + halfExtent) / RoadGridCellMetres), 0, cellsPerSide - 1);
        return cellZ * cellsPerSide + cellX;
    }

    private static Vector2 HeightGradientAt(TerrainGenerationProfile profile, float worldX, float worldZ)
    {
        const float Delta = 3f;
        float gradientX = (TerrainProceduralGenerator.AnalyticHeightAt(profile, worldX + Delta, worldZ) - TerrainProceduralGenerator.AnalyticHeightAt(profile, worldX - Delta, worldZ)) / (2f * Delta);
        float gradientZ = (TerrainProceduralGenerator.AnalyticHeightAt(profile, worldX, worldZ + Delta) - TerrainProceduralGenerator.AnalyticHeightAt(profile, worldX, worldZ - Delta)) / (2f * Delta);
        return new Vector2(gradientX, gradientZ);
    }

    private static float SlopeDegreesAt(TerrainGenerationProfile profile, float worldX, float worldZ)
    {
        return Mathf.Atan(HeightGradientAt(profile, worldX, worldZ).magnitude) * Mathf.Rad2Deg;
    }

    private static bool IsNearAnyLocation(List<Vector2> locations, Vector2 candidate)
    {
        for (int locationIndex = 0; locationIndex < locations.Count; locationIndex++)
        {
            if (Vector2.Distance(locations[locationIndex], candidate) < LocationMinimumSpacingMetres) return true;
        }
        return false;
    }

    private static bool IsInsideAnyMountain(List<TerrainMountainFeature> mountains, Vector2 candidate)
    {
        for (int mountainIndex = 0; mountainIndex < mountains.Count; mountainIndex++)
        {
            TerrainMountainFeature mountain = mountains[mountainIndex];
            if (DistanceToSegment(candidate, mountain.startWorld, mountain.endWorld) < mountain.radiusMetres) return true;
        }
        return false;
    }

    private static Vector2 ClampToSquare(Vector2 point, float limit)
    {
        return new Vector2(Mathf.Clamp(point.x, -limit, limit), Mathf.Clamp(point.y, -limit, limit));
    }

    public static float DistanceToSegment(Vector2 point, Vector2 segmentStart, Vector2 segmentEnd)
    {
        Vector2 segment = segmentEnd - segmentStart;
        float lengthSquared = segment.sqrMagnitude;
        if (lengthSquared < 0.0001f) return Vector2.Distance(point, segmentStart);
        float along = Mathf.Clamp01(Vector2.Dot(point - segmentStart, segment) / lengthSquared);
        return Vector2.Distance(point, segmentStart + segment * along);
    }
}
#endif
