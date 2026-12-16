using Unity.Mathematics;

// What the people of a parked wagon say in CaravanShopUI. Placeholder words until the owner writes their own.
public static class CaravanTalkLines
{
    public static string SpeakerName(CaravanCrewKind crewKind)
    {
        return crewKind == CaravanCrewKind.Trader ? "Trader" : "Traveller";
    }

    public static string Greeting(CaravanCrewKind crewKind, float timeOfDay01)
    {
        string hello = timeOfDay01 < 0.25f || timeOfDay01 >= 0.75f ? "Evening." : timeOfDay01 < 0.5f ? "Morning." : "Afternoon.";
        return crewKind == CaravanCrewKind.Trader
            ? hello + " Buying or selling? I do both."
            : hello + " We've nothing to sell, we're only passing through.";
    }

    public static string Leaving(double leavesAtWorldSeconds, double nowWorldSeconds, float secondsPerDay)
    {
        // Never set where no CaravanItinerarySystem runs: the wagon is there for good.
        if (leavesAtWorldSeconds <= 0d) return "Not planning to. This spot suits us.";
        int hoursLeft = (int)math.round((leavesAtWorldSeconds - nowWorldSeconds) / math.max(1f, secondsPerDay) * 24d);
        if (hoursLeft < 1) return "Any minute now. Be quick if you want something.";
        return hoursLeft == 1 ? "In about an hour." : "In about " + hoursLeft + " hours.";
    }

    public static string AskedForGoods(bool hasGoodsToSell)
    {
        return hasGoodsToSell ? "Have a look. Prices are as marked." : "I'm cleaned out, but I'm still buying.";
    }
}
