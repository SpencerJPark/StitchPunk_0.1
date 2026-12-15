using System;
using System.Runtime.InteropServices;
using Unity.Jobs.LowLevel.Unsafe;
using UnityEngine;

// Sets the job worker count once at start-up from this machine's fast cores (MT-D1). On a CPU with fast and slow cores
// Unity starts a worker for every core, and the main thread then waits on whichever job landed on a slow one.
// A new platform or CPU kind is one more detector inside FastCoreCount, not a change to the rule.
public static class JobWorkerRule
{
    private const string UnityWorkerCountSwitch = "-job-worker-count";

    public static string HowTheCountWasFound { get; private set; } = "not applied";

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void ApplyOnceAtStartUp()
    {
        // The Editor's own preference owns the count there.
        if (Application.isEditor)
        {
            HowTheCountWasFound = "Editor preference, rule not applied";
            return;
        }

        if (Array.IndexOf(Environment.GetCommandLineArgs(), UnityWorkerCountSwitch) >= 0)
        {
            HowTheCountWasFound = "command line " + UnityWorkerCountSwitch;
            Debug.Log("[JobWorkerRule] " + JobsUtility.JobWorkerCount + " job workers, from " + HowTheCountWasFound + ".");
            return;
        }

        int unityDefaultWorkerCount = JobsUtility.JobWorkerCount;
        int workerCount;
        if (FastCoreCount(out int fastCoreCount, out string detectedBy))
        {
            workerCount = WorkerCountForFastCores(fastCoreCount);
            HowTheCountWasFound = fastCoreCount + " fast cores by " + detectedBy;
        }
        else
        {
            workerCount = WorkerCountWhenDetectionFails(SystemInfo.processorCount);
            HowTheCountWasFound = "fallback from " + SystemInfo.processorCount + " logical processors";
        }

        JobsUtility.JobWorkerCount = Mathf.Min(workerCount, JobsUtility.JobWorkerMaximumCount);
        Debug.Log("[JobWorkerRule] " + JobsUtility.JobWorkerCount + " job workers (Unity's default was " + unityDefaultWorkerCount + "): " + HowTheCountWasFound + ".");
    }

    // One fast core is left for the main thread when there are more than two.
    public static int WorkerCountForFastCores(int fastCoreCount)
    {
        int coresLeftForWorkers = fastCoreCount > 2 ? fastCoreCount - 1 : fastCoreCount;
        return Mathf.Clamp(coresLeftForWorkers, ConstGameData.Performance.JOB_FEWEST_WORKERS, ConstGameData.Performance.JOB_MOST_WORKERS);
    }

    public static int WorkerCountWhenDetectionFails(int logicalProcessorCount)
    {
        return Mathf.Clamp(logicalProcessorCount - 1, ConstGameData.Performance.JOB_FEWEST_WORKERS, ConstGameData.Performance.JOB_MOST_WORKERS);
    }

    public static bool FastCoreCount(out int fastCoreCount, out string detectedBy)
    {
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
        detectedBy = "Windows efficiency class";
        return TryCountWindowsCoresInTheHighestEfficiencyClass(out fastCoreCount);
#else
        detectedBy = "none";
        fastCoreCount = 0;
        return false;
#endif
    }

#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
    private const int RelationProcessorCore = 0;
    private const int OffsetOfRecordSize = 4;
    private const int OffsetOfEfficiencyClass = 9;

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetLogicalProcessorInformationEx(int relationshipType, IntPtr buffer, ref uint bufferByteLength);

    // One record per physical core. A CPU whose cores are all one class reports them all as fast, which is correct.
    private static bool TryCountWindowsCoresInTheHighestEfficiencyClass(out int fastCoreCount)
    {
        fastCoreCount = 0;
        IntPtr buffer = IntPtr.Zero;
        try
        {
            uint bufferByteLength = 0;
            GetLogicalProcessorInformationEx(RelationProcessorCore, IntPtr.Zero, ref bufferByteLength);
            if (bufferByteLength == 0)
                return false;

            buffer = Marshal.AllocHGlobal((int)bufferByteLength);
            if (!GetLogicalProcessorInformationEx(RelationProcessorCore, buffer, ref bufferByteLength))
                return false;

            int highestEfficiencyClass = -1;
            int recordOffset = 0;
            while (recordOffset < bufferByteLength)
            {
                int recordByteLength = Marshal.ReadInt32(buffer, recordOffset + OffsetOfRecordSize);
                if (recordByteLength <= 0)
                    return false;

                int efficiencyClass = Marshal.ReadByte(buffer, recordOffset + OffsetOfEfficiencyClass);
                if (efficiencyClass > highestEfficiencyClass)
                {
                    highestEfficiencyClass = efficiencyClass;
                    fastCoreCount = 0;
                }
                if (efficiencyClass == highestEfficiencyClass)
                    fastCoreCount++;
                recordOffset += recordByteLength;
            }
            return fastCoreCount > 0;
        }
        catch (Exception exception) when (exception is DllNotFoundException || exception is EntryPointNotFoundException)
        {
            return false;
        }
        finally
        {
            if (buffer != IntPtr.Zero)
                Marshal.FreeHGlobal(buffer);
        }
    }
#endif
}
