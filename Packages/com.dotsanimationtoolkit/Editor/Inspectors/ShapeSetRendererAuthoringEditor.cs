// Copyright (c) 2026 Spencer Park. All rights reserved.

using System.Collections.Generic;
using DotsAnimationToolkit.Authoring;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace DotsAnimationToolkit.Editor
{
    /// <summary>Inspector for <see cref="ShapeSetRendererAuthoring"/>: shapes and parts are picked by name from the set, never typed.</summary>
    [CustomEditor(typeof(ShapeSetRendererAuthoring))]
    public sealed class ShapeSetRendererAuthoringEditor : UnityEditor.Editor
    {
        private const string NothingPickedLabel = "(pick one)";

        private VisualElement shapeBody;
        private VisualElement coloursBody;
        private VisualElement partsBody;
        private bool isSubscribedToUndo;

        private ShapeSetRendererAuthoring Authoring => (ShapeSetRendererAuthoring)target;

        /// <inheritdoc />
        public override VisualElement CreateInspectorGUI()
        {
            VisualElement root = new VisualElement();
            ToolkitChrome.AddInspectorStyleSheets(root);

            VisualElement shapeCard = ToolkitChrome.MakeCard("shape-renderer-shape-card", "Shape", out shapeBody, out VisualElement shapeActions);
            VisualElement drawCard = ToolkitChrome.MakeCard("shape-renderer-draw-card", "Drawing", out VisualElement drawBody, out VisualElement drawActions);
            VisualElement coloursCard = ToolkitChrome.MakeCard("shape-renderer-colours-card", "Colours", out coloursBody, out VisualElement coloursActions);
            VisualElement partsCard = ToolkitChrome.MakeCard("shape-renderer-parts-card", "Moving parts", out partsBody, out VisualElement partsActions);
            partsActions.Add(ToolkitChrome.MakeSecondaryAction(
                AddPartBone, "Toolbar Plus", "Let a child transform move one part of the shape.", "Add part"));

            AddBoundRow(drawBody, "Slice offset", "sliceOffset");
            AddBoundRow(drawBody, "Cast shadows", "castShadows");
            AddBoundRow(drawBody, "Receive shadows", "receiveShadows");
            AddBoundRow(drawBody, "Part frames from code", "partFramesFromCode");

            root.Add(shapeCard);
            root.Add(coloursCard);
            root.Add(drawCard);
            root.Add(partsCard);

            if (!isSubscribedToUndo)
            {
                Undo.undoRedoPerformed += Rebuild;
                isSubscribedToUndo = true;
            }

            Rebuild();
            return root;
        }

        private void OnDisable()
        {
            if (isSubscribedToUndo)
            {
                Undo.undoRedoPerformed -= Rebuild;
                isSubscribedToUndo = false;
            }
        }

        private void AddBoundRow(VisualElement body, string label, string propertyName)
        {
            SerializedProperty property = serializedObject.FindProperty(propertyName);
            PropertyField field = new PropertyField(property, string.Empty);
            field.BindProperty(property);
            body.Add(ToolkitChrome.MakePropertyRow(label, field, property.tooltip));
        }

        private void Rebuild()
        {
            if (target == null || shapeBody == null)
            {
                return;
            }

            serializedObject.Update();
            RebuildShape();
            RebuildColours();
            RebuildParts();
        }

        private void RebuildShape()
        {
            shapeBody.Clear();
            ObjectField setField = new ObjectField
            {
                objectType = typeof(ShapeSetAsset),
                allowSceneObjects = false,
                value = Authoring.shapeSet,
            };
            setField.RegisterValueChangedCallback(changeEvent =>
                Apply("Change shape set", () => Authoring.shapeSet = changeEvent.newValue as ShapeSetAsset));
            shapeBody.Add(ToolkitChrome.MakePropertyRow("Shape set", setField, "Every object using the same set is in the same draw."));

            List<string> shapeNames = new List<string>();
            if (Authoring.shapeSet != null)
            {
                foreach (ShapeSetShape shape in Authoring.shapeSet.shapes)
                {
                    if (shape != null)
                    {
                        shapeNames.Add(shape.name);
                    }
                }
            }

            DropdownField shapeField = MakeNameDropdown(
                shapeNames, Authoring.shapeName, pickedName => Apply("Change shape", () => Authoring.shapeName = pickedName));
            shapeBody.Add(ToolkitChrome.MakePropertyRow("Shape", shapeField, "The shape this object starts on."));

            bool resolves = ShapeSetValidation.TryResolveShape(
                Authoring.shapeSet, Authoring.shapeName, out int bakedShapeIndex, out string problem);
            if (!resolves)
            {
                shapeBody.Add(MakeProblemRow(problem, ToolkitStatusTone.Error));
            }
            else if (ShapeSetBakeBuilder.IsBakeStale(Authoring.shapeSet))
            {
                shapeBody.Add(MakeProblemRow("The set changed after its last bake. Open it and press Bake.", ToolkitStatusTone.Warning));
            }
        }

        private void RebuildColours()
        {
            coloursBody.Clear();
            Toggle ownColoursToggle = new Toggle { value = Authoring.ownColours };
            ownColoursToggle.RegisterValueChangedCallback(changeEvent =>
                Apply("Change own colours", () => Authoring.ownColours = changeEvent.newValue));
            coloursBody.Add(ToolkitChrome.MakePropertyRow(
                "Own colours", ownColoursToggle, serializedObject.FindProperty("ownColours").tooltip));
            if (!Authoring.ownColours)
            {
                coloursBody.Add(ToolkitChrome.MakeHint("Draws in the material's colours."));
                return;
            }

            AddBoundRow(coloursBody, "Base", "baseColour");
            AddBoundRow(coloursBody, "Second layer", "secondColour");
            AddBoundRow(coloursBody, "Third layer", "thirdColour");
        }

        private void RebuildParts()
        {
            partsBody.Clear();
            if (Authoring.partBones.Count == 0)
            {
                partsBody.Add(ToolkitChrome.MakeHint("No moving parts. Add one to let a child transform swing an arm or open a door."));
                return;
            }

            List<string> partNames = new List<string>();
            bool shapeResolves = ShapeSetValidation.TryResolveShape(
                Authoring.shapeSet, Authoring.shapeName, out int bakedShapeIndex, out string shapeProblem);
            if (shapeResolves)
            {
                partNames.AddRange(Authoring.shapeSet.shapes[Authoring.shapeSet.FindShapeIndex(Authoring.shapeName)].partNames);
            }

            for (int entryIndex = 0; entryIndex < Authoring.partBones.Count; entryIndex++)
            {
                ShapeSetPartBoneEntry entry = Authoring.partBones[entryIndex];
                partsBody.Add(BuildPartRow(entry, entryIndex, partNames));
                if (shapeResolves && !ShapeSetValidation.TryResolvePart(
                    Authoring.shapeSet, bakedShapeIndex, entry.partName, out int partId, out string partProblem))
                {
                    partsBody.Add(MakeProblemRow(partProblem, ToolkitStatusTone.Error));
                }
                else if (entry.bone == null || entry.bone == Authoring.transform || !entry.bone.IsChildOf(Authoring.transform))
                {
                    partsBody.Add(MakeProblemRow("The bone must be a child of this object.", ToolkitStatusTone.Error));
                }
            }

            AddBoundRow(partsBody, "Part reach", "partReach");
        }

        private static VisualElement MakeProblemRow(string problem, ToolkitStatusTone tone)
        {
            VisualElement statusRow = ToolkitChrome.MakeStatusRow(out Label statusLabel, out VisualElement statusActions, false);
            ToolkitChrome.SetStatus(statusLabel, problem, tone);
            return statusRow;
        }

        private VisualElement BuildPartRow(ShapeSetPartBoneEntry entry, int entryIndex, List<string> partNames)
        {
            VisualElement fields = new VisualElement();
            fields.style.flexDirection = FlexDirection.Row;
            fields.style.alignItems = Align.Center;

            DropdownField partField = MakeNameDropdown(
                partNames, entry.partName, pickedName => Apply("Change moving part", () => entry.partName = pickedName));
            partField.tooltip = "The part that moves.";
            ShareRowWidth(partField);

            ObjectField boneField = new ObjectField { objectType = typeof(Transform), value = entry.bone };
            boneField.tooltip = "The child transform it moves with.";
            ShareRowWidth(boneField);
            boneField.RegisterValueChangedCallback(changeEvent =>
                Apply("Change part bone", () => entry.bone = changeEvent.newValue as Transform));

            fields.Add(partField);
            fields.Add(boneField);

            Button removeButton = ToolkitChrome.MakeDestructiveIconSquare(
                () => Apply("Remove moving part", () => Authoring.partBones.RemoveAt(entryIndex)),
                "d_TreeEditor.Trash", "Remove this moving part");
            removeButton.style.marginLeft = 4f;
            fields.Add(removeButton);
            return fields;
        }

        private static void ShareRowWidth(VisualElement field)
        {
            field.style.flexGrow = 1f;
            field.style.flexShrink = 1f;
            field.style.flexBasis = 0f;
            field.style.minWidth = 0f;
        }

        private static DropdownField MakeNameDropdown(List<string> names, string currentName, System.Action<string> onPicked)
        {
            List<string> choices = new List<string>(names);
            // A name the set no longer has stays visible, so the owner sees what is missing.
            string shownName = string.IsNullOrEmpty(currentName) ? NothingPickedLabel : currentName;
            if (!choices.Contains(shownName))
            {
                choices.Insert(0, shownName);
            }

            DropdownField dropdown = new DropdownField(choices, shownName);
            dropdown.RegisterValueChangedCallback(changeEvent =>
            {
                if (changeEvent.newValue != NothingPickedLabel)
                {
                    onPicked(changeEvent.newValue);
                }
            });
            return dropdown;
        }

        private void AddPartBone()
        {
            Apply("Add moving part", () => Authoring.partBones.Add(new ShapeSetPartBoneEntry()));
        }

        private void Apply(string undoName, System.Action change)
        {
            Undo.RecordObject(Authoring, undoName);
            change();
            EditorUtility.SetDirty(Authoring);
            PrefabUtility.RecordPrefabInstancePropertyModifications(Authoring);
            Rebuild();
        }
    }
}
