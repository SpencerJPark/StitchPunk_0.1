// Copyright (c) 2026 Spencer Park. All rights reserved.

using DotsAnimationToolkit.Authoring;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace DotsAnimationToolkit.Editor
{
    // Small utility window: pick or create a shape set, name the shape, and fuse one source into it.
    public sealed class ShapeSetFusePopup : EditorWindow
    {
        private const string LastSetSessionKey = "DotsAnimationToolkit.ShapeSetFusePopup.LastSet";
        private const float WindowWidth = 440f;
        private const float WindowHeight = 200f;

        [SerializeField] private ShapeSetShapeSourceKind sourceKind;
        [SerializeField] private SheetAssemblyAsset sourceAssembly;
        [SerializeField] private int sourceFacingIndex;
        [SerializeField] private CutoutAsset sourceCutout;
        [SerializeField] private string sourceCutAddress = string.Empty;

        private ObjectField shapeSetField;
        private TextField shapeNameField;
        private Label updateHint;
        private Label statusLabel;
        private Button primaryButton;
        private bool shapeNameEdited;

        public static void ShowForAssemblyView(SheetAssemblyAsset assembly, int facingIndex)
        {
            ShapeSetFusePopup popup = CreateInstance<ShapeSetFusePopup>();
            popup.sourceKind = ShapeSetShapeSourceKind.AssemblyView;
            popup.sourceAssembly = assembly;
            popup.sourceFacingIndex = facingIndex;
            popup.titleContent = new GUIContent("Fuse into shape set");
            popup.Present();
        }

        public static void ShowForCut(CutoutAsset cutout, string cutAddress)
        {
            ShapeSetFusePopup popup = CreateInstance<ShapeSetFusePopup>();
            popup.sourceKind = ShapeSetShapeSourceKind.StandaloneCut;
            popup.sourceCutout = cutout;
            popup.sourceCutAddress = cutAddress ?? string.Empty;
            popup.titleContent = new GUIContent("Add to shape set");
            popup.Present();
        }

        // The Cutouts tab edits an in-memory copy; a shape set must reference the saved asset.
        public static CutoutAsset FindSavedCutoutFor(CutoutAsset workingCopy)
        {
            if (workingCopy == null)
            {
                return null;
            }

            if (EditorUtility.IsPersistent(workingCopy))
            {
                return workingCopy;
            }

            if (workingCopy.outputMesh == null)
            {
                return null;
            }

            string[] guids = AssetDatabase.FindAssets("t:CutoutAsset");
            foreach (string guid in guids)
            {
                CutoutAsset candidate = AssetDatabase.LoadAssetAtPath<CutoutAsset>(AssetDatabase.GUIDToAssetPath(guid));
                if (candidate != null && candidate.outputMesh != null && candidate.outputMesh == workingCopy.outputMesh)
                {
                    return candidate;
                }
            }

            return null;
        }

        private void Present()
        {
            minSize = new Vector2(WindowWidth, WindowHeight);
            maxSize = new Vector2(WindowWidth, WindowHeight);
            ShowUtility();
        }

        private bool IsAssemblyView => sourceKind == ShapeSetShapeSourceKind.AssemblyView;

        private string SourceTitle()
        {
            if (IsAssemblyView)
            {
                if (sourceAssembly == null)
                {
                    return "Missing assembly";
                }

                return sourceAssembly.name + " \u00B7 " + sourceAssembly.FacingName(sourceFacingIndex);
            }

            if (sourceCutout == null)
            {
                return "Missing cutout";
            }

            return sourceCutout.name + " \u00B7 " + sourceCutAddress;
        }

        private string DefaultShapeName()
        {
            if (IsAssemblyView)
            {
                return sourceAssembly != null ? ShapeSetEditing.DefaultShapeNameForView(sourceAssembly, sourceFacingIndex) : string.Empty;
            }

            return sourceCutAddress;
        }

        public void CreateGUI()
        {
            VisualElement root = rootVisualElement;
            ToolkitChrome.AddToolkitStyleSheets(root);
            root.style.paddingLeft = 12;
            root.style.paddingRight = 12;
            root.style.paddingTop = 12;
            root.style.paddingBottom = 12;
            root.style.flexDirection = FlexDirection.Column;

            Label sourceTitle = ToolkitChrome.MakeDetailTitle(SourceTitle());
            sourceTitle.tooltip = sourceTitle.text;
            sourceTitle.style.marginBottom = 8;
            root.Add(sourceTitle);

            shapeSetField = new ObjectField { objectType = typeof(ShapeSetAsset), allowSceneObjects = false };
            shapeSetField.SetValueWithoutNotify(LoadLastUsedSet());
            shapeSetField.RegisterValueChangedCallback(changeEvent => OnShapeSetChanged());
            VisualElement setRow = ToolkitChrome.MakePropertyRow("Shape set", shapeSetField, "The shape set the source is fused into.");
            Button newSetButton = ToolkitChrome.MakeGhostAction(OnNewShapeSetClicked, "d_Toolbar Plus", "Create a new shape set asset", "New\u2026");
            setRow.Add(newSetButton);
            setRow.style.marginBottom = 8;
            root.Add(setRow);

            shapeNameField = new TextField();
            shapeNameField.SetValueWithoutNotify(DefaultShapeName());
            shapeNameField.RegisterValueChangedCallback(changeEvent => shapeNameEdited = true);
            VisualElement nameRow = ToolkitChrome.MakePropertyRow("Shape name", shapeNameField, "The name of the shape inside the set.");
            nameRow.style.marginBottom = 8;
            root.Add(nameRow);

            updateHint = ToolkitChrome.MakeHint(string.Empty);
            root.Add(updateHint);

            VisualElement spacer = new VisualElement();
            spacer.style.flexGrow = 1;
            root.Add(spacer);

            VisualElement statusRow = ToolkitChrome.MakeStatusRow(out statusLabel, out VisualElement actions, true);
            // A refusal names the part and both arrays, longer than one line here.
            statusLabel.style.whiteSpace = WhiteSpace.Normal;
            primaryButton = ToolkitChrome.MakePrimaryAction(
                OnPrimaryClicked,
                "d_Import",
                IsAssemblyView ? "Fuse this view into the shape set" : "Add this cut to the shape set",
                IsAssemblyView ? "Fuse" : "Add");
            actions.Add(primaryButton);
            root.Add(statusRow);

            RefreshState();
        }

        private static ShapeSetAsset LoadLastUsedSet()
        {
            string guid = SessionState.GetString(LastSetSessionKey, string.Empty);
            if (string.IsNullOrEmpty(guid))
            {
                return null;
            }

            return AssetDatabase.LoadAssetAtPath<ShapeSetAsset>(AssetDatabase.GUIDToAssetPath(guid));
        }

        private ShapeSetAsset CurrentSet()
        {
            return shapeSetField.value as ShapeSetAsset;
        }

        private void OnShapeSetChanged()
        {
            ToolkitChrome.SetStatus(statusLabel, string.Empty, ToolkitStatusTone.Neutral);
            RefreshState();
        }

        private void OnNewShapeSetClicked()
        {
            string path = EditorUtility.SaveFilePanelInProject("New shape set", "NewShapeSet", "asset", "Where to save the shape set.");
            if (string.IsNullOrEmpty(path))
            {
                return;
            }

            ShapeSetAsset created = ShapeSetEditing.CreateShapeSetAsset(path);
            if (created != null)
            {
                shapeSetField.value = created;
            }
        }

        private ShapeSetShape FindExistingShape(ShapeSetAsset set)
        {
            if (set == null || set.shapes == null)
            {
                return null;
            }

            foreach (ShapeSetShape shape in set.shapes)
            {
                if (shape == null || shape.sourceKind != sourceKind)
                {
                    continue;
                }

                if (IsAssemblyView)
                {
                    if (shape.source == sourceAssembly && shape.facingIndex == sourceFacingIndex)
                    {
                        return shape;
                    }
                }
                else if (shape.source == sourceCutout && shape.cutAddress == sourceCutAddress)
                {
                    return shape;
                }
            }

            return null;
        }

        private void RefreshState()
        {
            ShapeSetAsset set = CurrentSet();
            ShapeSetShape existing = FindExistingShape(set);
            if (existing != null)
            {
                updateHint.text = "Updates '" + existing.name + "' in place (same name, same id).";
                shapeNameField.SetValueWithoutNotify(existing.name);
                shapeNameField.SetEnabled(false);
            }
            else
            {
                updateHint.text = string.Empty;
                shapeNameField.SetEnabled(true);
                if (!shapeNameEdited)
                {
                    shapeNameField.SetValueWithoutNotify(DefaultShapeName());
                }
            }

            updateHint.style.display = existing != null ? DisplayStyle.Flex : DisplayStyle.None;
            primaryButton.SetEnabled(set != null);
        }

        private void OnPrimaryClicked()
        {
            ShapeSetAsset set = CurrentSet();
            if (set == null)
            {
                return;
            }

            int shapeIndex;
            string refusal;
            bool succeeded;
            if (IsAssemblyView)
            {
                succeeded = ShapeSetEditing.TryAddOrUpdateAssemblyShape(
                    set, sourceAssembly, sourceFacingIndex, shapeNameField.value, out shapeIndex, out refusal);
            }
            else
            {
                succeeded = ShapeSetEditing.TryAddOrUpdateCutShape(
                    set, sourceCutout, sourceCutAddress, shapeNameField.value, out shapeIndex, out refusal);
            }

            if (!succeeded)
            {
                ToolkitChrome.SetStatus(statusLabel, refusal, ToolkitStatusTone.Error);
                return;
            }

            string setGuid = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(set));
            SessionState.SetString(LastSetSessionKey, setGuid);
            Selection.activeObject = set;
            EditorGUIUtility.PingObject(set);
            Close();
        }
    }

    // Registering here keeps the Assemblies tab free of shape set types.
    [InitializeOnLoad]
    internal static class ShapeSetFuseHookRegistration
    {
        static ShapeSetFuseHookRegistration()
        {
            SheetAssemblyFuseApi.FuseRequested = ShapeSetFusePopup.ShowForAssemblyView;
        }
    }
}
