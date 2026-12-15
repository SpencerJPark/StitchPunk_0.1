// Copyright (c) 2026 Spencer Park. All rights reserved.

using System;
using UnityEditor;

namespace DotsAnimationToolkit.Editor
{
    // Whether the Assemblies tab poses in 2D or 3D. Shared state rather than a panel field, so the canvas header toggle
    // and the inspector's pose fields agree without the panel wiring them together.
    public static class SheetAssemblyViewModeState
    {
        private const string ThreeDimensionalPrefsKey = "DotsAnimationToolkit.Assemblies.ThreeDimensional";

        public static event Action Changed;

        public static bool IsThreeDimensional => EditorPrefs.GetBool(ThreeDimensionalPrefsKey, false);

        public static void SetThreeDimensional(bool isThreeDimensional)
        {
            if (isThreeDimensional == IsThreeDimensional)
            {
                return;
            }

            EditorPrefs.SetBool(ThreeDimensionalPrefsKey, isThreeDimensional);
            Changed?.Invoke();
        }
    }
}
