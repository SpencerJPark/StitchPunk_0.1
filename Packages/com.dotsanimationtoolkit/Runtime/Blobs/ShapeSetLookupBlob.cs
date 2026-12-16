// Copyright (c) 2026 Spencer Park. All rights reserved.

using Unity.Collections;
using Unity.Entities;

namespace DotsAnimationToolkit
{
    /// <summary>Shape and part names of one baked shape set. A shape's position in <see cref="shapes"/> is its row in the shape table.</summary>
    public struct ShapeSetLookupBlob
    {
        public BlobArray<ShapeSetLookupShape> shapes;
    }

    public struct ShapeSetLookupShape
    {
        public FixedString64Bytes name;
        public int nameHash; // ShapeSetLookupApi.HashShapeName, so clips find a shape without comparing strings
        public BlobArray<FixedString64Bytes> partNames; // the index is the part id
    }
}
