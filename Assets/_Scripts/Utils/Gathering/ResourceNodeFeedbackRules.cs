using Unity.Mathematics;

// What the on-screen prompt says about a node (OpenWorldSlice P1b §3a item 1). A table indexed by ResourceType, not a switch,
// so a new resource is one row. A node's authoring can override the verb and name per prefab (trash heap = "Pick through").
public static class ResourceNodeFeedbackRules
{
    private const string FallbackVerb = "Gather";
    private const string FallbackNodeName = "Node";

    // Indexed by (int)ResourceType: None, Wood, ScrapMetal, Corpse, Electricity, Currency, RevivalRound, PistolRounds, BlunderbussShot, RifleRounds, Bandage, Ore, Food.
    private static readonly string[] InteractVerbs =
    {
        FallbackVerb, "Chop", "Salvage", "Dig", FallbackVerb, FallbackVerb,
        FallbackVerb, FallbackVerb, FallbackVerb, FallbackVerb, FallbackVerb, "Mine", "Butcher",
    };

    private static readonly string[] NodeNames =
    {
        FallbackNodeName, "Tree", "Scrap", "Grave", FallbackNodeName, FallbackNodeName,
        FallbackNodeName, FallbackNodeName, FallbackNodeName, FallbackNodeName, FallbackNodeName, "Rock", "Dead animal",
    };

    // Null entries fall back to ToString, so only the nouns that differ from the enum name need a row.
    private static readonly string[] UnitNames =
    {
        null, "wood", "scrap", "corpse", "electricity", "coin",
        null, null, null, null, null, "ore", "food",
    };

    private static readonly string[] DisplayNames =
    {
        null, "Wood", "Scrap", "Corpse", null, null,
        "Revival round", "Pistol rounds", "Blunderbuss shot", "Rifle rounds", null, "Ore", "Food",
    };

    private static readonly string[] SmelterWords =
    {
        "Smelting", "Needs ore", "Needs wood", "Needs ore + wood", "Full",
    };

    public static string DefaultInteractVerb(ResourceType resourceType)
    {
        return Lookup(InteractVerbs, (int)resourceType, FallbackVerb);
    }

    public static string DefaultNodeName(ResourceType resourceType)
    {
        return Lookup(NodeNames, (int)resourceType, FallbackNodeName);
    }

    public static string ResourceUnitName(ResourceType resourceType)
    {
        string name = Lookup(UnitNames, (int)resourceType, null);
        return name ?? resourceType.ToString().ToLowerInvariant();
    }

    public static string ResourceDisplayName(ResourceType resourceType)
    {
        string name = Lookup(DisplayNames, (int)resourceType, null);
        return name ?? resourceType.ToString();
    }

    public static string SmelterStateWord(SmelterDisplayState state)
    {
        return Lookup(SmelterWords, (int)state, SmelterWords[0]);
    }

    public static SmelterDisplayState ResolveSmelterState(int oreInHopper, int woodInHopper, int outputWaiting, int outputCap)
    {
        if (outputWaiting >= outputCap)
            return SmelterDisplayState.Full;
        if (oreInHopper < 1 && woodInHopper < 1)
            return SmelterDisplayState.NeedsOreAndWood;
        if (oreInHopper < 1)
            return SmelterDisplayState.NeedsOre;
        if (woodInHopper < 1)
            return SmelterDisplayState.NeedsWood;
        return SmelterDisplayState.Smelting;
    }

    private static string Lookup(string[] table, int index, string fallback)
    {
        if (index < 0 || index >= table.Length)
            return fallback;
        return table[index] ?? fallback;
    }
}

public enum SmelterDisplayState : byte { Smelting, NeedsOre, NeedsWood, NeedsOreAndWood, Full }

// Burst-callable (no managed statics in this class): the node systems call it from jobs.
public static class ResourceNodeVisualStepMath
{
    // Linear from emptyScale (0 left) to fullScale (fullAmount left), clamped; fullAmount <= 0 means always full.
    public static float Scale(int remaining, int fullAmount, float fullScale, float emptyScale)
    {
        if (fullAmount <= 0)
            return fullScale;
        float fraction = math.clamp((float)remaining / fullAmount, 0f, 1f);
        return math.lerp(emptyScale, fullScale, fraction);
    }
}
