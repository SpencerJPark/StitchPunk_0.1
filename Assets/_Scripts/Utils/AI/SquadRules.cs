using Unity.Mathematics;

// Pure squad-control rules, kept out of the MonoBehaviours so they can be tested.
public static class SquadRules
{
    // OS-D22 (owner 2026-12-15): N switches to squad N; Ctrl+N assigns the selection to squad N. Locked squads do nothing.
    public static SquadKeyAction ResolveNumberKey(int squadNumber, int unlockedSquadCount, bool hasSelection, bool controlHeld)
    {
        if (squadNumber < 1 || squadNumber > unlockedSquadCount) return SquadKeyAction.None;
        if (controlHeld && hasSelection) return SquadKeyAction.AssignSelectionToSquad;
        return SquadKeyAction.SwitchToSquad;
    }

    // Structural cap on squads.
    public const int MAX_SQUAD_COUNT = 4;

    public static int UnlockOneMoreSquad(int unlockedSquadCount)
    {
        return math.clamp(unlockedSquadCount + 1, 1, MAX_SQUAD_COUNT);
    }

    public static bool IsDoubleTap(int previousTapSquadNumber, double previousTapTime, int squadNumber, double tapTime, float doubleTapWindowSeconds)
    {
        if (previousTapSquadNumber != squadNumber) return false;
        double elapsed = tapTime - previousTapTime;
        return elapsed >= 0.0 && elapsed <= doubleTapWindowSeconds;
    }

    // How far the cursor is from a body drawn between its feet and head, in body heights, so zoom does not change the feel.
    public static float CursorDistanceFromBody(float2 cursorPosition, float2 feetOnScreen, float2 headOnScreen)
    {
        float2 feetToHead = headOnScreen - feetOnScreen;
        float bodyHeightSquared = math.max(math.lengthsq(feetToHead), 1f);
        float alongBody = math.saturate(math.dot(cursorPosition - feetOnScreen, feetToHead) / bodyHeightSquared);
        return math.distance(cursorPosition, feetOnScreen + feetToHead * alongBody) / math.sqrt(bodyHeightSquared);
    }

    // Cycles 1..unlocked and wraps; never lands on 0 (no squad).
    public static int NextSquadIndex(int currentSquadIndex, int unlockedSquadCount)
    {
        if (unlockedSquadCount < 1) return 0;
        if (currentSquadIndex < 1 || currentSquadIndex >= unlockedSquadCount) return 1;
        return currentSquadIndex + 1;
    }

    // Mounted at the workstation the whole squad hears a command; on foot only members in range.
    public static bool HearsCommand(bool commanderIsMounted, float3 commanderPosition, float3 memberPosition, float onFootCommandRadius)
    {
        if (commanderIsMounted) return true;
        float2 offset = memberPosition.xz - commanderPosition.xz;
        return math.lengthsq(offset) <= onFootCommandRadius * onFootCommandRadius;
    }
}
