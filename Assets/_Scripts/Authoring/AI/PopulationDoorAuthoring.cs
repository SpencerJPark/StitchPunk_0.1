using Unity.Entities;
using UnityEngine;

public class PopulationDoorAuthoring : MonoBehaviour
{
    [Tooltip("The district this door belongs to. Empty bakes districtId 0.")]
    public DistrictAuthoring district;

    public UnitType unitType = UnitType.MaleCitizen;
    public float spawnScatterMetres = 1.5f;

    [BakingVersion("stitchpunk", 1)]
    public class Baker : Baker<PopulationDoorAuthoring>
    {
        public override void Bake(PopulationDoorAuthoring authoring)
        {
            Entity entity = GetEntity(TransformUsageFlags.Dynamic);

            int districtId = 0;
            if (authoring.district != null)
            {
                DependsOn(authoring.district);
                districtId = authoring.district.districtId;
            }

            AddComponent(entity, new PopulationDoor { districtId = districtId });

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
