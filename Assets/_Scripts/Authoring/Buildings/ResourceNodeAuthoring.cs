using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

// Trees / wreckage the player's minions gather (CampLoop Phase 4); the player also harvests them on foot (hold E).
// Also bakes the prompt text (name/verb) and the visual-step scale range read by the node feedback systems.
public class ResourceNodeAuthoring : MonoBehaviour
{
    [SearchableEnum] public ResourceType resourceType = ResourceType.Wood;
    public int amount = 10;
    public float harvestSeconds = 3f;
    public int loadPerTrip = 1;
    [Tooltip("Prompt name, e.g. Trash heap. Empty = default by resource type (Tree, Grave, Rock, Scrap).")] public string nodeName = "";
    [Tooltip("Prompt verb after [E], e.g. Pick through. Empty = default by resource type (Chop, Dig, Mine, Salvage).")] public string interactVerb = "";
    [Tooltip("Visual scale while full")] [Min(0f)] public float fullScale = ConstGameData.Feedback.NODE_DEFAULT_FULL_SCALE;
    [Tooltip("Visual scale when empty; the node steps down linearly between")] [Min(0f)] public float emptyScale = ConstGameData.Feedback.NODE_DEFAULT_EMPTY_SCALE;
    [Tooltip("Leave the emptied node in the world (stump, open grave) instead of destroying it")] public bool keepWhenEmptied;

    [BakingVersion("stitchpunk", 4)]
    public class Baker : Baker<ResourceNodeAuthoring>
    {
        public override void Bake(ResourceNodeAuthoring authoring)
        {
            Entity entity = GetEntity(TransformUsageFlags.Dynamic);
            AddComponent(entity, new ResourceNode
            {
                resourceType = authoring.resourceType,
                remaining = authoring.amount,
                harvestSeconds = authoring.harvestSeconds,
                loadPerTrip = authoring.loadPerTrip
            });
            AddComponent<PlayerInteractable>(entity);
            AddComponent(entity, new ResourceNodePresentation
            {
                nodeName = ToFixedName(authoring.nodeName),
                interactVerb = ToFixedName(authoring.interactVerb),
                fullAmount = authoring.amount,
                fullScale = authoring.fullScale,
                emptyScale = authoring.emptyScale,
                scalesRoot = (byte)(GetComponentsInChildren<HarvestedNodeVisualPartAuthoring>().Length == 0 ? 1 : 0)
            });
            // SmelterAuthoring already adds KeepWhenEmptied; adding it twice on one entity is a baking error.
            if (authoring.keepWhenEmptied && GetComponent<SmelterAuthoring>() == null)
                AddComponent<KeepWhenEmptied>(entity);
            // Only what stands in a scene; a prefab baked for spawning has none. Trees are kept by HarvestableNodeKey.
            if (authoring.gameObject.scene.IsValid() && GetComponent<HarvestableNodeAuthoring>() == null && GetComponent<SmelterAuthoring>() == null)
            {
                Vector3 position = authoring.transform.position;
                AddComponent(entity, new PlacedResourceNode
                {
                    nodeKey = math.hash(new int4(
                        (int)math.round(position.x * 10f), (int)math.round(position.y * 10f), (int)math.round(position.z * 10f), (int)authoring.resourceType)),
                });
            }
        }

        // A FixedString32Bytes holds 29 UTF-8 bytes; a longer string throws, so truncate first.
        static FixedString32Bytes ToFixedName(string text)
        {
            FixedString32Bytes result = default;
            if (string.IsNullOrEmpty(text))
                return result;
            result.CopyFromTruncated(text);
            return result;
        }
    }
}
