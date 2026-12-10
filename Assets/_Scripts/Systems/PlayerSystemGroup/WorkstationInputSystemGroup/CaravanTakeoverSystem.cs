using Unity.Burst;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;
using UnityEngine;

// E beside an abandoned travelling caravan takes the reins (TravellingCaravans_System.md NC-D10): only a wagon with no
// crew left, and only to drive, since it has no work table. Getting down again is CaravanBoardSystem's ExitVehicle path,
// which works on any caravan. NPCs never take a wagon back, so the phase stays Abandoned.
[BurstCompile]
[UpdateInGroup(typeof(WorkstationInputSystemGroup))]
[UpdateAfter(typeof(CaravanLinkSystem))]
public partial struct CaravanTakeoverSystem : ISystem
{
    // The player's Target only says "this is the nearest thing": the reins are within this reach of the wagon's side.
    private const float TakeoverReachMetres = 6f;

    [BurstCompile]
    public void OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<TravellingCaravan>();
    }

    [BurstCompile]
    public void OnUpdate(ref SystemState state)
    {
        foreach ((
            RefRW<DrivingCaravan> drivingCaravan,
            EnabledRefRW<DrivingCaravan> drivingCaravanEnabled,
            EnabledRefRW<OnInteractPlayerInput> onInteractPlayerInputEnabled,
            EnabledRefRO<WorkstationMounted> workstationMountedEnabled,
            Entity playerEntity)
            in SystemAPI.Query<
                RefRW<DrivingCaravan>,
                EnabledRefRW<DrivingCaravan>,
                EnabledRefRW<OnInteractPlayerInput>,
                EnabledRefRO<WorkstationMounted>>()
                .WithAll<Player>()
                .WithOptions(EntityQueryOptions.IgnoreComponentEnabledState)
                .WithEntityAccess())
        {
            if (drivingCaravanEnabled.ValueRO || !onInteractPlayerInputEnabled.ValueRO || workstationMountedEnabled.ValueRO) continue;
            // Only on the frame E is pressed: the lookups below read other entities.
            state.CompleteDependency();
            if (!SystemAPI.IsComponentEnabled<Target>(playerEntity)) continue;

            Entity targetEntity = SystemAPI.GetComponent<Target>(playerEntity).entity;
            if (!SystemAPI.HasComponent<TravellingCaravan>(targetEntity)) continue;

            LocalTransform caravanTransform = SystemAPI.GetComponent<LocalTransform>(targetEntity);
            float3 playerPosition = SystemAPI.GetComponent<LocalTransform>(playerEntity).Position;
            if (math.distance(playerPosition.xz, caravanTransform.Position.xz) > TakeoverReachMetres) continue;

            // Consumed even when refused, so the press does nothing else this frame.
            onInteractPlayerInputEnabled.ValueRW = false;

            if (SystemAPI.GetComponent<TravellingCaravan>(targetEntity).phase != TravellingCaravanPhase.Abandoned)
            {
                Debug.Log("This caravan still has its crew.");
                continue;
            }
            if (SystemAPI.IsComponentEnabled<CaravanBroken>(targetEntity))
            {
                Debug.Log("This caravan is wrecked.");
                continue;
            }

            drivingCaravan.ValueRW = new DrivingCaravan { caravan = targetEntity };
            drivingCaravanEnabled.ValueRW = true;
            SystemAPI.SetComponent(targetEntity, new CaravanDriving { driver = playerEntity });
            SystemAPI.SetComponentEnabled<CaravanDriving>(targetEntity, true);
            SystemAPI.SetComponentEnabled<CaravanParked>(targetEntity, false);
            // Start heading the way the body already faces, or the first frame would swing it toward world +Z.
            SystemAPI.SetComponent(targetEntity, new CaravanDriveState
            {
                headingDegrees = CaravanDriveMath.HeadingDegrees(math.rotate(caravanTransform.Rotation, new float3(0f, 0f, 1f))),
                wheelSpinRadians = SystemAPI.GetComponent<CaravanDriveState>(targetEntity).wheelSpinRadians,
            });
            SystemAPI.SetComponent(playerEntity, new CaravanDriveInput());
        }
    }
}
