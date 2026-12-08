// Copyright (c) 2026 Spencer Park. All rights reserved.

using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace DotsAnimationToolkit.Editor
{
    // Turns a cutout with joints into a skinned mesh, and a prefab whose bones bend it.
    public static class CutoutSkinBuilder
    {
        public const string BendablePrefabSuffix = "_Bendable.prefab";

        public static bool IsBendable(CutoutAsset cutout)
        {
            return cutout != null && cutout.jointPixels != null && cutout.jointPixels.Count >= 2;
        }

        // Call after the mesh is built: vertex N of the mesh is outline point N.
        public static void ApplySkin(CutoutAsset cutout, Mesh mesh)
        {
            if (!IsBendable(cutout) || mesh.vertexCount != cutout.outlinePixels.Count)
            {
                return;
            }

            List<int> nearestBone = new List<int>();
            List<int> neighbourBone = new List<int>();
            List<float> nearestBoneWeight = new List<float>();
            CutoutSkinMath.ComputeWeights(cutout.outlinePixels, cutout.jointPixels, nearestBone, neighbourBone, nearestBoneWeight);
            BoneWeight[] boneWeights = new BoneWeight[mesh.vertexCount];
            for (int vertexIndex = 0; vertexIndex < boneWeights.Length; vertexIndex++)
            {
                BoneWeight weight = new BoneWeight();
                weight.boneIndex0 = nearestBone[vertexIndex];
                weight.weight0 = nearestBoneWeight[vertexIndex];
                weight.boneIndex1 = neighbourBone[vertexIndex];
                weight.weight1 = 1f - nearestBoneWeight[vertexIndex];
                boneWeights[vertexIndex] = weight;
            }

            int boneCount = CutoutSkinMath.BoneCount(cutout.jointPixels);
            Matrix4x4[] bindPoses = new Matrix4x4[boneCount];
            for (int boneIndex = 0; boneIndex < boneCount; boneIndex++)
            {
                bindPoses[boneIndex] = Matrix4x4.Translate(-JointPositionInMesh(cutout, boneIndex));
            }

            mesh.boneWeights = boneWeights;
            mesh.bindposes = bindPoses;
        }

        // Root, a chain of bones (one a joint but the last), and a skinned renderer. A material already on the prefab is kept.
        public static string WriteBendablePrefab(CutoutAsset cutout, Mesh mesh, string meshAssetPath)
        {
            if (!IsBendable(cutout))
            {
                return string.Empty;
            }

            string prefabPath = Path.ChangeExtension(meshAssetPath, null) + BendablePrefabSuffix;
            Material[] keptMaterials = null;
            GameObject existingPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            if (existingPrefab != null)
            {
                SkinnedMeshRenderer existingRenderer = existingPrefab.GetComponentInChildren<SkinnedMeshRenderer>();
                keptMaterials = existingRenderer != null ? existingRenderer.sharedMaterials : null;
            }

            GameObject root = new GameObject(Path.GetFileNameWithoutExtension(prefabPath));
            int boneCount = CutoutSkinMath.BoneCount(cutout.jointPixels);
            Transform[] bones = new Transform[boneCount];
            Transform parent = root.transform;
            for (int boneIndex = 0; boneIndex < boneCount; boneIndex++)
            {
                GameObject bone = new GameObject("Bone" + (boneIndex + 1));
                bone.transform.SetParent(parent, false);
                bone.transform.position = JointPositionInMesh(cutout, boneIndex);
                bones[boneIndex] = bone.transform;
                parent = bone.transform;
            }

            GameObject body = new GameObject("Mesh");
            body.transform.SetParent(root.transform, false);
            SkinnedMeshRenderer skinnedRenderer = body.AddComponent<SkinnedMeshRenderer>();
            skinnedRenderer.sharedMesh = mesh;
            skinnedRenderer.bones = bones;
            skinnedRenderer.rootBone = bones[0];
            if (keptMaterials != null)
            {
                skinnedRenderer.sharedMaterials = keptMaterials;
            }

            PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
            Object.DestroyImmediate(root);
            return prefabPath;
        }

        private static Vector3 JointPositionInMesh(CutoutAsset cutout, int jointIndex)
        {
            Vector2 unitPosition = (cutout.jointPixels[jointIndex] - cutout.originPixels) / cutout.pixelsPerUnit;
            Vector2 turned = CutoutSkinMath.Turn(unitPosition, cutout.rotationDegrees);
            return new Vector3(turned.x, turned.y, 0f);
        }
    }
}
