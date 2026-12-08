// Copyright (c) 2026 Spencer Park. All rights reserved.

using System;
using DotsAnimationToolkit.Authoring;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace DotsAnimationToolkit.Editor
{
    // The Assemblies tab: assemblies on the left, a canvas in the middle, an inspector on the right.
    // An assembly stacks parts cut on the Cutouts tab and poses them once a view.
    public sealed class CutoutAssembliesPanel : VisualElement, IDisposable
    {
        private const string CutoutsModeName = "cutouts";
        private const string SheetsModeName = "sheets";
        private readonly CatalogSidebarElement sidebar;
        private const string SidebarFoldedForSheetsPrefsKey = "DotsAnimationToolkit.Assemblies.SidebarFoldedForSheets";

        private readonly CutoutCatalogColumn cutoutCatalog;
        private readonly ViewportFrameElement viewportFrame;
        private readonly Label assemblyNameLabel;
        private readonly Label statusLabel;
        private readonly SheetAssemblyListElement sheetAssemblyList;
        private readonly SheetAssemblyCanvasElement sheetCanvas;
        private readonly SheetAssemblyInspector sheetInspector;
        private readonly SheetAssemblyFacingPicker facingPicker;
        private readonly SheetAssemblyPreviewBar previewBar;
        private readonly CoverPaneSplitView sidebarSplit;
        private readonly ToolbarToggle sidebarFoldToggle;
        private SheetAssemblyAsset activeSheetAssembly;
        private int activeFacingIndex;

        public CutoutAssembliesPanel()
        {
            name = "assemblies-panel";
            style.flexGrow = 1f;
            style.flexDirection = FlexDirection.Column;

            VisualElement assetBar = ToolkitChrome.MakeAssetBar("assemblies-asset-bar");
            Add(assetBar);
            assetBar.Add(ToolkitChrome.MakeAssetBarLabel("Assembly"));
            assemblyNameLabel = new Label("None") { name = "assemblies-asset-name" };
            assetBar.Add(assemblyNameLabel);
            assetBar.Add(ToolkitChrome.MakeAssetBarSpacer());

            cutoutCatalog = new CutoutCatalogColumn();
            cutoutCatalog.style.flexGrow = 1f;
            // Cutouts are made in the Cutouts tab; here the list is only something to drag from.
            VisualElement newCutoutButton = cutoutCatalog.HeaderActions.Q<VisualElement>("cutouts-new-button");
            if (newCutoutButton != null)
            {
                newCutoutButton.style.display = DisplayStyle.None;
            }

            sheetAssemblyList = new SheetAssemblyListElement();
            sheetAssemblyList.AssemblyActivated += OnSheetAssemblyActivated;
            sheetAssemblyList.AssemblyCreated += assembly => SetStatus("Created " + assembly.name, ToolkitStatusTone.Ok);
            sheetAssemblyList.AssemblyRenamed += OnSheetAssemblyRenamed;
            sheetAssemblyList.AssemblyDeleted += OnSheetAssemblyDeleted;

            // Left to right is the order of work: the cutouts to drag in, then the assemblies built from them.
            sidebar = new CatalogSidebarElement { name = "assemblies-sidebar" };
            sidebar.AddMode(CutoutsModeName, "Cutouts", cutoutCatalog, cutoutCatalog.HeaderActions);
            sidebar.AddMode(SheetsModeName, "Assemblies", sheetAssemblyList, sheetAssemblyList.HeaderActions);
            sidebar.SetMode(SheetsModeName);

            VisualElement centreColumn = ToolkitChrome.MakeColumn("assemblies-centre-column");
            centreColumn.AddToClassList("toolkit-column--flush");
            centreColumn.style.flexGrow = 1f;
            centreColumn.Add(ToolkitChrome.MakePaneHeader("Canvas", out Label _, out VisualElement _));

            viewportFrame = new ViewportFrameElement();
            viewportFrame.style.flexGrow = 1f;
            sheetCanvas = new SheetAssemblyCanvasElement();
            sheetCanvas.style.position = Position.Absolute;
            sheetCanvas.style.left = 0f;
            sheetCanvas.style.top = 0f;
            sheetCanvas.style.right = 0f;
            sheetCanvas.style.bottom = 0f;
            sheetCanvas.RegisterCallback<DragUpdatedEvent>(OnSheetCanvasDragUpdated);
            sheetCanvas.RegisterCallback<DragPerformEvent>(OnSheetCanvasDragPerformed);
            viewportFrame.ViewportImage.Add(sheetCanvas);

            facingPicker = new SheetAssemblyFacingPicker { name = "assemblies-facing-picker" };
            facingPicker.AddToClassList("sheet-assembly-facing-picker--on-viewport");
            facingPicker.FacingPicked += SetActiveFacing;
            viewportFrame.Overlay.Add(facingPicker);

            previewBar = new SheetAssemblyPreviewBar { name = "assemblies-preview-bar" };
            previewBar.PreviewChanged += () => sheetCanvas.RefreshPreview();
            viewportFrame.Overlay.Add(previewBar);

            viewportFrame.AddRailButton(
                "d_ViewToolZoom",
                "Frame every piece (F). Wheel zooms at the cursor; middle-drag or Alt+drag pans.",
                "Frame",
                FrameActiveCanvas);
            viewportFrame.AddRailButton(
                "Mirror",
                "Flip the selected part left to right (X).",
                "Flip",
                FlipSelectedPart);
            viewportFrame.AddRailButton(
                "d_RotateTool",
                "Flip the whole character in this view, every part at once (Shift+X).",
                "All",
                FlipWholeView);
            sidebarFoldToggle = viewportFrame.AddRailToggle(
                "d_VerticalSplit",
                "Fold the list away to give the canvas the room.",
                "List");
            sidebarFoldToggle.RegisterValueChangedCallback(foldChange => SetSidebarFolded(foldChange.newValue, true));
            viewportFrame.SetEmptyState(
                "assemblies-empty-state",
                "No assembly open",
                "Pick an assembly on the left, or press + to start one, then drag cutouts onto the canvas.");
            centreColumn.Add(viewportFrame);

            VisualElement statusRow = ToolkitChrome.MakeStatusRow(out statusLabel, out VisualElement _, true);
            statusRow.name = "assemblies-status";
            centreColumn.Add(statusRow);

            sheetInspector = new SheetAssemblyInspector();
            sheetInspector.StatusReported += SetStatus;
            sheetCanvas.PartSelected += sheetInspector.SetSelectedPart;
            sheetInspector.PartSelected += sheetCanvas.SetSelectedPart;
            sheetCanvas.AssemblyEdited += sheetInspector.Refresh;
            sheetInspector.AssemblyEdited += sheetCanvas.RefreshPreview;
            sheetInspector.FacingsChanged += OnSheetFacingsChanged;

            CoverPaneSplitView inspectorSplit =
                new CoverPaneSplitView("Assemblies.Inspector", 1, 320f, TwoPaneSplitViewOrientation.Horizontal);
            inspectorSplit.style.flexGrow = 1f;
            inspectorSplit.Add(centreColumn);
            sheetInspector.style.flexGrow = 1f;
            inspectorSplit.Add(sheetInspector);

            sidebarSplit =
                new CoverPaneSplitView("Assemblies.Sidebar", 0, 280f, TwoPaneSplitViewOrientation.Horizontal);
            sidebarSplit.style.flexGrow = 1f;
            sidebarSplit.Add(sidebar);
            sidebarSplit.Add(inspectorSplit);
            Add(sidebarSplit);

            ShowSheetAssembly(null);
        }

        public void RescanProject()
        {
            sheetAssemblyList.Rescan();
            cutoutCatalog.RescanProject();
        }

        public void Dispose()
        {
            sheetCanvas.Dispose();
            sheetInspector.Dispose();
        }

        private void ShowSheetAssembly(SheetAssemblyAsset sheetAssembly)
        {
            activeSheetAssembly = sheetAssembly;
            activeFacingIndex = 0;
            bool hasAssembly = sheetAssembly != null;
            sheetCanvas.SetAssembly(sheetAssembly);
            sheetInspector.SetAssembly(sheetAssembly);
            facingPicker.SetAssembly(sheetAssembly);
            facingPicker.style.display = hasAssembly ? DisplayStyle.Flex : DisplayStyle.None;
            previewBar.style.display = hasAssembly ? DisplayStyle.Flex : DisplayStyle.None;
            assemblyNameLabel.text = hasAssembly ? sheetAssembly.name : "None";
            viewportFrame.ShowEmptyState(!hasAssembly);
            // Posing needs the canvas wide, so an assembly opens with the list folded unless the owner unfolded it.
            SetSidebarFolded(hasAssembly && EditorPrefs.GetBool(SidebarFoldedForSheetsPrefsKey, true), false);
            if (!hasAssembly)
            {
                return;
            }

            previewBar.SetAssembly(sheetAssembly);
            SetActiveFacing(0);
            sheetCanvas.FrameAll();
        }

        private void SetSidebarFolded(bool isFolded, bool rememberForSheets)
        {
            sidebarFoldToggle.SetValueWithoutNotify(isFolded);
            if (isFolded)
            {
                sidebarSplit.SplitView.CollapseChild(0);
            }
            else
            {
                sidebarSplit.SplitView.UnCollapse();
            }

            if (rememberForSheets && activeSheetAssembly != null)
            {
                EditorPrefs.SetBool(SidebarFoldedForSheetsPrefsKey, isFolded);
            }
        }

        private void FrameActiveCanvas()
        {
            if (activeSheetAssembly != null)
            {
                sheetCanvas.FrameAll();
            }
        }

        private void FlipSelectedPart()
        {
            if (activeSheetAssembly != null && !sheetCanvas.FlipSelectedPart())
            {
                SetStatus("Click a part on the canvas first, then flip it", ToolkitStatusTone.Warning);
            }
        }

        private void FlipWholeView()
        {
            if (activeSheetAssembly == null)
            {
                return;
            }

            if (sheetCanvas.FlipWholeView())
            {
                SetStatus("Flipped every part in this view", ToolkitStatusTone.Ok);
            }
            else
            {
                SetStatus("This view is a mirror of the other side, or not posed yet: flip the side it copies", ToolkitStatusTone.Warning);
            }
        }

        private void SetActiveFacing(int facingIndex)
        {
            if (activeSheetAssembly == null)
            {
                return;
            }

            activeFacingIndex = facingIndex;
            facingPicker.SetActiveFacing(facingIndex);
            sheetCanvas.SetFacing(facingIndex);
            sheetInspector.SetFacing(facingIndex);
            ReportFacingStatus();
        }

        private void ReportFacingStatus()
        {
            string facingName = activeSheetAssembly.FacingName(activeFacingIndex);
            if (activeSheetAssembly.ViewForFacing(activeFacingIndex) == null)
            {
                SetStatus(facingName + " is not posed yet", ToolkitStatusTone.Warning);
                return;
            }

            if (!activeSheetAssembly.FacingOwnsItsView(activeFacingIndex))
            {
                SetStatus(facingName + " is a mirror of the other side", ToolkitStatusTone.Neutral);
                return;
            }

            SetStatus(
                facingName + ": drag to move, corner to size, knob to turn",
                ToolkitStatusTone.Neutral);
        }

        private void OnSheetFacingsChanged()
        {
            // The number of views may have changed under the active one.
            activeFacingIndex = Mathf.Clamp(activeFacingIndex, 0, activeSheetAssembly.FacingCount - 1);
            facingPicker.Refresh();
            facingPicker.SetActiveFacing(activeFacingIndex);
            sheetCanvas.SetFacing(activeFacingIndex);
            sheetInspector.SetFacing(activeFacingIndex);
            sheetCanvas.FrameAll();
            ReportFacingStatus();
        }

        private void OnSheetAssemblyActivated(SheetAssemblyAsset sheetAssembly)
        {
            ShowSheetAssembly(sheetAssembly);
            if (sheetAssembly != null && sheetAssembly.parts.Count == 0)
            {
                SetStatus("Switch the sidebar to Cutouts and drag them onto the canvas", ToolkitStatusTone.Neutral);
            }
        }

        private void OnSheetAssemblyRenamed(SheetAssemblyAsset sheetAssembly, string newName)
        {
            if (sheetAssembly == activeSheetAssembly)
            {
                assemblyNameLabel.text = newName;
            }

            SetStatus("Renamed to " + newName, ToolkitStatusTone.Ok);
        }

        private void OnSheetAssemblyDeleted(SheetAssemblyAsset deletedSheetAssembly)
        {
            if (activeSheetAssembly == deletedSheetAssembly)
            {
                ShowSheetAssembly(null);
            }

            SetStatus("Deleted assembly", ToolkitStatusTone.Ok);
        }

        private static FlipbookAsset FindDraggedFlipbook()
        {
            UnityEngine.Object[] references = DragAndDrop.objectReferences;
            for (int referenceIndex = 0; referenceIndex < references.Length; referenceIndex++)
            {
                FlipbookAsset flipbook = references[referenceIndex] as FlipbookAsset;
                // A dragged cutout stands for the flipbook it was cut from.
                CutoutAsset cutout = references[referenceIndex] as CutoutAsset;
                if (cutout != null)
                {
                    flipbook = cutout.flipbook as FlipbookAsset;
                    if (flipbook == null)
                    {
                        // Cut from a bare texture: use the flipbook made for that texture, when there is one.
                        flipbook = FlipbookAssetUtility.FindFlipbookForArray(cutout.flipbook as Texture2DArray);
                    }
                }

                if (flipbook != null && flipbook.texture != null)
                {
                    return flipbook;
                }
            }

            return null;
        }

        private void OnSheetCanvasDragUpdated(DragUpdatedEvent dragEvent)
        {
            if (activeSheetAssembly != null && FindDraggedFlipbook() == null && FindDraggedCutout() != null)
            {
                SetStatus("That cutout's texture has no flipbook yet. Make one on the Textures tab first.", ToolkitStatusTone.Warning);
                return;
            }

            if (activeSheetAssembly == null || FindDraggedFlipbook() == null)
            {
                return;
            }

            DragAndDrop.visualMode = DragAndDropVisualMode.Copy;
            dragEvent.StopPropagation();
        }

        private void OnSheetCanvasDragPerformed(DragPerformEvent dragEvent)
        {
            FlipbookAsset draggedFlipbook = FindDraggedFlipbook();
            if (activeSheetAssembly == null || draggedFlipbook == null)
            {
                return;
            }

            DragAndDrop.AcceptDrag();
            dragEvent.StopPropagation();
            Undo.RecordObject(activeSheetAssembly, "Add part");
            activeSheetAssembly.AddPart(draggedFlipbook, draggedFlipbook.texture.name, FindDraggedCutout());
            EditorUtility.SetDirty(activeSheetAssembly);
            sheetInspector.Refresh();
            sheetCanvas.RefreshPreview();
            SetStatus("Added part " + draggedFlipbook.texture.name, ToolkitStatusTone.Ok);
        }

        private static CutoutAsset FindDraggedCutout()
        {
            UnityEngine.Object[] references = DragAndDrop.objectReferences;
            for (int referenceIndex = 0; referenceIndex < references.Length; referenceIndex++)
            {
                CutoutAsset cutout = references[referenceIndex] as CutoutAsset;
                if (cutout != null)
                {
                    return cutout;
                }
            }

            return null;
        }

        private void SetStatus(string message, ToolkitStatusTone tone)
        {
            ToolkitChrome.SetStatus(statusLabel, message, tone);
        }
    }
}
