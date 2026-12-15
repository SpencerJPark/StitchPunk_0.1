using Unity.Entities;
using UnityEngine;

public class UnitAuthoring : MonoBehaviour {

    public UnitType unitType;

    [BakingVersion("stitchpunk", 3)]
    public class Baker : Baker<UnitAuthoring> {

        public override void Bake(UnitAuthoring authoring) {
            Entity entity = GetEntity(TransformUsageFlags.Dynamic);
            AddComponent(entity, new Unit());
            // Unit is the first stamp owner; Player, Caravan and VehicleRig bakers skip when a UnitAuthoring is on the object.
            PlayerControllerAuthoring playerController = GetComponent<PlayerControllerAuthoring>(authoring);
            float stampRadiusMetres = playerController != null
                ? playerController.bodyBlockRadius
                : ConstGameData.Grass.TRAMPLE_STAMP_DEFAULT_RADIUS_METRES * Mathf.Max(authoring.transform.lossyScale.x, authoring.transform.lossyScale.z);
            GrassTrampleStampBaking.AddDefaultStamp(this, entity, authoring, stampRadiusMetres);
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

