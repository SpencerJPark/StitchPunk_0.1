// Copyright (c) 2026 Spencer Park. All rights reserved.

using System.Collections.Generic;
using System.IO;
using DotsAnimationToolkit.Authoring;
using UnityEditor;
using UnityEngine;

namespace DotsAnimationToolkit.Editor
{
    public static class ShapeSetBakeBuilder
    {
        public static bool TryBuildBakeOutputs(ShapeSetAsset set, out Mesh templateMesh, out Texture2D shapeTable,
            out ShapeSetTableLayout layout, out Bounds unionBounds, out string problem)
        {
            templateMesh = null;
            shapeTable = null;
            layout = default;
            unionBounds = default;
            problem = string.Empty;

            if (set == null)
            {
                problem = "There is no shape set to bake.";
                return false;
            }

            if (set.shapes.Count == 0)
            {
                problem = "The shape set has no shapes.";
                return false;
            }

            int triangleBudget = set.TriangleBudget;
            if (triangleBudget < 1)
            {
                problem = "The triangle budget must be at least 1.";
                return false;
            }

            for (int shapeIndex = 0; shapeIndex < set.shapes.Count; shapeIndex++)
            {
                ShapeSetShape shape = set.shapes[shapeIndex];
                if (shape == null || shape.corners.Count == 0)
                {
                    string shapeName = shape != null ? shape.name : "Shape " + shapeIndex;
                    problem = "'" + shapeName + "' has no triangles.";
                    return false;
                }

                if (shape.TriangleCount > triangleBudget)
                {
                    problem = "'" + shape.name + "' has " + shape.TriangleCount + " triangles, over the budget of "
                        + triangleBudget + ".";
                    return false;
                }
            }

            List<IReadOnlyList<ShapeSetCorner>> paddedShapes = new List<IReadOnlyList<ShapeSetCorner>>(set.shapes.Count);
            Bounds measuredUnion = ShapeSetFuseBuilder.MeasureBounds(set.shapes[0].corners);
            for (int shapeIndex = 0; shapeIndex < set.shapes.Count; shapeIndex++)
            {
                ShapeSetShape shape = set.shapes[shapeIndex];
                List<ShapeSetCorner> paddedCorners = new List<ShapeSetCorner>(triangleBudget * 3);
                ShapeSetTableMath.PadToBudget(shape.corners, triangleBudget, paddedCorners);
                paddedShapes.Add(paddedCorners);
                measuredUnion.Encapsulate(ShapeSetFuseBuilder.MeasureBounds(shape.corners));
            }

            layout = ShapeSetTableMath.LayoutFor(triangleBudget, set.shapes.Count);
            Texture2D builtTable = new Texture2D(layout.width, layout.height, TextureFormat.RGBAFloat, false, true);
            builtTable.name = set.name + "_ShapeTable";
            builtTable.filterMode = FilterMode.Point;
            builtTable.wrapMode = TextureWrapMode.Clamp;
            builtTable.anisoLevel = 0;
            builtTable.SetPixels(ShapeSetTableMath.WriteTablePixels(paddedShapes, layout));
            builtTable.Apply(false, false);

            Mesh builtMesh = new Mesh();
            builtMesh.name = set.name + "_TemplateMesh";
            ShapeSetTableMath.FillTemplateMesh(builtMesh, paddedShapes[0], measuredUnion);

            templateMesh = builtMesh;
            shapeTable = builtTable;
            unionBounds = measuredUnion;
            return true;
        }

        public static bool TryBake(ShapeSetAsset set, out string problem)
        {
            if (!TryBuildBakeOutputs(set, out Mesh freshMesh, out Texture2D freshTable, out ShapeSetTableLayout layout,
                out Bounds unionBounds, out problem))
            {
                return false;
            }

            Mesh finalMesh = freshMesh;
            Texture2D finalTable = freshTable;
            bool setIsPersistent = EditorUtility.IsPersistent(set);
            if (setIsPersistent)
            {
                string setPath = AssetDatabase.GetAssetPath(set);
                string folder = Path.GetDirectoryName(setPath).Replace('\\', '/');
                finalMesh = WriteInPlace(freshMesh, set.templateMesh, folder + "/" + set.name + "_TemplateMesh.asset");
                finalTable = WriteInPlace(freshTable, set.shapeTable, folder + "/" + set.name + "_ShapeTable.asset");
            }
            else
            {
                DestroyIfTransient(set.templateMesh);
                DestroyIfTransient(set.shapeTable);
            }

            int triangleBudget = set.TriangleBudget;
            Undo.RecordObject(set, "Bake shape set");
            set.templateMesh = finalMesh;
            set.shapeTable = finalTable;
            set.unionBounds = unionBounds;
            set.bakedTriangleBudget = triangleBudget;
            set.bakedShapeCount = set.shapes.Count;
            set.bakedShapeStableIds.Clear();
            foreach (ShapeSetShape shape in set.shapes)
            {
                set.bakedShapeStableIds.Add(shape.stableId);
            }

            set.tableWidth = layout.width;
            set.tableHeight = layout.height;
            set.tableRowsPerShape = layout.rowsPerShape;
            set.tableTexelsPerCorner = layout.texelsPerCorner;
            set.bakedSourceHash = ShapeSetTableMath.HashShapes(set.shapes, triangleBudget);
            if (setIsPersistent && set.material == null)
            {
                set.material = ShapeSetMaterialBuilder.CreateMaterialBeside(set);
            }

            ShapeSetMaterialBuilder.WriteBakedProperties(set);
            EditorUtility.SetDirty(set);

            if (setIsPersistent)
            {
                if (set.material != null)
                {
                    AssetDatabase.SaveAssetIfDirty(set.material);
                }

                AssetDatabase.SaveAssetIfDirty(finalMesh);
                AssetDatabase.SaveAssetIfDirty(finalTable);
                AssetDatabase.SaveAssetIfDirty(set);
            }

            return true;
        }

        public static bool IsBakeStale(ShapeSetAsset set)
        {
            if (set == null || set.templateMesh == null || set.shapeTable == null)
            {
                return true;
            }

            // A set saved as an asset always has a material after a bake; one from before materials existed needs baking again.
            if (EditorUtility.IsPersistent(set) && set.material == null)
            {
                return true;
            }

            return set.bakedSourceHash != ShapeSetTableMath.HashShapes(set.shapes, set.TriangleBudget);
        }

        private static void DestroyIfTransient(Object previousOutput)
        {
            if (previousOutput != null && !EditorUtility.IsPersistent(previousOutput))
            {
                Object.DestroyImmediate(previousOutput);
            }
        }

        // Copying into the existing asset keeps its GUID, so materials and bakers that reference it keep working.
        private static TObject WriteInPlace<TObject>(TObject freshObject, TObject existingObject, string defaultAssetPath)
            where TObject : Object
        {
            TObject target = existingObject;
            if (target == null || !EditorUtility.IsPersistent(target))
            {
                target = AssetDatabase.LoadAssetAtPath<TObject>(defaultAssetPath);
            }

            if (target == null)
            {
                AssetDatabase.CreateAsset(freshObject, defaultAssetPath);
                return freshObject;
            }

            EditorUtility.CopySerialized(freshObject, target);
            // CopySerialized leaves a mesh's old graphics buffers: a shape bigger than the old budget would draw without its last triangles.
            if (target is Mesh targetMesh)
            {
                targetMesh.vertices = targetMesh.vertices;
            }

            Object.DestroyImmediate(freshObject);
            EditorUtility.SetDirty(target);
            return target;
        }
    }
}
