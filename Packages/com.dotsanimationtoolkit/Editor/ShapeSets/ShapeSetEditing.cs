// Copyright (c) 2026 Spencer Park. All rights reserved.

using System;
using System.Collections.Generic;
using DotsAnimationToolkit.Authoring;
using UnityEditor;
using UnityEngine;

namespace DotsAnimationToolkit.Editor
{
    public static class ShapeSetEditing
    {
        public static bool TryAddOrUpdateAssemblyShape(ShapeSetAsset set, SheetAssemblyAsset assembly, int facingIndex,
            string shapeName, out int shapeIndex, out string refusal)
        {
            shapeIndex = -1;
            List<ShapeSetCorner> fusedCorners = new List<ShapeSetCorner>();
            if (!ShapeSetFuseBuilder.TryFuseAssemblyView(assembly, facingIndex, set.array, fusedCorners,
                out Texture2DArray usedArray, out refusal))
            {
                return false;
            }

            int existingIndex = FindShapeIndex(set, ShapeSetShapeSourceKind.AssemblyView, assembly, facingIndex, string.Empty);
            string desiredName = string.IsNullOrWhiteSpace(shapeName) ? DefaultShapeNameForView(assembly, facingIndex) : shapeName;
            shapeIndex = ApplyFusedShape(set, existingIndex, ShapeSetShapeSourceKind.AssemblyView, assembly, facingIndex,
                string.Empty, desiredName, fusedCorners, PartNamesOf(assembly), usedArray);
            return true;
        }

        public static bool TryAddOrUpdateCutShape(ShapeSetAsset set, CutoutAsset cutout, string cutAddress, string shapeName,
            out int shapeIndex, out string refusal)
        {
            shapeIndex = -1;
            List<ShapeSetCorner> fusedCorners = new List<ShapeSetCorner>();
            if (!ShapeSetFuseBuilder.TryFuseStandaloneCut(cutout, cutAddress, set.array, fusedCorners,
                out Texture2DArray usedArray, out refusal))
            {
                return false;
            }

            int existingIndex = FindShapeIndex(set, ShapeSetShapeSourceKind.StandaloneCut, cutout, 0, cutAddress);
            string desiredName = string.IsNullOrWhiteSpace(shapeName) ? cutAddress : shapeName;
            shapeIndex = ApplyFusedShape(set, existingIndex, ShapeSetShapeSourceKind.StandaloneCut, cutout, 0, cutAddress,
                desiredName, fusedCorners, new List<string> { cutAddress }, usedArray);
            return true;
        }

        public static string DefaultShapeNameForView(SheetAssemblyAsset assembly, int facingIndex)
        {
            return assembly.name + " " + assembly.FacingName(facingIndex);
        }

        public static string MakeUniqueShapeName(ShapeSetAsset set, string desiredName, int ignoredShapeIndex)
        {
            string candidateName = desiredName;
            int suffixNumber = 2;
            while (IsNameTaken(set, candidateName, ignoredShapeIndex))
            {
                candidateName = desiredName + " " + suffixNumber;
                suffixNumber++;
            }

            return candidateName;
        }

        public static bool TryRenameShape(ShapeSetAsset set, int shapeIndex, string newName, out string refusal)
        {
            refusal = string.Empty;
            if (shapeIndex < 0 || shapeIndex >= set.shapes.Count)
            {
                refusal = "That shape does not exist.";
                return false;
            }

            string trimmedName = newName == null ? string.Empty : newName.Trim();
            if (trimmedName.Length == 0)
            {
                refusal = "A shape needs a name.";
                return false;
            }

            if (IsNameTaken(set, trimmedName, shapeIndex))
            {
                refusal = "Another shape is already named '" + trimmedName + "'.";
                return false;
            }

            Undo.RecordObject(set, "Rename shape");
            set.shapes[shapeIndex].name = trimmedName;
            EditorUtility.SetDirty(set);
            return true;
        }

        public static void RemoveShape(ShapeSetAsset set, int shapeIndex)
        {
            if (shapeIndex < 0 || shapeIndex >= set.shapes.Count)
            {
                return;
            }

            Undo.RecordObject(set, "Remove shape");
            set.shapes.RemoveAt(shapeIndex);
            EditorUtility.SetDirty(set);
        }

        public static void MoveShape(ShapeSetAsset set, int fromIndex, int toIndex)
        {
            if (fromIndex < 0 || fromIndex >= set.shapes.Count)
            {
                return;
            }

            int clampedToIndex = Mathf.Clamp(toIndex, 0, set.shapes.Count - 1);
            if (clampedToIndex == fromIndex)
            {
                return;
            }

            Undo.RecordObject(set, "Move shape");
            ShapeSetShape movedShape = set.shapes[fromIndex];
            set.shapes.RemoveAt(fromIndex);
            set.shapes.Insert(clampedToIndex, movedShape);
            EditorUtility.SetDirty(set);
        }

        public static void SetTriangleBudget(ShapeSetAsset set, bool isOwnerSet, int ownerBudget)
        {
            Undo.RecordObject(set, "Set triangle budget");
            set.triangleBudgetIsOwnerSet = isOwnerSet;
            set.ownerTriangleBudget = Mathf.Max(1, ownerBudget);
            EditorUtility.SetDirty(set);
        }

        public static int IndexOfShapeDrivingBudget(ShapeSetAsset set)
        {
            int drivingIndex = -1;
            int largestTriangleCount = 0;
            for (int shapeIndex = 0; shapeIndex < set.shapes.Count; shapeIndex++)
            {
                ShapeSetShape shape = set.shapes[shapeIndex];
                if (shape != null && shape.TriangleCount > largestTriangleCount)
                {
                    largestTriangleCount = shape.TriangleCount;
                    drivingIndex = shapeIndex;
                }
            }

            return drivingIndex;
        }

        public static ShapeSetAsset CreateShapeSetAsset(string assetPath)
        {
            ShapeSetAsset createdSet = ScriptableObject.CreateInstance<ShapeSetAsset>();
            string uniquePath = AssetDatabase.GenerateUniqueAssetPath(assetPath);
            AssetDatabase.CreateAsset(createdSet, uniquePath);
            return createdSet;
        }

        private static int ApplyFusedShape(ShapeSetAsset set, int existingIndex, ShapeSetShapeSourceKind sourceKind,
            UnityEngine.Object source, int facingIndex, string cutAddress, string desiredName,
            List<ShapeSetCorner> fusedCorners, List<string> partNames, Texture2DArray usedArray)
        {
            Undo.RecordObject(set, "Fuse into shape set");
            if (set.array == null)
            {
                set.array = usedArray;
            }

            int shapeIndex = existingIndex;
            if (existingIndex >= 0)
            {
                ShapeSetShape existingShape = set.shapes[existingIndex];
                existingShape.corners = fusedCorners;
                existingShape.partNames = partNames;
                existingShape.bounds = ShapeSetFuseBuilder.MeasureBounds(fusedCorners);
            }
            else
            {
                ShapeSetShape addedShape = new ShapeSetShape();
                addedShape.stableId = Guid.NewGuid().ToString("N");
                addedShape.name = MakeUniqueShapeName(set, desiredName, -1);
                addedShape.sourceKind = sourceKind;
                addedShape.source = source;
                addedShape.facingIndex = facingIndex;
                addedShape.cutAddress = cutAddress;
                addedShape.corners = fusedCorners;
                addedShape.partNames = partNames;
                addedShape.bounds = ShapeSetFuseBuilder.MeasureBounds(fusedCorners);
                set.shapes.Add(addedShape);
                shapeIndex = set.shapes.Count - 1;
            }

            EditorUtility.SetDirty(set);
            return shapeIndex;
        }

        private static List<string> PartNamesOf(SheetAssemblyAsset assembly)
        {
            List<string> partNames = new List<string>(assembly.parts.Count);
            for (int partIndex = 0; partIndex < assembly.parts.Count; partIndex++)
            {
                partNames.Add(assembly.parts[partIndex].name);
            }

            return partNames;
        }

        private static int FindShapeIndex(ShapeSetAsset set, ShapeSetShapeSourceKind sourceKind, UnityEngine.Object source,
            int facingIndex, string cutAddress)
        {
            for (int shapeIndex = 0; shapeIndex < set.shapes.Count; shapeIndex++)
            {
                ShapeSetShape shape = set.shapes[shapeIndex];
                if (shape == null || shape.sourceKind != sourceKind || shape.source != source)
                {
                    continue;
                }

                bool sameSlot = sourceKind == ShapeSetShapeSourceKind.AssemblyView
                    ? shape.facingIndex == facingIndex
                    : string.Equals(shape.cutAddress, cutAddress, StringComparison.Ordinal);
                if (sameSlot)
                {
                    return shapeIndex;
                }
            }

            return -1;
        }

        private static bool IsNameTaken(ShapeSetAsset set, string candidateName, int ignoredShapeIndex)
        {
            for (int shapeIndex = 0; shapeIndex < set.shapes.Count; shapeIndex++)
            {
                if (shapeIndex != ignoredShapeIndex && set.shapes[shapeIndex] != null
                    && string.Equals(set.shapes[shapeIndex].name, candidateName, StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }
    }
}
