// Copyright (c) 2026 Spencer Park. All rights reserved.

using System;
using System.Collections.Generic;
using UnityEngine;

namespace DotsAnimationToolkit.Authoring
{
    [Serializable]
    public sealed class FlipbookFrame
    {
        public string name;

        // The Texture2DArray layer this frame bakes to; always equal to its position in the frame list after a Bake.
        public int index;

        public Texture2D source;
    }

    public enum FlipbookReadMode
    {
        // Plain colour art.
        Colour = 0,

        // Distance field: R base fill, G and B extra colour layers, A the outline shape.
        DistanceFieldLayers = 1,

        // Distance field holding two shapes to switch between: R with A, G with B.
        DistanceFieldTwoShapes = 2,

        // Packed data (masks, ids, weights): linear, uncompressed, previewed as stored.
        Data = 3,
    }

    /// <summary>A named stack of same-size frames baked into one Texture2DArray; authoring-only, never baked into a clip blob.</summary>
    [CreateAssetMenu(fileName = "NewFlipbook", menuName = "DOTS Animation Toolkit/Flipbook", order = 41)]
    public sealed class FlipbookAsset : ScriptableObject
    {
        public Texture2DArray texture;

        // Taken from the first frame at Bake; read-only in the tab.
        public Vector2Int layerSize;

        // Bake copies every import setting except rows and columns from this array's importer; null uses the fields below.
        public Texture2DArray importSettingsSource;

        public FilterMode filterMode = FilterMode.Point;
        public TextureWrapMode wrapMode = TextureWrapMode.Clamp;
        public bool generateMips = true;
        public bool linear;
        public List<FlipbookFrame> frames = new List<FlipbookFrame>();
        public string outputPath = string.Empty;

        [Tooltip("What a layer's pixels mean. Previews draw a distance field resolved; a host picks its shader path from this.")]
        public FlipbookReadMode readMode;

        // Sheet layout: the layers repeat in looks. One look is statesPerLook groups of drawingsPerLook layers.
        public int drawingsPerLook = 1;
        public int statesPerLook = 1;

        // One name a drawing (Front, Side, Near, Far); shorter than drawingsPerLook leaves the rest unnamed.
        public List<string> drawingNames = new List<string>();

        public int LayersPerLook => Mathf.Max(1, drawingsPerLook) * Mathf.Max(1, statesPerLook);

        public bool HasSheetLayout => LayersPerLook > 1 || (drawingNames != null && drawingNames.Count > 0);

        public bool SheetLayoutFitsLayerCount(int layerCount)
        {
            return layerCount > 0 && layerCount % LayersPerLook == 0;
        }

        public string DrawingNameAt(int drawingIndex)
        {
            return drawingNames != null && drawingIndex >= 0 && drawingIndex < drawingNames.Count
                ? drawingNames[drawingIndex]
                : string.Empty;
        }

        public void DescribeLayer(int layerIndex, out int lookIndex, out int stateIndex, out int drawingIndex)
        {
            int drawingCount = Mathf.Max(1, drawingsPerLook);
            lookIndex = layerIndex / LayersPerLook;
            stateIndex = (layerIndex % LayersPerLook) / drawingCount;
            drawingIndex = layerIndex % drawingCount;
        }

        // Names only: the importer owns the layers, so Bake, reorder and frame removal do not apply.
        public bool IsImportedArray => texture != null && frames != null && frames.TrueForAll(frame => frame == null || frame.source == null);

        public FlipbookFrame FindFrameByLayerIndex(int layerIndex)
        {
            if (frames == null)
            {
                return null;
            }
            for (int listPosition = 0; listPosition < frames.Count; listPosition++)
            {
                FlipbookFrame frame = frames[listPosition];
                if (frame != null && frame.index == layerIndex)
                {
                    return frame;
                }
            }
            return null;
        }
    }
}
