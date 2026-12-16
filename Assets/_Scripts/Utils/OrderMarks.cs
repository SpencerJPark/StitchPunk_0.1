using System.Collections.Generic;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;
using UnityEngine;

// What the player's units were told to do, and where (OpenWorldSlice OS-D18). UnitSelectionManager adds one per right-click order and
// OrderMarkPresenter draws it until everyone has arrived. A unit given a new order leaves its old mark.
public static class OrderMarks
{
    public sealed class Mark
    {
        public Entity target;             // Entity.Null = a spot on the ground
        public float3 position;
        public string action;
        public Color colour;
        public float issuedRealtime;
        public readonly List<Entity> unitsOnTheWay = new List<Entity>();
    }

    private static readonly List<Mark> ActiveMarks = new List<Mark>();

    public static IReadOnlyList<Mark> Active => ActiveMarks;

    public static void Add(IReadOnlyList<Entity> units, Entity target, float3 position, string action, Color colour, float realtimeSinceStartup)
    {
        Forget(units);
        if (units.Count == 0) return;
        Mark mark = new Mark { target = target, position = position, action = action, colour = colour, issuedRealtime = realtimeSinceStartup };
        mark.unitsOnTheWay.AddRange(units);
        ActiveMarks.Add(mark);
    }

    public static void Forget(IReadOnlyList<Entity> units)
    {
        for (int markIndex = ActiveMarks.Count - 1; markIndex >= 0; markIndex--)
        {
            for (int unitIndex = 0; unitIndex < units.Count; unitIndex++) ActiveMarks[markIndex].unitsOnTheWay.Remove(units[unitIndex]);
            if (ActiveMarks[markIndex].unitsOnTheWay.Count == 0) ActiveMarks.RemoveAt(markIndex);
        }
    }

    // Drops units that arrived, died or are gone, then marks nobody is walking to any more.
    public static void Refresh(EntityManager entityManager, float realtimeSinceStartup)
    {
        for (int markIndex = ActiveMarks.Count - 1; markIndex >= 0; markIndex--)
        {
            Mark mark = ActiveMarks[markIndex];
            if (mark.target != Entity.Null)
            {
                if (!IsStanding(entityManager, mark.target)) mark.unitsOnTheWay.Clear();
                else mark.position = entityManager.GetComponentData<LocalTransform>(mark.target).Position;
            }
            float arrivedWithin = ConstGameData.Markers.ORDER_MARK_ARRIVED_METRES + ConstGameData.Markers.ORDER_MARK_ARRIVED_METRES_PER_UNIT * mark.unitsOnTheWay.Count;
            for (int unitIndex = mark.unitsOnTheWay.Count - 1; unitIndex >= 0; unitIndex--)
            {
                Entity unit = mark.unitsOnTheWay[unitIndex];
                if (!IsStanding(entityManager, unit)
                    || math.distance(entityManager.GetComponentData<LocalTransform>(unit).Position.xz, mark.position.xz) <= arrivedWithin)
                    mark.unitsOnTheWay.RemoveAt(unitIndex);
            }
            if (mark.unitsOnTheWay.Count == 0 || realtimeSinceStartup - mark.issuedRealtime > ConstGameData.Markers.ORDER_MARK_LONGEST_SECONDS)
                ActiveMarks.RemoveAt(markIndex);
        }
    }

    private static bool IsStanding(EntityManager entityManager, Entity entity)
    {
        if (!entityManager.Exists(entity) || !entityManager.HasComponent<LocalTransform>(entity)) return false;
        if (entityManager.HasComponent<Dead>(entity) && entityManager.IsComponentEnabled<Dead>(entity))
            return entityManager.HasComponent<ResourceNode>(entity); // a body being hauled is meant to be dead
        return true;
    }

    // Domain reload can be disabled in this project; statics must not leak between play sessions.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetForNewPlaySession()
    {
        ActiveMarks.Clear();
    }
}
