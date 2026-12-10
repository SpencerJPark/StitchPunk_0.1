using DotsMovementToolkit;
using Unity.Burst;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

// Passengers of an NPC caravan ride hidden inside it (TravellingCaravans_System.md NC-D6). This keeps each body at the
// wagon's interior point so it is where the wagon is when it steps out, and so anything hunting it finds the wagon.
// The driver is placed on the seat by CaravanDriveSystem.
[BurstCompile]
[UpdateInGroup(typeof(MovementExecutionSystemGroup))]
[UpdateAfter(typeof(CaravanDriveSystem))]
public partial struct CaravanPassengerRideSystem : ISystem
{
    [BurstCompile]
    public void OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<CaravanCrewMember>();
    }

    [BurstCompile]
    public void OnUpdate(ref SystemState state)
    {
        state.Dependency = new CaravanPassengerRideJob
        {
            localTransformLookup = SystemAPI.GetComponentLookup<LocalTransform>(true),
            caravanLookup = SystemAPI.GetComponentLookup<Caravan>(true),
        }.Schedule(state.Dependency);
    }
}

// Enabled state is ignored for the query: a passenger seated on an unloaded tile has Movement and Gravity switched off
// by the abstract tier, and must still ride with the wagon.
[BurstCompile]
[WithOptions(EntityQueryOptions.IgnoreComponentEnabledState)]
public partial struct CaravanPassengerRideJob : IJobEntity
{
    // Reads the wagon's pose while this job writes the passenger's own LocalTransform; single-threaded, and a passenger is never a wagon.
    [ReadOnly, NativeDisableContainerSafetyRestriction] public ComponentLookup<LocalTransform> localTransformLookup;
    [ReadOnly] public ComponentLookup<Caravan> caravanLookup;

    private void Execute(ref LocalTransform passengerTransform, ref Movement movement, ref Gravity gravity, in CaravanCrewMember crewMember,
        EnabledRefRO<CaravanCrewMember> caravanCrewMemberEnabled)
    {
        if (!caravanCrewMemberEnabled.ValueRO || crewMember.isDriver) return;
        if (!caravanLookup.HasComponent(crewMember.caravan) || !localTransformLookup.HasComponent(crewMember.caravan)) return;

        LocalTransform caravanTransform = localTransformLookup[crewMember.caravan];
        float3 interiorPoint = caravanTransform.TransformPoint(caravanLookup[crewMember.caravan].interiorStartLocalOffset);
        passengerTransform.Position = interiorPoint;
        movement.targetPosition = interiorPoint;
        gravity.verticalVelocity = 0f;
    }
}
