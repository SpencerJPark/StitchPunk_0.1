// Copyright (c) 2026 Spencer Park. All rights reserved.

using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace DotsAnimationToolkit.Editor
{
    // The Sheet Assemblies list: New, click to open, double-click or right-click to rename or delete.
    public sealed class SheetAssemblyListElement : VisualElement
    {
        private readonly VisualElement assemblyRowContainer;
        private SheetAssemblyAsset selectedAssembly;

        public VisualElement HeaderActions { get; }

        public event Action<SheetAssemblyAsset> AssemblyActivated;
        public event Action<SheetAssemblyAsset> AssemblyCreated;
        public event Action<SheetAssemblyAsset, string> AssemblyRenamed;
        public event Action<SheetAssemblyAsset> AssemblyDeleted;

        public SheetAssemblyListElement()
        {
            name = "sheet-assembly-list";
            style.flexGrow = 1f;

            // The sidebar owns the header, so the + button is handed over rather than drawn here.
            HeaderActions = ToolkitChrome.MakeIconSquareRun("sheet-assembly-list-actions");
            HeaderActions.AddToClassList("toolkit-pane-actions");
            Button newAssemblyButton = ToolkitChrome.MakeIconSquare(
                CreateNewAssembly, "d_Toolbar Plus", "New assembly: a character part built from cutouts and posed for each view");
            newAssemblyButton.name = "sheet-assembly-list-new-button";
            HeaderActions.Add(newAssemblyButton);

            ScrollView assemblyScroll = new ScrollView();
            assemblyScroll.name = "sheet-assembly-list-rows";
            assemblyScroll.AddToClassList("toolkit-list-surface");
            assemblyScroll.AddToClassList("toolkit-list-surface--flush");
            assemblyScroll.style.flexGrow = 1f;
            assemblyRowContainer = assemblyScroll.contentContainer;
            Add(assemblyScroll);

            RebuildAssemblyRows();
        }

        public void Rescan()
        {
            RebuildAssemblyRows();
        }

        public void SetSelectedAssembly(SheetAssemblyAsset assembly)
        {
            selectedAssembly = assembly;
            RebuildAssemblyRows();
        }

        private static List<SheetAssemblyAsset> ScanProjectAssemblies()
        {
            List<SheetAssemblyAsset> assemblies = new List<SheetAssemblyAsset>();
            string[] guids = AssetDatabase.FindAssets("t:SheetAssemblyAsset");
            for (int guidIndex = 0; guidIndex < guids.Length; guidIndex++)
            {
                SheetAssemblyAsset assembly = AssetDatabase.LoadAssetAtPath<SheetAssemblyAsset>(
                    AssetDatabase.GUIDToAssetPath(guids[guidIndex]));
                if (assembly != null)
                {
                    assemblies.Add(assembly);
                }
            }

            assemblies.Sort((SheetAssemblyAsset left, SheetAssemblyAsset right) =>
                string.Compare(left.name, right.name, StringComparison.OrdinalIgnoreCase));
            return assemblies;
        }

        private void RebuildAssemblyRows()
        {
            assemblyRowContainer.Clear();
            List<SheetAssemblyAsset> assemblies = ScanProjectAssemblies();
            if (assemblies.Count == 0)
            {
                Label emptyLabel = new Label("No assemblies yet");
                emptyLabel.AddToClassList("toolkit-list-row__meta");
                assemblyRowContainer.Add(emptyLabel);
                return;
            }

            for (int assemblyIndex = 0; assemblyIndex < assemblies.Count; assemblyIndex++)
            {
                assemblyRowContainer.Add(MakeAssemblyRow(assemblies[assemblyIndex]));
            }
        }

        private VisualElement MakeAssemblyRow(SheetAssemblyAsset assembly)
        {
            VisualElement slot = ToolkitChrome.MakeListRowSlot("sheet-assembly-list-row-box", out VisualElement row);
            slot.style.height = 22f;
            Label titleLabel = new Label(assembly.name);
            titleLabel.AddToClassList("toolkit-list-row__title");
            row.Add(titleLabel);
            row.tooltip = AssetDatabase.GetAssetPath(assembly);
            row.EnableInClassList("toolkit-list-row--selected", assembly == selectedAssembly);
            row.RegisterCallback<ClickEvent>((ClickEvent clickEvent) =>
            {
                if (clickEvent.clickCount == 2)
                {
                    InlineRenameEditing.Begin(
                        titleLabel,
                        assembly.name,
                        (string committedName) => RenameAssembly(assembly, committedName));
                    return;
                }

                selectedAssembly = assembly;
                RebuildAssemblyRows();
                AssemblyActivated?.Invoke(assembly);
            });
            row.AddManipulator(new ContextualMenuManipulator((ContextualMenuPopulateEvent populateEvent) =>
            {
                populateEvent.menu.AppendAction(
                    "Rename",
                    (DropdownMenuAction action) => InlineRenameEditing.Begin(
                        titleLabel,
                        assembly.name,
                        (string committedName) => RenameAssembly(assembly, committedName)),
                    DropdownMenuAction.AlwaysEnabled);
                populateEvent.menu.AppendAction(
                    "Delete",
                    (DropdownMenuAction action) => DeleteAssembly(assembly),
                    DropdownMenuAction.AlwaysEnabled);
            }));
            return slot;
        }

        private void CreateNewAssembly()
        {
            string folder = CutoutMeshWriter.RecallMeshFolder();
            if (string.IsNullOrEmpty(folder) || !AssetDatabase.IsValidFolder(folder))
            {
                folder = "Assets";
            }

            string assetPath = AssetDatabase.GenerateUniqueAssetPath(folder + "/NewSheetAssembly.asset");
            SheetAssemblyAsset assembly = ScriptableObject.CreateInstance<SheetAssemblyAsset>();
            AssetDatabase.CreateAsset(assembly, assetPath);
            AssetDatabase.SaveAssets();
            selectedAssembly = assembly;
            RebuildAssemblyRows();
            AssemblyCreated?.Invoke(assembly);
            AssemblyActivated?.Invoke(assembly);
        }

        private void RenameAssembly(SheetAssemblyAsset assembly, string committedName)
        {
            if (assembly == null || string.IsNullOrWhiteSpace(committedName) || committedName == assembly.name)
            {
                RebuildAssemblyRows();
                return;
            }

            string renameError = AssetDatabase.RenameAsset(AssetDatabase.GetAssetPath(assembly), committedName);
            RebuildAssemblyRows();
            if (string.IsNullOrEmpty(renameError))
            {
                AssemblyRenamed?.Invoke(assembly, committedName);
            }
        }

        private void DeleteAssembly(SheetAssemblyAsset assembly)
        {
            if (!EditorUtility.DisplayDialog(
                    "Delete assembly",
                    "Delete '" + assembly.name + "'? The flipbooks it uses are not deleted.",
                    "Delete",
                    "Cancel"))
            {
                return;
            }

            AssetDatabase.DeleteAsset(AssetDatabase.GetAssetPath(assembly));
            if (selectedAssembly == assembly)
            {
                selectedAssembly = null;
            }

            RebuildAssemblyRows();
            AssemblyDeleted?.Invoke(assembly);
        }
    }
}
