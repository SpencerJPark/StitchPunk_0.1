using Unity.Mathematics;

public static class HouseholdRules
{
    public static float RefillWorldDay(float vacantSinceWorldDay, float delayDays, float randomExtraDays, uint seed)
    {
        float extraDays = 0f;
        if (randomExtraDays > 0f)
        {
            Random random = Random.CreateFromIndex(seed);
            extraDays = random.NextFloat(0f, randomExtraDays);
        }
        return vacantSinceWorldDay + delayDays + extraDays;
    }

    public static float MoveOutWorldDay(float vacantSinceWorldDay, float refillWorldDay, int survivorIndex, int survivorCount)
    {
        int safeSurvivorCount = survivorCount <= 0 ? 1 : survivorCount;
        float gapDays = refillWorldDay - vacantSinceWorldDay;
        return vacantSinceWorldDay + gapDays * (survivorIndex + 1) / (safeSurvivorCount + 1);
    }

    public static int RollFamilySize(int minimumFamilySize, int maximumFamilySize, uint seed)
    {
        int flooredMinimum = math.max(1, minimumFamilySize);
        if (maximumFamilySize < minimumFamilySize)
        {
            return flooredMinimum;
        }
        Random random = Random.CreateFromIndex(seed);
        return random.NextInt(flooredMinimum, math.max(flooredMinimum, maximumFamilySize) + 1);
    }
}
