public static class UnitReviveRules
{
    // Field revives are humans only (CL-D4): the corpse must convert into a DIFFERENT unit. No becomesUnitType would no-op in
    // ReviveRequestSystem; becomesUnitType == itself is an undead form (e.g. PlayerZombie).
    public static bool TurnsIntoAnotherUnit(ref UnitLibraryBlob unitLibrary, UnitType corpseType)
    {
        int unitIndex = unitLibrary.FindByUnitType(corpseType);
        if (unitIndex < 0) return false;
        UnitType becomesUnitType = unitLibrary.units[unitIndex].becomesUnitType;
        return becomesUnitType != UnitType.None && becomesUnitType != corpseType;
    }
}
