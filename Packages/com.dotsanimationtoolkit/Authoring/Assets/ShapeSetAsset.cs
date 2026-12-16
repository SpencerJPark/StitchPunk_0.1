// Copyright (c) 2026 Spencer Park. All rights reserved.

using System;
using System.Collections.Generic;
using UnityEngine;

namespace DotsAnimationToolkit.Authoring
{
    // One corner of one fused triangle. Three in a row make a triangle; triangles are ordered by part (AS-D8).
    [Serializable]
    public struct ShapeSetCorner
    {
        // Posed position in assembly space: y up, -z toward the viewer.
        public Vector3 position;

        public Vector2 uv;

        public int sliceIndex;

        public Vector3 normal;

        // The assembly part this corner came from (0 for a standalone cut). Kept so a bone or a per-part drawing can
        // still move or repaint the piece after fusing.
        public int partId;
    }

    // Where a shape came from. The asset may not name Editor types, so the source is a plain Object.
    public enum ShapeSetShapeSourceKind
    {
        AssemblyView = 0,
        StandaloneCut = 1,
    }

    [Serializable]
    public sealed class ShapeSetShape
    {
        // Minted once; survives rename, reorder and re-fuse so anything keyed on it keeps working.
        public string stableId = string.Empty;

        public string name = string.Empty;

        public ShapeSetShapeSourceKind sourceKind;

        // A SheetAssemblyAsset (AssemblyView) or a CutoutAsset (StandaloneCut).
        public UnityEngine.Object source;

        public int facingIndex;

        // slice/cut, for a standalone cut.
        public string cutAddress = string.Empty;

        public List<ShapeSetCorner> corners = new List<ShapeSetCorner>();

        // The index is the part id. Bones and per-part drawings are authored by these names.
        public List<string> partNames = new List<string>();

        public Bounds bounds;

        public int TriangleCount => corners.Count / 3;
    }

    // Shapes that share one template mesh and one material, so a whole set is one draw (AS-D7..AS-D10). Each shape is a
    // fused assembly view or a single cut; the bake pads them all to the same triangle budget and writes a shape table
    // in the VAT layout with shape = frame.
    [CreateAssetMenu(
        fileName = "NewShapeSet",
        menuName = "DOTS Animation Toolkit/Shape Set",
        order = 40)]
    public sealed class ShapeSetAsset : ScriptableObject
    {
        // Position + part id, uv + slice, normal.
        public const int TexelsPerCornerInLayout = 3;

        [Tooltip("Every shape must draw from this texture array. Set by the first shape added.")]
        public Texture2DArray array;

        [Tooltip("On: the triangle budget below is used. Off: the budget is the largest shape's triangle count.")]
        public bool triangleBudgetIsOwnerSet;

        [Tooltip("Triangles every shape is padded to. Must be at least the largest shape's count.")]
        public int ownerTriangleBudget;

        public List<ShapeSetShape> shapes = new List<ShapeSetShape>();

        [Header("Baked (written by Bake, read-only by hand)")]
        public Mesh templateMesh;

        public Texture2D shapeTable;

        // The one material every instance draws with. Bake makes it once and keeps its textures current.
        public Material material;

        // Union of every shape (AS-D10), so an instance that changes shape is never culled wrongly.
        public Bounds unionBounds;

        public int bakedTriangleBudget;

        public int bakedShapeCount;

        // Row order of the baked table. Names resolve through this, so reordering the list cannot show the wrong shape.
        public List<string> bakedShapeStableIds = new List<string>();

        // The shape table layout, ToolkitVatTexelUV's (width, height, rowsPerFrame, elementCount) with shape = frame.
        // Texel k of corner c of shape s is element c * texelsPerCorner + k of frame s, row-in-frame 0.
        public int tableWidth;

        public int tableHeight;

        public int tableRowsPerShape;

        public int tableTexelsPerCorner = TexelsPerCornerInLayout;

        // Hash of the shapes' corners and the budget at the last bake; differs from the live hash when the bake is stale.
        public ulong bakedSourceHash;

        public int LargestShapeTriangleCount
        {
            get
            {
                int largestTriangleCount = 0;
                foreach (ShapeSetShape shape in shapes)
                {
                    if (shape != null && shape.TriangleCount > largestTriangleCount)
                    {
                        largestTriangleCount = shape.TriangleCount;
                    }
                }

                return largestTriangleCount;
            }
        }

        public int TriangleBudget => triangleBudgetIsOwnerSet ? ownerTriangleBudget : LargestShapeTriangleCount;

        public int TableElementCount => bakedTriangleBudget * 3 * tableTexelsPerCorner;

        public Vector4 TableTexelParams => new Vector4(tableWidth, tableHeight, tableRowsPerShape, TableElementCount);

        public ShapeSetShape FindShapeByStableId(string shapeStableId)
        {
            foreach (ShapeSetShape shape in shapes)
            {
                if (shape != null && string.Equals(shape.stableId, shapeStableId, StringComparison.Ordinal))
                {
                    return shape;
                }
            }

            return null;
        }

        public int FindShapeIndex(string shapeName)
        {
            for (int shapeIndex = 0; shapeIndex < shapes.Count; shapeIndex++)
            {
                if (shapes[shapeIndex] != null && string.Equals(shapes[shapeIndex].name, shapeName, StringComparison.Ordinal))
                {
                    return shapeIndex;
                }
            }

            return -1;
        }
    }
}
