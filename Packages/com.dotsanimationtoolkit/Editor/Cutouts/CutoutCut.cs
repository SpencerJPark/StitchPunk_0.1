// Copyright (c) 2026 Spencer Park. All rights reserved.

using System;
using System.Collections.Generic;
using UnityEngine;

namespace DotsAnimationToolkit.Editor
{
    // A separate piece of one cut. A nested list would not serialize, hence the wrapper.
    [Serializable]
    public sealed class CutoutCutShape
    {
        [Tooltip("Outline in frame pixel space, (0,0) bottom-left, counter-clockwise.")]
        public List<Vector2> outlinePixels = new List<Vector2>();

        [Tooltip("Drawn edges: pairs of this shape's outline vertex indices (x < y) the triangulation must keep.")]
        public List<Vector2Int> innerEdges = new List<Vector2Int>();

        public CutoutCutShape Clone()
        {
            return new CutoutCutShape
            {
                outlinePixels = new List<Vector2>(outlinePixels),
                innerEdges = new List<Vector2Int>(innerEdges)
            };
        }
    }

    // One named mesh cut from one slice of an array, addressed as "slice/cut" (AS-D4, AS-D5).
    [Serializable]
    public sealed class CutoutCut
    {
        public const char AddressSeparator = '/';

        [Tooltip("Never changes once made, so a rename or a slice reorder keeps references to this cut.")]
        public string stableId = string.Empty;

        [Tooltip("Unique within its slice. Part of the slice/cut address.")]
        public string name = string.Empty;

        [Tooltip("The slice this cut belongs to, by name, never by index: reordering the array keeps the cut on its art.")]
        public string sliceName = string.Empty;

        public CutoutCutKind kind = CutoutCutKind.Outline;

        [Tooltip("Outline in frame pixel space, (0,0) bottom-left, counter-clockwise.")]
        public List<Vector2> outlinePixels = new List<Vector2>();

        [Tooltip("Drawn edges: pairs of outline vertex indices (x < y) the triangulation must keep.")]
        public List<Vector2Int> innerEdges = new List<Vector2Int>();

        [Tooltip("Shapes after the first (outlinePixels), e.g. both eyes as one cut. Meshed as separate islands, nothing filled between.")]
        public List<CutoutCutShape> extraShapes = new List<CutoutCutShape>();

        [Tooltip("Pivot of the cut's mesh in frame pixels.")]
        public Vector2 pivotPixels;

        [Tooltip("Vertex count a re-trace aims for.")]
        public int vertexBudget = 24;

        [Tooltip("Made by Find islands. A later Find islands on the same slice replaces it; a drawn cut is never replaced.")]
        public bool isFoundByIslandFinder;

        [Tooltip("The cut's own mesh asset, written by Save mesh. Rewritten in place so its GUID survives.")]
        public Mesh outputMesh;

        [Tooltip("Project-relative .asset path of the cut's mesh. Empty until the first Save mesh.")]
        public string outputPath = string.Empty;

        public string Address => sliceName + AddressSeparator + name;

        public int ShapeCount => 1 + (extraShapes == null ? 0 : extraShapes.Count);

        public List<Vector2> OutlineOfShape(int shapeIndex)
        {
            return shapeIndex == 0 ? outlinePixels : extraShapes[shapeIndex - 1].outlinePixels;
        }

        public List<Vector2Int> InnerEdgesOfShape(int shapeIndex)
        {
            return shapeIndex == 0 ? innerEdges : extraShapes[shapeIndex - 1].innerEdges;
        }

        public int TotalPointCount
        {
            get
            {
                int pointCount = 0;
                for (int shapeIndex = 0; shapeIndex < ShapeCount; shapeIndex++)
                {
                    List<Vector2> outline = OutlineOfShape(shapeIndex);
                    pointCount += outline == null ? 0 : outline.Count;
                }
                return pointCount;
            }
        }

        public int TotalTriangleCount
        {
            get
            {
                int triangleCount = 0;
                for (int shapeIndex = 0; shapeIndex < ShapeCount; shapeIndex++)
                {
                    List<Vector2> outline = OutlineOfShape(shapeIndex);
                    triangleCount += CutoutMeshBuilder.TriangleCountOfOutline(outline == null ? 0 : outline.Count);
                }
                return triangleCount;
            }
        }

        public static string NewStableId()
        {
            return Guid.NewGuid().ToString("N");
        }

        public CutoutCut CloneWithNewStableId()
        {
            CutoutCut clone = (CutoutCut)MemberwiseClone();
            clone.stableId = NewStableId();
            clone.outlinePixels = new List<Vector2>(outlinePixels);
            clone.innerEdges = new List<Vector2Int>(innerEdges);
            clone.extraShapes = new List<CutoutCutShape>();
            if (extraShapes != null)
            {
                for (int shapeIndex = 0; shapeIndex < extraShapes.Count; shapeIndex++)
                {
                    clone.extraShapes.Add(extraShapes[shapeIndex].Clone());
                }
            }
            clone.outputMesh = null;
            clone.outputPath = string.Empty;
            return clone;
        }
    }
}
