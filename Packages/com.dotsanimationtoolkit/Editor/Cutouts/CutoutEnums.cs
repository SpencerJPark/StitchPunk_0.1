// Copyright (c) 2026 Spencer Park. All rights reserved.

namespace DotsAnimationToolkit.Editor
{
    // NegativeZ = toward a default camera, like Unity's built-in Quad.
    public enum CutoutFacing
    {
        NegativeZ,
        PositiveZ
    }

    // Blender's object mode, and edit mode's vertex / edge select modes.
    public enum CutoutCanvasMode
    {
        Object,
        EditVertices,
        EditEdges
    }

    public enum CutoutNormalMode
    {
        Flat,
        Rounded
    }

    // Union = one shape over every layer (the original behaviour); Cuts = many named cuts per slice (AS-D5).
    public enum CutoutArrayMode
    {
        Union,
        Cuts
    }

    // Outline = traced silhouette, concave where the art is (the default, AS-Q3); Hull = convex hull.
    public enum CutoutCutKind
    {
        Outline,
        Hull
    }

    // What a left-drag on the canvas does in Cuts mode. None leaves the canvas to the shape manipulator.
    public enum CutoutCutsDrawTool
    {
        None,
        Polygon,
        Rectangle,
        SplitLine
    }
}
