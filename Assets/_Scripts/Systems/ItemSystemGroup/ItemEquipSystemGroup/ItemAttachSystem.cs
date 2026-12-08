using Unity.Burst;
using Unity.Entities;
using Unity.Transforms;

// Parents a newly equipped item to its socket and resets its local transform so it sits at the socket origin.
// Runs after ItemEquipSystem so all equip data is final. The parenting lands at the end of the simulation group,
// so the item reaches the hand one frame after it is equipped (MT-D2).
[BurstCompile]
[UpdateInGroup(typeof(ItemEquipSystemGroup))]
[UpdateAfter(typeof(ItemEquipSystem))]
public partial struct ItemAttachSystem : ISystem
{
    [BurstCompile]
    public void OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<GameSceneTag>();
        state.RequireForUpdate<EndSimulationEntityCommandBufferSystem.Singleton>();
    }

    [BurstCompile]
    public void OnUpdate(ref SystemState state)
    {
        // A temporary buffer played back here was a structural change mid-frame, which completes every running job.
        EntityCommandBuffer endOfSimulationCommands = SystemAPI
            .GetSingleton<EndSimulationEntityCommandBufferSystem.Singleton>()
            .CreateCommandBuffer(state.WorldUnmanaged);

        state.Dependency = new ItemAttachJob { endOfSimulationCommands = endOfSimulationCommands }.Schedule(state.Dependency);
    }
}

[BurstCompile]
public partial struct ItemAttachJob : IJobEntity
{
    public EntityCommandBuffer endOfSimulationCommands;

    public void Execute(Entity itemEntity, in AttachedTo attachedTo, EnabledRefRW<AttachItemRequest> attachItemRequestEnabled)
    {
        Entity socket = attachedTo.socket;
        if (socket == Entity.Null) return;

        endOfSimulationCommands.AddComponent(itemEntity, new Parent { Value = socket });
        endOfSimulationCommands.SetComponent(itemEntity, LocalTransform.Identity);
        // Switched off now, not at playback, so the request is not handled a second time before the buffer runs.
        attachItemRequestEnabled.ValueRW = false;
    }
}
