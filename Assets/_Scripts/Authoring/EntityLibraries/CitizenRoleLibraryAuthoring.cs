using Unity.Entities;
using UnityEngine;

public class CitizenRoleLibraryAuthoring : MonoBehaviour
{
    public CitizenRoleLibrarySO library;

    [BakingVersion("stitchpunk", 1)]
    public class Baker : Baker<CitizenRoleLibraryAuthoring>
    {
        public override void Bake(CitizenRoleLibraryAuthoring authoring)
        {
            if (authoring.library == null) return;

            DependsOn(authoring.library);
            if (authoring.library.roles != null)
            {
                foreach (CitizenRoleSO role in authoring.library.roles)
                {
                    if (role != null) DependsOn(role);
                }
            }

            Entity entity = GetEntity(TransformUsageFlags.None);
            AddComponent(entity, new CitizenRoleLibraryReference { library = authoring.library });
            AddComponent(entity, new CitizenRoleLibrary());
        }
    }
}
