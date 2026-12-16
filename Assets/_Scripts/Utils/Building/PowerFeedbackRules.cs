using Unity.Mathematics;

// The words on the panels over generators and everything that uses electricity (CampPower_System.md).
public static class PowerFeedbackRules
{
    public static string GeneratorName(GeneratorKind kind)
    {
        switch (kind)
        {
            case GeneratorKind.Wind:  return "Wind turbine";
            case GeneratorKind.Water: return "Water wheel";
            default:                  return "Wood generator";
        }
    }

    // What stops it first, so the player reads the next thing to fix.
    public static string GeneratorState(in PowerGenerator generator, in GeneratorFuel fuel, int wireCount, out bool isWorking)
    {
        isWorking = false;
        if (generator.kind == GeneratorKind.Wood && fuel.isSwitchedOff) return "Switched off";
        if (generator.kind == GeneratorKind.Wood && !PowerRules.HasFuel(in fuel)) return "Out of wood";
        if (wireCount == 0) return "Not wired";
        if (generator.kind == GeneratorKind.Wind && generator.currentPerMinute <= 0f) return "No wind";
        isWorking = true;
        return generator.currentPerMinute <= 0f ? "Nothing needs it" : (int)math.round(generator.currentPerMinute) + " a minute";
    }

    public static string GridLine(in PowerNode node)
    {
        return "Wired: " + (int)math.round(node.gridMakesPerMinute) + " a minute made, " + (int)math.round(node.gridWantsPerMinute) + " needed";
    }

    public static string CoolerLine(in PowerConsumer consumer, in BodyCooler cooler, int wireCount, out bool isFine)
    {
        isFine = consumer.isPowered || (!consumer.wantsPower && wireCount > 0);
        if (consumer.isPowered) return "Cold";
        string cause = wireCount == 0 ? "Not wired" : "No power";
        if (!consumer.wantsPower) return wireCount == 0 ? cause : "Off while empty";
        int secondsLeft = (int)math.ceil(PowerRules.SecondsUntilNextBodySpoils(cooler.warmSeconds));
        return cause + ": next body spoils in " + secondsLeft / 60 + ":" + (secondsLeft % 60).ToString("00");
    }

    // Empty when there is nothing to say: a smelter needs no wire.
    public static string SmelterLine(in PowerConsumer consumer, int wireCount, out bool isFine)
    {
        isFine = consumer.isPowered || !consumer.wantsPower;
        if (wireCount == 0) return string.Empty;
        if (consumer.isPowered) return "Powered: twice as fast";
        return consumer.wantsPower ? "Wired, but no power" : "Wired";
    }

    public static string WireToolLine(in PlayerWireTool tool)
    {
        if (tool.startNode == Unity.Entities.Entity.Null)
            return tool.hoveredNode == Unity.Entities.Entity.Null ? "Click a building to start a wire" : "Click to start a wire here";
        if (tool.problem == WireProblem.TooFar) return "Too far for one wire: put a power pole between";
        if (tool.wouldRemoveWire) return "Click to take this wire off";
        return tool.problem == WireProblem.None ? "Click to join them" : "Click the building to join \u00B7 Esc lets go";
    }
}
