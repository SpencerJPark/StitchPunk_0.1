using Unity.Entities;
using Unity.Mathematics;

// The one way a gathering or smelter-tending zombie asks to walk somewhere. Burst-callable.
public static class GatherMoveOrder
{
    // Re-adding every frame would restart the behaviour, so only re-issue on a moved goal or a stale order.
    public static void Issue(
        ref MinionGatherOrder gatherOrder, ref DynamicBuffer<UtilityActions> actions, ref BrainLibraryBlob brainLibrary,
        UnitType unitType, double elapsedTime, float3 destination)
    {
        bool goalMoved  = math.distance(gatherOrder.lastIssuedDestination.xz, destination.xz) > ConstGameData.Minions.GATHER_GOAL_MOVED_METRES;
        bool orderStale = elapsedTime - gatherOrder.lastIssuedTime > ConstGameData.Minions.ORDER_REISSUE_INTERVAL_SECONDS;
        if (!goalMoved && !orderStale) return;

        int wanderDefIndex = BrainBlobUtils.GetActionDefIndex(ref brainLibrary, unitType, ActionType.Wander);
        if (wanderDefIndex < 0) return;

        actions.Add(new UtilityActions
        {
            actionType        = ActionType.Wander,
            targetEntity      = Entity.Null,
            targetPosition    = destination,
            hasTargetPosition = true,
            actionDefIndex    = wanderDefIndex,
            isPlayerOrdered   = true,
        });
        gatherOrder.lastIssuedDestination = destination;
        gatherOrder.lastIssuedTime        = elapsedTime;
    }
}
