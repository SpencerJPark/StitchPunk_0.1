using Unity.Entities;
using UnityEngine;

// A bagged body. Pair with ResourceNodeAuthoring (one Corpse) on the same object, which makes it a gather target for zombies.
[RequireComponent(typeof(ResourceNodeAuthoring))]
public class BodySackAuthoring : MonoBehaviour
{
    [BakingVersion("stitchpunk", 1)]
    public class Baker : Baker<BodySackAuthoring>
    {
        public override void Bake(BodySackAuthoring authoring)
        {
            Entity entity = GetEntity(TransformUsageFlags.Dynamic);
            AddComponent(entity, new BodySack { carrier = Entity.Null });
        }
    }
}
