// Copyright (c) 2026 Spencer Park. All rights reserved.

using System;
using System.Collections.Generic;
using DotsAnimationToolkit.Authoring;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace DotsAnimationToolkit.Editor
{
    public sealed class SheetAssemblyInspector : VisualElement, IDisposable
    {
        public event Action<int> PartSelected;
        public event Action AssemblyEdited;
        public event Action FacingsChanged;
        public event Action<string, ToolkitStatusTone> StatusReported;

        private const float PartThumbnailSize = 28f;
        private const float DrawingThumbnailSize = 40f;
        private const float StateThumbnailSize = 28f;
        private const float LiftUnitsPerPosedUnit = 1000f;
        private const string TrimmedSuffixArray = "Array";
        private const string TrimmedSuffixSdfArray = "SdfArray";
        private const string TrimmedSuffixFlipbook = "_Flipbook";

        private static readonly string[] DefaultColourChannelNames = { "None", "Colour 1", "Colour 2", "Colour 3", "Colour 4" };
        private static readonly string[] LookSourceLabels = { "Random", "Game" };

        private readonly FlipbookLayerThumbnailCache thumbnailCache = new FlipbookLayerThumbnailCache();
        private readonly Button buildButton;
        private readonly Button fuseButton;
        private readonly Label emptyHint;
        private readonly ScrollView partScroll;
        private readonly VisualElement partListContainer;
        private readonly VisualElement facingCountHost;
        private readonly VisualElement viewStateContainer;
        private readonly VisualElement detailArea;
        private readonly VisualElement drawingStrip;
        private readonly VisualElement drawingRow;
        private readonly VisualElement flipTurnRow;
        private readonly VisualElement threeDimensionalPoseRow;
        private readonly FloatField forwardField;
        private readonly FloatField pitchField;
        private readonly FloatField yawField;
        private readonly Button cutChoiceButton;
        private readonly VisualElement cutChoiceRow;
        private readonly Label cutProblemHint;
        private readonly VisualElement stateRow;
        private readonly Label stateHeading;
        private readonly ScrollView stateStrip;
        private readonly Button flipButton;
        private readonly FloatField turnField;
        private readonly FloatField liftField;
        private readonly Toggle shadedToggle;
        private readonly Toggle castsShadowToggle;
        private readonly Label lookLabel;
        private readonly PopupField<string> colourField;
        private readonly ObjectField cutoutField;
        private readonly Toggle canBeEmptyToggle;
        private readonly VisualElement lookSourceControl;

        private SheetAssemblyAsset assembly;
        private int facingIndex;
        private int selectedPartIndex = -1;

        public SheetAssemblyInspector()
        {
            name = "sheet-assembly-inspector";
            AddToClassList("toolkit-column");
            style.flexGrow = 1f;
            style.flexDirection = FlexDirection.Column;

            VisualElement headerRow = ToolkitChrome.MakePaneHeader("Parts", out _, out VisualElement headerActions);
            headerRow.style.flexShrink = 0f;
            headerActions.Add(ToolkitChrome.MakeIconSquare(OpenAddPartMenu, ToolkitIcons.Plus, "Add a part from a sheet"));
            buildButton = ToolkitChrome.MakePrimaryAction(BuildAssembly, "d_Prefab Icon", "Build the assembly", "Build");
            buildButton.name = "sheet-assembly-build";
            headerActions.Add(buildButton);
            fuseButton = ToolkitChrome.MakeSecondaryAction(FuseCurrentView, "d_Linked", "Fuse this view into a shape set: the whole view becomes one mesh", "Fuse into shape set…");
            fuseButton.name = "sheet-assembly-fuse";
            headerActions.Add(fuseButton);
            Add(headerRow);

            facingCountHost = new VisualElement { name = "sheet-assembly-facing-count-host" };
            facingCountHost.style.flexShrink = 0f;
            Add(facingCountHost);

            emptyHint = ToolkitChrome.MakeHint("Pick or create an assembly to pose its parts.");
            Add(emptyHint);

            partScroll = new ScrollView { name = "sheet-assembly-part-scroll" };
            partScroll.style.flexGrow = 1f;
            partListContainer = new VisualElement { name = "sheet-assembly-part-list" };
            partScroll.Add(partListContainer);
            Add(partScroll);

            viewStateContainer = new VisualElement { name = "sheet-assembly-view-state" };
            viewStateContainer.style.flexShrink = 0f;
            Add(viewStateContainer);

            detailArea = new VisualElement { name = "sheet-assembly-detail" };
            detailArea.AddToClassList("sheet-assembly-detail");
            detailArea.style.flexShrink = 0f;
            Add(detailArea);

            drawingRow = new VisualElement();
            drawingRow.Add(ToolkitChrome.MakeHeading("Drawing in this view"));
            drawingStrip = new VisualElement { name = "sheet-assembly-drawing-strip" };
            drawingStrip.AddToClassList("sheet-assembly-drawing-strip");
            drawingRow.Add(drawingStrip);
            detailArea.Add(drawingRow);

            stateRow = new VisualElement();
            stateHeading = ToolkitChrome.MakeHeading("State");
            stateHeading.tooltip = "The blink step or mouth shape shown while posing. In the game a clip picks it.";
            stateRow.Add(stateHeading);
            stateStrip = new ScrollView(ScrollViewMode.Horizontal) { name = "sheet-assembly-state-strip" };
            stateStrip.AddToClassList("sheet-assembly-state-strip");
            stateRow.Add(stateStrip);
            detailArea.Add(stateRow);

            flipTurnRow = new VisualElement { name = "sheet-assembly-flip-turn-row" };
            flipTurnRow.AddToClassList("sheet-assembly-flip-turn-row");
            flipButton = ToolkitChrome.MakeSecondaryAction(ToggleFlip, "Mirror", "Mirror this part's art left to right in this view (X on the canvas)", "Flip");
            flipTurnRow.Add(flipButton);
            turnField = new FloatField("Turn");
            turnField.tooltip = "Turn in degrees, anticlockwise, about the quad's centre";
            turnField.AddToClassList("sheet-assembly-turn-field");
            turnField.RegisterValueChangedCallback((ChangeEvent<float> changeEvent) => ChangeTurn(changeEvent.newValue));
            flipTurnRow.Add(turnField);
            liftField = new FloatField("Lift");
            liftField.tooltip = "How far this part sits in front of the plane the character is drawn on, in thousandths of a unit. "
                + "Parts with the same lift share one plane. A bigger gap shows as a shadow and as a shift when the camera tilts.";
            liftField.AddToClassList("sheet-assembly-turn-field");
            liftField.isDelayed = true;
            liftField.RegisterValueChangedCallback((ChangeEvent<float> changeEvent) => ChangeLift(changeEvent.newValue));
            flipTurnRow.Add(liftField);
            detailArea.Add(flipTurnRow);

            threeDimensionalPoseRow = new VisualElement { name = "sheet-assembly-3d-pose-row" };
            threeDimensionalPoseRow.AddToClassList("sheet-assembly-flip-turn-row");
            forwardField = MakePoseField("Forward", "How far toward the viewer this part sits, in units, on top of its lift. 3D only.", ChangeForward);
            pitchField = MakePoseField("Pitch", "Tilt about the part's own x axis, in degrees, after the turn.", ChangePitch);
            yawField = MakePoseField("Yaw", "Turn about the vertical axis, in degrees, after the turn and the pitch.", ChangeYaw);
            threeDimensionalPoseRow.Add(forwardField);
            threeDimensionalPoseRow.Add(pitchField);
            threeDimensionalPoseRow.Add(yawField);
            detailArea.Add(threeDimensionalPoseRow);

            VisualElement lookStepper = new VisualElement();
            lookStepper.AddToClassList("sheet-assembly-look-stepper");
            lookStepper.Add(ToolkitChrome.MakeIconSquare(() => StepLook(-1), ToolkitIcons.StepBack, "Previous look"));
            lookLabel = new Label();
            lookLabel.AddToClassList("sheet-assembly-look-label");
            lookStepper.Add(lookLabel);
            lookStepper.Add(ToolkitChrome.MakeIconSquare(() => StepLook(1), ToolkitIcons.StepForward, "Next look"));
            detailArea.Add(ToolkitChrome.MakePropertyRow("Look", lookStepper, "Which look (one design: a hair style, an eye colour) is shown while posing. The sheet's looks are counted on the Textures tab. Not saved into the built character."));

            cutoutField = new ObjectField { objectType = typeof(CutoutAsset), allowSceneObjects = false };
            cutoutField.name = "sheet-assembly-part-cutout";
            cutoutField.RegisterValueChangedCallback((ChangeEvent<UnityEngine.Object> changeEvent) => ChangeCutout(changeEvent.newValue as CutoutAsset));
            detailArea.Add(ToolkitChrome.MakePropertyRow("Shape", cutoutField, "The cutout whose outline trims this part, so its empty corners are not drawn. Drag one from the Cutouts list. None draws the whole square."));

            cutChoiceButton = new Button(OpenCutChoiceMenu) { name = "sheet-assembly-part-cut" };
            cutChoiceButton.AddToClassList("toolkit-button");
            cutChoiceRow = ToolkitChrome.MakePropertyRow("Cut", cutChoiceButton, "Which named cut of the cutout this part is. Union outline uses the whole cutout outline.");
            detailArea.Add(cutChoiceRow);
            cutProblemHint = ToolkitChrome.MakeHint(string.Empty);
            cutProblemHint.name = "sheet-assembly-part-cut-problem";
            detailArea.Add(cutProblemHint);

            colourField = new PopupField<string>(new List<string>(DefaultColourChannelNames), 0);
            colourField.RegisterValueChangedCallback((ChangeEvent<string> changeEvent) => ChangeColourChannel(colourField.index));
            detailArea.Add(ToolkitChrome.MakePropertyRow("Colour", colourField, "Which of the character's colours tints this part"));

            VisualElement lightRow = new VisualElement();
            lightRow.AddToClassList("sheet-assembly-light-row");
            shadedToggle = new Toggle { text = "Shaded" };
            shadedToggle.tooltip = "Off draws the part flat: no shading, and no shadow falls on it (eyes)";
            shadedToggle.RegisterValueChangedCallback((ChangeEvent<bool> changeEvent) => ChangeShaded(changeEvent.newValue));
            lightRow.Add(shadedToggle);
            castsShadowToggle = new Toggle { text = "Shadow" };
            castsShadowToggle.tooltip = "Off stops this part throwing a shadow on the parts behind it and on the ground";
            castsShadowToggle.RegisterValueChangedCallback((ChangeEvent<bool> changeEvent) => ChangeCastsShadow(changeEvent.newValue));
            lightRow.Add(castsShadowToggle);
            detailArea.Add(ToolkitChrome.MakePropertyRow("Light", lightRow, "How light treats this part in the game"));

            canBeEmptyToggle = new Toggle();
            canBeEmptyToggle.RegisterValueChangedCallback((ChangeEvent<bool> changeEvent) => ChangeCanBeEmpty(changeEvent.newValue));
            detailArea.Add(ToolkitChrome.MakePropertyRow("Can be empty", canBeEmptyToggle, "A character may have none of this part"));

            lookSourceControl = ToolkitChrome.MakeSegmentedControl("sheet-assembly-look-source", LookSourceLabels, 0, ChangeLookSource);
            detailArea.Add(ToolkitChrome.MakePropertyRow("Look set by", lookSourceControl, "Random picks a look per character; Game lets the game choose"));

            SheetAssemblyViewModeApi.Changed += RefreshAll;
            RefreshAll();
        }

        public void SetAssembly(SheetAssemblyAsset newAssembly)
        {
            assembly = newAssembly;
            if (assembly == null || selectedPartIndex >= assembly.parts.Count)
            {
                selectedPartIndex = -1;
            }

            RefreshAll();
        }

        public void SetFacing(int newFacingIndex)
        {
            int facingCount = assembly != null ? assembly.FacingCount : SheetAssemblyAsset.DefaultFacingCount;
            facingIndex = Mathf.Clamp(newFacingIndex, 0, facingCount - 1);
            RefreshAll();
        }

        public void SetSelectedPart(int partIndex)
        {
            selectedPartIndex = partIndex;
            RefreshAll();
        }

        public void Refresh()
        {
            if (assembly != null && selectedPartIndex >= assembly.parts.Count)
            {
                selectedPartIndex = -1;
            }

            RefreshAll();
        }

        public void Dispose()
        {
            SheetAssemblyViewModeApi.Changed -= RefreshAll;
            thumbnailCache.Dispose();
        }

        private void RefreshAll()
        {
            bool hasAssembly = assembly != null;
            emptyHint.style.display = hasAssembly ? DisplayStyle.None : DisplayStyle.Flex;
            partScroll.style.display = hasAssembly ? DisplayStyle.Flex : DisplayStyle.None;
            viewStateContainer.style.display = hasAssembly ? DisplayStyle.Flex : DisplayStyle.None;
            buildButton.style.display = hasAssembly ? DisplayStyle.Flex : DisplayStyle.None;
            bool fuseAvailable = hasAssembly && SheetAssemblyFuseApi.FuseRequested != null;
            fuseButton.style.display = fuseAvailable ? DisplayStyle.Flex : DisplayStyle.None;
            if (fuseAvailable)
            {
                fuseButton.SetEnabled(assembly.ViewForFacing(facingIndex) != null);
            }

            if (!hasAssembly)
            {
                detailArea.style.display = DisplayStyle.None;
                return;
            }

            RefreshBuildButton();
            RebuildPartList();
            RebuildViewState();
            RefreshDetail();
        }

        private FloatField MakePoseField(string label, string tooltipText, Action<float> onChanged)
        {
            FloatField field = new FloatField(label);
            field.tooltip = tooltipText;
            field.AddToClassList("sheet-assembly-turn-field");
            field.isDelayed = true;
            field.RegisterValueChangedCallback((ChangeEvent<float> changeEvent) => onChanged(changeEvent.newValue));
            return field;
        }

        private void FuseCurrentView()
        {
            if (assembly != null)
            {
                SheetAssemblyFuseApi.FuseRequested?.Invoke(assembly, facingIndex);
            }
        }

        private void OpenCutChoiceMenu()
        {
            SheetAssemblyPart part = SelectedPart();
            if (part == null || part.cutout == null)
            {
                return;
            }

            GenericMenu menu = new GenericMenu();
            SheetAssemblyCutPartEditing.AddCutChoiceItems(menu, part.cutout, part.cutAddress, (string address) =>
                Edit("Change Part Cut", () => SheetAssemblyCutPartEditing.SetPartShapeInPlace(assembly, assembly.parts.IndexOf(part), part.cutout, address)));
            menu.DropDown(cutChoiceButton.worldBound);
        }

        private SheetAssemblyView CurrentView()
        {
            return assembly != null ? assembly.ViewForFacing(facingIndex) : null;
        }

        private SheetAssemblyPose PoseFor(int partIndex)
        {
            SheetAssemblyView view = CurrentView();
            if (view == null || view.poses.Count != assembly.parts.Count || partIndex < 0 || partIndex >= view.poses.Count)
            {
                return null;
            }

            return view.poses[partIndex];
        }

        private SheetAssemblyPart SelectedPart()
        {
            if (assembly == null || selectedPartIndex < 0 || selectedPartIndex >= assembly.parts.Count)
            {
                return null;
            }

            return assembly.parts[selectedPartIndex];
        }

        private void Edit(string undoLabel, Action mutation)
        {
            Undo.RecordObject(assembly, undoLabel);
            mutation();
            EditorUtility.SetDirty(assembly);
            AssemblyEdited?.Invoke();
            RefreshAll();
        }

        private void ReportStatus(string text, ToolkitStatusTone tone)
        {
            StatusReported?.Invoke(text, tone);
        }

        private void RefreshBuildButton()
        {
            string problem = assembly.FindFirstProblem();
            bool hasHost = SheetAssemblyHostApi.Current != null;
            buildButton.SetEnabled(hasHost && problem == null);
            if (!hasHost)
            {
                buildButton.tooltip = "No builder is registered by the project";
            }
            else
            {
                buildButton.tooltip = problem ?? "Build the assembly";
            }
        }

        private void BuildAssembly()
        {
            if (assembly == null || SheetAssemblyHostApi.Current == null)
            {
                return;
            }

            string line = SheetAssemblyHostApi.Current.Build(assembly, out bool succeeded);
            ReportStatus(line, succeeded ? ToolkitStatusTone.Ok : ToolkitStatusTone.Error);
        }

        private void OpenAddPartMenu()
        {
            if (assembly == null)
            {
                return;
            }

            GenericMenu menu = new GenericMenu();
            string[] guids = AssetDatabase.FindAssets("t:FlipbookAsset");
            List<FlipbookAsset> candidates = new List<FlipbookAsset>();
            for (int guidIndex = 0; guidIndex < guids.Length; guidIndex++)
            {
                FlipbookAsset flipbook = AssetDatabase.LoadAssetAtPath<FlipbookAsset>(AssetDatabase.GUIDToAssetPath(guids[guidIndex]));
                if (flipbook != null && flipbook.texture != null)
                {
                    candidates.Add(flipbook);
                }
            }

            candidates.Sort((FlipbookAsset left, FlipbookAsset right) => string.Compare(left.name, right.name, StringComparison.OrdinalIgnoreCase));
            for (int candidateIndex = 0; candidateIndex < candidates.Count; candidateIndex++)
            {
                FlipbookAsset chosenFlipbook = candidates[candidateIndex];
                menu.AddItem(new GUIContent(chosenFlipbook.name), false, () => AddPartFromFlipbook(chosenFlipbook));
            }

            if (candidates.Count == 0)
            {
                menu.AddDisabledItem(new GUIContent("No sheets in the project"));
            }

            menu.AddSeparator(string.Empty);
            SheetAssemblyCutPartEditing.AddCutItems(menu, "Cut", AddPartFromCut);
            menu.DropDown(buildButton.parent.worldBound);
        }

        private void ChangeCutout(CutoutAsset newCutout)
        {
            SheetAssemblyPart part = SelectedPart();
            if (part == null || part.cutout == newCutout)
            {
                return;
            }

            Edit("Change Part Shape", () =>
            {
                bool keepsAddress = newCutout != null && CutoutCutLookupApi.ListAddresses(newCutout).Contains(part.cutAddress);
                SheetAssemblyCutPartEditing.SetPartShapeInPlace(
                    assembly, assembly.parts.IndexOf(part), newCutout, keepsAddress ? part.cutAddress : string.Empty);
            });
            if (newCutout != null && !part.TryBuildTrimmedShape(new List<Vector2>(), new List<int>()))
            {
                ReportStatus("That cutout cannot trim a sheet part (it is a piece of an atlas, or turned). The whole square is drawn.", ToolkitStatusTone.Warning);
            }
        }

        private void AddPartFromFlipbook(FlipbookAsset flipbook)
        {
            string partName = MakeUniquePartName(TrimSheetSuffix(flipbook.texture.name));
            Edit("Add Sheet Assembly Part", () => assembly.AddPart(flipbook, partName));
            selectedPartIndex = assembly.parts.Count - 1;
            RefreshAll();
            PartSelected?.Invoke(selectedPartIndex);
        }

        private void AddPartFromCut(CutoutAsset cutout, string address)
        {
            FlipbookAsset flipbook = SheetAssemblyCutPartEditing.ResolveFlipbookForCutout(cutout);
            if (flipbook == null)
            {
                ReportStatus(cutout.name + " has no flipbook over its array. Make one on the Textures tab first.", ToolkitStatusTone.Warning);
                return;
            }

            CutoutCutLookupApi.TrySplitAddress(address, out string sliceName, out string cutName);
            string partName = MakeUniquePartName(string.IsNullOrEmpty(cutName) ? cutout.name : cutName);
            Edit("Add Sheet Assembly Part", () =>
            {
                assembly.AddPart(flipbook, partName, cutout);
                assembly.parts[assembly.parts.Count - 1].cutAddress = address;
            });
            selectedPartIndex = assembly.parts.Count - 1;
            RefreshAll();
            PartSelected?.Invoke(selectedPartIndex);
        }

        private static string TrimSheetSuffix(string textureName)
        {
            string[] suffixes = { TrimmedSuffixSdfArray, TrimmedSuffixArray, TrimmedSuffixFlipbook };
            for (int suffixIndex = 0; suffixIndex < suffixes.Length; suffixIndex++)
            {
                if (textureName.Length > suffixes[suffixIndex].Length && textureName.EndsWith(suffixes[suffixIndex], StringComparison.Ordinal))
                {
                    return textureName.Substring(0, textureName.Length - suffixes[suffixIndex].Length);
                }
            }

            return textureName;
        }

        private string MakeUniquePartName(string baseName)
        {
            string candidateName = baseName;
            int suffixNumber = 2;
            while (IsPartNameTaken(candidateName))
            {
                candidateName = baseName + " " + suffixNumber;
                suffixNumber++;
            }

            return candidateName;
        }

        private bool IsPartNameTaken(string candidateName)
        {
            for (int partIndex = 0; partIndex < assembly.parts.Count; partIndex++)
            {
                if (assembly.parts[partIndex].name == candidateName)
                {
                    return true;
                }
            }

            return false;
        }

        // Front to back by the current view's depth; part order when the facing has no view.
        private List<int> PartIndicesFrontToBack()
        {
            List<int> order = new List<int>();
            for (int partIndex = 0; partIndex < assembly.parts.Count; partIndex++)
            {
                order.Add(partIndex);
            }

            SheetAssemblyView view = CurrentView();
            if (view != null && view.poses.Count == assembly.parts.Count)
            {
                order.Sort((int left, int right) =>
                {
                    int depthComparison = view.poses[left].depth.CompareTo(view.poses[right].depth);
                    // On one plane the later part draws on top, as the graphics card does it.
                    return depthComparison != 0 ? depthComparison : right.CompareTo(left);
                });
            }

            return order;
        }

        private void RebuildPartList()
        {
            partListContainer.Clear();
            List<int> order = PartIndicesFrontToBack();
            for (int orderPosition = 0; orderPosition < order.Count; orderPosition++)
            {
                partListContainer.Add(MakePartRow(order[orderPosition], orderPosition, order));
            }
        }

        private VisualElement MakePartRow(int partIndex, int orderPosition, List<int> order)
        {
            SheetAssemblyPart part = assembly.parts[partIndex];
            VisualElement slot = ToolkitChrome.MakeListRowSlot("sheet-assembly-part-row-" + partIndex, out VisualElement row);
            row.AddToClassList("sheet-assembly-part-row");
            bool isSelected = partIndex == selectedPartIndex;
            row.EnableInClassList("sheet-assembly-part-row--selected", isSelected);

            Image thumbnail = new Image();
            thumbnail.AddToClassList("sheet-assembly-part-thumbnail");
            thumbnail.image = ThumbnailForPart(part, PoseFor(partIndex));
            row.Add(thumbnail);

            Label nameLabel = new Label(string.IsNullOrEmpty(part.name) ? "(unnamed)" : part.name);
            nameLabel.AddToClassList("sheet-assembly-part-name");
            nameLabel.tooltip = "Double-click to rename";
            nameLabel.RegisterCallback<ClickEvent>((ClickEvent clickEvent) =>
            {
                if (clickEvent.clickCount == 2)
                {
                    BeginRename(row, nameLabel, partIndex);
                }
            });
            row.Add(nameLabel);

            row.RegisterCallback<ClickEvent>((ClickEvent clickEvent) =>
            {
                if (clickEvent.clickCount >= 2 || partIndex == selectedPartIndex)
                {
                    return;
                }

                selectedPartIndex = partIndex;
                RefreshAll();
                PartSelected?.Invoke(partIndex);
            });

            if (isSelected)
            {
                bool owns = assembly.FacingOwnsItsView(facingIndex) && PoseFor(partIndex) != null;
                VisualElement run = ToolkitChrome.MakeIconSquareRun("sheet-assembly-part-actions");
                Button forwardButton = ToolkitChrome.MakeIconSquare(() => MoveInDepth(order, orderPosition, -1), "d_scrollup_uielements", "Bring forward");
                ToolkitIcons.SetButtonIcon(forwardButton, "d_scrollup_uielements", "▲");
                forwardButton.SetEnabled(owns && orderPosition > 0);
                Button backButton = ToolkitChrome.MakeIconSquare(() => MoveInDepth(order, orderPosition, 1), "d_scrolldown_uielements", "Send back");
                ToolkitIcons.SetButtonIcon(backButton, "d_scrolldown_uielements", "▼");
                backButton.SetEnabled(owns && orderPosition < order.Count - 1);
                run.Add(forwardButton);
                run.Add(backButton);
                run.Add(ToolkitChrome.MakeDestructiveIconSquare(() => RemovePart(partIndex), ToolkitIcons.Trash, "Remove this part"));
                row.Add(run);
            }

            return slot;
        }

        private Texture2D ThumbnailForPart(SheetAssemblyPart part, SheetAssemblyPose pose)
        {
            if (part.flipbook == null || part.flipbook.texture == null)
            {
                return null;
            }

            int drawingIndex = pose != null ? pose.drawing : 0;
            return thumbnailCache.GetLayerThumbnail(part.flipbook.texture, part.PreviewLayerFor(drawingIndex), part.flipbook.readMode);
        }

        private void BeginRename(VisualElement row, Label nameLabel, int partIndex)
        {
            TextField renameField = new TextField();
            renameField.AddToClassList("sheet-assembly-part-name");
            renameField.value = assembly.parts[partIndex].name;
            bool finished = false;

            void Finish(bool commit)
            {
                if (finished)
                {
                    return;
                }

                finished = true;
                string newName = renameField.value;
                if (commit && !string.IsNullOrWhiteSpace(newName) && newName != assembly.parts[partIndex].name)
                {
                    Edit("Rename Sheet Assembly Part", () => assembly.parts[partIndex].name = newName);
                }
                else
                {
                    RefreshAll();
                }
            }

            renameField.RegisterCallback<KeyDownEvent>((KeyDownEvent keyEvent) =>
            {
                if (keyEvent.keyCode == KeyCode.Return || keyEvent.keyCode == KeyCode.KeypadEnter)
                {
                    Finish(true);
                    keyEvent.StopPropagation();
                }
                else if (keyEvent.keyCode == KeyCode.Escape)
                {
                    Finish(false);
                    keyEvent.StopPropagation();
                }
            });
            renameField.RegisterCallback<FocusOutEvent>((FocusOutEvent focusEvent) => Finish(true));

            int labelPosition = row.IndexOf(nameLabel);
            row.Remove(nameLabel);
            row.Insert(labelPosition, renameField);
            renameField.schedule.Execute(() =>
            {
                renameField.Focus();
                renameField.SelectAll();
            });
        }

        private void MoveInDepth(List<int> order, int orderPosition, int direction)
        {
            int neighbourPosition = orderPosition + direction;
            SheetAssemblyView view = CurrentView();
            if (view == null || neighbourPosition < 0 || neighbourPosition >= order.Count)
            {
                return;
            }

            SheetAssemblyPose movingPose = view.poses[order[orderPosition]];
            SheetAssemblyPose neighbourPose = view.poses[order[neighbourPosition]];
            Edit(direction < 0 ? "Bring Part Forward" : "Send Part Back", () =>
            {
                float movingDepth = movingPose.depth;
                movingPose.depth = neighbourPose.depth;
                neighbourPose.depth = movingDepth;
                if (Mathf.Approximately(movingPose.depth, neighbourPose.depth))
                {
                    movingPose.depth += direction * SheetAssemblyAsset.DepthStep;
                }
            });
        }

        private void RemovePart(int partIndex)
        {
            string partName = assembly.parts[partIndex].name;
            if (!EditorUtility.DisplayDialog("Remove part", "Remove '" + partName + "' from every view?", "Remove", "Cancel"))
            {
                return;
            }

            Edit("Remove Sheet Assembly Part", () => assembly.RemovePartAt(partIndex));
            selectedPartIndex = -1;
            RefreshAll();
            PartSelected?.Invoke(-1);
        }

        private void RebuildViewState()
        {
            viewStateContainer.Clear();
            facingCountHost.Clear();
            facingCountHost.Add(MakeFacingCountRow());
            string facingName = assembly.FacingName(facingIndex);
            SheetAssemblyView view = CurrentView();
            if (view == null)
            {
                viewStateContainer.Add(MakeUnposedState(facingName));
                return;
            }

            if (assembly.facings[facingIndex].mirrored)
            {
                VisualElement mirrorRow = new VisualElement();
                mirrorRow.AddToClassList("sheet-assembly-mirror-row");
                Label mirrorHint = ToolkitChrome.MakeHint("Mirror of " + NameOfViewOwner(assembly.facings[facingIndex].viewIndex) + ". Pose that view, or");
                mirrorHint.AddToClassList("sheet-assembly-mirror-hint");
                mirrorRow.Add(mirrorHint);
                mirrorRow.Add(ToolkitChrome.MakeSecondaryAction(MakeCurrentFacingItsOwn, "TreeEditor.Duplicate", "Copy the poses, mirrored, into a view of its own", "Make its own"));
                viewStateContainer.Add(mirrorRow);
            }
        }

        // How many directions this assembly is posed for. One is a fixed stack; a head that turns needs more.
        private VisualElement MakeFacingCountRow()
        {
            List<string> countLabels = new List<string>();
            for (int countIndex = 0; countIndex < SheetAssemblyAsset.SupportedFacingCounts.Length; countIndex++)
            {
                countLabels.Add(SheetAssemblyAsset.SupportedFacingCounts[countIndex].ToString());
            }

            VisualElement countControl = ToolkitChrome.MakeSegmentedControl(
                "sheet-assembly-facing-count", countLabels,
                Array.IndexOf(SheetAssemblyAsset.SupportedFacingCounts, assembly.FacingCount),
                chosenIndex => ChooseFacingCount(SheetAssemblyAsset.SupportedFacingCounts[chosenIndex]));
            return ToolkitChrome.MakePropertyRow(
                "Views", countControl, "How many directions this is posed for: 1 is a fixed stack, 2 is front and back, up to 8 all round.");
        }

        private void ChooseFacingCount(int newFacingCount)
        {
            if (newFacingCount == assembly.FacingCount)
            {
                return;
            }

            int lostCount = assembly.CountPosedFacingsLostBy(newFacingCount);
            if (lostCount > 0 && !EditorUtility.DisplayDialog(
                "Change views",
                "Going to " + newFacingCount + " drops " + lostCount + " posed view" + (lostCount == 1 ? "" : "s") + " that have no place in it. Undo brings them back.",
                "Change", "Cancel"))
            {
                RefreshAll();
                return;
            }

            facingIndex = 0;
            ChangeFacings("Change Assembly Views", () => assembly.SetFacingCount(newFacingCount));
        }

        private string NameOfViewOwner(int viewIndex)
        {
            for (int candidateFacing = 0; candidateFacing < assembly.FacingCount; candidateFacing++)
            {
                if (assembly.facings[candidateFacing].viewIndex == viewIndex && !assembly.facings[candidateFacing].mirrored)
                {
                    return assembly.FacingName(candidateFacing);
                }
            }

            return "another facing";
        }

        private VisualElement MakeUnposedState(string facingName)
        {
            VisualElement emptyState = ToolkitChrome.MakeEmptyState("sheet-assembly-unposed", facingName + " is not posed",
                "Give it a view to place the parts.", null, null);
            emptyState.AddToClassList("sheet-assembly-unposed");

            int sourceFacing = FindNearestFacingOwningAView();
            if (sourceFacing >= 0)
            {
                string sourceName = assembly.FacingName(sourceFacing);
                emptyState.Add(ToolkitChrome.MakeSecondaryAction(() => CopyViewFrom(sourceFacing), "TreeEditor.Duplicate",
                    "Start from a copy of the " + sourceName + " poses", "Copy from " + sourceName));
            }

            int oppositeFacing = assembly.OppositeSideFacing(facingIndex);
            if (oppositeFacing != facingIndex && assembly.ViewForFacing(oppositeFacing) != null)
            {
                string oppositeName = assembly.FacingName(oppositeFacing);
                emptyState.Add(ToolkitChrome.MakeSecondaryAction(() => MirrorFacingOf(oppositeFacing), ToolkitIcons.Link,
                    "Show the " + oppositeName + " view mirrored", "Mirror of " + oppositeName));
            }

            emptyState.Add(ToolkitChrome.MakeSecondaryAction(StartEmptyView, ToolkitIcons.Plus, "Add a view with every part at its default pose", "Start empty"));
            return emptyState;
        }

        private int FindNearestFacingOwningAView()
        {
            if (assembly.FacingOwnsItsView(0) && facingIndex != 0)
            {
                return 0;
            }

            int nearestFacing = -1;
            int nearestDistance = int.MaxValue;
            for (int candidateFacing = 0; candidateFacing < assembly.FacingCount; candidateFacing++)
            {
                if (candidateFacing == facingIndex || !assembly.FacingOwnsItsView(candidateFacing))
                {
                    continue;
                }

                int rawDistance = Mathf.Abs(candidateFacing - facingIndex);
                int ringDistance = Mathf.Min(rawDistance, assembly.FacingCount - rawDistance);
                if (ringDistance < nearestDistance)
                {
                    nearestDistance = ringDistance;
                    nearestFacing = candidateFacing;
                }
            }

            return nearestFacing;
        }

        private void CopyViewFrom(int sourceFacing)
        {
            SheetAssemblyView sourceView = assembly.ViewForFacing(sourceFacing);
            if (sourceView != null && sourceView.poses.Count != assembly.parts.Count)
            {
                ReportStatus(assembly.FacingName(sourceFacing) + " has out-of-date poses; pose it again first.", ToolkitStatusTone.Warning);
                return;
            }

            ChangeFacings("Copy Sheet Assembly View", () => assembly.CreateViewForFacing(facingIndex, sourceView, false));
        }

        private void MirrorFacingOf(int oppositeFacing)
        {
            ChangeFacings("Mirror Sheet Assembly Facing", () => assembly.SetFacingToMirrorOf(facingIndex, oppositeFacing));
        }

        private void StartEmptyView()
        {
            ChangeFacings("Start Empty Sheet Assembly View", () => assembly.CreateViewForFacing(facingIndex, null, false));
        }

        private void MakeCurrentFacingItsOwn()
        {
            SheetAssemblyView currentView = CurrentView();
            if (currentView == null || currentView.poses.Count != assembly.parts.Count)
            {
                return;
            }

            ChangeFacings("Make Sheet Assembly View Its Own", () => assembly.CreateViewForFacing(facingIndex, currentView, true));
        }

        private void ChangeFacings(string undoLabel, Action mutation)
        {
            Edit(undoLabel, mutation);
            FacingsChanged?.Invoke();
        }

        private void RefreshDetail()
        {
            SheetAssemblyPart part = SelectedPart();
            SheetAssemblyView view = CurrentView();
            bool showDetail = part != null && view != null && part.flipbook != null && part.flipbook.texture != null;
            detailArea.style.display = showDetail ? DisplayStyle.Flex : DisplayStyle.None;
            if (!showDetail)
            {
                return;
            }

            SheetAssemblyPose pose = PoseFor(selectedPartIndex);
            bool owns = assembly.FacingOwnsItsView(facingIndex) && pose != null;
            drawingRow.style.display = owns ? DisplayStyle.Flex : DisplayStyle.None;
            flipTurnRow.style.display = owns ? DisplayStyle.Flex : DisplayStyle.None;
            threeDimensionalPoseRow.style.display = owns && SheetAssemblyViewModeApi.IsThreeDimensional ? DisplayStyle.Flex : DisplayStyle.None;
            if (owns)
            {
                RebuildDrawingStrip(part, pose);
                flipButton.EnableInClassList("sheet-assembly-flip--on", pose.flipped);
                turnField.SetValueWithoutNotify(Mathf.Round(pose.rotationDegrees * 10f) / 10f);
                liftField.SetValueWithoutNotify(Mathf.Round(-pose.depth * LiftUnitsPerPosedUnit * 100f) / 100f);
                forwardField.SetValueWithoutNotify(Mathf.Round(pose.forward * 1000f) / 1000f);
                pitchField.SetValueWithoutNotify(Mathf.Round(pose.pitchDegrees * 10f) / 10f);
                yawField.SetValueWithoutNotify(Mathf.Round(pose.yawDegrees * 10f) / 10f);
            }

            int lookCount = Mathf.Max(1, part.flipbook.texture.depth / part.flipbook.LayersPerLook);
            part.previewLook = Mathf.Clamp(part.previewLook, 0, lookCount - 1);
            RebuildStateStrip(part, pose);
            lookLabel.text = (part.previewLook + 1) + " of " + lookCount;
            cutoutField.SetValueWithoutNotify(part.cutout);
            bool cutsAvailable = part.cutout != null && part.cutout.IsCutsMode;
            cutChoiceRow.style.display = cutsAvailable ? DisplayStyle.Flex : DisplayStyle.None;
            cutChoiceButton.text = string.IsNullOrEmpty(part.cutAddress) ? "Union outline" : part.cutAddress;
            string cutFailureReason = string.Empty;
            bool cutProblem = cutsAvailable && part.UsesCut && !CutoutCutLookupApi.TryResolve(part.cutout, part.cutAddress, out CutoutCutResolution unusedResolution, out cutFailureReason);
            cutProblemHint.text = cutProblem ? cutFailureReason : string.Empty;
            cutProblemHint.style.display = cutProblem ? DisplayStyle.Flex : DisplayStyle.None;

            IReadOnlyList<string> channelNames = SheetAssemblyHostApi.Current != null ? SheetAssemblyHostApi.Current.ColourChannelNames : DefaultColourChannelNames;
            List<string> channelChoices = new List<string>(channelNames);
            colourField.choices = channelChoices;
            int channelIndex = Mathf.Clamp(part.colourChannel, 0, channelChoices.Count - 1);
            colourField.SetValueWithoutNotify(channelChoices[channelIndex]);

            canBeEmptyToggle.SetValueWithoutNotify(part.canBeEmpty);
            shadedToggle.SetValueWithoutNotify(!part.unshaded);
            castsShadowToggle.SetValueWithoutNotify(!part.castsNoShadow);
            ToolkitChrome.SetSegmentedSelection(lookSourceControl, (int)part.lookSource);
        }

        private void RebuildDrawingStrip(SheetAssemblyPart part, SheetAssemblyPose pose)
        {
            drawingStrip.Clear();
            int drawingCount = Mathf.Max(1, part.flipbook.drawingsPerLook);
            for (int drawingIndex = 0; drawingIndex < drawingCount; drawingIndex++)
            {
                int capturedDrawingIndex = drawingIndex;
                VisualElement drawingCell = new VisualElement();
                drawingCell.AddToClassList("sheet-assembly-drawing");
                drawingCell.EnableInClassList("sheet-assembly-drawing--selected", drawingIndex == pose.drawing);
                string drawingName = part.flipbook.DrawingNameAt(drawingIndex);
                drawingCell.tooltip = string.IsNullOrEmpty(drawingName) ? "Drawing " + (drawingIndex + 1) : drawingName;

                Image drawingImage = new Image();
                drawingImage.style.width = DrawingThumbnailSize;
                drawingImage.style.height = DrawingThumbnailSize;
                drawingImage.image = thumbnailCache.GetLayerThumbnail(part.flipbook.texture, part.PreviewLayerFor(drawingIndex), part.flipbook.readMode);
                drawingCell.Add(drawingImage);

                Label caption = new Label(string.IsNullOrEmpty(drawingName) ? (drawingIndex + 1).ToString() : drawingName);
                caption.AddToClassList("sheet-assembly-drawing-caption");
                drawingCell.Add(caption);

                drawingCell.RegisterCallback<ClickEvent>((ClickEvent clickEvent) => ChooseDrawing(capturedDrawingIndex));
                drawingStrip.Add(drawingCell);
            }
        }

        private void RebuildStateStrip(SheetAssemblyPart part, SheetAssemblyPose pose)
        {
            int stateCount = Mathf.Max(1, part.flipbook.statesPerLook);
            stateRow.style.display = stateCount > 1 ? DisplayStyle.Flex : DisplayStyle.None;
            stateStrip.Clear();
            if (stateCount <= 1)
            {
                return;
            }

            int shownState = Mathf.Clamp(part.previewState, 0, stateCount - 1);
            stateHeading.text = "State " + (shownState + 1) + " of " + stateCount + " (preview)";
            int drawingCount = Mathf.Max(1, part.flipbook.drawingsPerLook);
            int shownDrawing = pose != null ? Mathf.Clamp(pose.drawing, 0, drawingCount - 1) : 0;
            for (int stateIndex = 0; stateIndex < stateCount; stateIndex++)
            {
                int capturedStateIndex = stateIndex;
                VisualElement stateCell = new VisualElement();
                stateCell.AddToClassList("sheet-assembly-drawing");
                stateCell.EnableInClassList("sheet-assembly-drawing--selected", stateIndex == shownState);
                stateCell.tooltip = "State " + (stateIndex + 1);

                Image stateImage = new Image();
                stateImage.style.width = StateThumbnailSize;
                stateImage.style.height = StateThumbnailSize;
                stateImage.image = thumbnailCache.GetLayerThumbnail(
                    part.flipbook.texture, part.previewLook * part.flipbook.LayersPerLook + stateIndex * drawingCount + shownDrawing, part.flipbook.readMode);
                stateCell.Add(stateImage);
                stateCell.RegisterCallback<ClickEvent>((ClickEvent clickEvent) => ChooseState(capturedStateIndex));
                stateStrip.Add(stateCell);
                if (stateIndex == shownState)
                {
                    // The cell has no layout until the next pass.
                    stateStrip.schedule.Execute(() => stateStrip.ScrollTo(stateCell));
                }
            }
        }

        private void ChooseState(int stateIndex)
        {
            SheetAssemblyPart part = SelectedPart();
            if (part == null || part.previewState == stateIndex)
            {
                return;
            }

            Edit("Change Preview State", () => part.previewState = stateIndex);
        }

        private void ChooseDrawing(int drawingIndex)
        {
            SheetAssemblyPose pose = PoseFor(selectedPartIndex);
            if (pose == null || pose.drawing == drawingIndex)
            {
                return;
            }

            Edit("Change Part Drawing", () => pose.drawing = drawingIndex);
        }

        private void ToggleFlip()
        {
            SheetAssemblyPose pose = PoseFor(selectedPartIndex);
            if (pose == null)
            {
                return;
            }

            Edit("Flip Part", () => pose.flipped = !pose.flipped);
        }

        private void ChangeTurn(float degrees)
        {
            SheetAssemblyPose pose = PoseFor(selectedPartIndex);
            if (pose == null)
            {
                return;
            }

            Edit("Turn Part", () => pose.rotationDegrees = degrees);
        }

        private void ChangeForward(float forward)
        {
            SheetAssemblyPose pose = PoseFor(selectedPartIndex);
            if (pose == null)
            {
                return;
            }

            Edit("Move Part Forward", () => pose.forward = forward);
        }

        private void ChangePitch(float degrees)
        {
            SheetAssemblyPose pose = PoseFor(selectedPartIndex);
            if (pose == null)
            {
                return;
            }

            Edit("Pitch Part", () => pose.pitchDegrees = degrees);
        }

        private void ChangeYaw(float degrees)
        {
            SheetAssemblyPose pose = PoseFor(selectedPartIndex);
            if (pose == null)
            {
                return;
            }

            Edit("Yaw Part", () => pose.yawDegrees = degrees);
        }

        private void ChangeLift(float lift)
        {
            SheetAssemblyPose pose = PoseFor(selectedPartIndex);
            if (pose == null)
            {
                return;
            }

            Edit("Change Part Lift", () => pose.depth = -lift / LiftUnitsPerPosedUnit);
        }

        private void ChangeShaded(bool shaded)
        {
            SheetAssemblyPart part = SelectedPart();
            if (part == null || part.unshaded == !shaded)
            {
                return;
            }

            Edit("Change Part Shading", () => part.unshaded = !shaded);
        }

        private void ChangeCastsShadow(bool castsShadow)
        {
            SheetAssemblyPart part = SelectedPart();
            if (part == null || part.castsNoShadow == !castsShadow)
            {
                return;
            }

            Edit("Change Part Shadow", () => part.castsNoShadow = !castsShadow);
        }

        private void StepLook(int direction)
        {
            SheetAssemblyPart part = SelectedPart();
            if (part == null || part.flipbook == null || part.flipbook.texture == null)
            {
                return;
            }

            int lookCount = Mathf.Max(1, part.flipbook.texture.depth / part.flipbook.LayersPerLook);
            int steppedLook = ((part.previewLook + direction) % lookCount + lookCount) % lookCount;
            Edit("Change Preview Look", () => part.previewLook = steppedLook);
        }

        private void ChangeColourChannel(int channelIndex)
        {
            SheetAssemblyPart part = SelectedPart();
            if (part == null || channelIndex < 0 || part.colourChannel == channelIndex)
            {
                return;
            }

            Edit("Change Part Colour", () => part.colourChannel = channelIndex);
        }

        private void ChangeCanBeEmpty(bool canBeEmpty)
        {
            SheetAssemblyPart part = SelectedPart();
            if (part == null || part.canBeEmpty == canBeEmpty)
            {
                return;
            }

            Edit("Change Part Can Be Empty", () => part.canBeEmpty = canBeEmpty);
        }

        private void ChangeLookSource(int selectedIndex)
        {
            SheetAssemblyPart part = SelectedPart();
            SheetAssemblyLookSource chosenSource = selectedIndex == 0 ? SheetAssemblyLookSource.RandomPerCharacter : SheetAssemblyLookSource.SetByGame;
            if (part == null || part.lookSource == chosenSource)
            {
                return;
            }

            Edit("Change Part Look Source", () => part.lookSource = chosenSource);
        }
    }
}
