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

    private struct JobInterval
    {
        public ulong startNanoseconds;
        public ulong endNanoseconds;
        public string jobName;
    }

    private struct WaitWindow
    {
        public ulong startNanoseconds;
        public ulong endNanoseconds;
        public string owningSystem;
    }

    private struct OpenSystemSample
    {
        public int lastSampleIndexInside;
        public string owningSystem;
    }

    // For each system that waits on jobs: which jobs were running (on the workers, or pulled onto the main thread) while it waited.
    // A wait filled by one single-threaded job reads about 1.0 in the threads column; a wait behind parallel work reads near the worker count.
    public static string WaitAttributionReport(string rawPath, float smallestWaitToListMilliseconds)
    {
        if (!ProfilerDriver.LoadProfile(rawPath, false))
            return "could not load " + rawPath;

        const int MostThreadsToLookAt = 400;
        const int MostJobsListedPerSystem = 8;
        List<WaitWindow> waitWindows = new List<WaitWindow>();
        Dictionary<string, List<JobInterval>> intervalsByWorkerThread = new Dictionary<string, List<JobInterval>>();
        Dictionary<string, double> waitMillisecondsBySystem = new Dictionary<string, double>();
        Dictionary<string, double> inlineMillisecondsBySystem = new Dictionary<string, double>();
        Dictionary<string, Dictionary<string, double>> jobMillisecondsBySystem = new Dictionary<string, Dictionary<string, double>>();
        Stack<OpenSystemSample> openSystems = new Stack<OpenSystemSample>();
        int frameCount = 0;

        for (int frameIndex = ProfilerDriver.firstFrameIndex; frameIndex <= ProfilerDriver.lastFrameIndex; frameIndex++)
        {
            using (RawFrameDataView mainThreadView = ProfilerDriver.GetRawFrameDataView(frameIndex, 0))
            {
                if (mainThreadView == null || !mainThreadView.valid)
                    continue;
                frameCount++;
                openSystems.Clear();
                int sampleIndex = 0;
                while (sampleIndex < mainThreadView.sampleCount)
                {
                    while (openSystems.Count > 0 && openSystems.Peek().lastSampleIndexInside < sampleIndex)
                        openSystems.Pop();
                    string markerName = mainThreadView.GetSampleName(sampleIndex);
                    int descendantCount = mainThreadView.GetSampleChildrenCountRecursive(sampleIndex);
                    if (markerName == JobWaitMarkerName)
                    {
                        string owningSystem = openSystems.Count > 0 ? openSystems.Peek().owningSystem : OutsideSystemsLabel;
                        ulong startNanoseconds = mainThreadView.GetSampleStartTimeNs(sampleIndex);
                        double waitMilliseconds = mainThreadView.GetSampleTimeMs(sampleIndex);
                        waitWindows.Add(new WaitWindow
                        {
                            startNanoseconds = startNanoseconds,
                            endNanoseconds = startNanoseconds + (ulong)(waitMilliseconds * 1000000.0),
                            owningSystem = owningSystem
                        });
                        AddTo(waitMillisecondsBySystem, owningSystem, waitMilliseconds);
                        AddJobsRunInsideTheWait(mainThreadView, sampleIndex, descendantCount, owningSystem, jobMillisecondsBySystem, inlineMillisecondsBySystem);
                        sampleIndex += 1 + descendantCount;
                        continue;
                    }
                    if (markerName.StartsWith(SystemMarkerPrefix, StringComparison.Ordinal))
                        openSystems.Push(new OpenSystemSample { lastSampleIndexInside = sampleIndex + descendantCount, owningSystem = markerName.Substring(SystemMarkerPrefix.Length) });
                    sampleIndex++;
                }
            }

            for (int threadIndex = 1; threadIndex < MostThreadsToLookAt; threadIndex++)
            {
                using (RawFrameDataView threadView = ProfilerDriver.GetRawFrameDataView(frameIndex, threadIndex))
                {
                    if (threadView == null || !threadView.valid)
                        break;
                    if (threadView.threadGroupName != "Job")
                        continue;
                    if (!intervalsByWorkerThread.TryGetValue(threadView.threadName, out List<JobInterval> intervals))
                    {
                        intervals = new List<JobInterval>();
                        intervalsByWorkerThread[threadView.threadName] = intervals;
                    }
                    int sampleIndex = 1;
                    while (sampleIndex < threadView.sampleCount)
                    {
                        string jobName = threadView.GetSampleName(sampleIndex);
                        if (!IsJobSystemBookkeeping(jobName))
                        {
                            ulong startNanoseconds = threadView.GetSampleStartTimeNs(sampleIndex);
                            intervals.Add(new JobInterval
                            {
                                startNanoseconds = startNanoseconds,
                                endNanoseconds = startNanoseconds + (ulong)(threadView.GetSampleTimeMs(sampleIndex) * 1000000.0),
                                jobName = jobName.Replace(" (Burst)", "")
                            });
                        }
                        sampleIndex += 1 + threadView.GetSampleChildrenCountRecursive(sampleIndex);
                    }
                }
            }
        }
        if (frameCount == 0)
            return "no main-thread frames in " + rawPath;

        Dictionary<string, double> workerMillisecondsBySystem = new Dictionary<string, double>();
        foreach (List<JobInterval> intervals in intervalsByWorkerThread.Values)
        {
            intervals.Sort((JobInterval first, JobInterval second) => first.startNanoseconds.CompareTo(second.startNanoseconds));
            for (int windowIndex = 0; windowIndex < waitWindows.Count; windowIndex++)
            {
                WaitWindow window = waitWindows[windowIndex];
                for (int intervalIndex = FirstIntervalEndingAfter(intervals, window.startNanoseconds); intervalIndex < intervals.Count; intervalIndex++)
                {
                    JobInterval interval = intervals[intervalIndex];
                    if (interval.startNanoseconds >= window.endNanoseconds)
                        break;
                    ulong overlapStart = Math.Max(interval.startNanoseconds, window.startNanoseconds);
                    ulong overlapEnd = Math.Min(interval.endNanoseconds, window.endNanoseconds);
                    if (overlapEnd <= overlapStart)
                        continue;
                    double overlapMilliseconds = (overlapEnd - overlapStart) / 1000000.0;
                    AddTo(JobsOf(jobMillisecondsBySystem, window.owningSystem), interval.jobName, overlapMilliseconds);
                    AddTo(workerMillisecondsBySystem, window.owningSystem, overlapMilliseconds);
                }
            }
        }

        List<string> systemNames = new List<string>(waitMillisecondsBySystem.Keys);
        systemNames.Sort((string firstName, string secondName) => waitMillisecondsBySystem[secondName].CompareTo(waitMillisecondsBySystem[firstName]));
        StringBuilder report = new StringBuilder();
        report.Append("# frames ").Append(frameCount).Append(" | job worker threads ").Append(intervalsByWorkerThread.Count).Append('\n');
        report.Append("system\twait_ms\tworker_job_ms_inside\tworker_threads_busy\tjobs_run_on_main_ms\n");
        for (int systemIndex = 0; systemIndex < systemNames.Count; systemIndex++)
        {
            string systemName = systemNames[systemIndex];
            double waitMilliseconds = waitMillisecondsBySystem[systemName] / frameCount;
            if (waitMilliseconds < smallestWaitToListMilliseconds)
                break;
            double workerMilliseconds = ValueOrZero(workerMillisecondsBySystem, systemName) / frameCount;
            report.Append(systemName).Append('\t').Append(Fixed(waitMilliseconds)).Append('\t').Append(Fixed(workerMilliseconds)).Append('\t')
                .Append(Fixed(workerMilliseconds / waitMilliseconds)).Append('\t')
                .Append(Fixed(ValueOrZero(inlineMillisecondsBySystem, systemName) / frameCount)).Append('\n');
            Dictionary<string, double> jobMilliseconds = JobsOf(jobMillisecondsBySystem, systemName);
            List<string> jobNames = new List<string>(jobMilliseconds.Keys);
            jobNames.Sort((string firstJob, string secondJob) => jobMilliseconds[secondJob].CompareTo(jobMilliseconds[firstJob]));
            for (int jobIndex = 0; jobIndex < jobNames.Count && jobIndex < MostJobsListedPerSystem; jobIndex++)
                report.Append("\t\t").Append(Fixed(jobMilliseconds[jobNames[jobIndex]] / frameCount)).Append('\t').Append(jobNames[jobIndex]).Append('\n');
        }

        string reportPath = Path.Combine(Path.GetDirectoryName(rawPath), Path.GetFileNameWithoutExtension(rawPath) + "_wait_attribution.tsv");
        File.WriteAllText(reportPath, report.ToString());
        return report.ToString();
    }

    // The main thread runs jobs itself while it waits; those samples sit under the wait, below the job system's own markers.
    private static void AddJobsRunInsideTheWait(RawFrameDataView mainThreadView, int waitSampleIndex, int descendantCount, string owningSystem,
        Dictionary<string, Dictionary<string, double>> jobMillisecondsBySystem, Dictionary<string, double> inlineMillisecondsBySystem)
    {
        int sampleIndex = waitSampleIndex + 1;
        int lastSampleIndex = waitSampleIndex + descendantCount;
        while (sampleIndex <= lastSampleIndex)
        {
            string sampleName = mainThreadView.GetSampleName(sampleIndex);
            if (IsJobSystemBookkeeping(sampleName))
            {
                sampleIndex++;
                continue;
            }
            double milliseconds = mainThreadView.GetSampleTimeMs(sampleIndex);
            AddTo(JobsOf(jobMillisecondsBySystem, owningSystem), sampleName.Replace(" (Burst)", "") + " [on main]", milliseconds);
            AddTo(inlineMillisecondsBySystem, owningSystem, milliseconds);
            sampleIndex += 1 + mainThreadView.GetSampleChildrenCountRecursive(sampleIndex);
        }
    }

    private static bool IsJobSystemBookkeeping(string sampleName)
    {
        return sampleName == "Idle" || sampleName == "BeginJob" || sampleName == "EndJob" || sampleName == "ScheduleJob"
            || sampleName == "ScheduleAllocJob" || sampleName == "KickJobs" || sampleName == "WaitForJobGroupID"
            || sampleName == "Find dependency chain" || sampleName == "WaitForCompleted" || sampleName.Length == 0
            || sampleName.StartsWith("Semaphore", StringComparison.Ordinal);
    }

    private static int FirstIntervalEndingAfter(List<JobInterval> sortedIntervals, ulong timeNanoseconds)
    {
        int low = 0;
        int high = sortedIntervals.Count;
        while (low < high)
        {
            int middle = (low + high) / 2;
            if (sortedIntervals[middle].endNanoseconds <= timeNanoseconds)
                low = middle + 1;
            else
                high = middle;
        }
        return low;
    }

    private static Dictionary<string, double> JobsOf(Dictionary<string, Dictionary<string, double>> jobMillisecondsBySystem, string systemName)
    {
        if (!jobMillisecondsBySystem.TryGetValue(systemName, out Dictionary<string, double> jobMilliseconds))
        {
            jobMilliseconds = new Dictionary<string, double>();
            jobMillisecondsBySystem[systemName] = jobMilliseconds;
        }
        return jobMilliseconds;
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
