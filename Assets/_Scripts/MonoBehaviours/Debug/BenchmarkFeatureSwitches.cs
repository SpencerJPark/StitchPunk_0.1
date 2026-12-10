using System;

// Command-line switches for the benchmark build: each turns one drawn thing off so a build run can prove
// or clear one GPU suspect (Frame Time Pass 2, task D1). Read once; all false without the flag.
public static class BenchmarkFeatureSwitches
{
    public static readonly bool CloseGrassRingIsOff = CommandLineHas("-benchmark-off-grass-ring");
    public static readonly bool OutlinesAreOff = CommandLineHas("-benchmark-off-outlines");
    public static readonly bool ZoomedShadowsAreOff = CommandLineHas("-benchmark-off-zoomed-shadows");

    private static bool CommandLineHas(string commandLineSwitch)
    {
        return Array.IndexOf(Environment.GetCommandLineArgs(), commandLineSwitch) >= 0;
    }
}
