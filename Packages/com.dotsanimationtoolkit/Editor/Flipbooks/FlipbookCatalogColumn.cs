// Copyright (c) 2026 Spencer Park. All rights reserved.

using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using DotsAnimationToolkit.Authoring;

namespace DotsAnimationToolkit.Editor
{
    /// <summary>The Flipbooks tab's catalog: every FlipbookAsset plus every Texture2DArray no flipbook wraps yet.</summary>
    public enum FlipbookCatalogRows
    {
        // Flipbooks, plus every array no flipbook wraps yet.
        FlipbooksAndUnwrappedArrays = 0,
        FlipbooksOnly = 1,
        // Every array, plus every image marked as a texture.
        TexturesOnly = 2,
    }

    public sealed class FlipbookCatalogColumn : ToolkitCatalogColumn<UnityEngine.Object>
    {
        public event Action<Texture2D> TextureSelected;
        public event Action<FlipbookAsset> FlipbookSelected;
        public event Action<Texture2DArray> ArraySelected;
        public event Action<FlipbookAsset, string> FlipbookRenameRequested;
        public event Action<FlipbookAsset> FlipbookDeleteRequested;

        public FlipbookAsset SelectedFlipbook => SelectedAsset as FlipbookAsset;
        public Texture2DArray SelectedArray => SelectedAsset as Texture2DArray;

        public FlipbookCatalogColumn() : this(FlipbookCatalogRows.FlipbooksAndUnwrappedArrays)
        {
        }

        public FlipbookCatalogColumn(FlipbookCatalogRows rows) : base(BuildOptions(rows))
        {
            if (rows == FlipbookCatalogRows.TexturesOnly)
            {
                // A texture is made by importing or baking, never from this list.
                VisualElement newButton = HeaderActions.Q<VisualElement>("textures-new-button");
                if (newButton != null)
                {
                    newButton.style.display = DisplayStyle.None;
                }
            }

            AssetSelected += RaiseRowSelected;
            RegisterCallback<PointerDownEvent>(OnRowPointerDown, TrickleDown.TrickleDown);
            RegisterCallback<PointerMoveEvent>(OnRowPointerMove, TrickleDown.TrickleDown);
            RegisterCallback<PointerUpEvent>(pointerUpEvent => pendingDragRow = null, TrickleDown.TrickleDown);
            RenameRequested += RaiseFlipbookRenameRequested;
            DeleteRequested += RaiseFlipbookDeleteRequested;
        }

        public void RescanProject()
        {
            Rescan();
        }

        private const float DragStartDistance = 6f;
        private UnityEngine.Object pendingDragRow;
        private Vector2 pendingDragOrigin;

        // A row drags as its asset, so a canvas on another panel can take a flipbook or a texture dropped on it.
        private void OnRowPointerDown(PointerDownEvent pointerDownEvent)
        {
            pendingDragRow = null;
            pendingDragOrigin = pointerDownEvent.position;
            if (pointerDownEvent.button != 0)
            {
                return;
            }

            VisualElement current = pointerDownEvent.target as VisualElement;
            while (current != null && pendingDragRow == null)
            {
                pendingDragRow = current.userData as UnityEngine.Object;
                current = current.parent;
            }
        }

        private void OnRowPointerMove(PointerMoveEvent pointerMoveEvent)
        {
            if (pendingDragRow == null || (pointerMoveEvent.pressedButtons & 1) == 0
                || Vector2.Distance(pendingDragOrigin, pointerMoveEvent.position) < DragStartDistance)
            {
                return;
            }

            UnityEngine.Object draggedRow = pendingDragRow;
            pendingDragRow = null;
            DragAndDrop.PrepareStartDrag();
            DragAndDrop.objectReferences = new UnityEngine.Object[] { draggedRow };
            DragAndDrop.StartDrag(draggedRow.name);
        }

        public void SetSelectedFlipbook(FlipbookAsset flipbook)
        {
            Select(flipbook);
        }

        public void SetSelectedArray(Texture2DArray array)
        {
            Select(array);
        }

        public void SetSelectedTexture(Texture2D texture)
        {
            Select(texture);
        }

        private static CatalogColumnOptions<UnityEngine.Object> BuildOptions(FlipbookCatalogRows rows)
        {
            if (rows == FlipbookCatalogRows.TexturesOnly)
            {
                return new CatalogColumnOptions<UnityEngine.Object>
                {
                    elementName = "texture-catalog-column",
                    namePrefix = "textures",
                    title = string.Empty,
                    newButtonIconName = "d_Toolbar Plus",
                    refreshButtonIconName = "d_Refresh",
                    refreshButtonTooltip = "Rescan the project for textures",
                    emptyProjectTitle = "No textures yet",
                    emptyProjectMessage = "Pick an image under Images and press Use as texture, or bake a distance field.",
                    emptyProjectActionText = string.Empty,
                    emptySearchMessage = "No textures match your search.",
                    scan = ScanTextureRows,
                    secondLine = DescribeRow,
                    tooltip = DescribeRowExtraTooltip,
                    allowRename = false,
                    allowDelete = false,
                };
            }

            Func<IReadOnlyList<UnityEngine.Object>> scanRows = ScanProjectRows;
            if (rows == FlipbookCatalogRows.FlipbooksOnly)
            {
                scanRows = ScanFlipbookRows;
            }

            return new CatalogColumnOptions<UnityEngine.Object>
            {
                elementName = "flipbook-catalog-column",
                namePrefix = "flipbooks",
                // No title: the Flipbooks sidebar owns the header and hoists HeaderActions into it.
                title = string.Empty,
                newButtonIconName = "d_Toolbar Plus",
                newButtonTooltip = "Create a flipbook: choose its name and folder",
                refreshButtonIconName = "d_Refresh",
                refreshButtonTooltip = "Rescan the project for flipbooks and texture arrays",
                emptyProjectTitle = "No flipbooks yet",
                emptyProjectMessage = "Build a flipbook or texture array from sprite frames.",
                emptyProjectActionText = "New Flipbook",
                emptySearchMessage = "No flipbooks match your search.",
                scan = scanRows,
                secondLine = DescribeRow,
                tooltip = DescribeRowExtraTooltip,
                allowRename = true,
                allowDelete = true,
                rowAllowsRenameAndDelete = row => row is FlipbookAsset,
            };
        }

        private static IReadOnlyList<UnityEngine.Object> ScanFlipbookRows()
        {
            List<UnityEngine.Object> foundRows = new List<UnityEngine.Object>();
            string[] flipbookGuids = AssetDatabase.FindAssets("t:FlipbookAsset");
            for (int guidIndex = 0; guidIndex < flipbookGuids.Length; guidIndex++)
            {
                FlipbookAsset flipbook = AssetDatabase.LoadAssetAtPath<FlipbookAsset>(AssetDatabase.GUIDToAssetPath(flipbookGuids[guidIndex]));
                if (flipbook != null)
                {
                    foundRows.Add(flipbook);
                }
            }

            foundRows.Sort((firstRow, secondRow) =>
                string.Compare(firstRow.name, secondRow.name, StringComparison.OrdinalIgnoreCase));
            return foundRows;
        }

        private static IReadOnlyList<UnityEngine.Object> ScanTextureRows()
        {
            List<UnityEngine.Object> foundRows = new List<UnityEngine.Object>();
            string[] arrayGuids = AssetDatabase.FindAssets("t:Texture2DArray");
            for (int guidIndex = 0; guidIndex < arrayGuids.Length; guidIndex++)
            {
                Texture2DArray array = AssetDatabase.LoadAssetAtPath<Texture2DArray>(AssetDatabase.GUIDToAssetPath(arrayGuids[guidIndex]));
                if (array != null)
                {
                    foundRows.Add(array);
                }
            }

            string[] markedGuids = AssetDatabase.FindAssets("l:" + ToolkitTextureLabelUtility.TextureLabel + " t:Texture2D");
            for (int guidIndex = 0; guidIndex < markedGuids.Length; guidIndex++)
            {
                Texture2D markedImage = AssetDatabase.LoadAssetAtPath<Texture2D>(AssetDatabase.GUIDToAssetPath(markedGuids[guidIndex]));
                if (markedImage != null)
                {
                    foundRows.Add(markedImage);
                }
            }

            foundRows.Sort((firstRow, secondRow) =>
                string.Compare(firstRow.name, secondRow.name, StringComparison.OrdinalIgnoreCase));
            return foundRows;
        }

        // Flipbooks first found, then every array whose path no flipbook's texture points at; one name-sorted list.
        private static IReadOnlyList<UnityEngine.Object> ScanProjectRows()
        {
            List<UnityEngine.Object> foundRows = new List<UnityEngine.Object>();
            HashSet<string> wrappedArrayPaths = new HashSet<string>(StringComparer.Ordinal);

            string[] flipbookGuids = AssetDatabase.FindAssets("t:FlipbookAsset");
            for (int guidIndex = 0; guidIndex < flipbookGuids.Length; guidIndex++)
            {
                string assetPath = AssetDatabase.GUIDToAssetPath(flipbookGuids[guidIndex]);
                FlipbookAsset flipbook = AssetDatabase.LoadAssetAtPath<FlipbookAsset>(assetPath);
                if (flipbook == null)
                {
                    continue;
                }

                foundRows.Add(flipbook);
                if (flipbook.texture != null)
                {
                    wrappedArrayPaths.Add(AssetDatabase.GetAssetPath(flipbook.texture));
                }
            }

            string[] arrayGuids = AssetDatabase.FindAssets("t:Texture2DArray");
            for (int guidIndex = 0; guidIndex < arrayGuids.Length; guidIndex++)
            {
                string assetPath = AssetDatabase.GUIDToAssetPath(arrayGuids[guidIndex]);
                if (wrappedArrayPaths.Contains(assetPath))
                {
                    continue;
                }

                Texture2DArray array = AssetDatabase.LoadAssetAtPath<Texture2DArray>(assetPath);
                if (array != null)
                {
                    foundRows.Add(array);
                }
            }

            foundRows.Sort((firstRow, secondRow) =>
                string.Compare(firstRow.name, secondRow.name, StringComparison.OrdinalIgnoreCase));

            return foundRows;
        }

        // Short form for the row's meta line (R01/R03): count and size only, state moves to a badge/tooltip.
        private static string DescribeRow(UnityEngine.Object row)
        {
            Texture2D singleImage = row as Texture2D;
            if (singleImage != null)
            {
                return singleImage.width.ToString() + "×" + singleImage.height.ToString();
            }

            Texture2DArray bareArray = row as Texture2DArray;
            if (bareArray != null)
            {
                return bareArray.depth.ToString() + " · " + bareArray.width.ToString() + "×" + bareArray.height.ToString();
            }

            FlipbookAsset flipbook = row as FlipbookAsset;
            int frameCount = flipbook != null && flipbook.frames != null ? flipbook.frames.Count : 0;
            if (flipbook != null && flipbook.IsImportedArray)
            {
                return frameCount.ToString() + " · " + flipbook.texture.width.ToString() + "×" + flipbook.texture.height.ToString();
            }

            if (flipbook != null && flipbook.texture != null)
            {
                return frameCount.ToString() + " · " + flipbook.layerSize.x.ToString() + "×" + flipbook.layerSize.y.ToString();
            }

            return frameCount.ToString() + " · not baked";
        }

        // Long form kept for the tooltip so shortening DescribeRow drops nothing (R01/R03 "say it once").
        private static string DescribeRowTooltip(UnityEngine.Object row)
        {
            Texture2D singleImage = row as Texture2D;
            if (singleImage != null)
            {
                return "One image · " + singleImage.width.ToString() + "×" + singleImage.height.ToString();
            }

            Texture2DArray bareArray = row as Texture2DArray;
            if (bareArray != null)
            {
                return bareArray.depth.ToString() + " frames · "
                    + bareArray.width.ToString() + "×" + bareArray.height.ToString() + " · imported, unnamed";
            }

            FlipbookAsset flipbook = row as FlipbookAsset;
            int frameCount = flipbook != null && flipbook.frames != null ? flipbook.frames.Count : 0;
            if (flipbook != null && flipbook.IsImportedArray)
            {
                return frameCount.ToString() + " frames · "
                    + flipbook.texture.width.ToString() + "×" + flipbook.texture.height.ToString() + " · imported";
            }

            if (flipbook != null && flipbook.texture != null)
            {
                return frameCount.ToString() + " frames · "
                    + flipbook.layerSize.x.ToString() + "×" + flipbook.layerSize.y.ToString();
            }

            return frameCount.ToString() + " frames · not baked";
        }

        // Feeds the base column's "extra" tooltip line: the long-form sentence plus the asset path, so
        // nothing DescribeRow used to say gets lost when its on-row text shortens.
        private static string DescribeRowExtraTooltip(UnityEngine.Object row)
        {
            string longForm = DescribeRowTooltip(row);
            string path = DescribeRowPath(row);
            if (string.IsNullOrEmpty(path))
            {
                return longForm;
            }

            return longForm + "\n" + path;
        }

        private static string DescribeRowPath(UnityEngine.Object row)
        {
            FlipbookAsset flipbook = row as FlipbookAsset;
            if (flipbook != null && !flipbook.IsImportedArray)
            {
                return flipbook.outputPath;
            }

            UnityEngine.Object describedAsset = flipbook != null ? flipbook.texture : row;
            return describedAsset != null ? AssetDatabase.GetAssetPath(describedAsset) : string.Empty;
        }

        private void RaiseRowSelected(UnityEngine.Object row)
        {
            Texture2DArray bareArray = row as Texture2DArray;
            if (bareArray != null)
            {
                ArraySelected?.Invoke(bareArray);
                return;
            }

            Texture2D singleImage = row as Texture2D;
            if (singleImage != null)
            {
                TextureSelected?.Invoke(singleImage);
                return;
            }

            FlipbookSelected?.Invoke(row as FlipbookAsset);
        }

        private void RaiseFlipbookRenameRequested(UnityEngine.Object row, string newName)
        {
            FlipbookAsset flipbook = row as FlipbookAsset;
            if (flipbook != null)
            {
                FlipbookRenameRequested?.Invoke(flipbook, newName);
            }
        }

        private void RaiseFlipbookDeleteRequested(UnityEngine.Object row)
        {
            FlipbookAsset flipbook = row as FlipbookAsset;
            if (flipbook != null)
            {
                FlipbookDeleteRequested?.Invoke(flipbook);
            }
        }
    }
}
