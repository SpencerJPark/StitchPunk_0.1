using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

// Goes beside WorkstationAuthoring and VehicleRigAuthoring on CaravanSim.prefab (Caravan_System.md). The art is
// part of the same prefab and bakes with it (CV-D21). A travelling (NPC) caravan has no WorkstationAuthoring.
public class CaravanAuthoring : MonoBehaviour
{
    [Tooltip("How it drives, crashes and rides, and where the driver and horse sit per facing (CV-D18).")]
    public VehicleProfileSO profile;

    [Header("Electricity (CampPower_System.md)")]
    [Tooltip("Where a wire meets the caravan while it is parked")] public Vector3 wireAttachOffset = new Vector3(1.1f, 2.6f, 0f);
    [Tooltip("The wire tool picks the caravan when the pointer is this close to its middle")] public float wirePickRadiusMetres = 2.5f;

    [Header("Points (empty = the default measured off Caravan.prefab)")]
    [Tooltip("Stand here and press E to drive. Parking puts the player back here.")]
    public Transform boardPoint;
    public Transform interiorStart;
    public Transform tailgateEdge;
    public Transform hopLanding;
    public Transform smokeBurstSpawn;
    public Transform chimneyTop;

    [Header("Doors")]
    [Tooltip("The doors a summon leaves through: held shut for a smoke burst, then slammed open, or held open for a walk-out.")]
    public DoorAuthoring[] summonExitDoors;

    [Header("Storage")]
    [Tooltip("Electricity the caravan can hold (Weather_System.md 3.3, owner 2026-12-15): a lightning rod catch fills to this.")]
    public int electricityStorageCap = 100;
    [Tooltip("Wood, scrap, ore and bodies share this much space (OS-D37), so taking one means leaving another.")]
    [Min(1)] public int sharedCargoLimit = 30;

    [Header("Summon exits (OS-D24: a unit on the ground within 0.8 s of the click, the player within 0.6 s of E)")]
    [Tooltip("Inside the back to the tailgate edge. The player's walk out after leaving the seat uses it too.")]
    public float walkOutSeconds = 0.35f;
    public float hopSeconds = 0.25f;
    public float hopArcHeight = 0.5f;
    public float shakeBeforeBurstSeconds = 0.3f;
    public float shakeBeforeBurstAmplitude = 0.05f;
    public float burstShakeSeconds = 0.3f;
    public float burstShakeAmplitude = 0.14f;
    public float smokeCoverDelaySeconds = 0.35f;
    public float smokeLingerSeconds = 1.5f;

    [BakingVersion("stitchpunk", 9)]
    public class Baker : Baker<CaravanAuthoring>
    {
        public override void Bake(CaravanAuthoring authoring)
        {
            Entity entity = GetEntity(TransformUsageFlags.Dynamic);

            AddComponent(entity, new Caravan
            {
                boardPointLocalOffset = LocalOffsetOf(authoring, authoring.boardPoint, new float3(-2.6f, 0f, 3f)),
                interiorStartLocalOffset = LocalOffsetOf(authoring, authoring.interiorStart, new float3(0f, 1.93f, -0.6f)),
                tailgateEdgeLocalOffset = LocalOffsetOf(authoring, authoring.tailgateEdge, new float3(0f, 1.93f, -2.35f)),
                hopLandingLocalOffset = LocalOffsetOf(authoring, authoring.hopLanding, new float3(0f, 0f, -3.6f)),
                smokeBurstSpawnLocalOffset = LocalOffsetOf(authoring, authoring.smokeBurstSpawn, new float3(0f, 0f, -4f)),
                chimneyTopLocalOffset = LocalOffsetOf(authoring, authoring.chimneyTop, new float3(-0.92f, 5.4f, -0.39f)),
            });
            VehicleProfileSO profile = authoring.profile;
            if (profile != null) DependsOn(profile);
            else Debug.LogWarning($"[CaravanAuthoring] {authoring.name} has no VehicleProfileSO: it can't drive.", authoring);
            if (GetComponent<UnitAuthoring>(authoring) == null && GetComponent<PlayerControllerAuthoring>(authoring) == null)
            {
                GrassTrampleStampBaking.AddDefaultStamp(this, entity, authoring, profile != null ? profile.halfWidth : 1.5f);
            }
            AddComponent(entity, new Vehicle { vehicleType = profile != null ? profile.vehicleType : VehicleType.None });
            AddComponent(entity, new CaravanDriveState());

            AddComponent(entity, new CaravanDriving { driver = Entity.Null });
            SetComponentEnabled<CaravanDriving>(entity, false);
            // CaravanLinkSystem parks it once the owner exists; until then it is neither driving nor parked.
            AddComponent<CaravanParked>(entity);
            SetComponentEnabled<CaravanParked>(entity, false);

            DynamicBuffer<CaravanSummonExitDoor> exitDoors = AddBuffer<CaravanSummonExitDoor>(entity);
            if (authoring.summonExitDoors != null)
            {
                foreach (DoorAuthoring door in authoring.summonExitDoors)
                {
                    if (door != null) exitDoors.Add(new CaravanSummonExitDoor { door = GetEntity(door, TransformUsageFlags.Dynamic) });
                }
            }
            AddComponent(entity, new CaravanShake());
            AddComponent(entity, new CaravanPresentationEvents());

            AddBuffer<CaravanRecentHit>(entity);

            AddComponent(entity, new CaravanExitTuning
            {
                walkOutSeconds = authoring.walkOutSeconds,
                hopSeconds = authoring.hopSeconds,
                hopArcHeight = authoring.hopArcHeight,
                shakeBeforeBurstSeconds = authoring.shakeBeforeBurstSeconds,
                shakeBeforeBurstAmplitude = authoring.shakeBeforeBurstAmplitude,
                burstShakeSeconds = authoring.burstShakeSeconds,
                burstShakeAmplitude = authoring.burstShakeAmplitude,
                smokeCoverDelaySeconds = authoring.smokeCoverDelaySeconds,
                smokeLingerSeconds = authoring.smokeLingerSeconds,
            });
            AddComponent(entity, new CaravanExitLine());
            AddBuffer<CaravanExitLineEntry>(entity);

            AddComponent<CaravanChimneySmoking>(entity);
            SetComponentEnabled<CaravanChimneySmoking>(entity, false);
            AddComponent<CaravanBroken>(entity);
            SetComponentEnabled<CaravanBroken>(entity, false);

            // Reachable from anywhere along the body (CV-D16), not just near the origin by the back axle.
            if (profile != null)
            {
                AddComponent(entity, new PlayerInteractableReach
                {
                    localSegmentStart = new float3(0f, 0f, profile.rearBumperLocalZ + profile.halfWidth),
                    localSegmentEnd = new float3(0f, 0f, profile.frontBumperLocalZ - profile.halfWidth),
                    radius = profile.halfWidth,
                });
            }

            // The caravan holds the ledger (CV-D5). Rows start empty; CaravanLinkSystem moves the player's stock in.
            AddBuffer<ResourceStack>(entity);
            DynamicBuffer<StorageCapacity> storageCapacities = AddBuffer<StorageCapacity>(entity);
            storageCapacities.Add(new StorageCapacity { resourceType = ResourceType.Electricity, cap = math.max(authoring.electricityStorageCap, 0) });
            storageCapacities.Add(new StorageCapacity { resourceType = CargoSpace.SHARED_LIMIT_ROW, cap = math.max(authoring.sharedCargoLimit, 1) });
            AddBuffer<ResourceChangeRequest>(entity);
            AddComponent(entity, new PowerStorage { onlyTakes = true });
            AddComponent(entity, new PowerNode
            {
                wireAttachOffset = (float3)authoring.wireAttachOffset,
                pickRadiusMetres = authoring.wirePickRadiusMetres,
            });
            AddComponent(entity, new ResourceShortfall());
            SetComponentEnabled<ResourceShortfall>(entity, false);
        }

        private float3 LocalOffsetOf(CaravanAuthoring authoring, Transform point, float3 fallbackOffset)
        {
            if (point == null) return fallbackOffset;
            DependsOn(point);
            return authoring.transform.InverseTransformPoint(point.position);
        }
    }
}
