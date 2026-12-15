// Copyright (c) 2026 Spencer Park. All rights reserved.

using System.Collections.Generic;
using DotsAnimationToolkit.Authoring;
using UnityEngine;

namespace DotsAnimationToolkit.Editor
{
    [CreateAssetMenu(fileName = "NewCutout", menuName = "DOTS Animation Toolkit/Cutout", order = 41)]
    public sealed class CutoutAsset : ScriptableObject
    {
        public const int MinimumVertexCount = 3;

        [Tooltip("The art the cutout is drawn over: a FlipbookAsset, a bare Texture2DArray, or a Texture2D image (a whole image or atlas sheet).")]
        public UnityEngine.Object flipbook;

        [Tooltip("Pixels per world unit, with the same meaning as a sprite's.")]
        public float pixelsPerUnit = 100f;

        [Tooltip("Outline in frame pixel space, (0,0) bottom-left. Empty means not drawn yet.")]
        public List<Vector2> outlinePixels = new List<Vector2>();

        [Tooltip("Pivot of the mesh in frame pixels.")]
        public Vector2 originPixels;

        [Tooltip("Where the origin sits on the canvas grid, in world units. Editor-only, never baked.")]
        public Vector2 artPositionWorld;

        [Tooltip("Drawn edges: pairs of outline vertex indices (x < y) the triangulation must keep.")]
        public List<Vector2Int> innerEdges = new List<Vector2Int>();

        [Tooltip("Which way the front face points. NegativeZ faces a default camera, like Unity's built-in Quad.")]
        public CutoutFacing facing = CutoutFacing.NegativeZ;

        [Tooltip("Flat uses one normal for the whole mesh; Rounded bends normals toward the edges.")]
        public CutoutNormalMode normalMode = CutoutNormalMode.Flat;

        [Tooltip("How strongly Rounded normals bend toward the edges.")]
        [Range(0f, 1f)] public float roundness = 0.5f;

        [Tooltip("Vertex count the Fit action aims for.")]
        public int fitVertexBudget = 8;

        [Tooltip("Pixels the Fit outline sits outside the opaque art.")]
        public float fitPaddingPixels = 2f;

        [Tooltip("Sizing aid drawn behind the outline. Never baked into the mesh.")]
        public Texture2D referenceImage;

        [Tooltip("Where the reference image sits in world units.")]
        public Rect referenceRectWorld = new Rect(-0.5f, 0f, 1f, 1f);

        [Tooltip("Opacity of the reference image overlay.")]
        [Range(0f, 1f)] public float referenceOpacity = 0.6f;

        [Tooltip("The generated mesh asset.")]
        public Mesh outputMesh;

        [Tooltip("Project-relative .asset path of the generated mesh.")]
        public string outputPath = string.Empty;

        [Tooltip("Region of the texture this piece uses, in texture pixels. Zero size means the whole texture. Outline and origin are local to this rect, (0,0) = its bottom-left.")]
        public RectInt sourceRectPixels;

        [Tooltip("Rotation baked into the vertices about the origin, in degrees.")]
        public float rotationDegrees;

        [Tooltip("Cells of a sheet flipbook in play order, all one size. Empty means a still piece.")]
        public List<RectInt> sheetFrameCells = new List<RectInt>();

        [Tooltip("Joints of a bendable piece (an arm, a leg) in frame pixels, from the root down the limb. Fewer than two means it does not bend.")]
        public List<Vector2> jointPixels = new List<Vector2>();

        [Tooltip("Over an array: Union is one shape over every layer; Cuts is many named cuts per slice. Old assets load as Union.")]
        public CutoutArrayMode arrayMode = CutoutArrayMode.Union;

        [Tooltip("The named cuts of every slice, addressed as slice/cut. Only used in Cuts mode.")]
        public List<CutoutCut> cuts = new List<CutoutCut>();

        [Tooltip("Slice names written once for a bare Texture2DArray, which has none of its own, so cut addresses stay stable.")]
        public List<string> generatedSliceNames = new List<string>();

        public bool IsSheetFlipbook => sheetFrameCells != null && sheetFrameCells.Count > 1;

        public bool IsCutsMode => arrayMode == CutoutArrayMode.Cuts && ResolveArray() != null;

        public RectInt ResolveSourceRectPixels()
        {
            if (sourceRectPixels.width > 0 && sourceRectPixels.height > 0)
            {
                return sourceRectPixels;
            }
            Texture sourceTexture = ResolveSourceTexture();
            return sourceTexture == null ? new RectInt(0, 0, 0, 0) : new RectInt(0, 0, sourceTexture.width, sourceTexture.height);
        }

        public Vector2Int FrameSize
        {
            get
            {
                if (sourceRectPixels.width > 0 && sourceRectPixels.height > 0)
                {
                    return sourceRectPixels.size;
                }
                Texture sourceTexture = ResolveSourceTexture();
                return sourceTexture == null ? Vector2Int.zero : new Vector2Int(sourceTexture.width, sourceTexture.height);
            }
        }

        public int FrameCount
        {
            get
            {
                Texture2DArray array = ResolveArray();
                if (array != null)
                {
                    return array.depth;
                }
                if (ResolveImage() == null)
                {
                    return 0;
                }
                return IsSheetFlipbook ? sheetFrameCells.Count : 1;
            }
        }

        public bool HasSource => FrameCount > 0;

        // A plain image is a one-frame source spanning the whole texture.
        public Texture2D ResolveImage()
        {
            return flipbook as Texture2D;
        }

        public Texture ResolveSourceTexture()
        {
            Texture2DArray array = ResolveArray();
            if (array != null)
            {
                return array;
            }
            return ResolveImage();
        }

        // The array the cutout is drawn over: the flipbook's texture, or the bare array itself; null when unset.
        public Texture2DArray ResolveArray()
        {
            FlipbookAsset flipbookAsset = flipbook as FlipbookAsset;
            if (flipbookAsset != null)
            {
                return flipbookAsset.texture;
            }
            return flipbook as Texture2DArray;
        }

        // Replaces the outline with the full frame quad and puts the origin at bottom-centre; no-op with no array.
        public void ResetToFullQuad()
        {
            Vector2Int frameSize = FrameSize;
            if (frameSize.x <= 0 || frameSize.y <= 0)
            {
                return;
            }

            float width = frameSize.x;
            float height = frameSize.y;
            outlinePixels = new List<Vector2>
            {
                new Vector2(0f, 0f),
                new Vector2(width, 0f),
                new Vector2(width, height),
                new Vector2(0f, height)
            };
            originPixels = new Vector2(width * 0.5f, 0f);
            // The outline was replaced, so the old vertex indices mean nothing.
            innerEdges.Clear();
        }
    }
}
