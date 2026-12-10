using Unity.Burst;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;
using UnityEngine;

// E beside a travelling caravan (TravellingCaravans_System.md NC-D10 and owner answers 1, 3, 5). A wagon its crew have
// left is emptied on the first press and driven on the second; one parked with its crew opens their panel (trade with
// a trader, steal from anyone). Driving only: it has no work table. Getting down is CaravanBoardSystem's ExitVehicle path.
[BurstCompile]
[UpdateInGroup(typeof(WorkstationInputSystemGroup))]
[UpdateAfter(typeof(CaravanLinkSystem))]
public partial struct CaravanTakeoverSystem : ISystem
{
    // The player's Target only says "this is the nearest thing": the reins are within this reach of the wagon's side.
    private const float TakeoverReachMetres = 6f;
    // A wagon left to the player this close wins the press over whatever else is nearest: a robbed crew crowd the thief,
    // and the press would otherwise land on one of them.
    private const float AbandonedWagonWinsThePressMetres = 4.5f;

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
            float3 playerPosition = SystemAPI.GetComponent<LocalTransform>(playerEntity).Position;
            Entity targetEntity = SystemAPI.IsComponentEnabled<Target>(playerEntity)
                ? SystemAPI.GetComponent<Target>(playerEntity).entity
                : Entity.Null;
            if (!SystemAPI.HasComponent<TravellingCaravan>(targetEntity))
                targetEntity = NearestAbandonedWagonInReach(ref state, playerPosition);
            if (targetEntity == Entity.Null) continue;

            LocalTransform caravanTransform = SystemAPI.GetComponent<LocalTransform>(targetEntity);
            if (math.distance(playerPosition.xz, caravanTransform.Position.xz) > TakeoverReachMetres) continue;

            // Consumed even when refused, so the press does nothing else this frame.
            onInteractPlayerInputEnabled.ValueRW = false;

            TravellingCaravanPhase phase = SystemAPI.GetComponent<TravellingCaravan>(targetEntity).phase;
            if (phase == TravellingCaravanPhase.Parked || phase == TravellingCaravanPhase.Defending)
            {
                SystemAPI.SetComponentEnabled<CaravanShopOpen>(targetEntity, true);
                continue;
            }
            if (phase != TravellingCaravanPhase.Abandoned)
            {
                Debug.Log("This caravan still has its crew.");
                continue;
            }
            if (CaravanTheft.HasCargo(state.EntityManager, targetEntity))
            {
                CaravanTheft.MoveAllCargoToPlayer(state.EntityManager, targetEntity, playerEntity);
                Debug.Log("You emptied the caravan.");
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

    private Entity NearestAbandonedWagonInReach(ref SystemState state, float3 playerPosition)
    {
        Entity nearestWagon = Entity.Null;
        float nearestMetres = AbandonedWagonWinsThePressMetres;
        foreach ((RefRO<TravellingCaravan> travellingCaravan, RefRO<LocalTransform> wagonTransform, Entity wagonEntity)
                 in SystemAPI.Query<RefRO<TravellingCaravan>, RefRO<LocalTransform>>().WithEntityAccess())
        {
            if (travellingCaravan.ValueRO.phase != TravellingCaravanPhase.Abandoned) continue;
            float metresToWagon = math.distance(playerPosition.xz, wagonTransform.ValueRO.Position.xz);
            if (metresToWagon >= nearestMetres) continue;
            nearestMetres = metresToWagon;
            nearestWagon = wagonEntity;
        }
        return nearestWagon;
    }
}
