using Unity.Entities;
using UnityEngine;

// Goes on a story character who sells for a shop: an Event node with DialogueIds.Events.OpenShop in their conversation opens its goods.
// The shop's counter must be in the same subscene.
public class ShopLinkAuthoring : MonoBehaviour
{
    public ShopCounterAuthoring shopCounter;

    [BakingVersion("stitchpunk", 1)]
    public class Baker : Baker<ShopLinkAuthoring>
    {
        public override void Bake(ShopLinkAuthoring authoring)
        {
            if (authoring.shopCounter == null) return;
            InteractionAuthoring workPost = GetComponent<InteractionAuthoring>(authoring.shopCounter);
            Transform counterTransform = GetComponent<Transform>(authoring.shopCounter);
            if (workPost == null) return;

            AddComponent(GetEntity(TransformUsageFlags.Dynamic), new ShopLink
            {
                counterSpotId = InteractionAuthoring.SpotIdFor(counterTransform.position, workPost.actionType),
            });
        }
    }
}
