using Unity.Entities;
using UnityEngine;

[RequireComponent(typeof(PowerNodeAuthoring))]
public class PowerConsumerAuthoring : MonoBehaviour
{
    [Tooltip("How much it draws and how early it is switched off when there is too little: PowerRules")] public PowerUse use = PowerUse.Smelter;

    [BakingVersion("stitchpunk", 1)]
    public class Baker : Baker<PowerConsumerAuthoring>
    {
        public override void Bake(PowerConsumerAuthoring authoring)
        {
            Entity entity = GetEntity(TransformUsageFlags.Dynamic);
            AddComponent(entity, new PowerConsumer { use = authoring.use });
            if (authoring.use == PowerUse.BodyCooler) AddComponent(entity, new BodyCooler());
        }
    }
}
