// Copyright (c) 2026 Spencer Park. All rights reserved.

using System;
using UnityEngine;

namespace DotsAnimationToolkit.Editor
{
    // The Assemblies 3D viewport's floor grid and its 1-unit reference, as line meshes (no Handles in a package Editor).
    public sealed class SheetAssembly3DSceneFurniture : IDisposable
    {
        // SKELETON (lead): a worker replaces every body below; the signatures are pinned.
        public GameObject GridObject => null;

        public GameObject ReferenceObject => null;

        public void EnsureBuilt()
        {
        }

        public void PlaceReferenceBeside(Bounds assemblyBounds)
        {
        }

        public void Dispose()
        {
        }
    }
}
