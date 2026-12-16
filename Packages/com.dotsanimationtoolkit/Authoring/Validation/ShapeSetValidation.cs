// Copyright (c) 2026 Spencer Park. All rights reserved.

using System;

namespace DotsAnimationToolkit.Authoring
{
    /// <summary>Names to baked indices for a shape set. A missing name is always a problem in words, never index 0.</summary>
    public static class ShapeSetValidation
    {
        /// <param name="bakedShapeIndex">The shape's row in the baked table, which is the runtime shape index.</param>
        public static bool TryResolveShape(ShapeSetAsset shapeSet, string shapeName, out int bakedShapeIndex, out string problem)
        {
            bakedShapeIndex = -1;
            if (shapeSet == null)
            {
                problem = "No shape set is assigned.";
                return false;
            }

            if (shapeSet.templateMesh == null || shapeSet.shapeTable == null || shapeSet.material == null
                || shapeSet.bakedShapeStableIds.Count == 0)
            {
                problem = "Shape set '" + shapeSet.name + "' has not been baked. Open it and press Bake.";
                return false;
            }

            if (string.IsNullOrEmpty(shapeName))
            {
                problem = "No shape is picked from '" + shapeSet.name + "'.";
                return false;
            }

            int listIndex = shapeSet.FindShapeIndex(shapeName);
            if (listIndex < 0)
            {
                problem = "Shape set '" + shapeSet.name + "' has no shape named '" + shapeName + "'.";
                return false;
            }

            bakedShapeIndex = shapeSet.bakedShapeStableIds.IndexOf(shapeSet.shapes[listIndex].stableId);
            if (bakedShapeIndex < 0)
            {
                problem = "Shape '" + shapeName + "' was added to '" + shapeSet.name + "' after its last bake. Bake the set again.";
                return false;
            }

            problem = string.Empty;
            return true;
        }

        // An instance can change shape while its bones stay, so a part numbered differently in another shape would jump
        // to the wrong bone.
        public static bool TryResolvePart(
            ShapeSetAsset shapeSet, int bakedShapeIndex, string partName, out int partId, out string problem)
        {
            partId = -1;
            ShapeSetShape shape = shapeSet.FindShapeByStableId(shapeSet.bakedShapeStableIds[bakedShapeIndex]);
            if (shape.partNames == null || shape.partNames.Count == 0)
            {
                problem = "Shape '" + shape.name + "' has no part names. Fuse it again from its assembly.";
                return false;
            }

            if (string.IsNullOrEmpty(partName))
            {
                problem = "No part is picked.";
                return false;
            }

            int foundPartId = shape.partNames.IndexOf(partName);
            if (foundPartId < 0)
            {
                problem = "Shape '" + shape.name + "' has no part named '" + partName + "'.";
                return false;
            }

            if (foundPartId >= PoseRowStore.BonesPerRow)
            {
                problem = "Part '" + partName + "' is number " + foundPartId + "; only the first "
                    + PoseRowStore.BonesPerRow + " parts of a shape can move.";
                return false;
            }

            foreach (ShapeSetShape otherShape in shapeSet.shapes)
            {
                int otherPartId = otherShape == null || otherShape.partNames == null ? -1 : otherShape.partNames.IndexOf(partName);
                if (otherPartId >= 0 && otherPartId != foundPartId)
                {
                    problem = "Part '" + partName + "' is number " + foundPartId + " in '" + shape.name + "' but "
                        + otherPartId + " in '" + otherShape.name + "'. Give both assemblies the same part order and fuse again.";
                    return false;
                }
            }

            partId = foundPartId;
            problem = string.Empty;
            return true;
        }
    }
}
