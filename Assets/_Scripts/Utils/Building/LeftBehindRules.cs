using Unity.Mathematics;

// How long a building lasts once the player has left its camp, and what becomes of it (OpenWorldSlice OS-D16). Burst-callable.
public static class LeftBehindRules
{
    // Share of a building's life that one world day away costs: 0 while the player is near, more the farther away they are.
    public static float NeglectPerDay(float metresAway, bool isStore)
    {
        if (metresAway <= ConstGameData.LeftBehind.NEAR_METRES) return 0f;
        float farShare = math.saturate(math.unlerp(ConstGameData.LeftBehind.NEAR_METRES, ConstGameData.LeftBehind.FAR_METRES, metresAway));
        float daysItLasts = math.lerp(ConstGameData.LeftBehind.DAYS_WHEN_JUST_AWAY, ConstGameData.LeftBehind.DAYS_WHEN_FAR_AWAY, farShare);
        if (isStore) daysItLasts *= ConstGameData.LeftBehind.STORE_LASTS_TIMES;
        return 1f / daysItLasts;
    }

    // Neighbours do not all go at the same moment. The same building always gets the same value.
    public static float LifeVariation(int2 originCell)
    {
        Random random = Random.CreateFromIndex(math.hash(originCell));
        return random.NextFloat(ConstGameData.LeftBehind.SHORTEST_LIFE_SHARE, ConstGameData.LeftBehind.LONGEST_LIFE_SHARE);
    }

    // A store with something in it is robbed a few times before it goes; anything else goes at once.
    public static BuildingFate NextFate(int2 originCell, int stockAmount, int timesRobbed)
    {
        if (stockAmount > 0 && timesRobbed < ConstGameData.LeftBehind.ROBBERIES_BEFORE_A_STORE_GOES) return BuildingFate.Robbed;
        Random random = Random.CreateFromIndex(math.hash(new int3(originCell, 7)));
        return random.NextBool() ? BuildingFate.Raided : BuildingFate.Burnt;
    }

    public static int StolenFrom(int stockAmount)
    {
        return (int)math.ceil(stockAmount * ConstGameData.LeftBehind.ROBBED_SHARE01);
    }
}
