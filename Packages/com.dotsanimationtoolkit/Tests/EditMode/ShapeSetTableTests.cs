// Copyright (c) 2026 Spencer Park. All rights reserved.

using System;
using System.Collections.Generic;
using DotsAnimationToolkit.Authoring;
using DotsAnimationToolkit.Editor;
using NUnit.Framework;
using UnityEngine;

namespace DotsAnimationToolkit.Tests.EditMode
{
    public sealed class ShapeSetTableTests
    {
        private static List<ShapeSetCorner> MakeShape(int triangleCount, int seed)
        {
            List<ShapeSetCorner> corners = new List<ShapeSetCorner>();
            for (int cornerIndex = 0; cornerIndex < triangleCount * 3; cornerIndex++)
            {
                int mixed = seed * 31 + cornerIndex * 7;
                corners.Add(new ShapeSetCorner
                {
                    position = new Vector3((mixed % 13) - 6.5f, (mixed % 7) * -0.75f, (mixed % 5) * 0.25f - 1f),
                    uv = new Vector2((mixed % 11) / 11f, (mixed % 17) / 17f),
                    sliceIndex = mixed % 13,
                    normal = new Vector3((mixed % 3) - 1f, 0.5f * (mixed % 4), -0.125f * (mixed % 9)),
                    partId = mixed % 8,
                });
            }

            return corners;
        }

        private static void AssertCornersEqual(ShapeSetCorner expected, ShapeSetCorner actual)
        {
            Assert.AreEqual(expected.position, actual.position);
            Assert.AreEqual(expected.uv, actual.uv);
            Assert.AreEqual(expected.sliceIndex, actual.sliceIndex);
            Assert.AreEqual(expected.normal, actual.normal);
            Assert.AreEqual(expected.partId, actual.partId);
        }

        [Test]
        public void PaddedTrianglesHaveZeroArea()
        {
            List<ShapeSetCorner> corners = MakeShape(2, 3);
            List<ShapeSetCorner> paddedCorners = new List<ShapeSetCorner>();

            ShapeSetTableMath.PadToBudget(corners, 5, paddedCorners);

            Assert.AreEqual(15, paddedCorners.Count);
            Vector3 paddingPoint = ShapeSetTableMath.PaddingPointFor(corners);
            for (int cornerIndex = 0; cornerIndex < 6; cornerIndex++)
            {
                AssertCornersEqual(corners[cornerIndex], paddedCorners[cornerIndex]);
            }

            for (int triangleIndex = 2; triangleIndex < 5; triangleIndex++)
            {
                Vector3 first = paddedCorners[triangleIndex * 3].position;
                Vector3 second = paddedCorners[triangleIndex * 3 + 1].position;
                Vector3 third = paddedCorners[triangleIndex * 3 + 2].position;
                Assert.AreEqual(0f, Vector3.Cross(second - first, third - first).magnitude);
                Assert.AreEqual(paddingPoint, first);
                Assert.AreEqual(paddingPoint, second);
                Assert.AreEqual(paddingPoint, third);
            }
        }

        [Test]
        public void TableRoundTripsEveryCorner()
        {
            const int triangleBudget = 6;
            List<ShapeSetCorner> paddedFirst = new List<ShapeSetCorner>();
            List<ShapeSetCorner> paddedSecond = new List<ShapeSetCorner>();
            ShapeSetTableMath.PadToBudget(MakeShape(4, 1), triangleBudget, paddedFirst);
            ShapeSetTableMath.PadToBudget(MakeShape(6, 2), triangleBudget, paddedSecond);
            List<IReadOnlyList<ShapeSetCorner>> paddedShapes = new List<IReadOnlyList<ShapeSetCorner>> { paddedFirst, paddedSecond };
            ShapeSetTableLayout layout = ShapeSetTableMath.LayoutFor(triangleBudget, paddedShapes.Count);

            Color[] tablePixels = ShapeSetTableMath.WriteTablePixels(paddedShapes, layout);

            for (int shapeIndex = 0; shapeIndex < paddedShapes.Count; shapeIndex++)
            {
                for (int cornerIndex = 0; cornerIndex < paddedShapes[shapeIndex].Count; cornerIndex++)
                {
                    ShapeSetCorner readBack = ShapeSetTableMath.ReadCorner(tablePixels, layout, shapeIndex, cornerIndex);
                    AssertCornersEqual(paddedShapes[shapeIndex][cornerIndex], readBack);
                }
            }
        }

        [Test]
        public void LayoutMatchesToolkitVatTexelUV()
        {
            ShapeSetTableLayout layout = ShapeSetTableMath.LayoutFor(200, 3);
            Assert.AreEqual(1800, layout.elementsPerShape);
            Assert.AreEqual(1024, layout.width);
            Assert.AreEqual(2, layout.rowsPerShape);
            Assert.AreEqual(new Vector2Int(177, 5), ShapeSetTableMath.TexelFor(layout, 2, 400, 1));

            ShapeSetTableLayout smallLayout = ShapeSetTableMath.LayoutFor(3, 4);
            for (int shapeIndex = 0; shapeIndex < 4; shapeIndex++)
            {
                for (int elementIndex = 0; elementIndex < smallLayout.elementsPerShape; elementIndex++)
                {
                    int cornerIndex = elementIndex / smallLayout.texelsPerCorner;
                    int texelInCorner = elementIndex % smallLayout.texelsPerCorner;
                    int expectedColumn = elementIndex % smallLayout.width;
                    int expectedRow = shapeIndex * smallLayout.rowsPerShape + elementIndex / smallLayout.width;
                    Assert.AreEqual(
                        new Vector2Int(expectedColumn, expectedRow),
                        ShapeSetTableMath.TexelFor(smallLayout, shapeIndex, cornerIndex, texelInCorner));
                }
            }

            ShapeSetTableLayout largeLayout = ShapeSetTableMath.LayoutFor(400, 3);
            HashSet<Vector2Int> usedTexels = new HashSet<Vector2Int>();
            for (int shapeIndex = 0; shapeIndex < 3; shapeIndex++)
            {
                for (int cornerIndex = 0; cornerIndex < 1200; cornerIndex++)
                {
                    for (int texelInCorner = 0; texelInCorner < largeLayout.texelsPerCorner; texelInCorner++)
                    {
                        Assert.IsTrue(usedTexels.Add(ShapeSetTableMath.TexelFor(largeLayout, shapeIndex, cornerIndex, texelInCorner)));
                    }
                }
            }
        }

        [Test]
        public void TemplateMeshCarriesCornerIndexInUv1()
        {
            List<ShapeSetCorner> paddedShape = new List<ShapeSetCorner>();
            ShapeSetTableMath.PadToBudget(MakeShape(3, 5), 4, paddedShape);
            Bounds unionBounds = new Bounds(new Vector3(1f, 2f, 3f), new Vector3(10f, 20f, 30f));
            Mesh mesh = new Mesh();
            try
            {
                ShapeSetTableMath.FillTemplateMesh(mesh, paddedShape, unionBounds);

                List<Vector2> cornerIndexUvs = new List<Vector2>();
                mesh.GetUVs(1, cornerIndexUvs);
                int[] triangles = mesh.triangles;
                Assert.AreEqual(12, mesh.vertexCount);
                Assert.AreEqual(12, triangles.Length);
                for (int vertexIndex = 0; vertexIndex < 12; vertexIndex++)
                {
                    Assert.AreEqual(vertexIndex, triangles[vertexIndex]);
                    Assert.AreEqual((float)vertexIndex, cornerIndexUvs[vertexIndex].x);
                }

                Assert.AreEqual(unionBounds, mesh.bounds);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(mesh);
            }
        }

        [Test]
        public void PadToBudgetRefusesAShapeOverBudget()
        {
            List<ShapeSetCorner> paddedCorners = new List<ShapeSetCorner>();
            Assert.Throws<ArgumentException>(() => ShapeSetTableMath.PadToBudget(MakeShape(3, 1), 2, paddedCorners));
        }
    }
}
