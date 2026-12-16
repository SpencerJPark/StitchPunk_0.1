using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

public static class ShopRules
{
    public static bool IsOpenAt(float timeOfDay01, float opensAtHour, float closesAtHour)
    {
        float hour = timeOfDay01 * 24f;
        return hour >= opensAtHour && hour < closesAtHour;
    }

    // Counts up by one at the start of each day (six in the morning), like CaravanItinerarySystem's day key.
    public static int WorldDay(in WorldClock worldClock)
    {
        return worldClock.weekNumber * 7 + worldClock.dayOfWeek;
    }

    public static int TillRowOf(DynamicBuffer<TradeGoods> goodsRows)
    {
        for (int rowIndex = 0; rowIndex < goodsRows.Length; rowIndex++)
            if (goodsRows[rowIndex].resourceType == ResourceType.Currency) return rowIndex;
        return -1;
    }

    public static int ZombiePriceFor(in DynamicBuffer<ZombiePrice> prices, UnitType unitType, float health01)
    {
        if (prices.IsEmpty) return 0;
        int priceInFullHealth = prices[0].priceInFullHealth;
        for (int rowIndex = 0; rowIndex < prices.Length; rowIndex++)
            if (prices[rowIndex].unitType == unitType) priceInFullHealth = prices[rowIndex].priceInFullHealth;
        return math.max(1, (int)math.round(priceInFullHealth * math.saturate(health01)));
    }

    // Places fill outwards from the counter, one side then the other.
    public static float3 SalePlacePosition(in LocalTransform counterTransform, int placeIndex)
    {
        float metresAlong = ConstGameData.Shops.FIRST_SALE_PLACE_METRES + (placeIndex / 2) * ConstGameData.Shops.SALE_PLACE_SPACING_METRES;
        return counterTransform.Position + math.rotate(counterTransform.Rotation, new float3(placeIndex % 2 == 0 ? metresAlong : -metresAlong, 0f, 0f));
    }

    public static float3 MinderPosition(in LocalTransform counterTransform)
    {
        return counterTransform.Position - math.rotate(counterTransform.Rotation, new float3(0f, 0f, ConstGameData.Shops.MINDER_STANDS_BEHIND_METRES));
    }

    public static float3 CustomerPosition(in LocalTransform counterTransform)
    {
        return counterTransform.Position + math.rotate(counterTransform.Rotation, new float3(0f, 0f, ConstGameData.Shops.CUSTOMER_STANDS_IN_FRONT_METRES));
    }

    public static float CustomersIn(float hoursServed, bool thePlayerServes)
    {
        return hoursServed / (thePlayerServes
            ? ConstGameData.Shops.HOURS_BETWEEN_CUSTOMERS_WITH_THE_PLAYER_SERVING
            : ConstGameData.Shops.HOURS_BETWEEN_CUSTOMERS_WITH_A_ZOMBIE_IN_CHARGE);
    }
}
