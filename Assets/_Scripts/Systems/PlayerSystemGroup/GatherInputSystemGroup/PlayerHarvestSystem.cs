using Unity.Collections;
using Unity.Entities;

// Holding E on a resource node harvests it; on the smelter it tends the hopper (OS-D7, OS-D11).
// Main-thread, no [BurstCompile]: it posts toasts through the managed CommandFeedback queue.
[UpdateInGroup(typeof(GatherInputSystemGroup))]
public partial struct PlayerHarvestSystem : ISystem
{
    public void OnUpdate(ref SystemState state)
    {
        float deltaTime = SystemAPI.Time.DeltaTime;
        NativeList<Entity> nodesToDestroy = new NativeList<Entity>(Allocator.Temp);

        foreach ((EnabledRefRW<OnInteractPlayerInput> onInteractPlayerInputEnabled, RefRO<Target> target, EnabledRefRO<Target> targetEnabled,
                  EnabledRefRO<InteractHeldPlayerInput> interactHeldPlayerInputEnabled, RefRW<PlayerHarvest> harvest, EnabledRefRW<PlayerHarvest> playerHarvestEnabled, Entity playerEntity)
            in SystemAPI.Query<EnabledRefRW<OnInteractPlayerInput>, RefRO<Target>, EnabledRefRO<Target>,
                               EnabledRefRO<InteractHeldPlayerInput>, RefRW<PlayerHarvest>, EnabledRefRW<PlayerHarvest>>()
                .WithAll<Player>()
                .WithOptions(EntityQueryOptions.IgnoreComponentEnabledState)
                .WithEntityAccess())
        {
            Entity targetEntity = target.ValueRO.entity;

            if (!playerHarvestEnabled.ValueRO)
            {
                if (!onInteractPlayerInputEnabled.ValueRO || !targetEnabled.ValueRO)
                    continue;
                if (!IsHarvestableOrSmelter(ref state, targetEntity))
                    continue;

                onInteractPlayerInputEnabled.ValueRW = false;
                harvest.ValueRW = new PlayerHarvest { node = targetEntity, timer = 0f };
                playerHarvestEnabled.ValueRW = true;
            }

            Entity nodeEntity = harvest.ValueRO.node;
            if (!interactHeldPlayerInputEnabled.ValueRO || !targetEnabled.ValueRO || targetEntity != nodeEntity
                || !IsHarvestableOrSmelter(ref state, nodeEntity))
            {
                playerHarvestEnabled.ValueRW = false;
                continue;
            }

            Entity holder = ResourceLedger.HolderOf(state.EntityManager, playerEntity);
            DynamicBuffer<ResourceChangeRequest> requests = SystemAPI.GetBuffer<ResourceChangeRequest>(holder);
            ResourceNode node = SystemAPI.GetComponent<ResourceNode>(nodeEntity);
            float timer = harvest.ValueRO.timer + deltaTime;

            if (SystemAPI.HasComponent<Smelter>(nodeEntity))
            {
                if (timer >= ConstGameData.Gathering.SMELTER_TEND_TICK_SECONDS)
                {
                    timer -= ConstGameData.Gathering.SMELTER_TEND_TICK_SECONDS;
                    Smelter smelter = SystemAPI.GetComponent<Smelter>(nodeEntity);
                    if (node.remaining > 0)
                    {
                        node.remaining -= 1;
                        SystemAPI.SetComponent(nodeEntity, node);
                        ResourceLedger.QueueAdd(ref requests, node.resourceType, 1);
                        CommandFeedback.Post("+1 " + DisplayName(node.resourceType));
                    }
                    else
                    {
                        DynamicBuffer<ResourceStack> stack = SystemAPI.GetBuffer<ResourceStack>(holder);
                        int ore = ResourceLedger.Get(in stack, ResourceType.Ore);
                        int wood = ResourceLedger.Get(in stack, ResourceType.Wood);
                        if (smelter.oreInHopper >= ConstGameData.Gathering.SMELTER_HOPPER_CAP
                            || smelter.woodInHopper >= ConstGameData.Gathering.SMELTER_HOPPER_CAP)
                        {
                            CommandFeedback.Post("Hopper full");
                            playerHarvestEnabled.ValueRW = false;
                        }
                        else if (ore < 1)
                        {
                            CommandFeedback.Post("Need ore");
                            playerHarvestEnabled.ValueRW = false;
                        }
                        else if (wood < 1)
                        {
                            CommandFeedback.Post("Need wood");
                            playerHarvestEnabled.ValueRW = false;
                        }
                        else
                        {
                            ResourceLedger.QueueAdd(ref requests, ResourceType.Ore, -1);
                            ResourceLedger.QueueAdd(ref requests, ResourceType.Wood, -1);
                            smelter.oreInHopper += 1;
                            smelter.woodInHopper += 1;
                            SystemAPI.SetComponent(nodeEntity, smelter);
                            CommandFeedback.Post("Loaded ore + wood");
                        }
                    }
                }
            }
            else if (timer >= ConstGameData.Gathering.PLAYER_HARVEST_SECONDS)
            {
                timer -= ConstGameData.Gathering.PLAYER_HARVEST_SECONDS;
                node.remaining -= 1;
                SystemAPI.SetComponent(nodeEntity, node);
                ResourceLedger.QueueAdd(ref requests, node.resourceType, 1);
                CommandFeedback.Post("+1 " + DisplayName(node.resourceType));
                if (node.remaining <= 0)
                {
                    playerHarvestEnabled.ValueRW = false;
                    if (!SystemAPI.HasComponent<HarvestableNodeKey>(nodeEntity) && !SystemAPI.HasComponent<KeepWhenEmptied>(nodeEntity))
                        nodesToDestroy.Add(nodeEntity);
                }
            }

            harvest.ValueRW.timer = timer;
        }

        if (nodesToDestroy.Length > 0)
            state.EntityManager.DestroyEntity(nodesToDestroy.AsArray());
        nodesToDestroy.Dispose();
    }

    // A smelter is always tendable; any other node needs something left (a keyed stump sits at 0 until it regrows).
    private bool IsHarvestableOrSmelter(ref SystemState state, Entity nodeEntity)
    {
        if (!SystemAPI.Exists(nodeEntity) || SystemAPI.HasComponent<CampLootLocked>(nodeEntity)) return false;
        if (!SystemAPI.HasComponent<ResourceNode>(nodeEntity)) return false;
        return SystemAPI.HasComponent<Smelter>(nodeEntity) || SystemAPI.GetComponent<ResourceNode>(nodeEntity).remaining > 0;
    }

    private static string DisplayName(ResourceType resourceType)
    {
        return resourceType == ResourceType.ScrapMetal ? "Scrap" : resourceType.ToString();
    }
}
