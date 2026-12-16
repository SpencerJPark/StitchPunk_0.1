using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

// A building that wires can go to. A bare one is a power pole.
public class PowerNodeAuthoring : MonoBehaviour
{
    [Tooltip("Where wires meet the building, from its origin")] public Vector3 wireAttachOffset = new Vector3(0f, 1.6f, 0f);
    [Tooltip("The wire tool picks this building when the pointer is this close to its middle")] [Min(0.1f)] public float pickRadiusMetres = 1f;

    [BakingVersion("stitchpunk", 1)]
    public class Baker : Baker<PowerNodeAuthoring>
    {
        public override void Bake(PowerNodeAuthoring authoring)
        {
            AddComponent(GetEntity(TransformUsageFlags.Dynamic), new PowerNode
            {
                wireAttachOffset = (float3)authoring.wireAttachOffset,
                pickRadiusMetres = authoring.pickRadiusMetres,
            });
        }
    }
}
