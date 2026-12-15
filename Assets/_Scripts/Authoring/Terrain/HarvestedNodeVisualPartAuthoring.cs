using Unity.Entities;
using UnityEngine;

// Put on a render child of any ResourceNodeAuthoring (tree stump, open grave), not only keyed trees: the whole mesh (off) or the emptied mesh (on).
public class HarvestedNodeVisualPartAuthoring : MonoBehaviour
{
    [Tooltip("On = this part appears only after the tree is cut (the stump); off = it disappears when cut")]
    public bool showWhenStump;

    [BakingVersion("stitchpunk", 2)]
    public class Baker : Baker<HarvestedNodeVisualPartAuthoring>
    {
        public override void Bake(HarvestedNodeVisualPartAuthoring authoring)
        {
            Entity partEntity = GetEntity(TransformUsageFlags.Dynamic);
            Component nodeAuthoring = GetComponentInParent<HarvestableNodeAuthoring>();
            if (nodeAuthoring == null)
            {
                nodeAuthoring = GetComponentInParent<ResourceNodeAuthoring>();
            }

            if (nodeAuthoring == null)
            {
                return;
            }

            Entity nodeEntity = GetEntity(nodeAuthoring, TransformUsageFlags.Dynamic);
            AddComponent(partEntity, new HarvestedNodeVisualPart
            {
                node = nodeEntity,
                showWhenStump = (byte)(authoring.showWhenStump ? 1 : 0)
            });
        }
    }
}
