using Unity.Mathematics;

// How much body detail a unit gets, 0 (all of it) to 3 (least), from how far it is from the focus and how far the
// view is zoomed out. One level drives animation rate, ground probes and wall collision so they fall off together.
public static class UnitBodyLodRules
{
    public const byte MostDetailLevel = 0;
    public const byte LeastDetailLevel = 3;

    // At the close zoom the screen shows about 20 m around the player, so the first band is everything on screen.
    private const float Level1FromMetres = 25f;
    private const float Level2FromMetres = 50f;
    private const float Level3FromMetres = 90f;

    // StrategicRigDriver's mix: 0 is the close view, 1 is fully zoomed out.
    private const float Level1FromStrategicMix = 0.15f;
    private const float Level2FromStrategicMix = 0.45f;
    private const float Level3FromStrategicMix = 0.8f;

    // Collider sweeps were the largest job with a crowd on screen (7 of 70 ms at 1,000 units). Only the close band
    // keeps them; everything else is held out of walls by the nav grid, as the Crowd tier already is.
    public const byte CheapWallCollisionFromLevel = 1;

    public static byte LevelFromStrategicMix(float strategicMix01)
    {
        if (strategicMix01 >= Level3FromStrategicMix) return 3;
        if (strategicMix01 >= Level2FromStrategicMix) return 2;
        if (strategicMix01 >= Level1FromStrategicMix) return 1;
        return 0;
    }

    public static byte LevelFromDistanceToFocus(float distanceToFocusSquared)
    {
        if (distanceToFocusSquared >= Level3FromMetres * Level3FromMetres) return 3;
        if (distanceToFocusSquared >= Level2FromMetres * Level2FromMetres) return 2;
        if (distanceToFocusSquared >= Level1FromMetres * Level1FromMetres) return 1;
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
        // One step sparser than the level: units follow the last slope between probes, so even the closest ones probe every other update.
        return (byte)(1 << math.min((int)level + 1, (int)LeastDetailLevel));
    }
}
