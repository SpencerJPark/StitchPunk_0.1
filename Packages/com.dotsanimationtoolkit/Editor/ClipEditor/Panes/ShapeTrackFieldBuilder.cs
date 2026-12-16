// Copyright (c) 2026 Spencer Park. All rights reserved.

using System;
using System.Collections.Generic;
using DotsAnimationToolkit.Authoring;
using UnityEditor.UIElements;
using UnityEngine.UIElements;

namespace DotsAnimationToolkit.Editor
{
    /// <summary>The fields a shape track and a shape key show: names picked from the shape set, never typed.</summary>
    public static class ShapeTrackFieldBuilder
    {
        public const string NoShapeChoice = "(no shape)";

        public static ObjectField BuildShapeSetField(ShapeTrack track, Action<ShapeSetAsset> shapeSetPicked)
        {
            ObjectField shapeSetField = new ObjectField("Shape Set")
            {
                objectType = typeof(ShapeSetAsset),
                allowSceneObjects = false,
                tooltip = "Where the names below come from. The clip stores names, so it also plays on a part whose set has the same names."
            };
            shapeSetField.SetValueWithoutNotify(track.shapeSet);
            shapeSetField.RegisterValueChangedCallback(changeEvent => shapeSetPicked(changeEvent.newValue as ShapeSetAsset));
            return shapeSetField;
        }

        public static PopupField<string> BuildShapePopup(ShapeTrack track, string currentShapeName, Action<string> shapeNamePicked)
        {
            List<string> choices = new List<string>();
            for (int shapeIndex = 0; track.shapeSet != null && shapeIndex < track.shapeSet.shapes.Count; shapeIndex++)
            {
                if (track.shapeSet.shapes[shapeIndex] != null)
                {
                    choices.Add(track.shapeSet.shapes[shapeIndex].name);
                }
            }

            // A name the set no longer has stays listed, so it is seen rather than silently replaced.
            string shownChoice = string.IsNullOrEmpty(currentShapeName) ? NoShapeChoice : currentShapeName;
            if (!choices.Contains(shownChoice))
            {
                choices.Insert(0, shownChoice);
            }

            PopupField<string> shapePopup = new PopupField<string>("Shape", choices, shownChoice);
            shapePopup.tooltip = "The shape drawn from this key on.";
            shapePopup.SetEnabled(track.shapeSet != null);
            shapePopup.RegisterValueChangedCallback(changeEvent =>
            {
                if (changeEvent.newValue != NoShapeChoice)
                {
                    shapeNamePicked(changeEvent.newValue);
                }
            });
            return shapePopup;
        }

        public static Toggle BuildMorphToggle(bool morphsToNext, Action<bool> morphChanged)
        {
            Toggle morphToggle = new Toggle("Morph To Next");
            morphToggle.tooltip = "Off: the shape holds, then snaps at the next key. On: it blends toward the next key's shape. "
                + "Clean only between shapes with matching triangles, such as two poses of one assembly.";
            morphToggle.SetValueWithoutNotify(morphsToNext);
            morphToggle.RegisterValueChangedCallback(changeEvent => morphChanged(changeEvent.newValue));
            return morphToggle;
        }
    }
}
