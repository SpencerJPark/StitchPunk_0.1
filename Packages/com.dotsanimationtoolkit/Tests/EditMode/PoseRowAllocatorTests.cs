// Copyright (c) 2026 Spencer Park. All rights reserved.

using System.Collections.Generic;
using NUnit.Framework;
using Unity.Collections;

namespace DotsAnimationToolkit.Tests.EditMode
{
    /// <summary>EditMode coverage of <see cref="PoseRowAllocator"/> row hand-out and release.</summary>
    public sealed class PoseRowAllocatorTests
    {
        [Test]
        public void EachRow_IsHandedOutOnce()
        {
            const int RowCount = 8;
            PoseRowAllocator allocator = new PoseRowAllocator(RowCount, Allocator.Persistent);
            HashSet<int> seenRows = new HashSet<int>();
            for (int takeIndex = 0; takeIndex < RowCount; takeIndex++)
            {
                int row = allocator.Take();
                Assert.That(row, Is.InRange(0, RowCount - 1));
                Assert.That(seenRows.Add(row), Is.True, "row handed out twice");
            }
            Assert.That(allocator.FreeCount, Is.EqualTo(0));
            allocator.Dispose();
        }

        [Test]
        public void FreedRow_IsReused()
        {
            PoseRowAllocator allocator = new PoseRowAllocator(3, Allocator.Persistent);
            allocator.Take();
            int middleRow = allocator.Take();
            allocator.Take();
            allocator.Free(middleRow);
            Assert.That(allocator.Take(), Is.EqualTo(middleRow));
            allocator.Dispose();
        }

        [Test]
        public void Exhaustion_ReturnsMinusOne()
        {
            PoseRowAllocator allocator = new PoseRowAllocator(2, Allocator.Persistent);
            allocator.Take();
            allocator.Take();
            Assert.That(allocator.Take(), Is.EqualTo(-1));
            allocator.Dispose();
        }

        [Test]
        public void DoubleFree_DoesNotHandOneRowToTwoTakers()
        {
            PoseRowAllocator allocator = new PoseRowAllocator(2, Allocator.Persistent);
            int firstRow = allocator.Take();
            allocator.Take();
            allocator.Free(firstRow);
            allocator.Free(firstRow);
            allocator.Free(99);
            Assert.That(allocator.FreeCount, Is.EqualTo(1));
            Assert.That(allocator.Take(), Is.EqualTo(firstRow));
            Assert.That(allocator.Take(), Is.EqualTo(-1));
            allocator.Dispose();
        }
    }
}
