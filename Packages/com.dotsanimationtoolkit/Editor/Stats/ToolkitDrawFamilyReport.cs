// Copyright (c) 2026 Spencer Park. All rights reserved.

using System;
using System.Collections.Generic;
using System.Globalization;
using DotsAnimationToolkit.Authoring;
using Unity.Entities;
using UnityEditor;
using UnityEngine;

namespace DotsAnimationToolkit.Editor
{
    // One shape set as the running game draws it.
    public struct ToolkitDrawFamilyRow
    {
        public string setName;
        public int drawCount; // per camera and per pass
        public int instanceCount;
        public long vertexCount;
        public long paddingVertexCount; // vertices spent on filling small shapes up to the set's triangle budget

        public float PaddingShare => vertexCount > 0L ? (float)paddingVertexCount / vertexCount : 0f;

        public bool WastesVertices => PaddingShare > ToolkitDrawFamilyReport.WastefulPaddingShare
            && paddingVertexCount > ToolkitDrawFamilyReport.HarmlessPaddingVertexCount;
    }

    // Turns the running world's shape set objects into one row a set for the Stats tab.
    public sealed class ToolkitDrawFamilyReport : IDisposable
    {
        // Past this, the set draws more padding than art.
        public const float WastefulPaddingShare = 0.5f;

        // Below this the padding is too cheap to act on: a lone crate is 60% padding and 45 vertices.
        public const long HarmlessPaddingVertexCount = 20000L;

        public readonly List<ToolkitDrawFamilyRow> rows = new List<ToolkitDrawFamilyRow>();

        private readonly List<ShapeSetDrawFamily> families = new List<ShapeSetDrawFamily>();
        private readonly Dictionary<Mesh, ShapeSetAsset> setByTemplateMesh = new Dictionary<Mesh, ShapeSetAsset>();
        private World trackedWorld;
        private EntityQuery shapeQuery;

        public void Collect(World world)
        {
            rows.Clear();
            if (world == null || !world.IsCreated)
            {
                Dispose();
                return;
            }

            if (world != trackedWorld)
            {
                Dispose();
                shapeQuery = ShapeSetDrawApi.CreateQuery(world.EntityManager);
                trackedWorld = world;
            }

            ShapeSetDrawApi.CollectFamilies(world.EntityManager, shapeQuery, families);
            for (int familyIndex = 0; familyIndex < families.Count; familyIndex++)
            {
                ShapeSetDrawFamily family = families[familyIndex];
                if (family.templateMesh != null)
                {
                    AddFamily(rows, family, FindSetFor(family.templateMesh));
                }
            }
        }

        public void Dispose()
        {
            // Queries die with their world; disposing one afterwards throws.
            if (trackedWorld != null && trackedWorld.IsCreated)
            {
                shapeQuery.Dispose();
            }

            trackedWorld = null;
        }

        // Families of one set join one row, so a set that split into two draws reads as 2.
        public static void AddFamily(List<ToolkitDrawFamilyRow> rows, ShapeSetDrawFamily family, ShapeSetAsset set)
        {
            string setName = set != null ? set.name : family.templateMesh.name;
            long templateVertexCount = family.templateMesh.vertexCount;
            long paddingVertexCount = 0L;
            if (set != null)
            {
                for (int shapeIndex = 0; shapeIndex < family.instanceCountByShape.Count; shapeIndex++)
                {
                    ShapeSetShape shape = shapeIndex < set.bakedShapeStableIds.Count
                        ? set.FindShapeByStableId(set.bakedShapeStableIds[shapeIndex])
                        : null;
                    if (shape != null)
                    {
                        paddingVertexCount += family.instanceCountByShape[shapeIndex] * Math.Max(0L, templateVertexCount - shape.TriangleCount * 3L);
                    }
                }
            }

            int rowIndex = rows.FindIndex(candidateRow => candidateRow.setName == setName);
            ToolkitDrawFamilyRow row = rowIndex >= 0 ? rows[rowIndex] : new ToolkitDrawFamilyRow { setName = setName };
            row.drawCount++;
            row.instanceCount += family.instanceCount;
            row.vertexCount += family.instanceCount * templateVertexCount;
            row.paddingVertexCount += paddingVertexCount;
            if (rowIndex >= 0)
            {
                rows[rowIndex] = row;
            }
            else
            {
                rows.Add(row);
            }
        }

        public static string DescribeRow(in ToolkitDrawFamilyRow row)
        {
            return row.drawCount.ToString(CultureInfo.InvariantCulture) + (row.drawCount == 1 ? " draw · " : " draws · ")
                + row.instanceCount.ToString(CultureInfo.InvariantCulture) + (row.instanceCount == 1 ? " object · " : " objects · ")
                + row.vertexCount.ToString(CultureInfo.InvariantCulture) + " vertices · "
                + Mathf.RoundToInt(row.PaddingShare * 100f).ToString(CultureInfo.InvariantCulture) + "% padding";
        }

        private ShapeSetAsset FindSetFor(Mesh templateMesh)
        {
            if (setByTemplateMesh.TryGetValue(templateMesh, out ShapeSetAsset knownSet))
            {
                return knownSet;
            }

            ShapeSetAsset foundSet = null;
            string[] setGuids = AssetDatabase.FindAssets("t:ShapeSetAsset");
            for (int guidIndex = 0; guidIndex < setGuids.Length && foundSet == null; guidIndex++)
            {
                ShapeSetAsset candidateSet = AssetDatabase.LoadAssetAtPath<ShapeSetAsset>(AssetDatabase.GUIDToAssetPath(setGuids[guidIndex]));
                if (candidateSet != null && candidateSet.templateMesh == templateMesh)
                {
                    foundSet = candidateSet;
                }
            }

            setByTemplateMesh[templateMesh] = foundSet;
            return foundSet;
        }
    }
}
