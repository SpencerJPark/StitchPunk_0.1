using DotsMovementToolkit;
using NUnit.Framework;
using Unity.Collections;
using Unity.Mathematics;

namespace StitchPunk.Tests.PlayMode
{
    public class CrowdWallInvariantTests
    {
        private const int GridSize = 40;
        private const float CellSize = 2f;
        private const byte WallCost = 255;
        private const byte OpenCost = 1;

        private static NativeArray<byte> BuildCostMapWithBorderAndBlocks()
        {
            NativeArray<byte> costs = new NativeArray<byte>(GridSize * GridSize, Allocator.Temp);
            for (int cellIndex = 0; cellIndex < costs.Length; cellIndex++)
            {
                costs[cellIndex] = OpenCost;
            }

            for (int edgeIndex = 0; edgeIndex < GridSize; edgeIndex++)
            {
                costs[edgeIndex] = WallCost;
                costs[(GridSize - 1) * GridSize + edgeIndex] = WallCost;
                costs[edgeIndex * GridSize] = WallCost;
                costs[edgeIndex * GridSize + GridSize - 1] = WallCost;
            }

            for (int blockRow = 10; blockRow < 16; blockRow++)
            {
                for (int blockColumn = 8; blockColumn < 30; blockColumn++)
                {
                    costs[blockRow * GridSize + blockColumn] = WallCost;
                }
            }

            for (int blockRow = 22; blockRow < 34; blockRow++)
            {
                for (int blockColumn = 20; blockColumn < 24; blockColumn++)
                {
                    costs[blockRow * GridSize + blockColumn] = WallCost;
                }
            }

            return costs;
        }

        private static float3 RandomWalkablePosition(ref Random random, NativeArray<byte> costs)
        {
            while (true)
            {
                float3 candidate = new float3(random.NextFloat(0f, GridSize * CellSize), 0f, random.NextFloat(0f, GridSize * CellSize));
                if (PathfindingUtils.IsWalkable(candidate, GridSize, GridSize, costs, CellSize, float3.zero, WallCost))
                {
                    return candidate;
                }
            }
        }

        [Test]
        public void TwoHundredWalkersNeverEndAStepInAWallCell()
        {
            NativeArray<byte> costs = BuildCostMapWithBorderAndBlocks();
            Random random = new Random(12345u);
            const int walkerCount = 200;
            const int stepCount = 2000;
            float stepLength = 3f * 0.05f;

            NativeArray<float3> positions = new NativeArray<float3>(walkerCount, Allocator.Temp);
            NativeArray<float3> targets = new NativeArray<float3>(walkerCount, Allocator.Temp);
            for (int walkerIndex = 0; walkerIndex < walkerCount; walkerIndex++)
            {
                positions[walkerIndex] = RandomWalkablePosition(ref random, costs);
                targets[walkerIndex] = new float3(random.NextFloat(0f, GridSize * CellSize), 0f, random.NextFloat(0f, GridSize * CellSize));
            }

            for (int stepIndex = 0; stepIndex < stepCount; stepIndex++)
            {
                for (int walkerIndex = 0; walkerIndex < walkerCount; walkerIndex++)
                {
                    float3 toTarget = targets[walkerIndex] - positions[walkerIndex];
                    float distance = math.length(toTarget);
                    if (distance < stepLength || stepIndex % 100 == 0)
                    {
                        targets[walkerIndex] = new float3(random.NextFloat(0f, GridSize * CellSize), 0f, random.NextFloat(0f, GridSize * CellSize));
                        toTarget = targets[walkerIndex] - positions[walkerIndex];
                        distance = math.length(toTarget);
                    }

                    float3 desiredStep = distance > 0.0001f ? toTarget / distance * stepLength : float3.zero;
                    float3 allowedStep = NavGridStep.Resolve(positions[walkerIndex], desiredStep, GridSize, GridSize, costs, CellSize, float3.zero, WallCost);
                    positions[walkerIndex] += allowedStep;

                    Assert.IsTrue(
                        PathfindingUtils.IsWalkable(positions[walkerIndex], GridSize, GridSize, costs, CellSize, float3.zero, WallCost),
                        "walker " + walkerIndex + " entered a wall cell at step " + stepIndex);
                }
            }

            positions.Dispose();
            targets.Dispose();
            costs.Dispose();
        }

        [Test]
        public void WalkerStartingInsideAWallCellMayStepOut()
        {
            NativeArray<byte> costs = BuildCostMapWithBorderAndBlocks();
            float3 insideWall = new float3(1f, 0f, 20f);
            float3 stepTowardOpenGround = new float3(0.15f, 0f, 0f);

            float3 allowedStep = NavGridStep.Resolve(insideWall, stepTowardOpenGround, GridSize, GridSize, costs, CellSize, float3.zero, WallCost);

            Assert.AreEqual(stepTowardOpenGround.x, allowedStep.x, 0.0001f);
            costs.Dispose();
        }
    }
}
