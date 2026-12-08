using NUnit.Framework;

public class JobWorkerRuleTests
{
    [TestCase(1, 2)]
    [TestCase(2, 2)]
    [TestCase(3, 2)]
    [TestCase(6, 5)]
    [TestCase(9, 8)]
    [TestCase(24, 8)]
    public void FastCoresBecomeWorkersWithOneLeftForTheMainThreadClampedTwoToEight(int fastCoreCount, int expectedWorkerCount)
    {
        Assert.AreEqual(expectedWorkerCount, JobWorkerRule.WorkerCountForFastCores(fastCoreCount));
    }

    [TestCase(1, 2)]
    [TestCase(4, 3)]
    [TestCase(9, 8)]
    [TestCase(20, 8)]
    public void FailedDetectionFallsBackToLogicalProcessorsMinusOneClampedTwoToEight(int logicalProcessorCount, int expectedWorkerCount)
    {
        Assert.AreEqual(expectedWorkerCount, JobWorkerRule.WorkerCountWhenDetectionFails(logicalProcessorCount));
    }
}
