#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor.Profiling;
using UnityEditorInternal;

// Reads a profiler .raw written by BenchmarkAutopilot and reports, for the main thread, how long each system waited on
// jobs and how many fixed steps each frame ran. From execute_code: ProfilerCaptureJobWaitReport.WriteReport(rawPath).
// It replaces whatever the Profiler window had loaded.
public static class ProfilerCaptureJobWaitReport
{
    private const string SystemMarkerPrefix = "Default World ";
    private const string JobWaitMarkerName = "JobHandle.Complete";
    // The fixed-step group's own marker wraps every step of a frame, so the steps are counted on a system inside it.
    private const string OncePerFixedStepMarkerName = "Default World Unity.Physics.Systems.BuildPhysicsWorld";
    private const string OutsideSystemsLabel = "(outside systems)";
    private const int MostStepsCountedSeparately = 7;

    private struct PendingItem
    {
        public int itemId;
        public string owningSystem;
    }

    public static string WriteReport(string rawPath)
    {
        if (!ProfilerDriver.LoadProfile(rawPath, false))
            return "could not load " + rawPath;

        Dictionary<string, double> waitMillisecondsBySystem = new Dictionary<string, double>();
        Dictionary<string, double> totalMillisecondsBySystem = new Dictionary<string, double>();
        int[] framesByStepCount = new int[MostStepsCountedSeparately + 1];
        int frameCount = 0;
        long fixedStepCount = 0;
        double frameMillisecondsSum = 0.0;
        double waitMillisecondsSum = 0.0;
        Stack<PendingItem> pendingItems = new Stack<PendingItem>();
        List<int> childItemIds = new List<int>();

        for (int frameIndex = ProfilerDriver.firstFrameIndex; frameIndex <= ProfilerDriver.lastFrameIndex; frameIndex++)
        {
            using (HierarchyFrameDataView mainThreadView = ProfilerDriver.GetHierarchyFrameDataView(frameIndex, 0,
                       HierarchyFrameDataView.ViewModes.MergeSamplesWithTheSameName, HierarchyFrameDataView.columnTotalTime, false))
            {
                if (mainThreadView == null || !mainThreadView.valid)
                    continue;

                frameCount++;
                frameMillisecondsSum += mainThreadView.frameTimeMs;
                int stepsThisFrame = 0;
                pendingItems.Push(new PendingItem { itemId = mainThreadView.GetRootItemID(), owningSystem = OutsideSystemsLabel });
                while (pendingItems.Count > 0)
                {
                    PendingItem item = pendingItems.Pop();
                    string markerName = mainThreadView.GetItemName(item.itemId);
                    float totalMilliseconds = mainThreadView.GetItemColumnDataAsFloat(item.itemId, HierarchyFrameDataView.columnTotalTime);

                    // A wait is charged whole to the innermost system above it; what runs inside it is other systems' jobs.
                    if (markerName == JobWaitMarkerName)
                    {
                        AddTo(waitMillisecondsBySystem, item.owningSystem, totalMilliseconds);
                        waitMillisecondsSum += totalMilliseconds;
                        continue;
                    }

                    if (markerName == OncePerFixedStepMarkerName)
                        stepsThisFrame += (int)mainThreadView.GetItemColumnDataAsFloat(item.itemId, HierarchyFrameDataView.columnCalls);

                    string owningSystem = item.owningSystem;
                    if (markerName.StartsWith(SystemMarkerPrefix, StringComparison.Ordinal))
                    {
                        owningSystem = markerName.Substring(SystemMarkerPrefix.Length);
                        AddTo(totalMillisecondsBySystem, owningSystem, totalMilliseconds);
                    }

                    mainThreadView.GetItemChildren(item.itemId, childItemIds);
                    for (int childIndex = 0; childIndex < childItemIds.Count; childIndex++)
                        pendingItems.Push(new PendingItem { itemId = childItemIds[childIndex], owningSystem = owningSystem });
                }

                fixedStepCount += stepsThisFrame;
                framesByStepCount[Math.Min(stepsThisFrame, MostStepsCountedSeparately)]++;
            }
        }

        if (frameCount == 0)
            return "no main-thread frames in " + rawPath;

        StringBuilder report = new StringBuilder();
        report.Append("# frames ").Append(frameCount);
        report.Append(" | mean frame ms ").Append(Fixed(frameMillisecondsSum / frameCount));
        report.Append(" | main-thread job wait ms a frame ").Append(Fixed(waitMillisecondsSum / frameCount));
        report.Append(" | fixed steps a frame ").Append(Fixed((double)fixedStepCount / frameCount));
        report.Append(" | frames with 0..").Append(MostStepsCountedSeparately).Append("+ steps");
        for (int stepCount = 0; stepCount < framesByStepCount.Length; stepCount++)
            report.Append(' ').Append(framesByStepCount[stepCount]);
        report.Append('\n');
        string summaryLine = report.ToString();

        report.Append("system\tjob_wait_ms\ttotal_ms\n");
        List<string> systemNames = new List<string>(totalMillisecondsBySystem.Keys);
        if (waitMillisecondsBySystem.ContainsKey(OutsideSystemsLabel))
            systemNames.Add(OutsideSystemsLabel);
        systemNames.Sort((string firstName, string secondName) =>
        {
            int byWait = ValueOrZero(waitMillisecondsBySystem, secondName).CompareTo(ValueOrZero(waitMillisecondsBySystem, firstName));
            return byWait != 0 ? byWait : ValueOrZero(totalMillisecondsBySystem, secondName).CompareTo(ValueOrZero(totalMillisecondsBySystem, firstName));
        });
        for (int systemIndex = 0; systemIndex < systemNames.Count; systemIndex++)
        {
            report.Append(systemNames[systemIndex]).Append('\t');
            report.Append(Fixed(ValueOrZero(waitMillisecondsBySystem, systemNames[systemIndex]) / frameCount)).Append('\t');
            report.Append(Fixed(ValueOrZero(totalMillisecondsBySystem, systemNames[systemIndex]) / frameCount)).Append('\n');
        }

        string reportPath = Path.Combine(Path.GetDirectoryName(rawPath), Path.GetFileNameWithoutExtension(rawPath) + "_job_waits.tsv");
        File.WriteAllText(reportPath, report.ToString());
        return summaryLine + reportPath;
    }

    // What the job worker threads spent their time on: milliseconds a frame summed over every worker, largest first.
    // When the main thread waits on jobs, this is the list that says which work it was waiting for.
    public static string WorkerJobReport(string rawPath, int howManyJobsToList)
    {
        if (!ProfilerDriver.LoadProfile(rawPath, false))
            return "could not load " + rawPath;

        const int MostThreadsToLookAt = 400;
        Dictionary<string, double> millisecondsByJob = new Dictionary<string, double>();
        List<int> topLevelItemIds = new List<int>();
        int frameCount = 0;
        for (int frameIndex = ProfilerDriver.firstFrameIndex; frameIndex <= ProfilerDriver.lastFrameIndex; frameIndex++)
        {
            frameCount++;
            for (int threadIndex = 1; threadIndex < MostThreadsToLookAt; threadIndex++)
            {
                using (HierarchyFrameDataView threadView = ProfilerDriver.GetHierarchyFrameDataView(frameIndex, threadIndex,
                           HierarchyFrameDataView.ViewModes.MergeSamplesWithTheSameName, HierarchyFrameDataView.columnTotalTime, false))
                {
                    if (threadView == null || !threadView.valid)
                        break;
                    if (!threadView.threadName.Contains("Job") && !threadView.threadGroupName.Contains("Job"))
                        continue;

                    threadView.GetItemChildren(threadView.GetRootItemID(), topLevelItemIds);
                    for (int itemIndex = 0; itemIndex < topLevelItemIds.Count; itemIndex++)
                    {
                        string jobName = threadView.GetItemName(topLevelItemIds[itemIndex]);
                        if (jobName == "Idle" || jobName.StartsWith("Semaphore", StringComparison.Ordinal))
                            continue;
                        AddTo(millisecondsByJob, jobName.Replace(" (Burst)", ""),
                            threadView.GetItemColumnDataAsFloat(topLevelItemIds[itemIndex], HierarchyFrameDataView.columnTotalTime));
                    }
                }
            }
        }
        if (frameCount == 0)
            return "no frames in " + rawPath;

        List<string> jobNames = new List<string>(millisecondsByJob.Keys);
        jobNames.Sort((string left, string right) => millisecondsByJob[right].CompareTo(millisecondsByJob[left]));
        double allJobsMilliseconds = 0.0;
        for (int jobIndex = 0; jobIndex < jobNames.Count; jobIndex++)
            allJobsMilliseconds += millisecondsByJob[jobNames[jobIndex]];

        StringBuilder report = new StringBuilder();
        report.Append("frames ").Append(frameCount).Append(" | all jobs, ms a frame over every worker ")
            .Append(Fixed(allJobsMilliseconds / frameCount)).Append('\n');
        for (int jobIndex = 0; jobIndex < jobNames.Count && jobIndex < howManyJobsToList; jobIndex++)
            report.Append(Fixed(millisecondsByJob[jobNames[jobIndex]] / frameCount)).Append('\t').Append(jobNames[jobIndex]).Append('\n');
        return report.ToString();
    }

    private static void AddTo(Dictionary<string, double> millisecondsByName, string name, double milliseconds)
    {
        millisecondsByName.TryGetValue(name, out double millisecondsSoFar);
        millisecondsByName[name] = millisecondsSoFar + milliseconds;
    }

    private static double ValueOrZero(Dictionary<string, double> millisecondsByName, string name)
    {
        return millisecondsByName.TryGetValue(name, out double milliseconds) ? milliseconds : 0.0;
    }

    private static string Fixed(double value)
    {
        return value.ToString("F2", CultureInfo.InvariantCulture);
    }
}
#endif
