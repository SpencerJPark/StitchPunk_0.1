using Unity.Entities;
using UnityEngine;

public class UnitAuthoring : MonoBehaviour {

    public UnitType unitType;

    [BakingVersion("stitchpunk", 2)]
    public class Baker : Baker<UnitAuthoring> {

        public override void Bake(UnitAuthoring authoring) {
            Entity entity = GetEntity(TransformUsageFlags.Dynamic);
            AddComponent(entity, new Unit());
            GrassTrampleStampBaking.AddDefaultStamp(this, entity, authoring, GrassTrampleStampBaking.DefaultRadiusMetres * Mathf.Max(authoring.transform.lossyScale.x, authoring.transform.lossyScale.z));
            AddComponent(entity, new UnitData { unitType = authoring.unitType });
            AddComponent(entity, new UnitAction());
            
            AddComponent<Target>(entity);
            SetComponentEnabled<Target>(entity, false);

            AddComponent(entity, new LocomotionStance { stance = StanceType.Normal });

            AddComponent<NewlySpawned>(entity);
            SetComponentEnabled<NewlySpawned>(entity, false);

            AddComponent(entity, new Despawn { mode = DespawnMode.Auto });
            SetComponentEnabled<Despawn>(entity, false);
        }
    }
}

