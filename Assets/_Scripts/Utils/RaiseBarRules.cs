using System.Text;
using Unity.Mathematics;

// Pure rules behind the lever-booth raise bar (OS-D23); RaiseBarPresenter draws them, RaiseBarRulesTests pins them.
public static class RaiseBarRules
{
    // Never shorter than the minimum or than what fits on screen; empty booths pad the rest.
    public static int BoothCount(int optionCount, int minimumBoothCount, int boothsThatFitWidth)
    {
        return math.max(math.max(optionCount, 0), math.max(minimumBoothCount, boothsThatFitWidth));
    }

    // How many of the requested raises the ledger can pay for right now. A zero cost line never limits.
    public static int AffordableRaiseCount(int requestedCount, in SummonCostBlob cost, int corpsesHeld, int scrapHeld, int electricityHeld)
    {
        int affordable = math.max(requestedCount, 0);
        affordable = math.min(affordable, RaisesPayableFromLine(cost.corpses, corpsesHeld));
        affordable = math.min(affordable, RaisesPayableFromLine(cost.scrapMetal, scrapHeld));
        affordable = math.min(affordable, RaisesPayableFromLine(cost.electricity, electricityHeld));
        return affordable;
    }

    // "Need 1 corpse, 2 scrap" for one raise; empty when one raise is affordable.
    public static string ShortfallText(in SummonCostBlob cost, int corpsesHeld, int scrapHeld, int electricityHeld)
    {
        StringBuilder shortfallBuilder = new StringBuilder(32);
        AppendShortfallLine(shortfallBuilder, cost.corpses - corpsesHeld, "corpse", "corpses");
        AppendShortfallLine(shortfallBuilder, cost.scrapMetal - scrapHeld, "scrap", "scrap");
        AppendShortfallLine(shortfallBuilder, cost.electricity - electricityHeld, "electricity", "electricity");
        return shortfallBuilder.ToString();
    }

    // Wheel and arrow steps move the highlight one booth at a time, never onto an empty booth.
    public static int StepHighlight(int currentIndex, int step, int optionCount)
    {
        if (optionCount <= 0)
            return 0;
        return math.clamp(currentIndex + step, 0, optionCount - 1);
    }

    // The station-summon variants read as their short names (Zombie, Runner, Brute); anything else keeps its enum name.
    public static string BoothDisplayName(UnitType unitType)
    {
        switch (unitType)
        {
            case UnitType.PlayerZombie: return "Zombie";
            case UnitType.PlayerZombieRunner: return "Runner";
            case UnitType.PlayerZombieBrute: return "Brute";
            default: return unitType.ToString();
        }
    }

    // Placeholder silhouette tint per unit type, spread around the hue wheel so neighbours differ.
    public static float SilhouetteHue01(UnitType unitType)
    {
        const float GoldenRatioConjugate = 0.618034f;
        float hue = ((int)unitType * GoldenRatioConjugate) % 1f;
        return hue < 0f ? hue + 1f : hue;
    }

    private static int RaisesPayableFromLine(int costPerRaise, int held)
    {
        if (costPerRaise <= 0)
            return int.MaxValue;
        return math.max(held, 0) / costPerRaise;
    }

    private static void AppendShortfallLine(StringBuilder shortfallBuilder, int missing, string singularName, string pluralName)
    {
        if (missing <= 0)
            return;
        shortfallBuilder.Append(shortfallBuilder.Length == 0 ? "Need " : ", ");
        shortfallBuilder.Append(missing).Append(' ').Append(missing == 1 ? singularName : pluralName);
    }
}
