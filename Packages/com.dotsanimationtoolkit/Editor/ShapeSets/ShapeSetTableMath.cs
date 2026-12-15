// Copyright (c) 2026 Spencer Park. All rights reserved.

using System;
using System.Collections.Generic;
using DotsAnimationToolkit.Authoring;
using UnityEngine;
using UnityEngine.Rendering;

namespace DotsAnimationToolkit.Editor
{
    public struct ShapeSetTableLayout
    {
        public int width;
        public int height;
        public int rowsPerShape;
        public int texelsPerCorner;
        public int elementsPerShape;

        public Vector4 TexelParams => new Vector4(width, height, rowsPerShape, elementsPerShape);
    }

    public static class ShapeSetTableMath
    {
        public const int MaximumTableWidth = 1024;

        private const ulong FnvOffsetBasis = 14695981039346656037UL;
        private const ulong FnvPrime = 1099511628211UL;

        public static ShapeSetTableLayout LayoutFor(int triangleBudget, int shapeCount)
        {
            ShapeSetTableLayout layout = new ShapeSetTableLayout();
            layout.texelsPerCorner = ShapeSetAsset.TexelsPerCornerInLayout;
            layout.elementsPerShape = triangleBudget * 3 * layout.texelsPerCorner;
            layout.width = Mathf.Min(MaximumTableWidth, Mathf.NextPowerOfTwo(Mathf.Max(1, layout.elementsPerShape)));
            layout.rowsPerShape = Mathf.Max(1, Mathf.CeilToInt(layout.elementsPerShape / (float)layout.width));
            layout.height = Mathf.Max(1, shapeCount * layout.rowsPerShape);
            return layout;
        }

        public static Vector2Int TexelFor(ShapeSetTableLayout layout, int shapeIndex, int cornerIndex, int texelInCorner)
        {
            int elementIndex = cornerIndex * layout.texelsPerCorner + texelInCorner;
            int column = elementIndex % layout.width;
            int row = shapeIndex * layout.rowsPerShape + elementIndex / layout.width;
            return new Vector2Int(column, row);
        }

        public static Vector3 PaddingPointFor(IReadOnlyList<ShapeSetCorner> corners)
        {
            if (corners.Count == 0)
            {
                return Vector3.zero;
            }

            Bounds cornerBounds = new Bounds(corners[0].position, Vector3.zero);
            for (int cornerIndex = 1; cornerIndex < corners.Count; cornerIndex++)
            {
                cornerBounds.Encapsulate(corners[cornerIndex].position);
            }

            return cornerBounds.center;
        }

        public static void PadToBudget(IReadOnlyList<ShapeSetCorner> corners, int triangleBudget, List<ShapeSetCorner> paddedCorners)
        {
            if (corners.Count % 3 != 0)
            {
                throw new ArgumentException("Corner count must be a multiple of 3, got " + corners.Count + ".", nameof(corners));
            }

            if (corners.Count > triangleBudget * 3)
            {
                throw new ArgumentException(
                    "Shape has " + corners.Count / 3 + " triangles, over the budget of " + triangleBudget + ".", nameof(corners));
            }

            paddedCorners.Clear();
            for (int cornerIndex = 0; cornerIndex < corners.Count; cornerIndex++)
            {
                paddedCorners.Add(corners[cornerIndex]);
            }

            // Padding sits on the shape's bounds centre so a blend toward a padded triangle collapses it into the
            // middle of the shape rather than toward the origin.
            ShapeSetCorner paddingCorner = new ShapeSetCorner
            {
                position = PaddingPointFor(corners),
                uv = corners.Count > 0 ? corners[0].uv : Vector2.zero,
                sliceIndex = corners.Count > 0 ? corners[0].sliceIndex : 0,
                normal = new Vector3(0f, 0f, -1f),
                partId = 0,
            };

            int paddingTriangleCount = triangleBudget - corners.Count / 3;
            for (int paddingCornerIndex = 0; paddingCornerIndex < paddingTriangleCount * 3; paddingCornerIndex++)
            {
                paddedCorners.Add(paddingCorner);
            }
        }

        public static Color[] WriteTablePixels(IReadOnlyList<IReadOnlyList<ShapeSetCorner>> paddedShapes, ShapeSetTableLayout layout)
        {
            int cornersPerShape = layout.elementsPerShape / layout.texelsPerCorner;
            Color[] tablePixels = new Color[layout.width * layout.height];

            for (int shapeIndex = 0; shapeIndex < paddedShapes.Count; shapeIndex++)
            {
                IReadOnlyList<ShapeSetCorner> paddedShape = paddedShapes[shapeIndex];
                if (paddedShape.Count != cornersPerShape)
                {
                    throw new ArgumentException(
                        "Shape " + shapeIndex + " has " + paddedShape.Count + " corners, expected " + cornersPerShape + ".",
                        nameof(paddedShapes));
                }

                for (int cornerIndex = 0; cornerIndex < paddedShape.Count; cornerIndex++)
                {
                    ShapeSetCorner corner = paddedShape[cornerIndex];
                    SetTexel(tablePixels, layout, shapeIndex, cornerIndex, 0,
                        new Color(corner.position.x, corner.position.y, corner.position.z, corner.partId));
                    SetTexel(tablePixels, layout, shapeIndex, cornerIndex, 1,
                        new Color(corner.uv.x, corner.uv.y, corner.sliceIndex, 0f));
                    SetTexel(tablePixels, layout, shapeIndex, cornerIndex, 2,
                        new Color(corner.normal.x, corner.normal.y, corner.normal.z, 0f));
                }
            }

            return tablePixels;
        }

        public static ShapeSetCorner ReadCorner(Color[] tablePixels, ShapeSetTableLayout layout, int shapeIndex, int cornerIndex)
        {
            Color positionTexel = GetTexel(tablePixels, layout, shapeIndex, cornerIndex, 0);
            Color uvTexel = GetTexel(tablePixels, layout, shapeIndex, cornerIndex, 1);
            Color normalTexel = GetTexel(tablePixels, layout, shapeIndex, cornerIndex, 2);

            return new ShapeSetCorner
            {
                position = new Vector3(positionTexel.r, positionTexel.g, positionTexel.b),
                partId = Mathf.RoundToInt(positionTexel.a),
                uv = new Vector2(uvTexel.r, uvTexel.g),
                sliceIndex = Mathf.RoundToInt(uvTexel.b),
                normal = new Vector3(normalTexel.r, normalTexel.g, normalTexel.b),
            };
        }

        public static void FillTemplateMesh(Mesh mesh, IReadOnlyList<ShapeSetCorner> paddedRestShape, Bounds unionBounds)
        {
            int vertexCount = paddedRestShape.Count;
            mesh.Clear();
            mesh.indexFormat = vertexCount > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16;

            Vector3[] vertices = new Vector3[vertexCount];
            Vector3[] normals = new Vector3[vertexCount];
            List<Vector2> baseUvs = new List<Vector2>(vertexCount);
            List<Vector2> cornerIndexUvs = new List<Vector2>(vertexCount);
            List<Vector2> sliceUvs = new List<Vector2>(vertexCount);
            int[] indices = new int[vertexCount];

            for (int cornerIndex = 0; cornerIndex < vertexCount; cornerIndex++)
            {
                ShapeSetCorner corner = paddedRestShape[cornerIndex];
                vertices[cornerIndex] = corner.position;
                normals[cornerIndex] = corner.normal;
                baseUvs.Add(corner.uv);
                // The shader's vertex index (AS-D9): it addresses the shape table with this.
                cornerIndexUvs.Add(new Vector2(cornerIndex, 0f));
                sliceUvs.Add(new Vector2(corner.sliceIndex, 0f));
                indices[cornerIndex] = cornerIndex;
            }

            mesh.vertices = vertices;
            mesh.normals = normals;
            mesh.SetUVs(0, baseUvs);
            mesh.SetUVs(1, cornerIndexUvs);
            mesh.SetUVs(2, sliceUvs);
            mesh.SetIndices(indices, MeshTopology.Triangles, 0, false);
            // Union of every shape (AS-D10), set last so recalculation never replaces it.
            mesh.bounds = unionBounds;
        }

        public static ulong HashShapes(IReadOnlyList<ShapeSetShape> shapes, int triangleBudget)
        {
            ulong hash = FnvOffsetBasis;
            hash = MixInt(hash, triangleBudget);
            hash = MixInt(hash, shapes.Count);

            for (int shapeIndex = 0; shapeIndex < shapes.Count; shapeIndex++)
            {
                List<ShapeSetCorner> corners = shapes[shapeIndex].corners;
                hash = MixInt(hash, corners.Count);
                for (int cornerIndex = 0; cornerIndex < corners.Count; cornerIndex++)
                {
                    ShapeSetCorner corner = corners[cornerIndex];
                    hash = MixFloat(hash, corner.position.x);
                    hash = MixFloat(hash, corner.position.y);
                    hash = MixFloat(hash, corner.position.z);
                    hash = MixFloat(hash, corner.uv.x);
                    hash = MixFloat(hash, corner.uv.y);
                    hash = MixInt(hash, corner.sliceIndex);
                    hash = MixFloat(hash, corner.normal.x);
                    hash = MixFloat(hash, corner.normal.y);
                    hash = MixFloat(hash, corner.normal.z);
                    hash = MixInt(hash, corner.partId);
                }
            }

            return hash;
        }

        private static void SetTexel(Color[] tablePixels, ShapeSetTableLayout layout, int shapeIndex, int cornerIndex, int texelInCorner, Color value)
        {
            Vector2Int texel = TexelFor(layout, shapeIndex, cornerIndex, texelInCorner);
            tablePixels[texel.y * layout.width + texel.x] = value;
        }

        private static Color GetTexel(Color[] tablePixels, ShapeSetTableLayout layout, int shapeIndex, int cornerIndex, int texelInCorner)
        {
            Vector2Int texel = TexelFor(layout, shapeIndex, cornerIndex, texelInCorner);
            return tablePixels[texel.y * layout.width + texel.x];
        }

        private static ulong MixFloat(ulong hash, float value)
        {
            return MixInt(hash, BitConverter.SingleToInt32Bits(value));
        }

        private static ulong MixInt(ulong hash, int value)
        {
            for (int byteIndex = 0; byteIndex < 4; byteIndex++)
            {
                hash ^= (byte)(value >> (byteIndex * 8));
                hash *= FnvPrime;
            }

            return hash;
        }
    }
}
