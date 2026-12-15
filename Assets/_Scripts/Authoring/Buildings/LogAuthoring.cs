using Unity.Entities;
using UnityEngine;

// A log from a felled tree (OpenWorldSlice OS-D30). Pair with ResourceNodeAuthoring (Wood) on the same object, which makes it
// a gather target for zombies and the player; TreeFellingSystem overwrites the amount with the log's share when it spawns one.
[RequireComponent(typeof(ResourceNodeAuthoring))]
public class LogAuthoring : MonoBehaviour
{
    [BakingVersion("stitchpunk", 1)]
    public class Baker : Baker<LogAuthoring>
    {
        public override void Bake(LogAuthoring authoring)
        {
            Entity entity = GetEntity(TransformUsageFlags.Dynamic);
            ResourceNodeAuthoring resourceNodeAuthoring = GetComponent<ResourceNodeAuthoring>();
            int woodAmount = resourceNodeAuthoring != null ? resourceNodeAuthoring.amount : 0;
            AddComponent(entity, new LogPiece { woodAmount = woodAmount, carrier = Entity.Null });
        }
    }
}
