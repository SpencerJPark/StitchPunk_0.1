// Copyright (c) 2026 Spencer Park. All rights reserved.

using DotsAnimationToolkit.Authoring;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace DotsAnimationToolkit.Editor
{
    /// <summary>
    /// Inspector for <see cref="ShapeSetAsset"/>: the triangle budget, the shape list, the one Bake
    /// action with its status, and a live preview.
    /// </summary>
    [CustomEditor(typeof(ShapeSetAsset))]
    public sealed class ShapeSetAssetEditor : UnityEditor.Editor
    {
        private const float SmallGap = 4f;

        private VisualElement budgetBody;
        private VisualElement shapesBody;
        private Label shapesCountLabel;
        private VisualElement bakeBody;
        private Label statusLabel;
        private VisualElement mergeBody;
        private Button mergeButton;
        private ShapeSetAsset setToMergeIn;
        private string mergeResult = string.Empty;
        private ShapeSetPreviewElement preview;
        private string lastMessage = string.Empty;
        private ToolkitStatusTone lastMessageTone = ToolkitStatusTone.Neutral;
        private bool isSubscribedToUndo;

        /// <inheritdoc />
        public override VisualElement CreateInspectorGUI()
        {
            VisualElement root = new VisualElement();
            ToolkitChrome.AddInspectorStyleSheets(root);

            VisualElement budgetCard = ToolkitChrome.MakeCard("shape-set-budget-card", "Triangle budget", out budgetBody, out VisualElement budgetActions);
            VisualElement shapesCard = ToolkitChrome.MakeCard("shape-set-shapes-card", "Shapes", out shapesBody, out VisualElement shapesActions);
            shapesCountLabel = new Label();
            shapesCountLabel.AddToClassList("toolkit-hint");
            shapesActions.Add(shapesCountLabel);
            VisualElement bakeCard = ToolkitChrome.MakeCard("shape-set-bake-card", "Bake", out bakeBody, out VisualElement bakeActions);
            bakeActions.Add(ToolkitChrome.MakePrimaryAction(
                BakeNow,
                "d_Refresh",
                "Write the template mesh, the shape table and the material beside this asset (updated in place, GUIDs kept).",
                "Bake"));
            VisualElement mergeCard = ToolkitChrome.MakeCard("shape-set-merge-card", "Merge", out mergeBody, out VisualElement mergeActions);
            mergeButton = ToolkitChrome.MakeSecondaryAction(
                MergeNow,
                "d_Toolbar Plus",
                "Copy the other set's shapes into this one, bake, and point prefabs and clips here.",
                "Merge in");
            mergeActions.Add(mergeButton);
            VisualElement previewCard = ToolkitChrome.MakeCard("shape-set-preview-card", "Preview", out VisualElement previewBody, out VisualElement previewActions);

            preview = new ShapeSetPreviewElement();
            preview.SetShapeSet(target as ShapeSetAsset);
            previewBody.Add(preview);

            root.Add(budgetCard);
            root.Add(shapesCard);
            root.Add(bakeCard);
            root.Add(previewCard);
            root.Add(mergeCard);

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

            if (preview != null)
            {
                preview.Dispose();
            }
        }

        private void Rebuild()
        {
            ShapeSetAsset set = target as ShapeSetAsset;
            if (set == null || budgetBody == null)
            {
                return;
            }

            RebuildBudget(set);
            RebuildShapes(set);
            RebuildBake(set);
            RebuildMerge(set);
            preview.Refresh();
        }

        private void RebuildBudget(ShapeSetAsset set)
        {
            budgetBody.Clear();

            string arrayLine = set.array != null ? "Array: " + set.array.name : "Array: set by the first shape";
            Label arrayLabel = ToolkitChrome.MakeHint(arrayLine);
            budgetBody.Add(arrayLabel);

            IntegerField budgetField = new IntegerField { isDelayed = true };
            budgetField.SetValueWithoutNotify(set.ownerTriangleBudget);
            budgetField.SetEnabled(set.triangleBudgetIsOwnerSet);
            budgetField.RegisterValueChangedCallback(changeEvent =>
            {
                ShapeSetEditing.SetTriangleBudget(set, true, Mathf.Max(0, changeEvent.newValue));
                Rebuild();
            });

            Toggle handToggle = new Toggle { value = set.triangleBudgetIsOwnerSet };
            handToggle.RegisterValueChangedCallback(changeEvent =>
            {
                ShapeSetEditing.SetTriangleBudget(set, changeEvent.newValue, set.ownerTriangleBudget);
                Rebuild();
            });

            budgetBody.Add(ToolkitChrome.MakePropertyRow("Set by hand", handToggle, "Pin the triangle budget instead of using the largest shape."));
            budgetBody.Add(ToolkitChrome.MakePropertyRow("Budget", budgetField, "Triangles every shape is padded to."));

            if (set.triangleBudgetIsOwnerSet && set.ownerTriangleBudget < set.LargestShapeTriangleCount)
            {
                VisualElement badgeRow = ToolkitChrome.MakeBadgeRow("shape-set-budget-badges");
                badgeRow.Add(ToolkitChrome.MakeBadge("Under the largest shape (" + set.LargestShapeTriangleCount + ")", ToolkitStatusTone.Error));
                budgetBody.Add(badgeRow);
            }

            budgetBody.Add(ToolkitChrome.MakeHint("T = " + set.TriangleBudget
                + ". Every shape is padded to T triangles with zero-area triangles on its bounds centre."));
        }

        private void RebuildShapes(ShapeSetAsset set)
        {
            shapesBody.Clear();
            shapesCountLabel.text = set.shapes.Count.ToString();

            if (set.shapes.Count == 0)
            {
                shapesBody.Add(ToolkitChrome.MakeEmptyState(
                    "shape-set-empty",
                    "No shapes yet",
                    "Fuse an assembly view from the Assemblies tab, or add a cut from the Cutouts tab.",
                    null,
                    null));
                return;
            }

            int drivingIndex = ShapeSetEditing.IndexOfShapeDrivingBudget(set);
            int budget = set.TriangleBudget;
            for (int shapeIndex = 0; shapeIndex < set.shapes.Count; shapeIndex++)
            {
                shapesBody.Add(BuildShapeRow(set, shapeIndex, drivingIndex, budget));
            }
        }

        private VisualElement BuildShapeRow(ShapeSetAsset set, int shapeIndex, int drivingIndex, int budget)
        {
            ShapeSetShape shape = set.shapes[shapeIndex];
            VisualElement slot = ToolkitChrome.MakeListRowSlot("shape-set-row-" + shapeIndex, out VisualElement row);
            row.style.minWidth = 0f;
            row.style.flexDirection = FlexDirection.Column;
            row.style.alignItems = Align.Stretch;
            row.style.marginBottom = SmallGap;

            VisualElement titleLine = new VisualElement();
            titleLine.style.flexDirection = FlexDirection.Row;
            titleLine.style.alignItems = Align.Center;
            titleLine.style.minWidth = 0f;

            TextField nameField = new TextField { isDelayed = true, value = shape.name, tooltip = shape.name };
            nameField.style.flexGrow = 1f;
            nameField.style.flexShrink = 1f;
            nameField.style.minWidth = 0f;
            nameField.style.marginLeft = 0f;
            nameField.style.marginRight = 0f;
            nameField.RegisterValueChangedCallback(changeEvent =>
            {
                string refusal;
                if (ShapeSetEditing.TryRenameShape(set, shapeIndex, changeEvent.newValue, out refusal))
                {
                    lastMessage = string.Empty;
                }
                else
                {
                    lastMessage = refusal;
                    lastMessageTone = ToolkitStatusTone.Error;
                }

                Rebuild();
            });

            titleLine.Add(nameField);

            Label metaLabel = new Label(shape.TriangleCount + " / " + budget + " tris")
            {
                tooltip = shape.TriangleCount + " triangles of the " + budget + " every shape is padded to",
            };
            metaLabel.AddToClassList("toolkit-list-row__meta");
            metaLabel.style.flexShrink = 0f;
            metaLabel.style.marginLeft = 0f;
            metaLabel.style.marginRight = SmallGap;

            VisualElement detailLine = new VisualElement();
            detailLine.style.flexDirection = FlexDirection.Row;
            detailLine.style.alignItems = Align.Center;
            detailLine.style.minWidth = 0f;
            detailLine.Add(metaLabel);
            detailLine.Add(BuildSourceLabel(shape));

            VisualElement badgeRow = ToolkitChrome.MakeBadgeRow("shape-set-row-badges-" + shapeIndex);
            badgeRow.style.flexShrink = 0f;
            badgeRow.style.marginLeft = StyleKeyword.Auto;
            if (shapeIndex == drivingIndex)
            {
                badgeRow.Add(ToolkitChrome.MakeBadge("Sets T", ToolkitStatusTone.Neutral));
            }

            if (shape.TriangleCount > budget)
            {
                badgeRow.Add(ToolkitChrome.MakeBadge("Over T", ToolkitStatusTone.Error));
            }

            detailLine.Add(badgeRow);

            VisualElement buttons = ToolkitChrome.MakeIconSquareRun("shape-set-row-buttons-" + shapeIndex);
            buttons.style.flexShrink = 0f;
            buttons.Add(ToolkitChrome.MakeIconSquare(() => Refuse(set, shape, shapeIndex), "d_Refresh", "Fuse this view again from its source"));
            buttons.Add(ToolkitChrome.MakeIconSquare(() => MoveAndRebuild(set, shapeIndex, shapeIndex - 1), "d_scrollup", "Move up"));
            buttons.Add(ToolkitChrome.MakeIconSquare(() => MoveAndRebuild(set, shapeIndex, shapeIndex + 1), "d_scrolldown", "Move down"));
            buttons.Add(ToolkitChrome.MakeDestructiveIconSquare(() =>
            {
                ShapeSetEditing.RemoveShape(set, shapeIndex);
                Rebuild();
            }, "d_TreeEditor.Trash", "Remove this shape"));
            titleLine.Add(buttons);

            row.Add(titleLine);
            row.Add(detailLine);
            return slot;
        }

        private static Label BuildSourceLabel(ShapeSetShape shape)
        {
            string text;
            bool isMissing = shape.source == null;
            if (isMissing)
            {
                text = "Source missing";
            }
            else if (shape.sourceKind == ShapeSetShapeSourceKind.AssemblyView)
            {
                SheetAssemblyAsset assembly = shape.source as SheetAssemblyAsset;
                string facing = assembly != null ? assembly.FacingName(shape.facingIndex) : shape.facingIndex.ToString();
                text = shape.source.name + " · " + facing;
            }
            else
            {
                text = shape.source.name + " · " + shape.cutAddress;
            }

            Label sourceLabel = new Label(text) { tooltip = text };
            sourceLabel.AddToClassList("toolkit-hint");
            sourceLabel.style.overflow = Overflow.Hidden;
            sourceLabel.style.textOverflow = TextOverflow.Ellipsis;
            sourceLabel.style.whiteSpace = WhiteSpace.NoWrap;
            sourceLabel.style.minWidth = 0f;
            sourceLabel.style.flexShrink = 1f;
            if (isMissing)
            {
                Label missingBadge = ToolkitChrome.MakeBadge(text, ToolkitStatusTone.Warning);
                missingBadge.style.flexShrink = 0f;
                return missingBadge;
            }

            return sourceLabel;
        }

        private void Refuse(ShapeSetAsset set, ShapeSetShape shape, int shapeIndex)
        {
            string refusal = null;
            bool succeeded = false;
            int resultIndex;
            if (shape.source == null)
            {
                refusal = "Source missing: nothing to fuse again.";
            }
            else if (shape.sourceKind == ShapeSetShapeSourceKind.AssemblyView)
            {
                succeeded = ShapeSetEditing.TryAddOrUpdateAssemblyShape(
                    set, shape.source as SheetAssemblyAsset, shape.facingIndex, shape.name, out resultIndex, out refusal);
            }
            else
            {
                succeeded = ShapeSetEditing.TryAddOrUpdateCutShape(
                    set, shape.source as CutoutAsset, shape.cutAddress, shape.name, out resultIndex, out refusal);
            }

            lastMessage = succeeded ? string.Empty : refusal;
            lastMessageTone = ToolkitStatusTone.Error;
            Rebuild();
        }

        private void MoveAndRebuild(ShapeSetAsset set, int fromIndex, int toIndex)
        {
            if (toIndex < 0 || toIndex >= set.shapes.Count)
            {
                return;
            }

            ShapeSetEditing.MoveShape(set, fromIndex, toIndex);
            Rebuild();
        }

        private void BakeNow()
        {
            ShapeSetAsset set = target as ShapeSetAsset;
            if (set == null)
            {
                return;
            }

            string problem;
            if (ShapeSetBakeBuilder.TryBake(set, out problem))
            {
                lastMessage = string.Empty;
            }
            else
            {
                lastMessage = problem;
                lastMessageTone = ToolkitStatusTone.Error;
            }

            Rebuild();
        }

        private void RebuildBake(ShapeSetAsset set)
        {
            bakeBody.Clear();

            VisualElement statusRow = ToolkitChrome.MakeStatusRow(out statusLabel, out VisualElement statusActions, false);
            // A refusal names the part and the array at fault, so it wraps instead of trailing off.
            statusLabel.style.whiteSpace = WhiteSpace.Normal;
            if (!string.IsNullOrEmpty(lastMessage))
            {
                ToolkitChrome.SetStatus(statusLabel, lastMessage, lastMessageTone);
            }
            else if (ShapeSetBakeBuilder.IsBakeStale(set))
            {
                ToolkitChrome.SetStatus(statusLabel, "Out of date: bake to update the template mesh and shape table.", ToolkitStatusTone.Warning);
            }
            else
            {
                ToolkitChrome.SetStatus(
                    statusLabel,
                    "Baked: " + set.bakedShapeCount + " shapes, " + set.bakedTriangleBudget + " triangles each",
                    ToolkitStatusTone.Ok);
                statusLabel.tooltip = "Shape table " + set.tableWidth + "×" + set.tableHeight + ", "
                    + set.tableRowsPerShape + " rows per shape";
            }

            bakeBody.Add(statusRow);
            bakeBody.Add(BuildReadOnlyObjectRow("Template mesh", typeof(Mesh), set.templateMesh));
            bakeBody.Add(BuildReadOnlyObjectRow("Shape table", typeof(Texture2D), set.shapeTable));
            bakeBody.Add(BuildReadOnlyObjectRow("Material", typeof(Material), set.material));
        }

        private void RebuildMerge(ShapeSetAsset set)
        {
            mergeBody.Clear();
            ObjectField otherSetField = new ObjectField { objectType = typeof(ShapeSetAsset), value = setToMergeIn, allowSceneObjects = false };
            otherSetField.RegisterValueChangedCallback(changeEvent =>
            {
                setToMergeIn = changeEvent.newValue as ShapeSetAsset;
                mergeResult = string.Empty;
                Rebuild();
            });
            mergeBody.Add(ToolkitChrome.MakePropertyRow("Other set", otherSetField, "Its objects will draw together with this set's. Both must use the same texture array."));

            bool canMerge = ShapeSetMergeEditing.CanMerge(set, setToMergeIn, out string refusal);
            mergeButton.SetEnabled(canMerge);
            if (setToMergeIn == null)
            {
                mergeBody.Add(ToolkitChrome.MakeHint(mergeResult.Length > 0
                    ? mergeResult
                    : "Two sets on one texture array can become one draw."));
                return;
            }

            if (!canMerge)
            {
                VisualElement refusalRow = ToolkitChrome.MakeStatusRow(out Label refusalLabel, out VisualElement refusalActions, false);
                refusalLabel.style.whiteSpace = WhiteSpace.Normal;
                ToolkitChrome.SetStatus(refusalLabel, refusal, ToolkitStatusTone.Error);
                mergeBody.Add(refusalRow);
                return;
            }

            ShapeSetMergeForecast forecast = ShapeSetMergeEditing.Forecast(set, setToMergeIn);
            mergeBody.Add(ToolkitChrome.MakeHint("One object of each shape: 2 draws, " + forecast.vertexCountBefore + " vertices now; 1 draw, "
                + forecast.vertexCountAfter + " after. "
                + (forecast.triangleBudgetAfter == forecast.triangleBudgetBefore
                    ? "Every object still costs " + forecast.triangleBudgetAfter + " triangles."
                    : "Every object grows from " + forecast.triangleBudgetBefore + " to " + forecast.triangleBudgetAfter + " triangles.")));
            VisualElement badgeRow = ToolkitChrome.MakeBadgeRow("shape-set-merge-badges");
            Label paddingBadge = ToolkitChrome.MakeBadge(
                Mathf.RoundToInt(forecast.paddingShareAfter * 100f) + "% padding",
                forecast.WastesMoreThanItDraws ? ToolkitStatusTone.Error : ToolkitStatusTone.Ok);
            paddingBadge.tooltip = "Red: most of the merged set's vertices would be padding, so keep the sets apart.";
            badgeRow.Add(paddingBadge);
            if (set.material != null && setToMergeIn.material != null && set.material.shader != setToMergeIn.material.shader)
            {
                Label shaderBadge = ToolkitChrome.MakeBadge("Different shader", ToolkitStatusTone.Warning);
                shaderBadge.tooltip = "The merged shapes will draw with this set's material.";
                badgeRow.Add(shaderBadge);
            }

            mergeBody.Add(badgeRow);
        }

        private void MergeNow()
        {
            ShapeSetAsset set = target as ShapeSetAsset;
            ShapeSetAsset absorbed = setToMergeIn;
            if (!ShapeSetMergeEditing.CanMerge(set, absorbed, out string refusal))
            {
                return;
            }

            ShapeSetReferences references = ShapeSetMergeEditing.FindReferences(absorbed);
            bool confirmed = EditorUtility.DisplayDialog(
                "Merge '" + absorbed.name + "' into '" + set.name + "'?",
                references.prefabPaths.Count + " prefabs and " + references.clipPaths.Count + " clips will be changed and saved to use '"
                    + set.name + "'. This can't be undone.",
                "Merge",
                "Cancel");
            if (!confirmed || !ShapeSetMergeEditing.TryMergeShapes(set, absorbed, out refusal))
            {
                return;
            }

            // Prefabs move over only once the new table exists, or they would draw nothing.
            BakeNow();
            if (!ShapeSetBakeBuilder.IsBakeStale(set))
            {
                ShapeSetMergeEditing.RepointReferences(references, absorbed, set);
                setToMergeIn = null;
                mergeResult = references.scenePaths.Count == 0
                    ? "Merged. Nothing uses '" + absorbed.name + "' now, so you can delete it."
                    : "Merged. These scenes still use '" + absorbed.name + "': " + string.Join(", ", references.scenePaths);
            }

            Rebuild();
        }

        private static VisualElement BuildReadOnlyObjectRow(string labelText, System.Type objectType, Object value)
        {
            ObjectField objectField = new ObjectField { objectType = objectType, value = value };
            objectField.SetEnabled(false);
            return ToolkitChrome.MakePropertyRow(labelText, objectField, labelText + " written by the last bake.");
        }
    }
}
