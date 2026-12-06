#if UNITY_EDITOR
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;

// Seconds per announced stage of a world build. Marks with the same label accumulate into one row.
public static class TerrainBuildStageTimer
{
    public static string LastReport = "";

    static readonly Stopwatch stageStopwatch = new Stopwatch();
    static readonly Stopwatch totalStopwatch = new Stopwatch();
    static readonly Dictionary<string, double> secondsByStageLabel = new Dictionary<string, double>();
    static string currentStageLabel;

    public static void Begin()
    {
        secondsByStageLabel.Clear();
        currentStageLabel = null;
        stageStopwatch.Reset();
        totalStopwatch.Restart();
    }

    public static void Mark(string stageLabel)
    {
        CloseCurrentStage();
        currentStageLabel = stageLabel;
        stageStopwatch.Restart();
    }

    public static string EndAndReport()
    {
        CloseCurrentStage();
        totalStopwatch.Stop();
        List<KeyValuePair<string, double>> rows = new List<KeyValuePair<string, double>>(secondsByStageLabel);
        rows.Sort((left, right) => right.Value.CompareTo(left.Value));
        double totalSeconds = totalStopwatch.Elapsed.TotalSeconds;
        StringBuilder builder = new StringBuilder();
        for (int rowIndex = 0; rowIndex < rows.Count; rowIndex++)
        {
            double share = totalSeconds > 0.0 ? rows[rowIndex].Value / totalSeconds * 100.0 : 0.0;
            builder.AppendLine(rows[rowIndex].Key + ": " + rows[rowIndex].Value.ToString("F1") + " s (" + share.ToString("F0") + "%)");
        }
        builder.Append("Total: " + totalSeconds.ToString("F1") + " s");
        LastReport = builder.ToString();
        return LastReport;
    }

    static void CloseCurrentStage()
    {
        if (currentStageLabel == null) return;
        stageStopwatch.Stop();
        double previousSeconds;
        secondsByStageLabel.TryGetValue(currentStageLabel, out previousSeconds);
        secondsByStageLabel[currentStageLabel] = previousSeconds + stageStopwatch.Elapsed.TotalSeconds;
        currentStageLabel = null;
    }
}
#endif
