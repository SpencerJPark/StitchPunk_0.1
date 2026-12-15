using Unity.Mathematics;

// How much body detail a unit gets, 0 (all of it) to 3 (least), from how far it is from the focus and how far the
// view is zoomed out. One level drives animation rate, ground probes and wall collision so they fall off together.
public static class UnitBodyLodRules
{
    public const byte MostDetailLevel = 0;
    public const byte LeastDetailLevel = 3;

    // Collider sweeps were the largest job with a crowd on screen (7 of 70 ms at 1,000 units). Only the close band
    // keeps them; everything else is held out of walls by the nav grid, as the Crowd tier already is.
    public const byte CheapWallCollisionFromLevel = 1;

    public static byte LevelFromStrategicMix(float strategicMix01)
    {
        if (strategicMix01 >= ConstGameData.CameraView.UNIT_BODY_LOD_LEVEL_3_FROM_STRATEGIC_MIX) return 3;
        if (strategicMix01 >= ConstGameData.CameraView.UNIT_BODY_LOD_LEVEL_2_FROM_STRATEGIC_MIX) return 2;
        if (strategicMix01 >= ConstGameData.CameraView.UNIT_BODY_LOD_LEVEL_1_FROM_STRATEGIC_MIX) return 1;
        return 0;
    }

    public static byte LevelFromDistanceToFocus(float distanceToFocusSquared)
    {
        if (distanceToFocusSquared >= ConstGameData.CameraView.UNIT_BODY_LOD_LEVEL_3_FROM_METRES * ConstGameData.CameraView.UNIT_BODY_LOD_LEVEL_3_FROM_METRES) return 3;
        if (distanceToFocusSquared >= ConstGameData.CameraView.UNIT_BODY_LOD_LEVEL_2_FROM_METRES * ConstGameData.CameraView.UNIT_BODY_LOD_LEVEL_2_FROM_METRES) return 2;
        if (distanceToFocusSquared >= ConstGameData.CameraView.UNIT_BODY_LOD_LEVEL_1_FROM_METRES * ConstGameData.CameraView.UNIT_BODY_LOD_LEVEL_1_FROM_METRES) return 1;
        return 0;
    }

    // The less detailed of the two wins: a unit beside the player still drops detail when the view is far out.
    public static byte Level(float distanceToFocusSquared, byte levelFromStrategicMix)
    {
        return (byte)math.max((int)LevelFromDistanceToFocus(distanceToFocusSquared), (int)levelFromStrategicMix);
    }

    // Level 0 probes the ground every update, then every 2nd, 4th and 8th.
    public static byte GroundProbeEveryNthUpdate(byte level)
    {
        return (byte)(1 << math.min((int)level, (int)LeastDetailLevel));
    }
}
