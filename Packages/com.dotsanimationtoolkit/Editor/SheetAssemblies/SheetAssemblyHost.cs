// Copyright (c) 2026 Spencer Park. All rights reserved.

using System.Collections.Generic;
using UnityEngine;

namespace DotsAnimationToolkit.Editor
{
    // What the project supplies so the Assemblies tab can show and build a sheet assembly with the project's own shader.
    public interface ISheetAssemblyHost
    {
        // Index 0 is "None". Shown in the part's colour dropdown.
        IReadOnlyList<string> ColourChannelNames { get; }

        // Draws the view (every part at its previewLook) into target. visibleRect is in posed units, y up.
        // Returns false when it cannot draw; the canvas then falls back to plain thumbnails.
        bool RenderPreview(SheetAssemblyAsset assembly, int viewIndex, bool mirrored, Rect visibleRect, RenderTexture target);

        // Writes the project's built assets. Returns the line for the footer.
        string Build(SheetAssemblyAsset assembly, out bool succeeded);
    }

    public static class SheetAssemblyHostApi
    {
        // Register from an [InitializeOnLoad] static constructor.
        public static ISheetAssemblyHost Current { get; set; }
    }
}
