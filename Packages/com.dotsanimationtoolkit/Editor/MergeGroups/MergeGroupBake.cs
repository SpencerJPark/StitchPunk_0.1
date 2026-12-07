// Copyright (c) 2026 Spencer Park. All rights reserved.

using System.Collections.Generic;
using DotsAnimationToolkit.Authoring;
using UnityEngine;

namespace DotsAnimationToolkit.Editor
{
    public sealed class MergeGroupBakeResult
    {
        public List<VatPartTextures> parts = new List<VatPartTextures>();

        public List<VatClipRange> clipRanges = new List<VatClipRange>();

        public List<string> messages = new List<string>(); // refusals plus one summary line per group
    }

    public static class MergeGroupBake
    {
        // Same layout as VatTextureBaker's bone flavour: three texels a bone, 3 rows a frame.
        private const int BoneRowsPerFrame = 3;

        private const int MaxTextureWidth = 1024;

        // Creates Mesh and Texture2D objects but writes no asset; the caller saves or destroys them.
        public static MergeGroupBakeResult BakeInMemory(RigAsset rig, ClipSetAsset clipSet)
        {
            MergeGroupBakeResult result = new MergeGroupBakeResult();
            MergeGroupReport report = MergeGroupValidation.Validate(rig, clipSet);
            result.messages.AddRange(report.refusals);

            for (int groupIndex = 0; groupIndex < report.groups.Count; groupIndex++)
            {
                BakeOneGroup(rig, clipSet, report.groups[groupIndex], result);
            }
            return result;
        }

        private static void BakeOneGroup(
            RigAsset rig, ClipSetAsset clipSet, ResolvedMergeGroup resolvedGroup, MergeGroupBakeResult result)
        {
            string groupName = resolvedGroup.group.displayName;

            Mesh mergedMesh = new Mesh();
            mergedMesh.name = groupName + " Merged";
            Matrix4x4[] restBoneMatrices;
            string failureReason;
            if (!MergeGroupMeshBuilder.TryBuild(rig, resolvedGroup, mergedMesh, out restBoneMatrices, out failureReason))
            {
                Object.DestroyImmediate(mergedMesh);
                result.messages.Add(groupName + ": mesh build failed. " + failureReason);
                return;
            }

            VatPartTextures part = new VatPartTextures();
            part.targetId = 0u;
            part.mergeGroupId = resolvedGroup.group.StableId;
            // MV-D17 is recorded, not acted on yet: a plain group still bakes a bone texture, because nothing draws a texture-less group mesh (spec section 7).
            part.isPlainGroup = false;
            part.displayName = groupName;
            part.runtimeMesh = mergedMesh;
            part.boneCount = resolvedGroup.memberTargetIndices.Count;
            part.vertexCount = mergedMesh.vertexCount;
            for (int memberIndex = 0; memberIndex < resolvedGroup.memberTargetIndices.Count; memberIndex++)
            {
                part.boneTargetIds.Add(rig.targets[resolvedGroup.memberTargetIndices[memberIndex]].Id.Value);
            }
            for (int pieceIndex = 0; pieceIndex < resolvedGroup.pieces.Count; pieceIndex++)
            {
                part.pieceNodePaths.Add(resolvedGroup.pieces[pieceIndex].nodePath);
            }
            result.parts.Add(part);

            if (part.isPlainGroup)
            {
                result.messages.Add(groupName + ": plain");
                return;
            }

            BakeBoneTexture(rig, clipSet, resolvedGroup, restBoneMatrices, mergedMesh, part, result);
        }

        private static void BakeBoneTexture(
            RigAsset rig,
            ClipSetAsset clipSet,
            ResolvedMergeGroup resolvedGroup,
            Matrix4x4[] restBoneMatrices,
            Mesh mergedMesh,
            VatPartTextures part,
            MergeGroupBakeResult result)
        {
            string groupName = resolvedGroup.group.displayName;
            int boneCount = part.boneCount;
            List<Matrix4x4[]> framesOfMatrices = new List<Matrix4x4[]>();
            List<VatClipRange> groupRanges = new List<VatClipRange>();

            for (int clipIndex = 0; clipIndex < clipSet.clips.Count; clipIndex++)
            {
                ClipAsset clip = clipSet.clips[clipIndex];
                if (clip == null)
                {
                    continue;
                }
                Matrix4x4[][] rows = MergeGroupClipBaker.BakeBoneRows(rig, clipSet, resolvedGroup, clip, clip.frameRate);
                if (rows == null)
                {
                    result.messages.Add(groupName + ": clip '" + clip.name + "' skipped, no rows baked.");
                    continue;
                }

                Bounds clipBounds = mergedMesh.bounds;
                for (int frameIndex = 0; frameIndex < rows.Length; frameIndex++)
                {
                    Matrix4x4[] skinMatrices = new Matrix4x4[boneCount];
                    for (int boneIndex = 0; boneIndex < boneCount; boneIndex++)
                    {
                        skinMatrices[boneIndex] = rows[frameIndex][boneIndex] * restBoneMatrices[boneIndex].inverse;
                        clipBounds.Encapsulate(rows[frameIndex][boneIndex].GetColumn(3));
                    }
                    framesOfMatrices.Add(skinMatrices);
                }

                groupRanges.Add(new VatClipRange
                {
                    clipId = clip.Id.Value,
                    targetId = part.boneTargetIds[0],
                    frameStart = framesOfMatrices.Count - rows.Length,
                    frameCount = rows.Length,
                    fps = clip.frameRate,
                    bounds = clipBounds
                });
            }

            part.textureWidth = Mathf.Min(MaxTextureWidth, Mathf.NextPowerOfTwo(Mathf.Max(1, boneCount)));
            int wrapRows = Mathf.CeilToInt((float)boneCount / part.textureWidth);
            part.rowsPerFrame = BoneRowsPerFrame;
            int rowsPerFrameTotal = BoneRowsPerFrame * wrapRows;
            int textureHeight = Mathf.Max(1, framesOfMatrices.Count * rowsPerFrameTotal);
            part.boneTexture = WriteBoneTexture(framesOfMatrices, part.textureWidth, textureHeight, boneCount);
            result.clipRanges.AddRange(groupRanges);
            result.messages.Add(groupName + ": VAT, " + boneCount.ToString() + " bones, " + framesOfMatrices.Count.ToString() + " frames");
        }

        private static Texture2D WriteBoneTexture(List<Matrix4x4[]> frames, int width, int height, int boneCount)
        {
            Texture2D texture = new Texture2D(width, height, TextureFormat.RGBAHalf, false, true);
            texture.filterMode = FilterMode.Point;
            texture.wrapMode = TextureWrapMode.Clamp;
            texture.anisoLevel = 0;
            Color[] pixels = new Color[width * height];

            for (int frameIndex = 0; frameIndex < frames.Count; frameIndex++)
            {
                Matrix4x4[] frameMatrices = frames[frameIndex];
                for (int boneIndex = 0; boneIndex < boneCount; boneIndex++)
                {
                    Matrix4x4 boneMatrix = frameMatrices[boneIndex];
                    int column = boneIndex % width;
                    int wrapRow = boneIndex / width;
                    for (int matrixRow = 0; matrixRow < BoneRowsPerFrame; matrixRow++)
                    {
                        int row = frameIndex * BoneRowsPerFrame + matrixRow + wrapRow;
                        if (row >= height)
                        {
                            continue;
                        }
                        pixels[row * width + column] = new Color(
                            boneMatrix[matrixRow, 0],
                            boneMatrix[matrixRow, 1],
                            boneMatrix[matrixRow, 2],
                            boneMatrix[matrixRow, 3]);
                    }
                }
            }

            texture.SetPixels(pixels);
            texture.Apply(false, false);
            return texture;
        }
    }
}
