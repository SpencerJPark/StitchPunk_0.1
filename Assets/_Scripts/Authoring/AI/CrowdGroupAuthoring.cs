using Unity.Entities;
using UnityEngine;

public class CrowdGroupAuthoring : MonoBehaviour
{
    [Tooltip("Unique per group, never 0.")]
    public int groupId = 1;

    public int memberCount = 6;

    [Tooltip("Index in the Citizen Role Library; the group follows this role's schedule.")]
    public int roleIndex;

    public UnitType unitType = UnitType.MaleCitizen;
    public float spawnScatterMetres = 2f;

    [BakingVersion("stitchpunk", 1)]
    public class Baker : Baker<CrowdGroupAuthoring>
    {
        public override void Bake(CrowdGroupAuthoring authoring)
        {
            Entity entity = GetEntity(TransformUsageFlags.Dynamic);

            AddComponent(entity, new CrowdGroup
            {
                groupId = authoring.groupId,
                memberCount = authoring.memberCount,
                roleIndex = (byte)authoring.roleIndex,
            });

            AddComponent(entity, new UnitSpawner
            {
                unitType = authoring.unitType,
                spawnCount = 0,
                range = authoring.spawnScatterMetres,
            });
            SetComponentEnabled<UnitSpawner>(entity, false);
        }
    }
}
