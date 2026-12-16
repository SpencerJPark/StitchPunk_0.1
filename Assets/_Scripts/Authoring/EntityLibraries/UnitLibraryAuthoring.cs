using Unity.Entities;
using UnityEngine;

public class UnitLibraryAuthoring : MonoBehaviour
{
    public UnitLibrarySO unitLibrary;

    [BakingVersion("stitchpunk", 2)]
    public class UnitLibraryBaker : Baker<UnitLibraryAuthoring>
    {
        public override void Bake(UnitLibraryAuthoring authoring)
        {
            Entity entity = GetEntity(TransformUsageFlags.None);

            AddComponent(entity, new UnitDataLibraryReference
            {
                library = authoring.unitLibrary
            });

            // Each UnitSO in the library becomes one DynamicBuffer element.
            // The SO is the single source of truth — no extra Inspector fields needed here.
            // Body and brain are baked as separate prefab entities so the spawner can
            // instantiate them independently (fixes IEnableableComponent bit copying
            // and enables runtime brain-swapping).
            DynamicBuffer<UnitPrefabEntry> buffer = AddBuffer<UnitPrefabEntry>(entity);
            if (authoring.unitLibrary == null) return;

            DependsOn(authoring.unitLibrary);
            if (authoring.unitLibrary.bodySackPrefab != null)
                AddComponent(entity, new BodySackPrefab { prefab = GetEntity(authoring.unitLibrary.bodySackPrefab, TransformUsageFlags.Dynamic) });

            foreach (UnitSO unitSO in authoring.unitLibrary.units)
            {
                if (unitSO == null) continue;
                buffer.Add(new UnitPrefabEntry
                {
                    unitType   = unitSO.unitType,
                    bodyPrefab  = unitSO.prefab != null
                        ? GetEntity(unitSO.prefab, TransformUsageFlags.Dynamic)
                        : Entity.Null,
                });
            }
        }
    }
}