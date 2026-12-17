using Unity.Entities;
using UnityEngine;

// On the pile raiders and wrecked rival stations drop, so a save can tell it from a scrap heap placed in the scene.
public class SalvagePileAuthoring : MonoBehaviour
{
    [BakingVersion("stitchpunk", 1)]
    public class Baker : Baker<SalvagePileAuthoring>
    {
        public override void Bake(SalvagePileAuthoring authoring)
        {
            AddComponent<SalvagePile>(GetEntity(TransformUsageFlags.Dynamic));
        }
    }
}
