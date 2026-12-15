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

    // A raised unit joins the active squad, or squad 1 when none is active; 0 when no squad is unlocked.
    public static int SquadForRaisedUnit(int activeSquadIndex, int unlockedSquadCount)
    {
        if (unlockedSquadCount < 1) return 0;
        if (activeSquadIndex < 1 || activeSquadIndex > unlockedSquadCount) return 1;
        return activeSquadIndex;
    }

    public static bool IsDoubleTap(int previousTapSquadNumber, double previousTapTime, int squadNumber, double tapTime, float doubleTapWindowSeconds)
    {
        if (previousTapSquadNumber != squadNumber) return false;
        double elapsed = tapTime - previousTapTime;
        return elapsed >= 0.0 && elapsed <= doubleTapWindowSeconds;
    }

    // Raised units walk to their squad's order point, else stay at the caravan rally (OS-D17).
    public static void SetSquadOrderPoint(ref PlayerMinionGroupsData groups, int squadIndex, float3 orderPoint)
    {
        switch (squadIndex)
        {
            case 1: groups.squadOneOrderPoint = orderPoint; break;
            case 2: groups.squadTwoOrderPoint = orderPoint; break;
            case 3: groups.squadThreeOrderPoint = orderPoint; break;
            case 4: groups.squadFourOrderPoint = orderPoint; break;
            default: return;
        }
        groups.squadsWithOrderPointMask |= 1 << (squadIndex - 1);
    }

    public static void ClearSquadOrderPoint(ref PlayerMinionGroupsData groups, int squadIndex)
    {
        if (squadIndex < 1 || squadIndex > MAX_SQUAD_COUNT) return;
        groups.squadsWithOrderPointMask &= ~(1 << (squadIndex - 1));
    }

    public static bool TryGetSquadOrderPoint(in PlayerMinionGroupsData groups, int squadIndex, out float3 orderPoint)
    {
        orderPoint = float3.zero;
        if (squadIndex < 1 || squadIndex > MAX_SQUAD_COUNT) return false;
        if ((groups.squadsWithOrderPointMask & (1 << (squadIndex - 1))) == 0) return false;
        switch (squadIndex)
        {
            case 1: orderPoint = groups.squadOneOrderPoint; break;
            case 2: orderPoint = groups.squadTwoOrderPoint; break;
            case 3: orderPoint = groups.squadThreeOrderPoint; break;
            default: orderPoint = groups.squadFourOrderPoint; break;
        }
        return true;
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
