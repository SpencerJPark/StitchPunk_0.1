using Unity.Entities;
using Unity.Mathematics;

// Who someone at a shop is, for the panel and the prompt. shop is a travelling wagon or a ShopCounter.
public static class ShopPeople
{
    public static string NameOf(EntityManager entityManager, Entity shop, Entity person)
    {
        if (entityManager.HasComponent<HouseholdMember>(person) && entityManager.GetComponentData<HouseholdMember>(person).householdId != 0)
        {
            uint householdId = (uint)entityManager.GetComponentData<HouseholdMember>(person).householdId;
            return PersonNames.FullName(math.hash(new uint2(householdId, (uint)WorkSpotOf(entityManager, person))), householdId);
        }
        if (entityManager.HasComponent<TravellingCaravan>(shop))
        {
            uint seatSeed = math.hash(new uint2(entityManager.GetComponentData<TravellingCaravan>(shop).nameSeed, (uint)SeatOf(entityManager, shop, person)));
            return PersonNames.FullName(seatSeed, seatSeed);
        }
        return "Shopkeeper";
    }

    // "Albert Pemberton, trader"
    public static string NameAndTrade(EntityManager entityManager, Entity shop, Entity person)
    {
        return NameOf(entityManager, shop, person) + ", " + (entityManager.HasComponent<ShopCounter>(shop)
            ? entityManager.GetComponentData<ShopCounter>(shop).shopName.ToString()
            : ShopTalkLines.TradeName(entityManager.GetComponentData<TravellingCaravan>(shop).crewKind));
    }

    public static bool TradesNow(EntityManager entityManager, Entity shop)
    {
        if (entityManager.HasComponent<ShopCounter>(shop))
            return !IsForThePlayerToRun(entityManager, shop) && entityManager.GetComponentData<ShopCounter>(shop).server != Entity.Null;
        TravellingCaravan wagon = entityManager.GetComponentData<TravellingCaravan>(shop);
        return wagon.crewKind == CaravanCrewKind.Trader && wagon.phase == TravellingCaravanPhase.Parked;
    }

    // An empty shop or the player's own: no keeper and no goods on a shelf.
    public static bool IsForThePlayerToRun(EntityManager entityManager, Entity shop)
    {
        return entityManager.HasComponent<ShopCounter>(shop) && entityManager.GetComponentData<ShopCounter>(shop).owner != ShopOwner.Keeper;
    }

    private static int WorkSpotOf(EntityManager entityManager, Entity person)
    {
        return entityManager.HasComponent<Resident>(person) ? entityManager.GetComponentData<Resident>(person).workSpotId : 0;
    }

    private static int SeatOf(EntityManager entityManager, Entity wagon, Entity person)
    {
        DynamicBuffer<CaravanCrewSlot> crewSlots = entityManager.GetBuffer<CaravanCrewSlot>(wagon, true);
        for (int slotIndex = 0; slotIndex < crewSlots.Length; slotIndex++)
            if (crewSlots[slotIndex].unit == person) return slotIndex;
        return 0;
    }
}
