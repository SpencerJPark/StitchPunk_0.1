using System;

// Command-line switches for the benchmark build: each turns one drawn thing off so a build run can prove
// or clear one GPU suspect (Frame Time Pass 2, task D1). Read once; all false without the flag.
public static class BenchmarkFeatureSwitches
{
    public static readonly bool CloseGrassRingIsOff = CommandLineHas("-benchmark-off-grass-ring");
    public static readonly bool OutlinesAreOff = CommandLineHas("-benchmark-off-outlines");
    public static readonly bool ZoomedShadowsAreOff = CommandLineHas("-benchmark-off-zoomed-shadows");
    public static readonly bool CachedShadowsAreOff = CommandLineHas("-benchmark-off-cached-shadows");
    // The cache is off by default, so its build A/B needs a switch that turns it on.
    public static readonly bool CachedShadowsAreForcedOn = CommandLineHas("-benchmark-on-cached-shadows");
    public static readonly bool GroundPlantsAreOff = CommandLineHas("-benchmark-off-ground-plants");
    public static readonly bool CloseGrassRingHandsOverEarly = CommandLineHas("-benchmark-early-grass-ring-handover");
    public static readonly bool OnlyOneFixedStepAFrame = CommandLineHas("-benchmark-one-fixed-step");

    private static bool CommandLineHas(string commandLineSwitch)
    {
        return Array.IndexOf(Environment.GetCommandLineArgs(), commandLineSwitch) >= 0;
    }
}
