using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace StitchPunk.Editor.ContentAuthoring
{
    // Builds the one-mesh head from the MaleHead prefab: every piece becomes a quad whose UV1.x names its
    // slot in StitchPunk/Units/MergedHead. The prefab's own texture arrays are bound as they are.
    public static class MergedHeadBuilder
    {
        public const string SourcePrefabPath = "Assets/Prefabs/Units/Visuals/MaleHead.prefab";
        public const string MeshAssetPath = "Assets/Models/Units/MergedHead/MaleMergedHead.asset";
        public const string MaterialAssetPath = "Assets/Materials/Units/MaleMergedHead.mat";
        public const string ShaderName = "StitchPunk/Units/MergedHead";

        public const int SlotCount = 8;

        private static readonly Dictionary<string, int> SlotByPieceName = new Dictionary<string, int>
        {
            { "HeadShape", 0 }, { "Hair", 1 }, { "Ear", 2 }, { "Nose", 3 }, { "Mustache", 4 }, { "Mouth", 5 },
            { "LeftEye", 6 }, { "RightEye", 6 }, { "LeftEyeBrow", 7 }, { "RightEyeBrow", 7 },
        };

        private static readonly string[] TexturePropertyBySlot =
        {
            "_HeadSdfArray", "_HairSdfArray", "_EarArray", "_NoseArray",
            "_FacialHairArray", "_MouthArray", "_EyeArray", "_EyebrowArray",
        };

        [MenuItem("Stitch Punk/Content/Build Merged Head From MaleHead Prefab")]
        public static void BuildFromMenu()
        {
            Debug.Log(Build());
        }

        public static string Build()
        {
            GameObject sourcePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(SourcePrefabPath);
            Shader mergedHeadShader = Shader.Find(ShaderName);
            if (sourcePrefab == null || mergedHeadShader == null)
            {
                return "Merged head: missing " + (sourcePrefab == null ? SourcePrefabPath : ShaderName);
            }

            Material mergedMaterial = AssetDatabase.LoadAssetAtPath<Material>(MaterialAssetPath);
            if (mergedMaterial == null)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(MaterialAssetPath));
                mergedMaterial = new Material(mergedHeadShader);
                AssetDatabase.CreateAsset(mergedMaterial, MaterialAssetPath);
            }

            mergedMaterial.shader = mergedHeadShader;
            mergedMaterial.enableInstancing = true;

            List<Vector3> positions = new List<Vector3>();
            List<Vector3> normals = new List<Vector3>();
            List<Vector2> textureCoordinates = new List<Vector2>();
            List<Vector2> slotCoordinates = new List<Vector2>();
            List<int> triangleIndices = new List<int>();
            float[] sliceBySlot = new float[SlotCount];
            List<string> skippedPieces = new List<string>();

            // Vertices are stored relative to the head shape's centre, so the mesh origin is the head's middle
            // whatever offset the prefab root carries.
            Transform headShape = sourcePrefab.transform.Find("HeadShape");
            Matrix4x4 worldToHead = headShape != null
                ? Matrix4x4.Translate(-headShape.position)
                : sourcePrefab.transform.worldToLocalMatrix;

            MeshRenderer[] pieceRenderers = sourcePrefab.GetComponentsInChildren<MeshRenderer>(true);
            for (int pieceIndex = 0; pieceIndex < pieceRenderers.Length; pieceIndex++)
            {
                MeshRenderer pieceRenderer = pieceRenderers[pieceIndex];
                if (!SlotByPieceName.TryGetValue(pieceRenderer.name, out int slot))
                {
                    skippedPieces.Add(pieceRenderer.name);
                    continue;
                }

                Material pieceMaterial = pieceRenderer.sharedMaterial;
                mergedMaterial.SetTexture(TexturePropertyBySlot[slot], pieceMaterial.GetTexture("_Texture2D_Array"));
                sliceBySlot[slot] = Mathf.Round(pieceMaterial.GetFloat("_ImageIndex"));

                if (slot == 0)
                {
                    mergedMaterial.SetColor("_BaseColor", pieceMaterial.GetColor("_BaseColor"));
                    mergedMaterial.SetColor("_SecondaryColor", pieceMaterial.GetColor("_SecondaryColor"));
                    mergedMaterial.SetColor("_TertiaryColor", pieceMaterial.GetColor("_TertiaryColor"));
                    mergedMaterial.SetColor("_AmbientTint", pieceMaterial.GetColor("_AmbientTint"));
                    mergedMaterial.SetFloat("_ShadowStrength", pieceMaterial.GetFloat("_ShadowStrength"));
                    mergedMaterial.SetFloat("_NdotLInfluence", pieceMaterial.GetFloat("_NdotLInfluence"));
                    mergedMaterial.SetFloat("_PointLightBoost", pieceMaterial.GetFloat("_PointLightBoost"));
                }
                else if (slot == 1)
                {
                    mergedMaterial.SetColor("_HairColor", pieceMaterial.GetColor("_BaseColor"));
                    mergedMaterial.SetFloat("_UseAltShape", pieceMaterial.GetFloat("_UseAltShape"));
                }

                Mesh pieceMesh = pieceRenderer.GetComponent<MeshFilter>().sharedMesh;
                Matrix4x4 pieceToHead = worldToHead * pieceRenderer.transform.localToWorldMatrix;
                int firstVertexIndex = positions.Count;
                Vector3[] piecePositions = pieceMesh.vertices;
                Vector3[] pieceNormals = pieceMesh.normals;
                Vector2[] pieceTextureCoordinates = pieceMesh.uv;
                for (int vertexIndex = 0; vertexIndex < piecePositions.Length; vertexIndex++)
                {
                    positions.Add(pieceToHead.MultiplyPoint3x4(piecePositions[vertexIndex]));
                    normals.Add(pieceToHead.MultiplyVector(pieceNormals[vertexIndex]).normalized);
                    textureCoordinates.Add(pieceTextureCoordinates[vertexIndex]);
                    slotCoordinates.Add(new Vector2(slot, 0f));
                }

                int[] pieceTriangles = pieceMesh.triangles;
                for (int triangleIndex = 0; triangleIndex < pieceTriangles.Length; triangleIndex++)
                {
                    triangleIndices.Add(firstVertexIndex + pieceTriangles[triangleIndex]);
                }
            }

            mergedMaterial.SetVector("_HeadSlicesA", new Vector4(sliceBySlot[0], sliceBySlot[1], sliceBySlot[2], sliceBySlot[3]));
            mergedMaterial.SetVector("_HeadSlicesB", new Vector4(sliceBySlot[4], sliceBySlot[5], sliceBySlot[6], sliceBySlot[7]));
            EditorUtility.SetDirty(mergedMaterial);

            Mesh mergedMesh = AssetDatabase.LoadAssetAtPath<Mesh>(MeshAssetPath);
            bool meshIsNew = mergedMesh == null;
            if (meshIsNew)
            {
                mergedMesh = new Mesh();
            }

            mergedMesh.Clear();
            mergedMesh.name = "MaleMergedHead";
            mergedMesh.SetVertices(positions);
            mergedMesh.SetNormals(normals);
            mergedMesh.SetUVs(0, textureCoordinates);
            mergedMesh.SetUVs(1, slotCoordinates);
            mergedMesh.SetTriangles(triangleIndices, 0);
            mergedMesh.RecalculateBounds();
            if (meshIsNew)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(MeshAssetPath));
                AssetDatabase.CreateAsset(mergedMesh, MeshAssetPath);
            }
            else
            {
                EditorUtility.SetDirty(mergedMesh);
            }

            AssetDatabase.SaveAssetIfDirty(mergedMaterial);
            AssetDatabase.SaveAssetIfDirty(mergedMesh);

            return "Merged head built: " + positions.Count + " vertices, bounds " + mergedMesh.bounds.size.ToString("F2")
                + (skippedPieces.Count > 0 ? ", skipped " + string.Join(", ", skippedPieces) : "");
        }
    }
}
