using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

// Attach this to the selection ring prefab asset that MinionAuthoring.selectedVisual points at.
// SelectionColor drives _SelectionColor; SelectionRing starts free (unit Null) for SelectedVisualSystem's pool.
public class SelectionVisualAuthoring : MonoBehaviour
{
    [BakingVersion("stitchpunk", 2)]
    public class Baker : Baker<SelectionVisualAuthoring>
    {
        public override void Bake(SelectionVisualAuthoring authoring)
        {
            Entity ringEntity = GetEntity(TransformUsageFlags.Dynamic);
            AddComponent(ringEntity, new SelectionColor
            {
                Value = new float4(1f, 1f, 1f, 1f),
            });
            AddComponent(ringEntity, new SelectionRing { unit = Entity.Null });
        }
    }
}
