using DotsMovementToolkit;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

// Main thread. Stops the caravan where it stands and puts the player on the ground beside the driver's seat.
public static class CaravanParking
{
    public static void ParkAndStepOut(EntityManager entityManager, Entity playerEntity, Entity caravanEntity)
    {
        entityManager.SetComponentData(caravanEntity, new CaravanDriving { driver = Entity.Null });
        entityManager.SetComponentEnabled<CaravanDriving>(caravanEntity, false);
        entityManager.SetComponentEnabled<CaravanParked>(caravanEntity, true);

        CaravanDriveState driveState = entityManager.GetComponentData<CaravanDriveState>(caravanEntity);
        driveState.forwardSpeed = 0f;
        driveState.headingTurnVelocity = 0f;
        driveState.yawRateDegrees = 0f;
        driveState.steerInput = 0f;
        entityManager.SetComponentData(caravanEntity, driveState);

        LocalTransform caravanTransform = entityManager.GetComponentData<LocalTransform>(caravanEntity);
        float3 stepOutPosition = caravanTransform.TransformPoint(entityManager.GetComponentData<Caravan>(caravanEntity).boardPointLocalOffset);
        LocalTransform playerTransform = entityManager.GetComponentData<LocalTransform>(playerEntity);
        playerTransform.Position = stepOutPosition;
        // Yaw only: the caravan body is tilted on a slope, the player is not.
        playerTransform.Rotation = quaternion.RotateY(math.radians(
            CaravanDriveMath.HeadingDegrees(math.rotate(caravanTransform.Rotation, new float3(0f, 0f, 1f)))));
        entityManager.SetComponentData(playerEntity, playerTransform);

        // The mover would otherwise walk the player back to wherever it last aimed before boarding.
        if (entityManager.HasComponent<Movement>(playerEntity))
        {
            Movement movement = entityManager.GetComponentData<Movement>(playerEntity);
            movement.targetPosition = stepOutPosition;
            entityManager.SetComponentData(playerEntity, movement);
        }
        if (entityManager.HasComponent<Gravity>(playerEntity))
        {
            Gravity gravity = entityManager.GetComponentData<Gravity>(playerEntity);
            gravity.verticalVelocity = 0f;
            entityManager.SetComponentData(playerEntity, gravity);
        }
        if (entityManager.HasComponent<CaravanDriveInput>(playerEntity)) entityManager.SetComponentData(playerEntity, new CaravanDriveInput());
    }
}
