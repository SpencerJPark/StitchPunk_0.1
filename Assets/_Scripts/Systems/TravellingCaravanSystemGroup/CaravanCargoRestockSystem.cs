using Unity.Burst;
using Unity.Entities;

// Owner answer (TravellingCaravans_System.md section 0, answer 5): a wagon refills what it set out with at a town or city stop.
[BurstCompile]
[UpdateInGroup(typeof(TravellingCaravanSystemGroup))]
[UpdateAfter(typeof(CaravanItinerarySystem))]
public partial struct CaravanCargoRestockSystem : ISystem
{
    [BurstCompile]
    public void OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<TravellingCaravan>();
    }

    [BurstCompile]
    public void OnUpdate(ref SystemState state)
    {
        ComponentLookup<CaravanStopZone> stopZoneLookup = SystemAPI.GetComponentLookup<CaravanStopZone>(true);

        foreach ((RefRW<TravellingCaravan> travellingCaravan, DynamicBuffer<TradeGoods> cargoRows, DynamicBuffer<TradeGoodsStock> stockRows)
                 in SystemAPI.Query<RefRW<TravellingCaravan>, DynamicBuffer<TradeGoods>, DynamicBuffer<TradeGoodsStock>>())
        {
            if (travellingCaravan.ValueRO.phase != TravellingCaravanPhase.Parked)
            {
                continue;
            }
            if (travellingCaravan.ValueRO.cargoRestockedForStopStartedWorldSeconds == travellingCaravan.ValueRO.phaseStartedWorldSeconds)
            {
                continue;
            }
            if (!stopZoneLookup.TryGetComponent(travellingCaravan.ValueRO.occupiedZone, out CaravanStopZone stopZone))
            {
                continue;
            }
            if (stopZone.kind != CaravanStopZoneKind.TownParking && stopZone.kind != CaravanStopZoneKind.CityParking)
            {
                continue;
            }

            DynamicBuffer<TradeGoods> restockedCargoRows = cargoRows;
            for (int stockIndex = 0; stockIndex < stockRows.Length; stockIndex++)
            {
                TradeGoodsStock stockRow = stockRows[stockIndex];
                bool foundCargoRow = false;
                for (int cargoIndex = 0; cargoIndex < restockedCargoRows.Length; cargoIndex++)
                {
                    if (restockedCargoRows[cargoIndex].resourceType != stockRow.resourceType)
                    {
                        continue;
                    }
                    foundCargoRow = true;
                    if (restockedCargoRows[cargoIndex].amount < stockRow.amount)
                    {
                        TradeGoods cargoRow = restockedCargoRows[cargoIndex];
                        cargoRow.amount = stockRow.amount;
                        restockedCargoRows[cargoIndex] = cargoRow;
                    }
                    break;
                }

                if (!foundCargoRow)
                {
                    restockedCargoRows.Add(new TradeGoods
                    {
                        resourceType = stockRow.resourceType,
                        amount = stockRow.amount,
                        priceToBuyOne = stockRow.priceToBuyOne,
                        pricePaidForOne = stockRow.pricePaidForOne
                    });
                }
            }

            travellingCaravan.ValueRW.cargoRestockedForStopStartedWorldSeconds = travellingCaravan.ValueRO.phaseStartedWorldSeconds;
        }
    }
}
