using System.Collections.Generic;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

// A place NPC caravans park: a town or city yard, or a roadside camp (TravellingCaravans_System.md NC-D5). Each bay is a
// child transform: its position is where the wagon stops and its forward is the way the wagon faces. Lives in the
// persistent subscene, within 30 m of a road, so it exists whatever tiles are loaded.
public class CaravanStopZoneAuthoring : MonoBehaviour
{
    public CaravanStopZoneKind kind = CaravanStopZoneKind.TownParking;

    [Tooltip("Game hours a wagon stays, picked between the two. A camp reached at night is kept until morning whatever these say.")]
    public float minimumStayHours = 1f;
    public float maximumStayHours = 4f;

    [Tooltip("One per wagon the zone holds. Empty = the zone's own transform is the only bay.")]
    public List<Transform> bays = new List<Transform>();

    void OnDrawGizmos()
    {
        Gizmos.color = kind == CaravanStopZoneKind.Camp ? new Color(1f, 0.55f, 0.1f) : new Color(0.2f, 0.7f, 1f);
        if (bays.Count == 0) DrawBay(transform);
        foreach (Transform bay in bays)
        {
            if (bay != null) DrawBay(bay);
        }
    }

    static void DrawBay(Transform bay)
    {
        Matrix4x4 previousMatrix = Gizmos.matrix;
        Gizmos.matrix = Matrix4x4.TRS(bay.position, bay.rotation, Vector3.one);
        // A caravan's footprint, with a line out of the front.
        Gizmos.DrawWireCube(new Vector3(0f, 1f, 1f), new Vector3(3f, 2f, 8f));
        Gizmos.DrawLine(new Vector3(0f, 1f, 5f), new Vector3(0f, 1f, 8f));
        Gizmos.matrix = previousMatrix;
    }

    [BakingVersion("stitchpunk", 1)]
    public class Baker : Baker<CaravanStopZoneAuthoring>
    {
        public override void Bake(CaravanStopZoneAuthoring authoring)
        {
            Entity entity = GetEntity(TransformUsageFlags.Dynamic);
            AddComponent(entity, new CaravanStopZone
            {
                kind = authoring.kind,
                minimumStayHours = authoring.minimumStayHours,
                maximumStayHours = authoring.maximumStayHours,
            });

            DynamicBuffer<CaravanStopBay> bayBuffer = AddBuffer<CaravanStopBay>(entity);
            if (authoring.bays.Count == 0) bayBuffer.Add(BayAt(authoring.transform));
            foreach (Transform bay in authoring.bays)
            {
                if (bay == null) continue;
                DependsOn(bay);
                bayBuffer.Add(BayAt(bay));
            }
        }

        private static CaravanStopBay BayAt(Transform bay)
        {
            return new CaravanStopBay
            {
                position = bay.position,
                headingDegrees = CaravanDriveMath.HeadingDegrees(bay.forward),
            };
        }
    }
}
