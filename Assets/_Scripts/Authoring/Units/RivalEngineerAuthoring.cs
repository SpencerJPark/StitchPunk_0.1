using Unity.Entities;
using UnityEngine;

// CampLoop Phase 7: marks a unit as the rival station's engineer; when the station falls it flees or fights
// (RivalEngineerAwarenessSystem). Pair it with a GuardPostAuthoring pointing at the same station so it stays
// home while the station stands; the leash is removed when the station falls.
public class RivalEngineerAuthoring : MonoBehaviour
{
    [Tooltip("The rival station this engineer tends. Its fall triggers the flee-or-fight choice.")]
    public GameObject rivalStation;

    [BakingVersion("stitchpunk", 1)]
    public class Baker : Baker<RivalEngineerAuthoring>
    {
        public override void Bake(RivalEngineerAuthoring authoring)
        {
            Entity entity = GetEntity(TransformUsageFlags.Dynamic);
            AddComponent(entity, new RivalEngineer
            {
                rivalStation = authoring.rivalStation != null
                    ? GetEntity(authoring.rivalStation, TransformUsageFlags.Dynamic)
                    : Entity.Null,
                resolve = RivalEngineerResolve.Undecided,
            });
        }
    }
}
