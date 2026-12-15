// Copyright (c) 2026 Spencer Park. All rights reserved.

using System;
using System.Collections.Generic;
using UnityEngine;

namespace DotsAnimationToolkit.Editor
{
    // Owns one PreviewRenderUtility and draws a view's posed pieces into it, each piece a mesh textured with its slice.
    // Whoever creates one disposes it (the 3D viewport, the 2D canvas); a static cache would leak across a domain reload.
    public sealed class SheetAssemblyPieceRenderer : IDisposable
    {
        private readonly List<SheetAssemblyPosedPiece> pieces = new List<SheetAssemblyPosedPiece>();
        private readonly List<string> problems = new List<string>();

        public IReadOnlyList<SheetAssemblyPosedPiece> Pieces => pieces;

        public IReadOnlyList<string> Problems => problems;

        // SKELETON (lead): a worker replaces every body below; the signatures are pinned.
        public Camera Camera => null;

        public void Rebuild(SheetAssemblyAsset assembly, int facingIndex)
        {
        }

        public Bounds MeasureAssemblyBounds()
        {
            return new Bounds(Vector3.zero, Vector3.one);
        }

        public void AddSceneObject(GameObject sceneObject)
        {
        }

        public Texture Render(Rect viewportRect)
        {
            return null;
        }

        public void Dispose()
        {
        }
    }
}
