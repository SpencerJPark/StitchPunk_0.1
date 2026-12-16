using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

// Camps you drive away from do not last (OS-D16): other buildings are raided or burnt after about two days, sooner the farther away you
// are; a store is robbed first and lasts longer. Only ever happens out of sight. SmelterStatusPresenter says what happened on your return.
[BurstCompile]
[UpdateInGroup(typeof(BuildingsSystemGroup))]
public partial struct LeftBehindBuildingSystem : ISystem
{
    private double _nextCheckWorldSeconds;

    [BurstCompile]
    public void OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<Player>();
        state.RequireForUpdate<WorldClock>();
        state.RequireForUpdate(SystemAPI.QueryBuilder().WithAny<PlacedBuilding, BuildingRuin>().Build());
    }

    [BurstCompile]
    public void OnUpdate(ref SystemState state)
    {
        WorldClock worldClock = SystemAPI.GetSingleton<WorldClock>();
        double nowWorldSeconds = worldClock.totalWorldSeconds;
        // A loaded save can put the clock back.
        bool clockWentBack = nowWorldSeconds < _nextCheckWorldSeconds - ConstGameData.LeftBehind.CHECK_EVERY_WORLD_SECONDS;
        if (worldClock.secondsPerDay <= 0f || (nowWorldSeconds < _nextCheckWorldSeconds && !clockWentBack)) return;
        _nextCheckWorldSeconds = nowWorldSeconds + ConstGameData.LeftBehind.CHECK_EVERY_WORLD_SECONDS;

        state.CompleteDependency();
        Entity playerEntity = SystemAPI.GetSingletonEntity<Player>();
        float3 playerPosition = SystemAPI.GetComponent<LocalTransform>(playerEntity).Position;
        float3 caravanPosition = playerPosition;
        if (SystemAPI.HasComponent<PlayerWorkstationLink>(playerEntity))
        {
            Entity caravan = SystemAPI.GetComponent<PlayerWorkstationLink>(playerEntity).workstation;
            if (SystemAPI.HasComponent<LocalTransform>(caravan)) caravanPosition = SystemAPI.GetComponent<LocalTransform>(caravan).Position;
        }

        Entity ruinPrefab = SystemAPI.TryGetSingleton<BuildingRuinPrefab>(out BuildingRuinPrefab buildingRuinPrefab)
            ? buildingRuinPrefab.prefab : Entity.Null;
        BufferLookup<ResourceStack> resourceStackLookup = SystemAPI.GetBufferLookup<ResourceStack>(false);
        EntityCommandBuffer commandBuffer = new EntityCommandBuffer(Allocator.Temp);

        foreach ((RefRW<BuildingNeglect> neglect, RefRO<PlacedBuilding> placed, RefRO<LocalTransform> transform, Entity buildingEntity)
            in SystemAPI.Query<RefRW<BuildingNeglect>, RefRO<PlacedBuilding>, RefRO<LocalTransform>>().WithEntityAccess())
        {
            double worldSecondsPassed = math.max(nowWorldSeconds - neglect.ValueRO.lastCheckedWorldSeconds, 0.0);
            neglect.ValueRW.lastCheckedWorldSeconds = nowWorldSeconds;

            float metresAway = math.min(
                math.distance(playerPosition.xz, transform.ValueRO.Position.xz),
                math.distance(caravanPosition.xz, transform.ValueRO.Position.xz));
            if (metresAway <= ConstGameData.LeftBehind.NEAR_METRES)
            {
                neglect.ValueRW.neglect01 = 0f;
                if (neglect.ValueRO.newsWorldSecondsLeft > 0f)
                    neglect.ValueRW.newsWorldSecondsLeft -= (float)worldSecondsPassed;
                else
                    neglect.ValueRW.news = BuildingFate.None;
                continue;
            }

            bool isStore = SystemAPI.HasComponent<CampStore>(buildingEntity);
            float daysPassed = (float)(worldSecondsPassed / worldClock.secondsPerDay);
            neglect.ValueRW.neglect01 += daysPassed * LeftBehindRules.NeglectPerDay(metresAway, isStore) / LeftBehindRules.LifeVariation(placed.ValueRO.originCell);
            if (neglect.ValueRO.neglect01 < 1f) continue;
            neglect.ValueRW.neglect01 = 0f;

            int stockAmount = isStore ? StockIn(in resourceStackLookup, buildingEntity) : 0;
            BuildingFate fate = LeftBehindRules.NextFate(placed.ValueRO.originCell, stockAmount, neglect.ValueRO.timesRobbed);
            if (fate == BuildingFate.Robbed)
            {
                TakeShareOfStock(ref resourceStackLookup, buildingEntity);
                neglect.ValueRW.timesRobbed++;
                neglect.ValueRW.news = BuildingFate.Robbed;
                neglect.ValueRW.newsWorldSecondsLeft = ConstGameData.LeftBehind.NEWS_SHOWN_WORLD_SECONDS;
                continue;
            }

            commandBuffer.DestroyEntity(buildingEntity);
            if (ruinPrefab == Entity.Null) continue;
            Entity ruin = commandBuffer.Instantiate(ruinPrefab);
            commandBuffer.SetComponent(ruin, transform.ValueRO);
            commandBuffer.AddComponent(ruin, new BuildingRuin
            {
                definitionIndex = placed.ValueRO.definitionIndex,
                fate = fate,
                happenedWorldSeconds = nowWorldSeconds
            });
        }

        foreach ((RefRO<BuildingRuin> ruin, RefRO<LocalTransform> transform, Entity ruinEntity)
            in SystemAPI.Query<RefRO<BuildingRuin>, RefRO<LocalTransform>>().WithEntityAccess())
        {
            bool isOld = nowWorldSeconds - ruin.ValueRO.happenedWorldSeconds > ConstGameData.LeftBehind.RUIN_LASTS_DAYS * worldClock.secondsPerDay;
            if (isOld && math.distance(playerPosition.xz, transform.ValueRO.Position.xz) > ConstGameData.LeftBehind.NEAR_METRES)
                commandBuffer.DestroyEntity(ruinEntity);
        }

        commandBuffer.Playback(state.EntityManager);
        commandBuffer.Dispose();
    }

    private static int StockIn(in BufferLookup<ResourceStack> resourceStackLookup, Entity storeEntity)
    {
        if (!resourceStackLookup.TryGetBuffer(storeEntity, out DynamicBuffer<ResourceStack> stockRows)) return 0;
        int stockAmount = 0;
        for (int rowIndex = 0; rowIndex < stockRows.Length; rowIndex++) stockAmount += stockRows[rowIndex].amount;
        return stockAmount;
    }

    private static void TakeShareOfStock(ref BufferLookup<ResourceStack> resourceStackLookup, Entity storeEntity)
    {
        DynamicBuffer<ResourceStack> stockRows = resourceStackLookup[storeEntity];
        for (int rowIndex = 0; rowIndex < stockRows.Length; rowIndex++)
        {
            ResourceStack stockRow = stockRows[rowIndex];
            stockRow.amount -= LeftBehindRules.StolenFrom(stockRow.amount);
            stockRows[rowIndex] = stockRow;
        }
    }
}
