using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

public class InteractionAuthoring : MonoBehaviour
{
    [Header("Interaction Settings")]
    public ActionType actionType;

    [Header("Player")]
    [Tooltip("Whether the player can directly target and interact with this entity.")]
    public bool playerInteractable;

    // 0 means "no spot" everywhere else, so a hash of 0 is bumped to 1.
    public static int SpotIdFor(float3 worldPosition, ActionType actionType)
    {
        int4 hashInput = new int4(
            (int)math.round(worldPosition.x * 10f),
            (int)math.round(worldPosition.y * 10f),
            (int)math.round(worldPosition.z * 10f),
            (int)actionType);
        int spotId = (int)math.hash(hashInput);
        return spotId == 0 ? 1 : spotId;
    }

    [BakingVersion("stitchpunk", 2)]
    public class Baker : Baker<InteractionAuthoring>
    {
        public override void Bake(InteractionAuthoring authoring)
        {
            Entity entity = GetEntity(TransformUsageFlags.Dynamic);
            Transform authoringTransform = GetComponent<Transform>();

            AddComponent(entity, new Interaction
            {
                action = authoring.actionType,
            });
            SetComponentEnabled<Interaction>(entity, true);

            AddComponent(entity, new InteractionSpot
            {
                spotId = SpotIdFor(authoringTransform.position, authoring.actionType),
            });

            if (authoring.playerInteractable) AddComponent(entity, new PlayerInteractable());
        }
    }
}
