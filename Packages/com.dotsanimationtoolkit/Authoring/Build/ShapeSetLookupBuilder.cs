// Copyright (c) 2026 Spencer Park. All rights reserved.

using System.Collections.Generic;
using Unity.Collections;
using Unity.Entities;

namespace DotsAnimationToolkit.Authoring
{
    public static class ShapeSetLookupBuilder
    {
        // Order is the baked table's, not the asset list's: the list can be reordered after a bake.
        public static BlobAssetReference<ShapeSetLookupBlob> Build(ShapeSetAsset shapeSet, Allocator allocator)
        {
            BlobBuilder builder = new BlobBuilder(Allocator.Temp);
            ref ShapeSetLookupBlob root = ref builder.ConstructRoot<ShapeSetLookupBlob>();
            BlobBuilderArray<ShapeSetLookupShape> shapes = builder.Allocate(ref root.shapes, shapeSet.bakedShapeStableIds.Count);
            for (int bakedIndex = 0; bakedIndex < shapeSet.bakedShapeStableIds.Count; bakedIndex++)
            {
                // A shape removed since the bake keeps its row and loses its name, so nothing can ask for it.
                ShapeSetShape shape = shapeSet.FindShapeByStableId(shapeSet.bakedShapeStableIds[bakedIndex]);
                List<string> partNames = shape != null ? shape.partNames : null;
                int partCount = partNames != null ? partNames.Count : 0;
                shapes[bakedIndex].name = ToFixedName(shape != null ? shape.name : string.Empty);
                shapes[bakedIndex].nameHash = shape != null
                    ? ShapeSetLookupApi.HashShapeName(shapes[bakedIndex].name)
                    : ShapeSetLookupApi.NoShapeHash;
                BlobBuilderArray<FixedString64Bytes> bakedPartNames = builder.Allocate(ref shapes[bakedIndex].partNames, partCount);
                for (int partId = 0; partId < partCount; partId++)
                {
                    bakedPartNames[partId] = ToFixedName(partNames[partId]);
                }
            }

            BlobAssetReference<ShapeSetLookupBlob> lookup = builder.CreateBlobAssetReference<ShapeSetLookupBlob>(allocator);
            builder.Dispose();
            return lookup;
        }

        // A name over 61 bytes is cut, so code must look it up with the same cut.
        public static FixedString64Bytes ToFixedName(string name)
        {
            FixedString64Bytes fixedName = default;
            fixedName.CopyFromTruncated(name ?? string.Empty);
            return fixedName;
        }
    }
}
