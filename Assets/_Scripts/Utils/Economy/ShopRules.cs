using Unity.Mathematics;

public static class ShopRules
{
    public static bool IsOpenAt(float timeOfDay01, float opensAtHour, float closesAtHour)
    {
        float hour = timeOfDay01 * 24f;
        return hour >= opensAtHour && hour < closesAtHour;
    }

    public static int WorldDay(double totalWorldSeconds, float secondsPerDay)
    {
        return (int)math.floor(totalWorldSeconds / math.max(1f, secondsPerDay));
    }
}
