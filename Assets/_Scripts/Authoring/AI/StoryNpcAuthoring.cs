using Unity.Entities;
using UnityEngine;

// A story NPC: cannot be killed and is always fully simulated (never parked, never dropped to the crowd tier).
public class StoryNpcAuthoring : MonoBehaviour
{
    [BakingVersion("stitchpunk", 1)]
    public class Baker : Baker<StoryNpcAuthoring>
    {
        public override void Bake(StoryNpcAuthoring authoring)
        {
            Entity entity = GetEntity(TransformUsageFlags.Dynamic);
            AddComponent<Immortal>(entity);
            AddComponent<PinnedActive>(entity);
        }
    }
}
