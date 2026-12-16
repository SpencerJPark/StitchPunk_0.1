using System;
using Unity.Entities;
using UnityEngine;

// One per scene that should have animals. Numbers: ConstGameData.Wildlife.
public class WildlifeAuthoring : MonoBehaviour
{
    [Serializable]
    public struct AnimalPrefab
    {
        public AnimalKind kind;
        public GameObject prefab;
    }

    public AnimalPrefab[] animals = new AnimalPrefab[0];

    [BakingVersion("stitchpunk", 1)]
    public class Baker : Baker<WildlifeAuthoring>
    {
        public override void Bake(WildlifeAuthoring authoring)
        {
            Entity entity = GetEntity(TransformUsageFlags.None);
            AddComponent(entity, new WildlifeSpawner { random = new Unity.Mathematics.Random(20261215u) });
            DynamicBuffer<WildlifePrefab> prefabs = AddBuffer<WildlifePrefab>(entity);
            for (int animalIndex = 0; animalIndex < authoring.animals.Length; animalIndex++)
            {
                if (authoring.animals[animalIndex].prefab == null) continue;
                prefabs.Add(new WildlifePrefab
                {
                    kind = authoring.animals[animalIndex].kind,
                    prefab = GetEntity(authoring.animals[animalIndex].prefab, TransformUsageFlags.Dynamic),
                });
            }
        }
    }
}
