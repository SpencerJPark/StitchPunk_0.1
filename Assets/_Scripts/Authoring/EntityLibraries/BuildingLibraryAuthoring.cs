using Unity.Entities;
using UnityEngine;

public class BuildingLibraryAuthoring : MonoBehaviour
{
    public BuildingLibrarySO library;

    [BakingVersion("stitchpunk", 2)]
    public class Baker : Baker<BuildingLibraryAuthoring>
    {
        public override void Bake(BuildingLibraryAuthoring authoring)
        {
            if (authoring.library == null) return;

            DependsOn(authoring.library);

            Entity entity = GetEntity(TransformUsageFlags.None);
            AddComponent(entity, new BuildingLibraryReference { library = authoring.library });
            AddComponent(entity, new BuildingLibrary());

            if (authoring.library.ruinPrefab != null)
                AddComponent(entity, new BuildingRuinPrefab { prefab = GetEntity(authoring.library.ruinPrefab, TransformUsageFlags.Dynamic) });

            DynamicBuffer<BuildingPrefabEntry> prefabEntries = AddBuffer<BuildingPrefabEntry>(entity);
            BuildingDefinitionSO[] definitions = authoring.library.definitions;
            int definitionCount = definitions != null ? definitions.Length : 0;
            for (int definitionIndex = 0; definitionIndex < definitionCount; definitionIndex++)
            {
                BuildingDefinitionSO definition = definitions[definitionIndex];
                Entity prefabEntity = Entity.Null;
                if (definition != null)
                {
                    DependsOn(definition);
                    if (definition.prefab != null)
                        prefabEntity = GetEntity(definition.prefab, TransformUsageFlags.Dynamic);
                }
                prefabEntries.Add(new BuildingPrefabEntry { prefab = prefabEntity });
            }
        }
    }
}
