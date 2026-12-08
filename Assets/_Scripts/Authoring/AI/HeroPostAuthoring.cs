using Unity.Entities;
using UnityEngine;

public class HeroPostAuthoring : MonoBehaviour
{
    public DistrictAuthoring district;

    [Tooltip("The house door this post's household lives behind. That object needs an InteractionAuthoring and a PopulationDoorAuthoring.")]
    public InteractionAuthoring homeDoor;

    public int roleIndex;

    [Tooltip("The role of everyone in the household except the post holder, for example the idler.")]
    public int familyRoleIndex;

    public int minimumFamilySize = 1;
    public int maximumFamilySize = 4;

    [BakingVersion("stitchpunk", 1)]
    public class Baker : Baker<HeroPostAuthoring>
    {
        public override void Bake(HeroPostAuthoring authoring)
        {
            Entity entity = GetEntity(TransformUsageFlags.Dynamic);

            int districtId = 0;
            if (authoring.district != null)
            {
                DependsOn(authoring.district);
                districtId = authoring.district.districtId;
            }

            int homeSpotId = 0;
            Entity homeDoorEntity = Entity.Null;
            if (authoring.homeDoor != null)
            {
                DependsOn(authoring.homeDoor);
                Transform homeDoorTransform = GetComponent<Transform>(authoring.homeDoor);
                homeSpotId = InteractionAuthoring.SpotIdFor(homeDoorTransform.position, authoring.homeDoor.actionType);
                homeDoorEntity = GetEntity(authoring.homeDoor, TransformUsageFlags.Dynamic);
            }

            AddComponent(entity, new HeroPost
            {
                roleIndex = (byte)authoring.roleIndex,
                familyRoleIndex = (byte)authoring.familyRoleIndex,
                districtId = districtId,
                homeSpotId = homeSpotId,
                homeDoorEntity = homeDoorEntity,
                minimumFamilySize = authoring.minimumFamilySize,
                maximumFamilySize = authoring.maximumFamilySize,
            });
        }
    }
}
