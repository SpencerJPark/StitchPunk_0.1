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
}
