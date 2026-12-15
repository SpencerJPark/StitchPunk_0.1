using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Transforms;

// A dead raider drops one salvage pile, exactly once (SalvageDropped marks it done).
[BurstCompile]
[UpdateInGroup(typeof(HealthSystemGroup))]
public partial struct SalvageDropSystem : ISystem
{
    [BurstCompile]
    public void OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<GatheringPrefabs>();
    }

    [BurstCompile]
    public void OnUpdate(ref SystemState state)
    {
        Entity prefab = SystemAPI.GetSingleton<GatheringPrefabs>().salvagePilePrefab;
        if (prefab == Entity.Null) return;

        LocalTransform prefabTransform = SystemAPI.GetComponent<LocalTransform>(prefab);
        ResourceNode prefabNode = SystemAPI.GetComponent<ResourceNode>(prefab);
        prefabNode.resourceType = ResourceType.ScrapMetal;
        prefabNode.remaining = ConstGameData.Gathering.SALVAGE_SCRAP_PER_RAIDER;

        EntityCommandBuffer commandBuffer = new EntityCommandBuffer(Allocator.Temp);
        foreach ((RefRO<LocalTransform> raiderTransform, Entity raider) in
                 SystemAPI.Query<RefRO<LocalTransform>>().WithAll<RaidAttacker, Dead>().WithNone<SalvageDropped>().WithEntityAccess())
        {
            Entity pile = commandBuffer.Instantiate(prefab);
            LocalTransform pileTransform = prefabTransform;
            pileTransform.Position = raiderTransform.ValueRO.Position;
            commandBuffer.SetComponent(pile, pileTransform);
            commandBuffer.SetComponent(pile, prefabNode);
            commandBuffer.AddComponent<SalvageDropped>(raider);
        }
        commandBuffer.Playback(state.EntityManager);
        commandBuffer.Dispose();
    }
}
