using Unity.Collections;
using Unity.Mathematics;

// Steering for an NPC caravan along a list of road points (TravellingCaravans_System.md). The output is the same
// "stick" the player's caravan takes: a world direction whose length is the fraction of top speed.
public static class CaravanRoadFollowMath
{
    private const float FullSpeedBendDegrees = 15f;
    private const float SlowestBendDegrees = 70f;
    private const float SlowestBendSpeedFraction = 0.35f;
    // Aim to be stopped this far short of the end, so the last metre is crept, not overshot.
    private const float ArrivalMarginMetres = 0.5f;
    private const float MinimumArrivalSpeedFraction = 0.12f;
    private const float MinimumRouteLeftAfterTrimMetres = 5f;

    // Moves every point to the left of the direction of travel, so two caravans on one road pass each other.
    public static void ApplyLaneOffset(ref NativeList<float3> points, float laneOffsetMetres)
    {
        if (points.Length < 2 || laneOffsetMetres == 0f) return;

        NativeArray<float3> centreLine = points.ToArray(Allocator.Temp);
        for (int pointIndex = 0; pointIndex < centreLine.Length; pointIndex++)
        {
            float3 previousPoint = centreLine[math.max(pointIndex - 1, 0)];
            float3 nextPoint = centreLine[math.min(pointIndex + 1, centreLine.Length - 1)];
            float2 travelDirection = math.normalizesafe(nextPoint.xz - previousPoint.xz);
            float2 leftOfTravel = new float2(-travelDirection.y, travelDirection.x);
            float3 shiftedPoint = centreLine[pointIndex];
            shiftedPoint.xz += leftOfTravel * laneOffsetMetres;
            points[pointIndex] = shiftedPoint;
        }
        centreLine.Dispose();
    }

    // Road points move left of travel by the lane offset; points with isOnRoad false (bay approach, bay) are copied as they are.
    public static void BuildLaneWaypoints(in NativeArray<CaravanRouteWaypoint> centreLineWaypoints, float laneOffsetMetres,
        ref NativeList<CaravanRouteWaypoint> laneWaypoints)
    {
        laneWaypoints.Clear();
        for (int pointIndex = 0; pointIndex < centreLineWaypoints.Length; pointIndex++)
        {
            CaravanRouteWaypoint waypoint = centreLineWaypoints[pointIndex];
            if (waypoint.isOnRoad && centreLineWaypoints.Length >= 2)
            {
                float3 previousPoint = centreLineWaypoints[math.max(pointIndex - 1, 0)].position;
                float3 nextPoint = centreLineWaypoints[math.min(pointIndex + 1, centreLineWaypoints.Length - 1)].position;
                float2 travelDirection = math.normalizesafe(nextPoint.xz - previousPoint.xz);
                float2 leftOfTravel = new float2(-travelDirection.y, travelDirection.x);
                waypoint.position.xz += leftOfTravel * laneOffsetMetres;
            }
            laneWaypoints.Add(waypoint);
        }
    }

    // Nearest point on the leg from waypoint nextWaypointIndex - 1 to nextWaypointIndex (the waypoint itself when the index is 0).
    public static float3 ClosestPointOnCurrentLeg(in NativeArray<CaravanRouteWaypoint> waypoints, int nextWaypointIndex, float3 position)
    {
        if (waypoints.Length == 0) return position;
        int endIndex = math.clamp(nextWaypointIndex, 0, waypoints.Length - 1);
        float3 legEnd = waypoints[endIndex].position;
        if (endIndex == 0) return legEnd;

        float3 legStart = waypoints[endIndex - 1].position;
        float3 legVector = legEnd - legStart;
        float legLengthSquared = math.lengthsq(legVector);
        if (legLengthSquared < 1e-6f) return legEnd;
        float fractionAlongLeg = math.saturate(math.dot(position - legStart, legVector) / legLengthSquared);
        return legStart + legVector * fractionAlongLeg;
    }

    // Signed sideways drift in metres, within ±amplitudeMetres, from noise.snoise on position.xz / wavelengthMetres offset by the seed.
    public static float LaneWanderMetres(float3 position, uint wagonSeed, float amplitudeMetres, float wavelengthMetres)
    {
        if (wavelengthMetres <= 0f) return 0f;
        float2 seedOffset = new float2(wagonSeed % 1024u, (wagonSeed / 1024u) % 1024u) * 17.31f;
        return math.clamp(noise.snoise(position.xz / wavelengthMetres + seedOffset), -1f, 1f) * amplitudeMetres;
    }

    // A waypoint counts as done when the caravan is close to it or has driven past it.
    public static int AdvancePastReachedWaypoints(in NativeArray<CaravanRouteWaypoint> waypoints, int nextWaypointIndex,
        float3 position, float reachedMetres)
    {
        int lastIndex = waypoints.Length - 1;
        int waypointIndex = math.clamp(nextWaypointIndex, 0, math.max(lastIndex, 0));
        while (waypointIndex < lastIndex)
        {
            float3 waypoint = waypoints[waypointIndex].position;
            bool closeEnough = math.distance(waypoint.xz, position.xz) <= reachedMetres;
            // The first waypoint has no leg leading to it, so it is judged against the leg leaving it: a wagon that starts
            // beside or beyond it must not turn back for it (it circles, its turning circle being wider than the gap).
            float2 legDirection = waypointIndex > 0
                ? waypoint.xz - waypoints[waypointIndex - 1].position.xz
                : waypoints[waypointIndex + 1].position.xz - waypoint.xz;
            bool drivenPast = math.dot(position.xz - waypoint.xz, legDirection) >= 0f;
            if (!closeEnough && !drivenPast) break;
            waypointIndex++;
        }
        return waypointIndex;
    }

    // Arrived = within arrivalRadiusMetres of the end, or level with it and no further off than overshootRadiusMetres:
    // a cart cannot be steered onto a point exactly, and one that misses by a metre must not circle back for it.
    public static bool HasArrived(in NativeArray<CaravanRouteWaypoint> waypoints, int nextWaypointIndex, float3 position,
        float remainingMetres, float arrivalRadiusMetres, float overshootRadiusMetres)
    {
        if (remainingMetres <= arrivalRadiusMetres) return true;
        int lastIndex = waypoints.Length - 1;
        if (lastIndex < 1 || nextWaypointIndex < lastIndex) return false;

        float3 endPoint = waypoints[lastIndex].position;
        float2 lastLegDirection = endPoint.xz - waypoints[lastIndex - 1].position.xz;
        bool levelWithEnd = math.dot(position.xz - endPoint.xz, lastLegDirection) >= 0f;
        return levelWithEnd && math.distance(position.xz, endPoint.xz) <= overshootRadiusMetres;
    }

    // Cuts this much path off the end of a route (and TrimRouteStart off its start), so a wagon leaves and rejoins the
    // road at a shallow angle instead of turning square across it. A route too short to spare the length is left alone.
    public static void TrimRouteEnd(ref NativeList<float3> points, float trimMetres)
    {
        float metresLeftToTrim = trimMetres;
        if (TotalLengthMetres(in points) <= trimMetres + MinimumRouteLeftAfterTrimMetres) return;
        while (points.Length >= 2)
        {
            float3 lastPoint = points[points.Length - 1];
            float3 pointBefore = points[points.Length - 2];
            float legLengthMetres = math.distance(lastPoint.xz, pointBefore.xz);
            if (legLengthMetres > metresLeftToTrim)
            {
                points[points.Length - 1] = math.lerp(lastPoint, pointBefore, metresLeftToTrim / legLengthMetres);
                return;
            }
            metresLeftToTrim -= legLengthMetres;
            points.RemoveAt(points.Length - 1);
        }
    }

    public static void TrimRouteStart(ref NativeList<float3> points, float trimMetres)
    {
        float metresLeftToTrim = trimMetres;
        if (TotalLengthMetres(in points) <= trimMetres + MinimumRouteLeftAfterTrimMetres) return;
        while (points.Length >= 2)
        {
            float3 firstPoint = points[0];
            float3 pointAfter = points[1];
            float legLengthMetres = math.distance(firstPoint.xz, pointAfter.xz);
            if (legLengthMetres > metresLeftToTrim)
            {
                points[0] = math.lerp(firstPoint, pointAfter, metresLeftToTrim / legLengthMetres);
                return;
            }
            metresLeftToTrim -= legLengthMetres;
            points.RemoveAt(0);
        }
    }

    private static float TotalLengthMetres(in NativeList<float3> points)
    {
        float totalLengthMetres = 0f;
        for (int pointIndex = 1; pointIndex < points.Length; pointIndex++)
        {
            totalLengthMetres += math.distance(points[pointIndex - 1].xz, points[pointIndex].xz);
        }
        return totalLengthMetres;
    }

    public static float RemainingMetres(in NativeArray<CaravanRouteWaypoint> waypoints, int nextWaypointIndex, float3 position)
    {
        if (waypoints.Length == 0) return 0f;
        int waypointIndex = math.clamp(nextWaypointIndex, 0, waypoints.Length - 1);
        float remainingMetres = math.distance(position.xz, waypoints[waypointIndex].position.xz);
        for (int legIndex = waypointIndex + 1; legIndex < waypoints.Length; legIndex++)
        {
            remainingMetres += math.distance(waypoints[legIndex - 1].position.xz, waypoints[legIndex].position.xz);
        }
        return remainingMetres;
    }

    // The point this far along the route from the caravan: what it steers at, so it cuts no corner sharper than the lookahead.
    public static float3 LookaheadPoint(in NativeArray<CaravanRouteWaypoint> waypoints, int nextWaypointIndex, float3 position,
        float lookaheadMetres)
    {
        int waypointIndex = math.clamp(nextWaypointIndex, 0, waypoints.Length - 1);
        float3 legStart = position;
        float lookaheadLeftMetres = lookaheadMetres;
        while (true)
        {
            float3 legEnd = waypoints[waypointIndex].position;
            float legLengthMetres = math.distance(legStart.xz, legEnd.xz);
            if (legLengthMetres >= lookaheadLeftMetres && legLengthMetres > 0.0001f)
                return math.lerp(legStart, legEnd, lookaheadLeftMetres / legLengthMetres);
            if (waypointIndex >= waypoints.Length - 1) return legEnd;

            lookaheadLeftMetres -= legLengthMetres;
            legStart = legEnd;
            waypointIndex++;
        }
    }

    // Full speed while the aim point is nearly straight ahead, down to a crawl for a hairpin.
    public static float SpeedFractionForBend(float3 bodyForward, float3 position, float3 aimPoint)
    {
        float2 forwardDirection = math.normalizesafe(bodyForward.xz);
        float2 aimDirection = math.normalizesafe(aimPoint.xz - position.xz);
        if (math.lengthsq(forwardDirection) < 0.5f || math.lengthsq(aimDirection) < 0.5f) return 1f;

        float bendDegrees = math.degrees(math.acos(math.clamp(math.dot(forwardDirection, aimDirection), -1f, 1f)));
        float bendSharpness = math.saturate((bendDegrees - FullSpeedBendDegrees) / (SlowestBendDegrees - FullSpeedBendDegrees));
        return math.lerp(1f, SlowestBendSpeedFraction, bendSharpness);
    }

    // The fastest it may go and still stop at the end with the vehicle's own braking.
    public static float SpeedFractionForArrival(float remainingMetres, float forwardDeceleration, float moveSpeed)
    {
        if (moveSpeed <= 0f) return 0f;
        float brakingRoomMetres = math.max(0f, remainingMetres - ArrivalMarginMetres);
        float speedThatStopsInTime = math.sqrt(2f * math.max(forwardDeceleration, 0.01f) * brakingRoomMetres);
        return math.clamp(speedThatStopsInTime / moveSpeed, MinimumArrivalSpeedFraction, 1f);
    }

    public static float StoppingDistanceMetres(float forwardSpeed, float forwardDeceleration)
    {
        return forwardSpeed * forwardSpeed / (2f * math.max(forwardDeceleration, 0.01f));
    }

    public static float2 SteerToward(float3 position, float3 aimPoint, float speedFraction)
    {
        return math.normalizesafe(aimPoint.xz - position.xz) * math.saturate(speedFraction);
    }
}
