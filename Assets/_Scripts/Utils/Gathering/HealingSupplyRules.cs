// Bandages and food share one hold-to-heal button (Wildlife_System.md WL-D9). Burst-callable.
public static class HealingSupplyRules
{
    // A bandage when all of it would be used, otherwise food; whichever there is if there is only one. None = nothing to heal with.
    public static ResourceType ChooseFor(int missingHalfHearts, int bandageCount, int foodCount, int halfHeartsPerBandage)
    {
        if (bandageCount > 0 && (missingHalfHearts >= halfHeartsPerBandage || foodCount <= 0)) return ResourceType.Bandage;
        return foodCount > 0 ? ResourceType.Food : ResourceType.None;
    }
}
