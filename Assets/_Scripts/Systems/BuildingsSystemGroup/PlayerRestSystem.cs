using Unity.Collections;
using Unity.Entities;

// PC-Q6 heal only: WorldClock has no hour advance (only a whole-day skip with day/week signals), so the clock is untouched.
[UpdateInGroup(typeof(BuildingsSystemGroup))]
[RequireMatchingQueriesForUpdate]
public partial struct PlayerRestSystem : ISystem
{
    public void OnUpdate(ref SystemState state)
    {
        NativeList<Entity> requestingWorkstations = new NativeList<Entity>(Allocator.Temp);
        foreach ((RefRO<RestRequest> _, Entity workstationEntity)
                 in SystemAPI.Query<RefRO<RestRequest>>().WithEntityAccess())
        {
            requestingWorkstations.Add(workstationEntity);
        }

        for (int workstationIndex = 0; workstationIndex < requestingWorkstations.Length; workstationIndex++)
        {
            Entity workstationEntity = requestingWorkstations[workstationIndex];
            // Disabled first so an early skip below can never leave the request re-firing every frame.
            SystemAPI.SetComponentEnabled<RestRequest>(workstationEntity, false);

            Entity ownerPlayer = SystemAPI.GetComponent<Workstation>(workstationEntity).ownerPlayer;
            if (ownerPlayer == Entity.Null || !SystemAPI.HasComponent<Health>(ownerPlayer)) continue;

            RefRW<Health> playerHealth = SystemAPI.GetComponentRW<Health>(ownerPlayer);
            if (playerHealth.ValueRO.healthAmount <= 0) continue;
            playerHealth.ValueRW.healthAmount = playerHealth.ValueRO.healthAmountMax;
        }
    }
}
