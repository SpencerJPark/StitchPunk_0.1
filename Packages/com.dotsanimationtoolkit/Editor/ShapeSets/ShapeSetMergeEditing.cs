// Copyright (c) 2026 Spencer Park. All rights reserved.

using System;
using System.Collections.Generic;
using DotsAnimationToolkit.Authoring;
using UnityEditor;
using UnityEngine;

namespace DotsAnimationToolkit.Editor
{
    // What joining two sets costs, counted with one object of each shape.
    public struct ShapeSetMergeForecast
    {
        public int triangleBudgetBefore;
        public int triangleBudgetAfter;
        public int vertexCountBefore;
        public int vertexCountAfter;
        public float paddingShareAfter;

        public bool WastesMoreThanItDraws => paddingShareAfter > ToolkitDrawFamilyReport.WastefulPaddingShare;
    }

    // Everything that names the absorbed set directly.
    public sealed class ShapeSetReferences
    {
        public readonly List<string> prefabPaths = new List<string>();
        public readonly List<string> clipPaths = new List<string>();

        // Listed, never edited: a scene may hold unsaved work.
        public readonly List<string> scenePaths = new List<string>();
    }

    // Joins two shape sets on one texture array, so objects of both draw together.
    public static class ShapeSetMergeEditing
    {
        public static bool CanMerge(ShapeSetAsset target, ShapeSetAsset absorbed, out string refusal)
        {
            refusal = string.Empty;
            if (target == null || absorbed == null)
            {
                refusal = "Pick a set to merge in.";
            }
            else if (target == absorbed)
            {
                refusal = "Pick a different set.";
            }
            else if (absorbed.shapes.Count == 0)
            {
                refusal = "'" + absorbed.name + "' has no shapes.";
            }
            else if (target.array != null && target.array != absorbed.array)
            {
                refusal = "'" + absorbed.name + "' uses another texture array. One draw needs one array.";
            }
            else if (target.triangleBudgetIsOwnerSet && target.ownerTriangleBudget < absorbed.LargestShapeTriangleCount)
            {
                refusal = "The budget is set by hand to " + target.ownerTriangleBudget + ", but '" + absorbed.name
                    + "' needs " + absorbed.LargestShapeTriangleCount + ".";
            }
            else
            {
                foreach (ShapeSetShape absorbedShape in absorbed.shapes)
                {
                    // Clips and code find a shape by name, so renaming one here would break them without a word.
                    if (absorbedShape != null && target.FindShapeIndex(absorbedShape.name) >= 0)
                    {
                        refusal = "Both sets have a shape named '" + absorbedShape.name + "'. Rename one first.";
                        break;
                    }
                }
            }

            return refusal.Length == 0;
        }

        public static ShapeSetMergeForecast Forecast(ShapeSetAsset target, ShapeSetAsset absorbed)
        {
            ShapeSetMergeForecast forecast = new ShapeSetMergeForecast
            {
                triangleBudgetBefore = target.TriangleBudget,
                triangleBudgetAfter = target.triangleBudgetIsOwnerSet
                    ? target.ownerTriangleBudget
                    : Mathf.Max(target.LargestShapeTriangleCount, absorbed.LargestShapeTriangleCount),
            };
            int drawnTriangleCount = CountDrawnTriangles(target) + CountDrawnTriangles(absorbed);
            int shapeCount = target.shapes.Count + absorbed.shapes.Count;
            forecast.vertexCountBefore = (target.shapes.Count * target.TriangleBudget + absorbed.shapes.Count * absorbed.TriangleBudget) * 3;
            forecast.vertexCountAfter = shapeCount * forecast.triangleBudgetAfter * 3;
            forecast.paddingShareAfter = forecast.vertexCountAfter > 0
                ? 1f - drawnTriangleCount * 3f / forecast.vertexCountAfter
                : 0f;
            return forecast;
        }

        // Copies the shapes only. Shape ids are kept, so a later re-fuse still finds its shape.
        public static bool TryMergeShapes(ShapeSetAsset target, ShapeSetAsset absorbed, out string refusal)
        {
            if (!CanMerge(target, absorbed, out refusal))
            {
                return false;
            }

            Undo.RecordObject(target, "Merge shape sets");
            if (target.array == null)
            {
                target.array = absorbed.array;
            }

            foreach (ShapeSetShape absorbedShape in absorbed.shapes)
            {
                if (absorbedShape != null)
                {
                    target.shapes.Add(CopyShape(absorbedShape));
                }
            }

            EditorUtility.SetDirty(target);
            return true;
        }

        public static ShapeSetReferences FindReferences(ShapeSetAsset absorbed)
        {
            ShapeSetReferences references = new ShapeSetReferences();
            string absorbedPath = AssetDatabase.GetAssetPath(absorbed);
            AddPathsNaming(absorbedPath, "t:Prefab", references.prefabPaths);
            AddPathsNaming(absorbedPath, "t:ClipAsset", references.clipPaths);
            AddPathsNaming(absorbedPath, "t:Scene", references.scenePaths);
            return references;
        }

        // Prefabs and clips only. Not undoable: each file is saved as it is changed.
        public static void RepointReferences(ShapeSetReferences references, ShapeSetAsset absorbed, ShapeSetAsset target)
        {
            foreach (string prefabPath in references.prefabPaths)
            {
                RepointPrefab(AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath), absorbed, target);
            }

            foreach (string clipPath in references.clipPaths)
            {
                ClipAsset clip = AssetDatabase.LoadAssetAtPath<ClipAsset>(clipPath);
                foreach (ShapeTrack shapeTrack in clip.shapeTracks)
                {
                    if (shapeTrack.shapeSet == absorbed)
                    {
                        shapeTrack.shapeSet = target;
                    }
                }

                EditorUtility.SetDirty(clip);
                AssetDatabase.SaveAssetIfDirty(clip);
            }
        }

        private static void RepointPrefab(GameObject prefabRoot, ShapeSetAsset absorbed, ShapeSetAsset target)
        {
            bool changed = false;
            foreach (ShapeSetRendererAuthoring shapeRenderer in prefabRoot.GetComponentsInChildren<ShapeSetRendererAuthoring>(true))
            {
                SerializedObject serializedRenderer = new SerializedObject(shapeRenderer);
                SerializedProperty shapeSetProperty = serializedRenderer.FindProperty(nameof(ShapeSetRendererAuthoring.shapeSet));
                // A value that comes from a nested prefab changes with that prefab; writing it here would pin an override.
                bool isInherited = PrefabUtility.IsPartOfPrefabInstance(shapeRenderer) && !shapeSetProperty.prefabOverride;
                if (shapeSetProperty.objectReferenceValue != absorbed || isInherited)
                {
                    continue;
                }

                shapeSetProperty.objectReferenceValue = target;
                serializedRenderer.ApplyModifiedPropertiesWithoutUndo();
                changed = true;
            }

            if (changed)
            {
                PrefabUtility.SavePrefabAsset(prefabRoot);
            }
        }

        private static void AddPathsNaming(string namedAssetPath, string searchFilter, List<string> foundPaths)
        {
            if (string.IsNullOrEmpty(namedAssetPath))
            {
                return;
            }

            foreach (string assetGuid in AssetDatabase.FindAssets(searchFilter))
            {
                string assetPath = AssetDatabase.GUIDToAssetPath(assetGuid);
                if (Array.IndexOf(AssetDatabase.GetDependencies(assetPath, false), namedAssetPath) >= 0)
                {
                    foundPaths.Add(assetPath);
                }
            }
        }

        private static int CountDrawnTriangles(ShapeSetAsset set)
        {
            int triangleCount = 0;
            foreach (ShapeSetShape shape in set.shapes)
            {
                triangleCount += shape != null ? shape.TriangleCount : 0;
            }

            return triangleCount;
        }

        private static ShapeSetShape CopyShape(ShapeSetShape original)
        {
            return new ShapeSetShape
            {
                stableId = original.stableId,
                name = original.name,
                sourceKind = original.sourceKind,
                source = original.source,
                facingIndex = original.facingIndex,
                cutAddress = original.cutAddress,
                corners = new List<ShapeSetCorner>(original.corners),
                partNames = new List<string>(original.partNames),
                bounds = original.bounds,
            };
        }
    }
}
