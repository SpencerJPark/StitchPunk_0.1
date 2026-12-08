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
    // Rigs-tab section that authors RigAsset.mergeGroups: list of groups, the selected group's pieces, a refusal list.
    public sealed class RigMergeGroupsElement : VisualElement
    {
        private sealed class PieceEntry
        {
            public string nodePath = string.Empty;
            public uint targetId; // 0 when the node is not a rig target
            public string displayName = string.Empty;
            public Material material;
        }

        private RigAsset rig;
        private int selectedGroupIndex = -1;
        private bool pickPiecesEnabled;
        private Label pickHintLabel;

        private void RefreshPickHint()
        {
            bool hasSelectedGroup = rig != null && selectedGroupIndex >= 0 && selectedGroupIndex < rig.mergeGroups.Count;
            pickHintLabel.style.display = pickPiecesEnabled && hasSelectedGroup ? DisplayStyle.Flex : DisplayStyle.None;
        }

        private readonly VisualElement groupListContainer;
        private readonly VisualElement membersContainer;
        private readonly VisualElement refusalContainer;
        private readonly VisualElement addPieceRow;
        private readonly Label membersTitleLabel;
        private readonly Toggle forceLayeredToggle;
        private readonly Toggle pickPiecesToggle;
        private readonly Button addPieceButton;
        private readonly Label emptyHintLabel;

        public RigMergeGroupsElement()
        {
            name = "rig-merge-groups";

            // The Rigs tab's section switch already names this list, so the header keeps only its actions.
            VisualElement header = ToolkitChrome.MakePaneHeader("Merge groups", out Label headerTitle, out VisualElement headerActions);
            headerTitle.style.display = DisplayStyle.None;
            headerActions.Add(ToolkitChrome.MakeSecondaryAction(
                AddEmptyGroup, "Toolbar Plus", "Add an empty merge group", "Add group"));
            headerActions.Add(ToolkitChrome.MakeSecondaryAction(
                SuggestGroups, "d_Refresh", "Propose one group per material shared by two or more renderers", "Suggest groups"));
            Add(header);

            // The section scrolls inside itself so a long piece list never squeezes the targets list above it.
            ScrollView body = new ScrollView(ScrollViewMode.Vertical) { name = "rig-merge-body" };
            body.style.flexGrow = 1f;
            body.style.flexShrink = 1f;
            Add(body);


            emptyHintLabel = ToolkitChrome.MakeHint(
                "Pieces that share a material can bake into one mesh. Suggest groups finds them from the source prefab.");
            body.Add(emptyHintLabel);

            groupListContainer = new VisualElement { name = "rig-merge-group-list" };
            groupListContainer.style.flexShrink = 0f;
            body.Add(groupListContainer);

            membersTitleLabel = ToolkitChrome.MakeHeading(string.Empty);
            body.Add(membersTitleLabel);
            membersContainer = new VisualElement { name = "rig-merge-member-list" };
            membersContainer.style.flexShrink = 0f;
            body.Add(membersContainer);

            addPieceRow = new VisualElement { name = "rig-merge-add-piece-row" };
            addPieceRow.style.flexDirection = FlexDirection.Row;
            addPieceRow.style.flexShrink = 0f;
            addPieceButton = ToolkitChrome.MakeSecondaryAction(
                OpenAddPieceMenu, "Toolbar Plus", "Add a piece of the source prefab to the selected group", "Add piece");
            addPieceRow.Add(addPieceButton);
            pickPiecesToggle = new Toggle();
            pickPiecesToggle.RegisterValueChangedCallback(changeEvent =>
            {
                pickPiecesEnabled = changeEvent.newValue;
                RefreshPickHint();
            });
            body.Add(addPieceRow);
            body.Add(ToolkitChrome.MakePropertyRow(
                "Pick pieces in preview", pickPiecesToggle, "Click a piece in the preview to add it to the selected group."));
            pickHintLabel = ToolkitChrome.MakeHint("Click a piece in the preview to add it.");
            pickHintLabel.name = "rig-merge-pick-hint";
            pickHintLabel.style.display = DisplayStyle.None;
            body.Add(pickHintLabel);

            refusalContainer = new VisualElement { name = "rig-merge-refusals" };
            refusalContainer.style.flexShrink = 0f;
            body.Add(refusalContainer);

            forceLayeredToggle = new Toggle { name = "rig-merge-force-layered-toggle" };
            forceLayeredToggle.RegisterValueChangedCallback(changeEvent =>
            {
                if (rig == null || rig.forceLayeredForm == changeEvent.newValue)
                {
                    return;
                }

                Undo.RecordObject(rig, "Change Draw Layered");
                rig.forceLayeredForm = changeEvent.newValue;
                CommitRigEdit(false);
            });
            body.Add(ToolkitChrome.MakePropertyRow(
                "Draw layered (do not merge)", forceLayeredToggle, "Keeps every piece as its own layer even when groups exist."));

            SetRig(null);
        }

        public bool PickPiecesEnabled
        {
            get { return pickPiecesEnabled; }
        }

        public void SetRig(RigAsset newRig)
        {
            rig = newRig;
            selectedGroupIndex = -1;
            style.display = rig == null ? DisplayStyle.None : DisplayStyle.Flex;
            if (rig != null && rig.mergeGroups.Count > 0)
            {
                selectedGroupIndex = 0;
            }

            Rebuild();
        }

        private void CommitRigEdit(bool rebuildList)
        {
            rig.EnsureStableIds();
            EditorUtility.SetDirty(rig);
            if (rebuildList)
            {
                Rebuild();
            }
            else
            {
                RebuildRefusals();
            }
        }

        private void AddEmptyGroup()
        {
            if (rig == null)
            {
                return;
            }

            Undo.RecordObject(rig, "Add Merge Group");
            RigMergeGroup newGroup = new RigMergeGroup { displayName = "Group " + (rig.mergeGroups.Count + 1) };
            rig.mergeGroups.Add(newGroup);
            selectedGroupIndex = rig.mergeGroups.Count - 1;
            CommitRigEdit(true);
        }

        private void SuggestGroups()
        {
            if (rig == null || rig.sourcePrefab == null)
            {
                return;
            }

            List<PieceEntry> pieces = CollectPieces();
            HashSet<Material> materialsAlreadyGrouped = new HashSet<Material>();
            for (int groupIndex = 0; groupIndex < rig.mergeGroups.Count; groupIndex++)
            {
                if (rig.mergeGroups[groupIndex].material != null)
                {
                    materialsAlreadyGrouped.Add(rig.mergeGroups[groupIndex].material);
                }
            }

            Dictionary<Material, List<PieceEntry>> piecesByMaterial = new Dictionary<Material, List<PieceEntry>>();
            List<Material> materialOrder = new List<Material>();
            for (int pieceIndex = 0; pieceIndex < pieces.Count; pieceIndex++)
            {
                Material pieceMaterial = pieces[pieceIndex].material;
                if (pieceMaterial == null || materialsAlreadyGrouped.Contains(pieceMaterial))
                {
                    continue;
                }

                if (!piecesByMaterial.TryGetValue(pieceMaterial, out List<PieceEntry> sharing))
                {
                    sharing = new List<PieceEntry>();
                    piecesByMaterial.Add(pieceMaterial, sharing);
                    materialOrder.Add(pieceMaterial);
                }

                sharing.Add(pieces[pieceIndex]);
            }

            Undo.RecordObject(rig, "Suggest Merge Groups");
            int addedCount = 0;
            for (int materialIndex = 0; materialIndex < materialOrder.Count; materialIndex++)
            {
                List<PieceEntry> sharing = piecesByMaterial[materialOrder[materialIndex]];
                if (sharing.Count < 2)
                {
                    continue;
                }

                RigMergeGroup suggested = new RigMergeGroup
                {
                    displayName = materialOrder[materialIndex].name,
                    material = materialOrder[materialIndex]
                };
                for (int sharingIndex = 0; sharingIndex < sharing.Count; sharingIndex++)
                {
                    if (sharing[sharingIndex].targetId != 0u)
                    {
                        suggested.memberTargetIds.Add(sharing[sharingIndex].targetId);
                    }
                    else
                    {
                        suggested.memberNodePaths.Add(sharing[sharingIndex].nodePath);
                    }
                }

                rig.mergeGroups.Add(suggested);
                selectedGroupIndex = rig.mergeGroups.Count - 1;
                addedCount++;
            }

            if (addedCount == 0)
            {
                Rebuild();
                return;
            }

            CommitRigEdit(true);
        }

        // Every MeshRenderer node under the source prefab, with whether a rig target stands on it.
        private List<PieceEntry> CollectPieces()
        {
            List<PieceEntry> pieces = new List<PieceEntry>();
            if (rig == null || rig.sourcePrefab == null)
            {
                return pieces;
            }

            Transform prefabRoot = rig.sourcePrefab.transform;
            MeshRenderer[] renderers = rig.sourcePrefab.GetComponentsInChildren<MeshRenderer>(true);
            for (int rendererIndex = 0; rendererIndex < renderers.Length; rendererIndex++)
            {
                string nodePath = PrefabAuthoringBridge.GetHierarchyPath(renderers[rendererIndex].transform, prefabRoot);
                if (string.IsNullOrEmpty(nodePath))
                {
                    continue;
                }

                PieceEntry entry = new PieceEntry
                {
                    nodePath = nodePath,
                    displayName = renderers[rendererIndex].name,
                    material = renderers[rendererIndex].sharedMaterial
                };
                for (int targetIndex = 0; targetIndex < rig.targets.Count; targetIndex++)
                {
                    if (rig.targets[targetIndex].sourceNodePath == nodePath)
                    {
                        entry.targetId = rig.targets[targetIndex].Id.Value;
                        entry.displayName = rig.targets[targetIndex].displayName;
                        break;
                    }
                }

                pieces.Add(entry);
            }

            return pieces;
        }

        private bool IsPieceInAnyGroup(PieceEntry piece)
        {
            for (int groupIndex = 0; groupIndex < rig.mergeGroups.Count; groupIndex++)
            {
                RigMergeGroup group = rig.mergeGroups[groupIndex];
                if (piece.targetId != 0u ? group.memberTargetIds.Contains(piece.targetId) : group.memberNodePaths.Contains(piece.nodePath))
                {
                    return true;
                }
            }

            return false;
        }

        private void OpenAddPieceMenu()
        {
            if (rig == null || selectedGroupIndex < 0 || selectedGroupIndex >= rig.mergeGroups.Count)
            {
                return;
            }

            List<PieceEntry> candidates = new List<PieceEntry>();
            List<PieceEntry> pieces = CollectPieces();
            for (int pieceIndex = 0; pieceIndex < pieces.Count; pieceIndex++)
            {
                if (!IsPieceInAnyGroup(pieces[pieceIndex]))
                {
                    candidates.Add(pieces[pieceIndex]);
                }
            }

            // A searchable popup: type in the field to narrow the list, click a row to add that piece.
            VisualElement popup = new VisualElement { name = "rig-merge-add-piece-popup" };
            popup.style.width = Mathf.Max(addPieceButton.resolvedStyle.width, 260f);
            popup.style.maxHeight = 240f;
            popup.AddToClassList("toolkit-card");
            ToolbarSearchField searchField = new ToolbarSearchField();
            searchField.style.flexShrink = 0f;
            popup.Add(searchField);
            ScrollView candidateScroll = new ScrollView();
            popup.Add(candidateScroll);

            Action<string> fillCandidates = filterText =>
            {
                candidateScroll.Clear();
                for (int candidateIndex = 0; candidateIndex < candidates.Count; candidateIndex++)
                {
                    PieceEntry candidate = candidates[candidateIndex];
                    string label = candidate.displayName + (candidate.targetId != 0u ? "  (target)" : "  (node)");
                    if (!string.IsNullOrEmpty(filterText)
                        && label.IndexOf(filterText, StringComparison.OrdinalIgnoreCase) < 0)
                    {
                        continue;
                    }

                    VisualElement slot = ToolkitChrome.MakeListRowSlot("rig-merge-candidate", out VisualElement row);
                    Label title = new Label(label);
                    title.AddToClassList("toolkit-list-row__title");
                    title.tooltip = candidate.nodePath;
                    row.Add(title);
                    PieceEntry chosen = candidate;
                    row.RegisterCallback<ClickEvent>(clickEvent =>
                    {
                        popup.RemoveFromHierarchy();
                        AddPieceToSelectedGroup(chosen);
                    });
                    candidateScroll.Add(slot);
                }

                if (candidateScroll.childCount == 0)
                {
                    candidateScroll.Add(ToolkitChrome.MakeHint(
                        candidates.Count == 0 ? "Every renderer is already in a group." : "No piece matches."));
                }
            };
            fillCandidates(string.Empty);
            searchField.RegisterValueChangedCallback(changeEvent => fillCandidates(changeEvent.newValue));
            popup.RegisterCallback<FocusOutEvent>(focusEvent =>
            {
                if (focusEvent.relatedTarget == null || !popup.Contains(focusEvent.relatedTarget as VisualElement))
                {
                    popup.schedule.Execute(() => popup.RemoveFromHierarchy());
                }
            });

            VisualElement host = panel != null ? panel.visualTree : null;
            if (host == null)
            {
                return;
            }

            Rect anchor = addPieceButton.worldBound;
            popup.style.position = Position.Absolute;
            popup.style.left = anchor.xMin;
            popup.style.top = anchor.yMax + 2f;
            host.Add(popup);
            searchField.Focus();
        }

        public void AddPieceToSelectedGroup(string nodePath)
        {
            List<PieceEntry> pieces = CollectPieces();
            for (int pieceIndex = 0; pieceIndex < pieces.Count; pieceIndex++)
            {
                if (pieces[pieceIndex].nodePath == nodePath)
                {
                    AddPieceToSelectedGroup(pieces[pieceIndex]);
                    return;
                }
            }
        }

        private void AddPieceToSelectedGroup(PieceEntry piece)
        {
            if (rig == null || selectedGroupIndex < 0 || selectedGroupIndex >= rig.mergeGroups.Count)
            {
                return;
            }

            RigMergeGroup group = rig.mergeGroups[selectedGroupIndex];
            if (piece.targetId != 0u ? group.memberTargetIds.Contains(piece.targetId) : group.memberNodePaths.Contains(piece.nodePath))
            {
                return;
            }

            // One Undo step covers removing the piece from its old group and adding it here.
            Undo.RecordObject(rig, "Add Piece To Merge Group");
            for (int groupIndex = 0; groupIndex < rig.mergeGroups.Count; groupIndex++)
            {
                RigMergeGroup otherGroup = rig.mergeGroups[groupIndex];
                if (piece.targetId != 0u)
                {
                    otherGroup.memberTargetIds.Remove(piece.targetId);
                }
                else
                {
                    otherGroup.memberNodePaths.Remove(piece.nodePath);
                }
            }

            if (piece.targetId != 0u)
            {
                group.memberTargetIds.Add(piece.targetId);
            }
            else
            {
                group.memberNodePaths.Add(piece.nodePath);
            }

            CommitRigEdit(true);
        }

        private static Color SwatchColorForGroup(RigMergeGroup group, int groupIndex)
        {
            Color[] palette = ToolkitPalette.EventColors;
            int paletteIndex = group.StableId != 0u ? (int)(group.StableId % (uint)palette.Length) : groupIndex % palette.Length;
            return palette[paletteIndex];
        }

        private void Rebuild()
        {
            groupListContainer.Clear();
            membersContainer.Clear();
            bool hasRig = rig != null;
            bool hasGroups = hasRig && rig.mergeGroups.Count > 0;
            emptyHintLabel.style.display = hasGroups ? DisplayStyle.None : DisplayStyle.Flex;
            addPieceRow.style.display = hasGroups ? DisplayStyle.Flex : DisplayStyle.None;
            RefreshPickHint();
            membersTitleLabel.style.display = hasGroups ? DisplayStyle.Flex : DisplayStyle.None;
            if (hasRig)
            {
                forceLayeredToggle.SetValueWithoutNotify(rig.forceLayeredForm);
            }

            if (hasGroups)
            {
                selectedGroupIndex = Mathf.Clamp(selectedGroupIndex, 0, rig.mergeGroups.Count - 1);
                for (int groupIndex = 0; groupIndex < rig.mergeGroups.Count; groupIndex++)
                {
                    groupListContainer.Add(BuildGroupRow(groupIndex));
                }

                BuildMemberRows();
            }

            RebuildRefusals();
        }

        private VisualElement BuildGroupRow(int groupIndex)
        {
            RigMergeGroup group = rig.mergeGroups[groupIndex];
            VisualElement slot = ToolkitChrome.MakeListRowSlot("rig-merge-group-row", out VisualElement row);
            row.style.flexDirection = FlexDirection.Row;
            row.style.alignItems = Align.Center;
            row.EnableInClassList("toolkit-list-row--selected", groupIndex == selectedGroupIndex);
            row.RegisterCallback<ClickEvent>(clickEvent =>
            {
                if (selectedGroupIndex != groupIndex)
                {
                    selectedGroupIndex = groupIndex;
                    Rebuild();
                }
            });

            row.Add(ToolkitChrome.MakeSeverityDot(SwatchColorForGroup(group, groupIndex)));

            TextField nameField = new TextField { value = group.displayName, tooltip = "Group name" };
            nameField.style.flexGrow = 1f;
            nameField.style.flexShrink = 1f;
            nameField.style.flexBasis = 0f;
            nameField.style.minWidth = 40f;
            nameField.RegisterCallback<FocusOutEvent>(focusEvent =>
            {
                if (nameField.value == group.displayName)
                {
                    return;
                }

                Undo.RecordObject(rig, "Rename Merge Group");
                group.displayName = nameField.value;
                CommitRigEdit(false);
            });
            row.Add(nameField);

            ObjectField materialField = new ObjectField
            {
                objectType = typeof(Material),
                allowSceneObjects = false,
                value = group.material,
                tooltip = "The one material every piece of this group draws with"
            };
            materialField.style.flexGrow = 1f;
            materialField.style.flexShrink = 1f;
            materialField.style.flexBasis = 0f;
            materialField.style.minWidth = 60f;
            materialField.RegisterValueChangedCallback(changeEvent =>
            {
                Undo.RecordObject(rig, "Change Merge Group Material");
                group.material = changeEvent.newValue as Material;
                CommitRigEdit(false);
            });
            row.Add(materialField);

            int memberCount = group.memberTargetIds.Count + group.memberNodePaths.Count;
            Label countBadge = ToolkitChrome.MakeBadge(memberCount.ToString(), ToolkitStatusTone.Neutral);
            countBadge.tooltip = memberCount + " pieces";
            row.Add(countBadge);

            row.Add(ToolkitChrome.MakeDestructiveIconSquare(() =>
            {
                Undo.RecordObject(rig, "Remove Merge Group");
                rig.mergeGroups.Remove(group);
                CommitRigEdit(true);
            }, "Toolbar Minus", "Remove this group (the pieces stay on the rig)"));
            return slot;
        }

        private void BuildMemberRows()
        {
            RigMergeGroup group = rig.mergeGroups[selectedGroupIndex];
            membersTitleLabel.text = group.displayName + " pieces";
            for (int memberIndex = 0; memberIndex < group.memberTargetIds.Count; memberIndex++)
            {
                uint memberId = group.memberTargetIds[memberIndex];
                string memberName = "Missing target " + memberId;
                for (int targetIndex = 0; targetIndex < rig.targets.Count; targetIndex++)
                {
                    if (rig.targets[targetIndex].Id.Value == memberId)
                    {
                        memberName = rig.targets[targetIndex].displayName;
                        break;
                    }
                }

                membersContainer.Add(BuildMemberRow(memberName, "Rig target", () => group.memberTargetIds.Remove(memberId)));
            }

            for (int pathIndex = 0; pathIndex < group.memberNodePaths.Count; pathIndex++)
            {
                string memberPath = group.memberNodePaths[pathIndex];
                int lastSlash = memberPath.LastIndexOf('/');
                string shortName = lastSlash >= 0 ? memberPath.Substring(lastSlash + 1) : memberPath;
                membersContainer.Add(BuildMemberRow(shortName, memberPath, () => group.memberNodePaths.Remove(memberPath)));
            }

            if (membersContainer.childCount == 0)
            {
                membersContainer.Add(ToolkitChrome.MakeHint("No pieces yet. Use Add piece."));
            }
        }

        private VisualElement BuildMemberRow(string pieceName, string tooltipText, Action removeMember)
        {
            VisualElement slot = ToolkitChrome.MakeListRowSlot("rig-merge-member-row", out VisualElement row);
            row.style.flexDirection = FlexDirection.Row;
            row.style.alignItems = Align.Center;
            Label title = new Label(pieceName) { tooltip = tooltipText };
            title.AddToClassList("toolkit-list-row__title");
            title.style.flexGrow = 1f;
            row.Add(title);
            row.Add(ToolkitChrome.MakeIconSquare(() =>
            {
                Undo.RecordObject(rig, "Remove Piece From Merge Group");
                removeMember();
                CommitRigEdit(true);
            }, "Toolbar Minus", "Remove this piece from the group"));
            return slot;
        }

        private void RebuildRefusals()
        {
            refusalContainer.Clear();
            if (rig == null || rig.mergeGroups.Count == 0)
            {
                return;
            }

            MergeGroupReport report = MergeGroupValidation.Validate(rig, null);
            for (int refusalIndex = 0; refusalIndex < report.refusals.Count; refusalIndex++)
            {
                VisualElement refusalRow = ToolkitChrome.MakeStatusRow(out Label refusalLabel, out _, false);
                ToolkitChrome.SetStatus(refusalLabel, report.refusals[refusalIndex], ToolkitStatusTone.Warning);
                refusalLabel.tooltip = report.refusals[refusalIndex];
                refusalContainer.Add(refusalRow);
            }
        }
    }
}
