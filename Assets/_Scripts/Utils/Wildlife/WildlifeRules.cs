using Unity.Mathematics;

// The decisions animals make, apart from anything that needs a world (Wildlife_System.md). Burst-callable.
public static class WildlifeRules
{
    public static bool IsPredator(AnimalKind kind)
    {
        return kind == AnimalKind.Wolf || kind == AnimalKind.Bear;
    }

    public static bool IsNight(float timeOfDay01)
    {
        return timeOfDay01 >= ConstGameData.Wildlife.NIGHT_STARTS_01 || timeOfDay01 < ConstGameData.Wildlife.NIGHT_ENDS_01;
    }

    // The same six directions as a character: front, back, and two on each side that share a drawing. Walking straight across the screen is the side view.
    // The current view holds a little past its edge, or an animal walking along one would flicker between two.
    public static AnimalView ChooseView(float3 heading, float3 cameraRight, float3 flatCameraForward, AnimalView currentView)
    {
        float degreesFromFacingCamera = math.degrees(math.atan2(math.abs(math.dot(heading, cameraRight)), -math.dot(heading, flatCameraForward)));
        if (degreesFromFacingCamera < ViewEdge(ConstGameData.Wildlife.FRONT_VIEW_WITHIN_DEGREES, currentView <= AnimalView.Front)) return AnimalView.Front;
        if (degreesFromFacingCamera < ViewEdge(ConstGameData.Wildlife.SIDE_VIEW_WITHIN_DEGREES, currentView <= AnimalView.Side)) return AnimalView.Side;
        return degreesFromFacingCamera < ViewEdge(ConstGameData.Wildlife.AWAY_VIEW_WITHIN_DEGREES, currentView <= AnimalView.Away) ? AnimalView.Away : AnimalView.Back;
    }

    private static float ViewEdge(float edgeDegrees, bool isOnTheNearSide)
    {
        return edgeDegrees + (isOnTheNearSide ? 1f : -1f) * ConstGameData.Wildlife.VIEW_HOLDS_PAST_EDGE_DEGREES;
    }

    // A pack goes for a lone player at night, or for whoever hurt it. Company keeps it off either way.
    public static bool WolvesDareAttack(bool isNight, bool wasHurt, int companyCount)
    {
        return (isNight || wasHurt) && companyCount < ConstGameData.Wildlife.COMPANY_THAT_SCARES_WOLVES;
    }

    public static float3 FlatDirection(float3 from, float3 to, float3 fallback)
    {
        float3 offset = to - from;
        offset.y = 0f;
        return math.normalizesafe(offset, fallback);
    }

    public static float3 TurnFlat(float3 direction, float radians)
    {
        return math.rotate(quaternion.RotateY(radians), direction);
    }

    // Turns by angle: blending two opposite directions gives back the first one, so the animal would never come round.
    public static float3 SteerFlat(float3 heading, float3 wantedHeading, float mostRadians)
    {
        float signedAngle = math.atan2(heading.z * wantedHeading.x - heading.x * wantedHeading.z, math.dot(heading.xz, wantedHeading.xz));
        return math.normalizesafe(TurnFlat(heading, math.clamp(signedAngle, -mostRadians, mostRadians)), wantedHeading);
    }

    public static float3 FleeGoal(float3 position, float3 threatPosition, float spreadRadians)
    {
        float3 away = FlatDirection(threatPosition, position, new float3(1f, 0f, 0f));
        return position + TurnFlat(away, spreadRadians) * ConstGameData.Wildlife.FLEE_DISTANCE_METRES;
    }

    // False once the goal is nearly reached, or whatever it runs from has got round in front.
    public static bool StillLeadsAway(float3 position, float3 goal, float3 threatPosition)
    {
        float2 toGoal = goal.xz - position.xz;
        return math.length(toGoal) > ConstGameData.Wildlife.FLEE_NEW_LINE_WITHIN_METRES
            && math.dot(toGoal, position.xz - threatPosition.xz) > 0f;
    }

    // False when the predator is already in plain sight. The camera looks along flatCameraForward, so further along it is behind the target.
    public static bool TryFindStrikePointInSight(float3 position, float3 targetPosition, float3 flatCameraForward, float biteMetres, out float3 strikePoint)
    {
        strikePoint = targetPosition;
        float3 outward = FlatDirection(targetPosition, position, flatCameraForward);
        float3 cameraRight = math.cross(math.up(), flatCameraForward);
        float degreesToTheRight = math.degrees(math.atan2(math.dot(outward, cameraRight), math.dot(outward, flatCameraForward)));
        if (math.abs(degreesToTheRight) >= ConstGameData.Wildlife.WOLF_HIDDEN_WITHIN_DEGREES) return false;

        float strikeRadians = math.radians(ConstGameData.Wildlife.WOLF_STRIKES_FROM_DEGREES) * (degreesToTheRight < 0f ? -1f : 1f);
        strikePoint = targetPosition + TurnFlat(flatCameraForward, strikeRadians) * biteMetres * ConstGameData.Wildlife.WOLF_STRIKE_DISTANCE_SHARE;
        return true;
    }

    // Each wolf holds its own bearing around the player, so a pack surrounds instead of queueing.
    public static float3 CirclePoint(float3 centre, float3 position, float bearingOffsetRadians)
    {
        float3 outward = FlatDirection(centre, position, new float3(0f, 0f, 1f));
        return centre + TurnFlat(outward, bearingOffsetRadians) * ConstGameData.Wildlife.WOLF_CIRCLE_METRES;
    }
}
