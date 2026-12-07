// Copyright (c) 2026 Spencer Park. All rights reserved.

using DotsAnimationToolkit.Authoring;
using UnityEngine.UIElements;

namespace DotsAnimationToolkit.Editor
{
    // One list row per merge group of the rig, plus one warning row per validation refusal (A115 U2).
    public sealed class MergeGroupBakeRowsElement : VisualElement
    {
        private const float RowGap = 4f;

        public MergeGroupBakeRowsElement()
        {
            name = "vat-merge-group-rows";
        }

        public int Refresh(RigAsset rig, ClipSetAsset clipSet, VatTextureSetAsset bakedSet)
        {
            Clear();
            if (rig == null || rig.mergeGroups == null || rig.mergeGroups.Count == 0)
            {
                style.display = DisplayStyle.None;
                return 0;
            }
            style.display = DisplayStyle.Flex;

            MergeGroupReport report = MergeGroupValidation.Validate(rig, clipSet);
            for (int groupIndex = 0; groupIndex < report.groups.Count; groupIndex++)
            {
                Add(MakeGroupRow(report.groups[groupIndex], FindBakedPart(bakedSet, report.groups[groupIndex].group.StableId)));
            }
            for (int refusalIndex = 0; refusalIndex < report.refusals.Count; refusalIndex++)
            {
                Add(MakeRefusalRow(report.refusals[refusalIndex]));
            }
            return report.groups.Count;
        }

        private static VatPartTextures FindBakedPart(VatTextureSetAsset bakedSet, uint mergeGroupId)
        {
            if (bakedSet == null || bakedSet.parts == null)
            {
                return null;
            }
            for (int partIndex = 0; partIndex < bakedSet.parts.Count; partIndex++)
            {
                if (bakedSet.parts[partIndex].mergeGroupId == mergeGroupId)
                {
                    return bakedSet.parts[partIndex];
                }
            }
            return null;
        }

        private static VisualElement MakeGroupRow(ResolvedMergeGroup resolved, VatPartTextures baked)
        {
            VisualElement row;
            VisualElement slot = ToolkitChrome.MakeListRowSlot("vat-merge-group-row", out row);
            row.style.flexDirection = FlexDirection.Row;
            row.style.alignItems = Align.Center;

            Label nameLabel = new Label(resolved.group.displayName);
            nameLabel.style.flexShrink = 0f;
            nameLabel.style.overflow = Overflow.Hidden;
            nameLabel.style.textOverflow = TextOverflow.Ellipsis;
            nameLabel.tooltip = resolved.group.displayName;
            row.Add(nameLabel);

            Label vatBadge = ToolkitChrome.MakeBadge("VAT", ToolkitStatusTone.Neutral);
            vatBadge.style.marginLeft = RowGap;
            row.Add(vatBadge);

            string meta = resolved.memberTargetIndices.Count.ToString() + " bones · "
                + resolved.pieces.Count.ToString() + " pieces";
            string metaTooltip = meta + " · not baked";
            if (baked != null)
            {
                string boneTextureSize = baked.boneTexture != null
                    ? baked.boneTexture.width.ToString() + "x" + baked.boneTexture.height.ToString()
                    : "no bone texture";
                // One line a row: the material name and the baked bone count ride in the tooltip.
                metaTooltip = meta + " · baked " + baked.boneCount.ToString() + " bones · " + boneTextureSize
                    + " · " + (baked.mergedMaterial != null ? baked.mergedMaterial.name : "no material");
                meta = meta + " · " + boneTextureSize;
            }
            else
            {
                meta = meta + " · not baked";
            }
            Label metaLabel = new Label(meta);
            metaLabel.AddToClassList("toolkit-hint");
            metaLabel.style.marginLeft = RowGap;
            metaLabel.style.flexShrink = 1f;
            metaLabel.style.overflow = Overflow.Hidden;
            metaLabel.style.textOverflow = TextOverflow.Ellipsis;
            metaLabel.style.whiteSpace = WhiteSpace.NoWrap;
            metaLabel.tooltip = metaTooltip;
            row.Add(metaLabel);
            return slot;
        }

        private static VisualElement MakeRefusalRow(string refusal)
        {
            VisualElement row;
            VisualElement slot = ToolkitChrome.MakeListRowSlot("vat-merge-group-refusal", out row);
            row.style.flexDirection = FlexDirection.Row;
            row.style.alignItems = Align.Center;

            Label badge = ToolkitChrome.MakeBadge("Refused", ToolkitStatusTone.Warning);
            row.Add(badge);

            Label reason = new Label(refusal);
            reason.AddToClassList("toolkit-hint");
            reason.style.marginLeft = RowGap;
            reason.style.flexShrink = 1f;
            reason.style.whiteSpace = WhiteSpace.Normal;
            reason.tooltip = refusal;
            row.Add(reason);
            return slot;
        }
    }
}
