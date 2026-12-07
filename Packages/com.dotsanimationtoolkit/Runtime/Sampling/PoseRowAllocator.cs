// Copyright (c) 2026 Spencer Park. All rights reserved.

using System;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;

namespace DotsAnimationToolkit
{
    /// <summary>Hands out rows of the pose-row texture, one per ragdolling or dead merged actor.</summary>
    public struct PoseRowAllocator : IDisposable
    {
        private NativeList<int> freeRowStack;
        private NativeArray<byte> takenFlags;

        public PoseRowAllocator(int rowCount, Allocator allocator)
        {
            int safeRowCount = rowCount < 0 ? 0 : rowCount;
            freeRowStack = new NativeList<int>(safeRowCount, allocator);
            takenFlags = new NativeArray<byte>(safeRowCount, allocator, NativeArrayOptions.ClearMemory);
            // Descending push so row 0 pops first on a fresh allocator.
            for (int row = safeRowCount - 1; row >= 0; row--)
            {
                freeRowStack.Add(row);
            }
        }

        public bool IsCreated => takenFlags.IsCreated;

        public int RowCount => takenFlags.IsCreated ? takenFlags.Length : 0;

        public int FreeCount => freeRowStack.IsCreated ? freeRowStack.Length : 0;

        public int Take()
        {
            if (!freeRowStack.IsCreated || freeRowStack.Length == 0)
            {
                return -1;
            }
            int lastIndex = freeRowStack.Length - 1;
            int row = freeRowStack[lastIndex];
            freeRowStack.RemoveAt(lastIndex);
            takenFlags[row] = 1;
            return row;
        }

        // A row that is out of range or not taken is ignored so a double release cannot duplicate it on the stack.
        public void Free(int row)
        {
            if (!takenFlags.IsCreated || row < 0 || row >= takenFlags.Length || takenFlags[row] == 0)
            {
                return;
            }
            takenFlags[row] = 0;
            freeRowStack.Add(row);
        }

        public void Dispose()
        {
            if (freeRowStack.IsCreated)
            {
                freeRowStack.Dispose();
            }
            if (takenFlags.IsCreated)
            {
                takenFlags.Dispose();
            }
        }
    }
}
