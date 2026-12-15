// Copyright (c) 2026 Spencer Park. All rights reserved.

using System;

namespace DotsAnimationToolkit.Editor
{
    // The Assemblies inspector's "Fuse into shape set..." button raises this; the shape set tools register for it from an
    // [InitializeOnLoad] constructor. Keeps the Assemblies tab free of any shape set type.
    public static class SheetAssemblyFuseHook
    {
        // The assembly and the facing whose view is fused. Null hides the button.
        public static Action<SheetAssemblyAsset, int> FuseRequested { get; set; }
    }
}
