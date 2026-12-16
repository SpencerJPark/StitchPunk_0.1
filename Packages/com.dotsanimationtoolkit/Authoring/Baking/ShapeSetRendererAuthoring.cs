// Copyright (c) 2026 Spencer Park. All rights reserved.

using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace DotsAnimationToolkit.Authoring
{
    /// <summary>One fused part that a child transform moves: an arm on its shoulder, a door on its hinge.</summary>
    [Serializable]
    public sealed class ShapeSetPartBoneEntry
    {
        [Tooltip("The part's name in the fused assembly.")]
        public string partName = string.Empty;

        [Tooltip("A child of this object. The part moves with it, from where it stands now.")]
        public Transform bone;
    }

    /// <summary>
    /// Draws one shape of a <see cref="ShapeSetAsset"/>. Every object using the same set is in the same draw, whatever
    /// shape it shows.
    /// </summary>
    [AddComponentMenu("DOTS Animation Toolkit/Shape Set Renderer")]
    [DisallowMultipleComponent]
    public sealed class ShapeSetRendererAuthoring : MonoBehaviour
    {
        public ShapeSetAsset shapeSet;

        [Tooltip("The shape this object starts on. Stored by name, so reordering the set is safe.")]
        public string shapeName = string.Empty;

        [Tooltip("Added to every slice this object samples: another paint of the same shape, such as a rusted variant.")]
        public int sliceOffset;

        public ShadowCastingMode castShadows = ShadowCastingMode.On;

        public bool receiveShadows = true;

        [Tooltip("Parts that move on their own. Empty costs nothing.")]
        public List<ShapeSetPartBoneEntry> partBones = new List<ShapeSetPartBoneEntry>();

        [Tooltip("How far, in units, a moving part can reach past the shape. Too small and the object vanishes at the screen edge.")]
        [Min(0f)]
        public float partReach = 0.5f;

        [Tooltip("Lets code swap the drawing of single parts (the first 16). A Rig Slot Tracks component beside this one does it from clips instead.")]
        public bool partFramesFromCode;
    }
}
