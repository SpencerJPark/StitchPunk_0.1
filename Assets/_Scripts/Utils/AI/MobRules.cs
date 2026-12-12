using Unity.Mathematics;

public static class MobRules
{
    // UnitSpawner.populationSlotKey of a unit spawned to join a mob.
    public const int MobReinforcementSlotKey = PopulationSlotKeys.MobReinforcement;

    public static float OutrageAfterIncident(float outrage, bool wasLethal, float outragePerKill, float outragePerHit)
    {
        return outrage + (wasLethal ? outragePerKill : outragePerHit);
    }

    public static float OutrageAfterDecay(float outrage, float deltaSeconds, float outrageDecayPerSecond)
    {
        return math.max(0f, outrage - deltaSeconds * outrageDecayPerSecond);
    }

    public static int ReinforcementsToSpawn(int membersAlive, int spawnsPending, int mobFullSize)
    {
        return math.max(0, mobFullSize - membersAlive - spawnsPending);
    }

    public static bool ShouldBreak(int membersAlive, int largestMemberCount, float breakWhenFractionDead)
    {
        if (largestMemberCount <= 0)
        {
            return false;
        }
        float deadFraction = (largestMemberCount - membersAlive) / (float)largestMemberCount;
        return deadFraction >= breakWhenFractionDead;
    }
}
