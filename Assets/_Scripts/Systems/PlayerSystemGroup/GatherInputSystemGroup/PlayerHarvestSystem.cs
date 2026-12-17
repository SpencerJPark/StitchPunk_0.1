using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

// Holding E on a resource node harvests it; on the smelter it tends the hopper (OS-D7, OS-D11); at a store it loads the caravan, or with
// Sneak held puts goods away (OS-D37). What the player gathers goes to the caravan, then to the stores at its camp once that is full.
// On a tree (TreeFelling) it chops toward a topple instead, at the same 1 wood per PLAYER_HARVEST_SECONDS pace; on a log it
// takes the whole log straight into the ledger the moment E goes down (OS-D30, no carrying for the player yet).
// Main-thread, no [BurstCompile]: it posts toasts through the managed CommandFeedback queue.
[UpdateInGroup(typeof(GatherInputSystemGroup))]
public partial struct PlayerHarvestSystem : ISystem
{
    private EntityQuery _campStoreQuery;

    public void OnCreate(ref SystemState state)
    {
        _campStoreQuery = CampStorage.BuildStoreQuery(ref state);
    }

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
                if (!IsSomethingToHoldInteractOn(ref state, targetEntity))
                    continue;

                onInteractPlayerInputEnabled.ValueRW = false;
                harvest.ValueRW = new PlayerHarvest { node = targetEntity, timer = 0f };
                playerHarvestEnabled.ValueRW = true;
            }

            Entity nodeEntity = harvest.ValueRO.node;
            if (!interactHeldPlayerInputEnabled.ValueRO || !targetEnabled.ValueRO || targetEntity != nodeEntity
                || !IsSomethingToHoldInteractOn(ref state, nodeEntity))
            {
                playerHarvestEnabled.ValueRW = false;
                continue;
            }

            Entity holder = ResourceLedger.HolderOf(state.EntityManager, playerEntity);
            float timer = harvest.ValueRO.timer + deltaTime;
            if (SystemAPI.HasComponent<CampStore>(nodeEntity))
            {
                bool puttingAway = SystemAPI.GetComponent<InteractHeldPlayerInput>(playerEntity).putAwayHeld;
                string blocker = PlayerCargo.WhyBlocked(state.EntityManager, playerEntity, nodeEntity, puttingAway);
                if (blocker != null)
                {
                    CommandFeedback.Post(blocker);
                    playerHarvestEnabled.ValueRW = false;
                    continue;
                }
                if (timer >= ConstGameData.Gathering.STORE_TRANSFER_TICK_SECONDS)
                {
                    timer -= ConstGameData.Gathering.STORE_TRANSFER_TICK_SECONDS;
                    PlayerCargo.Move(state.EntityManager, puttingAway ? holder : nodeEntity, puttingAway ? nodeEntity : holder,
                        SystemAPI.GetComponent<CampStore>(nodeEntity).resourceType, ConstGameData.Gathering.STORE_TRANSFER_PER_TICK);
                }
                harvest.ValueRW.timer = timer;
                continue;
            }

            if (SystemAPI.HasComponent<GeneratorFuel>(nodeEntity))
            {
                if (!TendGenerator(ref state, playerEntity, holder, nodeEntity, ref timer)) playerHarvestEnabled.ValueRW = false;
                harvest.ValueRW.timer = timer;
                continue;
            }

            DynamicBuffer<ResourceChangeRequest> requests = SystemAPI.GetBuffer<ResourceChangeRequest>(holder);
            ResourceNode node = SystemAPI.GetComponent<ResourceNode>(nodeEntity);
            bool isSmelter = SystemAPI.HasComponent<Smelter>(nodeEntity);
            bool hasRoom = PlayerCargo.HasRoomForGathered(state.EntityManager, holder, _campStoreQuery, node.resourceType);
            // Chopping a tree needs no room: the wood lands on the ground as logs.
            if (!hasRoom && !isSmelter && !SystemAPI.HasComponent<TreeFelling>(nodeEntity))
            {
                CommandFeedback.Post(PlayerCargo.NoRoomMessage(node.resourceType));
                playerHarvestEnabled.ValueRW = false;
                continue;
            }

            if (isSmelter)
            {
                if (timer >= ConstGameData.Gathering.SMELTER_TEND_TICK_SECONDS)
                {
                    timer -= ConstGameData.Gathering.SMELTER_TEND_TICK_SECONDS;
                    Smelter smelter = SystemAPI.GetComponent<Smelter>(nodeEntity);
                    if (node.remaining > 0 && hasRoom)
                    {
                        node.remaining -= 1;
                        SystemAPI.SetComponent(nodeEntity, node);
                        PlayerCargo.StoreGathered(state.EntityManager, holder, _campStoreQuery, node.resourceType, 1);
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
                            CommandFeedback.Post(node.remaining > 0 ? PlayerCargo.CARAVAN_FULL_MESSAGE : "Hopper full");
                            playerHarvestEnabled.ValueRW = false;
                        }
                        else if (ore < 1)
                        {
                            CommandFeedback.Post(node.remaining > 0 ? PlayerCargo.CARAVAN_FULL_MESSAGE : "Need ore");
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
            else if (SystemAPI.HasComponent<LogPiece>(nodeEntity))
            {
                int storedWood = PlayerCargo.StoreGathered(state.EntityManager, holder, _campStoreQuery, node.resourceType, node.remaining);
                CommandFeedback.Post("+" + storedWood + " " + DisplayName(node.resourceType));
                node.remaining -= storedWood;
                SystemAPI.SetComponent(nodeEntity, node);
                if (node.remaining <= 0)
                {
                    nodesToDestroy.Add(nodeEntity);
                }
                else
                {
                    // Only part of it fitted: the rest of the log stays on the ground.
                    LogPiece log = SystemAPI.GetComponent<LogPiece>(nodeEntity);
                    log.woodAmount = node.remaining;
                    SystemAPI.SetComponent(nodeEntity, log);
                    CommandFeedback.Post(PlayerCargo.CARAVAN_FULL_MESSAGE);
                }
                playerHarvestEnabled.ValueRW = false;
            }
            else if (SystemAPI.HasComponent<TreeFelling>(nodeEntity))
            {
                TreeFelling treeFelling = SystemAPI.GetComponent<TreeFelling>(nodeEntity);
                bool choppedThrough = TreeFellingRules.AddChopAndStartToppleWhenChoppedThrough(ref treeFelling, ref node,
                    deltaTime / ConstGameData.Gathering.PLAYER_HARVEST_SECONDS, PositionOf(ref state, nodeEntity), PositionOf(ref state, playerEntity));
                SystemAPI.SetComponent(nodeEntity, treeFelling);
                if (choppedThrough)
                {
                    SystemAPI.SetComponent(nodeEntity, node);
                    playerHarvestEnabled.ValueRW = false;
                }
            }
            else if (timer >= ConstGameData.Gathering.PLAYER_HARVEST_SECONDS)
            {
                timer -= ConstGameData.Gathering.PLAYER_HARVEST_SECONDS;
                node.remaining -= 1;
                SystemAPI.SetComponent(nodeEntity, node);
                PlayerCargo.StoreGathered(state.EntityManager, holder, _campStoreQuery, node.resourceType, 1);
                CommandFeedback.Post(node.resourceType == ResourceType.Food ? "+1 Food · hold [H] to eat" : "+1 " + DisplayName(node.resourceType));
                if (node.remaining <= 0)
                {
                    playerHarvestEnabled.ValueRW = false;
                    if (!SystemAPI.HasComponent<HarvestableNodeKey>(nodeEntity) && !SystemAPI.HasComponent<KeepWhenEmptied>(nodeEntity)
                        && !SystemAPI.HasComponent<PlacedResourceNode>(nodeEntity))
                        nodesToDestroy.Add(nodeEntity);
                }
            }

            harvest.ValueRW.timer = timer;
        }

        if (nodesToDestroy.Length > 0)
            state.EntityManager.DestroyEntity(nodesToDestroy.AsArray());
        nodesToDestroy.Dispose();
    }

    // Loads a wood a tick while E is held; with Sneak held it switches the generator off or on once. False = nothing more to do here.
    private bool TendGenerator(ref SystemState state, Entity playerEntity, Entity holder, Entity generatorEntity, ref float timer)
    {
        GeneratorFuel fuel = SystemAPI.GetComponent<GeneratorFuel>(generatorEntity);
        if (SystemAPI.GetComponent<InteractHeldPlayerInput>(playerEntity).putAwayHeld)
        {
            fuel.isSwitchedOff = !fuel.isSwitchedOff;
            SystemAPI.SetComponent(generatorEntity, fuel);
            CommandFeedback.Post(fuel.isSwitchedOff ? "Generator switched off" : "Generator switched on");
            return false;
        }

        if (timer < ConstGameData.Gathering.SMELTER_TEND_TICK_SECONDS) return true;
        timer -= ConstGameData.Gathering.SMELTER_TEND_TICK_SECONDS;
        DynamicBuffer<ResourceStack> stack = SystemAPI.GetBuffer<ResourceStack>(holder);
        bool hopperIsFull = fuel.woodInHopper >= ConstGameData.Power.WOOD_GENERATOR_HOPPER_CAP;
        if (hopperIsFull || ResourceLedger.Get(in stack, ResourceType.Wood) < 1)
        {
            CommandFeedback.Post(hopperIsFull ? "Generator is full of wood" : "Need wood");
            return false;
        }

        DynamicBuffer<ResourceChangeRequest> requests = SystemAPI.GetBuffer<ResourceChangeRequest>(holder);
        ResourceLedger.QueueAdd(ref requests, ResourceType.Wood, -1);
        fuel.woodInHopper += 1;
        SystemAPI.SetComponent(generatorEntity, fuel);
        return true;
    }

    // A smelter, store or wood generator always is; any other node needs something left (a keyed stump sits at 0 until it regrows).
    private bool IsSomethingToHoldInteractOn(ref SystemState state, Entity nodeEntity)
    {
        if (!SystemAPI.Exists(nodeEntity) || SystemAPI.HasComponent<CampLootLocked>(nodeEntity)) return false;
        if (SystemAPI.HasComponent<CampStore>(nodeEntity) || SystemAPI.HasComponent<GeneratorFuel>(nodeEntity)) return true;
        if (!SystemAPI.HasComponent<ResourceNode>(nodeEntity)) return false;
        return SystemAPI.HasComponent<Smelter>(nodeEntity) || SystemAPI.GetComponent<ResourceNode>(nodeEntity).remaining > 0;
    }

    // Terrain-tile trees bake static (LocalToWorld only); everything else has a LocalTransform.
    private float3 PositionOf(ref SystemState state, Entity entity)
    {
        if (SystemAPI.HasComponent<LocalToWorld>(entity))
            return SystemAPI.GetComponent<LocalToWorld>(entity).Position;
        if (SystemAPI.HasComponent<LocalTransform>(entity))
            return SystemAPI.GetComponent<LocalTransform>(entity).Position;
        return float3.zero;
    }

    private static string DisplayName(ResourceType resourceType)
    {
        return resourceType == ResourceType.ScrapMetal ? "Scrap" : resourceType.ToString();
    }
}
