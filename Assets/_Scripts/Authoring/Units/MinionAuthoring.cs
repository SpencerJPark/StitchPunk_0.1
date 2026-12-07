using Unity.Entities;
using UnityEngine;

// Bakes the player-controllable minion components onto a unit body entity.
// selectedVisual is a ring prefab ASSET (not a child) carrying SelectionVisualAuthoring; SelectedVisualSystem
// pools free-standing instances of it. The field keeps its old name so serialized prefabs survive.
//
// Add UndeadAuthoring separately on zombie prefabs that can also be revived.
public class MinionAuthoring : MonoBehaviour
{
    public bool startMinion;

    [Tooltip("Selection ring prefab asset with SelectionVisualAuthoring. Pooled and placed under the unit while selected.")]
    public GameObject selectedVisual;
    public float showScale;

    [BakingVersion("stitchpunk", 2)]
    public class Baker : Baker<MinionAuthoring>
    {
        public override void Bake(MinionAuthoring authoring)
        {
            Entity bodyEntity = GetEntity(TransformUsageFlags.Dynamic);

            AddComponent<Minion>(bodyEntity);
            SetComponentEnabled<Minion>(bodyEntity, authoring.startMinion);

            Entity ringPrefabEntity = authoring.selectedVisual != null
                ? GetEntity(authoring.selectedVisual, TransformUsageFlags.Dynamic)
                : Entity.Null;

            AddComponent(bodyEntity, new Selected
            {
                ringPrefab   = ringPrefabEntity,
                showScale    = authoring.showScale,
            });
            SetComponentEnabled<Selected>(bodyEntity, false);

            // Squad 0 = unassigned; set by the number keys or by joining the active squad on summon.
            AddComponent(bodyEntity, new SquadMember { squadIndex = 0 });
            AddComponent(bodyEntity, new MinionStandingOrder { type = StandingOrderType.None });
            AddComponent(bodyEntity, new MinionGatherOrder { phase = GatherPhase.None });
        }
    }
}
