using Unity.Entities;
using UnityEngine;

// Pair with ResourceNodeAuthoring (ScrapMetal, amount 0) on the same object; that one bakes ResourceNode and PlayerInteractable.
[RequireComponent(typeof(ResourceNodeAuthoring))]
public class SmelterAuthoring : MonoBehaviour
{
    [BakingVersion("stitchpunk", 1)]
    public class Baker : Baker<SmelterAuthoring>
    {
        public override void Bake(SmelterAuthoring authoring)
        {
            Entity entity = GetEntity(TransformUsageFlags.Dynamic);
            AddComponent(entity, new Smelter());
            AddComponent<KeepWhenEmptied>(entity);
        }
    }
}
