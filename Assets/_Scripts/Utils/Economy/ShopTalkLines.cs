using Unity.Mathematics;

// What the people of a parked wagon and the shopkeepers say in ShopUI. Placeholder words until the owner writes their own.
public static class ShopTalkLines
{
    public static string TradeName(CaravanCrewKind crewKind)
    {
        return crewKind == CaravanCrewKind.Trader ? "trader" : "traveller";
    }

    public static string Greeting(CaravanCrewKind crewKind, float timeOfDay01)
    {
        return crewKind == CaravanCrewKind.Trader
            ? Hello(timeOfDay01) + " Buying or selling? I do both."
            : Hello(timeOfDay01) + " We've nothing to sell, we're only passing through.";
    }

    public static string ShopkeeperGreeting(string keeperName, float timeOfDay01)
    {
        return Hello(timeOfDay01) + " " + keeperName + ", at your service. What can I get you?";
    }

    public static string ClosingTime(float closesAtHour)
    {
        return "We shut at " + HourOnTheClock(closesAtHour) + ".";
    }

    // Over a counter with nobody serving.
    public static string WhyNobodyServes(float timeOfDay01, float opensAtHour, float closesAtHour)
    {
        return ShopRules.IsOpenAt(timeOfDay01, opensAtHour, closesAtHour)
            ? "Nobody is serving"
            : "Closed, opens at " + HourOnTheClock(opensAtHour);
    }

    // Over the player's own counter, and at the top of its panel.
    public static string WhoServes(in ShopCounter counter, bool isThePlayer, float timeOfDay01)
    {
        if (!ShopRules.IsOpenAt(timeOfDay01, counter.opensAtHour, counter.closesAtHour))
            return "Closed, opens at " + HourOnTheClock(counter.opensAtHour);
        if (counter.server == Unity.Entities.Entity.Null) return "Open, but nobody is serving";
        return isThePlayer ? "Open, you are serving" : "Open, your zombie is serving";
    }

    private static string HourOnTheClock(float hour)
    {
        int wholeHour = (int)math.round(hour) % 24;
        return wholeHour == 12 ? "noon" : (wholeHour % 12 == 0 ? 12 : wholeHour % 12) + (wholeHour < 12 ? " in the morning" : " in the evening");
    }

    private static string Hello(float timeOfDay01)
    {
        return timeOfDay01 < 0.25f || timeOfDay01 >= 0.75f ? "Evening." : timeOfDay01 < 0.5f ? "Morning." : "Afternoon.";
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
