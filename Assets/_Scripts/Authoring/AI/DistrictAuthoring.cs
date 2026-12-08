using System.Collections.Generic;
using Unity.Entities;
using UnityEngine;

[System.Serializable]
public struct DistrictRoleQuotaAuthoring
{
    [Tooltip("Index of the role in the Citizen Role Library asset.")]
    public int roleIndex;

    [Tooltip("How many fillers of this role the district keeps alive while the role is awake.")]
    public int wantedCount;
}

public class DistrictAuthoring : MonoBehaviour
{
    [Tooltip("Unique per district, never 0.")]
    public int districtId = 1;

    public float radiusMetres = 60f;

    [Tooltip("How big an angry mob grows here: 40 for a town, 100 or more for a city.")]
    public int mobFullSize = 40;

    public List<DistrictRoleQuotaAuthoring> roleQuotas = new List<DistrictRoleQuotaAuthoring>();

    void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(transform.position, radiusMetres);
    }

    [BakingVersion("stitchpunk", 1)]
    public class Baker : Baker<DistrictAuthoring>
    {
        public override void Bake(DistrictAuthoring authoring)
        {
            Entity entity = GetEntity(TransformUsageFlags.Dynamic);

            AddComponent(entity, new District
            {
                districtId = authoring.districtId,
                radiusMetres = authoring.radiusMetres,
                mobFullSize = authoring.mobFullSize,
            });
            AddComponent(entity, new DistrictOutrage());

            DynamicBuffer<DistrictRoleQuota> quotaBuffer = AddBuffer<DistrictRoleQuota>(entity);
            for (int quotaIndex = 0; quotaIndex < authoring.roleQuotas.Count; quotaIndex++)
            {
                DistrictRoleQuotaAuthoring entry = authoring.roleQuotas[quotaIndex];
                quotaBuffer.Add(new DistrictRoleQuota
                {
                    roleIndex = (byte)entry.roleIndex,
                    authoredCount = entry.wantedCount,
                    wantedCount = entry.wantedCount,
                    liveCount = 0,
                });
            }
        }
    }
}
