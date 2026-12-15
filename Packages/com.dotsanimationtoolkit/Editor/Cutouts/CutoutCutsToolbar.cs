// Copyright (c) 2026 Spencer Park. All rights reserved.
using System;
using UnityEngine.UIElements;

namespace DotsAnimationToolkit.Editor
{
    public sealed class CutoutCutsToolbar : VisualElement
    {
        private const string ToolOnClassName = "toolkit-icon-square--on";

        private readonly VisualElement modeSegmented;
        private readonly VisualElement toolRun;
        private readonly Button polygonButton;
        private readonly Button rectangleButton;
        private readonly Button splitLineButton;
        private CutoutCutsDrawTool currentTool;

        public event Action<CutoutArrayMode> ModeSelected;
        public event Action<CutoutCutsDrawTool> ToolSelected;
        public event Action FindIslandsRequested;

        public CutoutCutsToolbar()
        {
            name = "cutouts-cuts-toolbar";
            style.flexDirection = FlexDirection.Row;
            style.alignItems = Align.Center;
            style.flexShrink = 0f;
            style.display = DisplayStyle.None;

            modeSegmented = ToolkitChrome.MakeSegmentedControl("cutouts-cuts-mode", new string[] { "Union", "Cuts" }, 0,
                (int selectedIndex) => ModeSelected?.Invoke((CutoutArrayMode)selectedIndex));
            modeSegmented.tooltip = "Union: one shape over every slice. Cuts: many named cuts per slice.";
            modeSegmented.style.flexShrink = 0f;
            Add(modeSegmented);

            toolRun = ToolkitChrome.MakeIconSquareRun("cutouts-cuts-tools");
            toolRun.style.flexShrink = 0f;
            toolRun.style.marginLeft = 8f;

            toolRun.Add(ToolkitChrome.MakeIconSquare(() => FindIslandsRequested?.Invoke(), "d_Search Icon",
                "Find islands: one cut per island of art on this slice"));
            polygonButton = ToolkitChrome.MakeIconSquare(() => RaiseToolClicked(CutoutCutsDrawTool.Polygon), "d_EditCollider",
                "Draw a cut: click points, click the first point to close");
            rectangleButton = ToolkitChrome.MakeIconSquare(() => RaiseToolClicked(CutoutCutsDrawTool.Rectangle), "d_RectTool",
                "Draw a rectangle cut: drag a box");
            splitLineButton = ToolkitChrome.MakeIconSquare(() => RaiseToolClicked(CutoutCutsDrawTool.SplitLine), "d_Grid.EraserTool",
                "Split the selected cut: drag a line across it");
            toolRun.Add(polygonButton);
            toolRun.Add(rectangleButton);
            toolRun.Add(splitLineButton);
            Add(toolRun);
        }

        public void SetState(bool isArraySource, CutoutArrayMode mode, CutoutCutsDrawTool tool)
        {
            style.display = isArraySource ? DisplayStyle.Flex : DisplayStyle.None;
            ToolkitChrome.SetSegmentedSelection(modeSegmented, (int)mode);
            toolRun.style.display = mode == CutoutArrayMode.Cuts ? DisplayStyle.Flex : DisplayStyle.None;

            currentTool = tool;
            polygonButton.EnableInClassList(ToolOnClassName, tool == CutoutCutsDrawTool.Polygon);
            rectangleButton.EnableInClassList(ToolOnClassName, tool == CutoutCutsDrawTool.Rectangle);
            splitLineButton.EnableInClassList(ToolOnClassName, tool == CutoutCutsDrawTool.SplitLine);
        }

        private void RaiseToolClicked(CutoutCutsDrawTool clickedTool)
        {
            ToolSelected?.Invoke(currentTool == clickedTool ? CutoutCutsDrawTool.None : clickedTool);
        }
    }
}
