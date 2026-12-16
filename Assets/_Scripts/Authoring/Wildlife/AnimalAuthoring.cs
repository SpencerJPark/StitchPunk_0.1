using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

// Root of an animal prefab. Health 0 = cannot be hit (birds: shots ignore height, so a bird with health would stop bullets from the sky).
public class AnimalAuthoring : MonoBehaviour
{
    public AnimalKind kind;
    public int health = 30;

    [BakingVersion("stitchpunk", 2)]
    public class Baker : Baker<AnimalAuthoring>
    {
        public override void Bake(AnimalAuthoring authoring)
        {
            Entity entity = GetEntity(TransformUsageFlags.Dynamic);
            AddComponent(entity, new Animal
            {
                kind = authoring.kind,
                heading = new float3(1f, 0f, 0f),
                lastSeenHealth = authoring.health,
                random = new Unity.Mathematics.Random(1u),
            });
            if (authoring.health <= 0) return;

            AddComponent(entity, new Health { healthAmount = authoring.health, healthAmountMax = authoring.health });
            AddComponent<Dead>(entity);
            SetComponentEnabled<Dead>(entity, false);

            float extraHitRadiusMetres = ConstGameData.Wildlife.TraitsOf(authoring.kind).extraHitRadiusMetres;
            if (extraHitRadiusMetres > 0f) AddComponent(entity, new ExtraHitRadius { metres = extraHitRadiusMetres });

            if (!WildlifeRules.IsPredator(authoring.kind))
            {
                AddComponent<AimAssistIgnored>(entity);
                return;
            }
            AddComponent(entity, new Faction { factionType = FactionType.Predators });
            AddComponent<Staggered>(entity);
            SetComponentEnabled<Staggered>(entity, false);
            AddComponent<ParryMarked>(entity);
            SetComponentEnabled<ParryMarked>(entity, false);
        }
    }
}
