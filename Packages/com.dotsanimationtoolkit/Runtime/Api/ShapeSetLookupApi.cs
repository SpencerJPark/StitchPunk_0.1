// Copyright (c) 2026 Spencer Park. All rights reserved.

using Unity.Collections;

namespace DotsAnimationToolkit
{
    /// <summary>Name to index over a baked shape set. Look a name up once and keep the index: the search compares every name.</summary>
    public static class ShapeSetLookupApi
    {
        /// <param name="shapeIndex">The value for <see cref="ShapeIndexProperty"/> on success; -1 on failure.</param>
        public static bool TryFindShape(ref ShapeSetLookupBlob lookup, in FixedString64Bytes shapeName, out int shapeIndex)
        {
            for (int candidateIndex = 0; candidateIndex < lookup.shapes.Length; candidateIndex++)
            {
                if (lookup.shapes[candidateIndex].name.Equals(shapeName))
                {
                    shapeIndex = candidateIndex;
                    return true;
                }
            }

            shapeIndex = -1;
            return false;
        }

        /// <param name="partId">The part's bone index and frame slot on success; -1 on failure.</param>
        public static bool TryFindPart(
            ref ShapeSetLookupBlob lookup, int shapeIndex, in FixedString64Bytes partName, out int partId)
        {
            partId = -1;
            if (shapeIndex < 0 || shapeIndex >= lookup.shapes.Length)
            {
                return false;
            }

            ref ShapeSetLookupShape shape = ref lookup.shapes[shapeIndex];
            for (int candidateId = 0; candidateId < shape.partNames.Length; candidateId++)
            {
                if (shape.partNames[candidateId].Equals(partName))
                {
                    partId = candidateId;
                    return true;
                }
            }

            return false;
        }
    }
}
