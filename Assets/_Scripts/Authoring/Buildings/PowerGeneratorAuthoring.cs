using Unity.Entities;
using UnityEngine;

[RequireComponent(typeof(PowerNodeAuthoring))]
public class PowerGeneratorAuthoring : MonoBehaviour
{
    public GeneratorKind kind = GeneratorKind.Wood;
    [Tooltip("The wheel or blades. Turns about its own z axis while electricity is made")] public Transform turningPart;

    [BakingVersion("stitchpunk", 1)]
    public class Baker : Baker<PowerGeneratorAuthoring>
    {
        public override void Bake(PowerGeneratorAuthoring authoring)
        {
            Entity entity = GetEntity(TransformUsageFlags.Dynamic);
            AddComponent(entity, new PowerGenerator { kind = authoring.kind });
            if (authoring.kind == GeneratorKind.Wood)
            {
                AddComponent(entity, new GeneratorFuel());
                AddComponent<PlayerInteractable>(entity); // E loads wood
                AddComponent(entity, new LoopingSound { type = SoundType.FireCrackle, volumeMul = 0.9f, pitchMul = 0.75f });
                SetComponentEnabled<LoopingSound>(entity, false);
            }
            if (authoring.turningPart != null)
            {
                AddComponent(entity, new GeneratorSpin
                {
                    turningPart = GetEntity(authoring.turningPart, TransformUsageFlags.Dynamic),
                    fullPerMinute = PowerRules.FullOutputPerMinute(authoring.kind),
                });
            }
        }
    }
}
