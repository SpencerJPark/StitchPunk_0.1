using System.Collections.Generic;
using DotsAnimationToolkit.Authoring;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Rendering;

namespace DotsAnimationToolkit.Editor
{
    public static class MergeGroupMeshBuilder
    {
        // A mesh asset saved non-readable drops its vertex data once it has been drawn; a copy flagged readable gets it back from the asset.
        private static void ReadPieceMesh(
            Mesh pieceMesh, out Vector3[] vertices, out Vector3[] normals, out Vector2[] uvs, out int[] triangles)
        {
            if (pieceMesh.isReadable)
            {
                ReadReadableMesh(pieceMesh, out vertices, out normals, out uvs, out triangles);
                return;
            }

            Mesh readableCopy = Object.Instantiate(pieceMesh);
            try
            {
                UnityEditor.SerializedObject serializedCopy = new UnityEditor.SerializedObject(readableCopy);
                serializedCopy.FindProperty("m_IsReadable").boolValue = true;
                serializedCopy.ApplyModifiedPropertiesWithoutUndo();
                ReadReadableMesh(readableCopy, out vertices, out normals, out uvs, out triangles);
            }
            finally
            {
                Object.DestroyImmediate(readableCopy);
            }
        }

        private static void ReadReadableMesh(
            Mesh pieceMesh, out Vector3[] vertices, out Vector3[] normals, out Vector2[] uvs, out int[] triangles)
        {
            Mesh.MeshDataArray meshDataArray = Mesh.AcquireReadOnlyMeshData(pieceMesh);
            try
            {
                Mesh.MeshData meshData = meshDataArray[0];
                int vertexCount = meshData.vertexCount;
                NativeArray<Vector3> vertexBuffer = new NativeArray<Vector3>(vertexCount, Allocator.Temp);
                meshData.GetVertices(vertexBuffer);
                vertices = vertexBuffer.ToArray();

                normals = new Vector3[0];
                if (meshData.HasVertexAttribute(VertexAttribute.Normal))
                {
                    NativeArray<Vector3> normalBuffer = new NativeArray<Vector3>(vertexCount, Allocator.Temp);
                    meshData.GetNormals(normalBuffer);
                    normals = normalBuffer.ToArray();
                }

                uvs = new Vector2[0];
                if (meshData.HasVertexAttribute(VertexAttribute.TexCoord0))
                {
                    NativeArray<Vector2> uvBuffer = new NativeArray<Vector2>(vertexCount, Allocator.Temp);
                    meshData.GetUVs(0, uvBuffer);
                    uvs = uvBuffer.ToArray();
                }

                List<int> triangleList = new List<int>();
                for (int subMeshIndex = 0; subMeshIndex < meshData.subMeshCount; subMeshIndex++)
                {
                    NativeArray<int> indexBuffer = new NativeArray<int>(meshData.GetSubMesh(subMeshIndex).indexCount, Allocator.Temp);
                    meshData.GetIndices(indexBuffer, subMeshIndex);
                    triangleList.AddRange(indexBuffer.ToArray());
                }
                triangles = triangleList.ToArray();
            }
            finally
            {
                meshDataArray.Dispose();
            }
        }

        // Vertices are root-space rest positions, so the shader's bone matrix for a frame must be
        // rootSpaceBoneMatrixAtFrame * inverse(restBoneMatrix); the clip baker applies it.
        // restBoneMatrices[boneIndex] = the member target's rest matrix in the space of rig.sourcePrefab's root.
        public static bool TryBuild(RigAsset rig, ResolvedMergeGroup resolvedGroup, Mesh target, out Matrix4x4[] restBoneMatrices, out string failureReason)
        {
            restBoneMatrices = null;
            failureReason = string.Empty;
            if (rig == null || rig.sourcePrefab == null || resolvedGroup == null || target == null)
            {
                failureReason = "The merge group needs a rig with a source prefab and a target mesh.";
                return false;
            }

            Transform root = rig.sourcePrefab.transform;
            int memberCount = resolvedGroup.memberTargetIndices.Count;
            Matrix4x4[] boneMatrices = new Matrix4x4[memberCount];
            for (int boneIndex = 0; boneIndex < memberCount; boneIndex++)
            {
                int targetIndex = resolvedGroup.memberTargetIndices[boneIndex];
                if (targetIndex < 0 || targetIndex >= rig.targets.Count)
                {
                    failureReason = "Member target index " + targetIndex + " is not a target of the rig.";
                    return false;
                }
                string targetPath = rig.targets[targetIndex].sourceNodePath;
                Transform targetNode = PrefabAuthoringBridge.ResolveByPath(root, targetPath);
                if (targetNode == null)
                {
                    failureReason = "Member target '" + rig.targets[targetIndex].displayName + "' has no node at '" + targetPath + "'.";
                    return false;
                }
                boneMatrices[boneIndex] = root.worldToLocalMatrix * targetNode.localToWorldMatrix;
            }

            List<Vector3> positions = new List<Vector3>();
            List<Vector3> normals = new List<Vector3>();
            List<Vector2> uvs = new List<Vector2>();
            List<Vector4> boneIndexChannel = new List<Vector4>();
            List<Vector4> boneWeightChannel = new List<Vector4>();
            List<Vector4> colourRegionChannel = new List<Vector4>();
            bool hasColourRegions = resolvedGroup.group != null && resolvedGroup.group.colourRegions != null
                && resolvedGroup.group.colourRegions.Count > 0;
            List<int> triangles = new List<int>();

            for (int pieceIndex = 0; pieceIndex < resolvedGroup.pieces.Count; pieceIndex++)
            {
                ResolvedMergePiece piece = resolvedGroup.pieces[pieceIndex];
                Transform pieceNode = PrefabAuthoringBridge.ResolveByPath(root, piece.nodePath);
                if (pieceNode == null)
                {
                    failureReason = "Piece '" + piece.nodePath + "' was not found under the rig's source prefab.";
                    return false;
                }
                MeshFilter meshFilter = pieceNode.GetComponent<MeshFilter>();
                Mesh pieceMesh = meshFilter != null ? meshFilter.sharedMesh : null;
                if (pieceMesh == null)
                {
                    failureReason = "Piece '" + piece.nodePath + "' has no mesh.";
                    return false;
                }
                int boneIndex = resolvedGroup.memberTargetIndices.IndexOf(piece.boneTargetIndex);
                if (boneIndex < 0)
                {
                    failureReason = "Piece '" + piece.nodePath + "' rides a target that is not a member of the group.";
                    return false;
                }

                Matrix4x4 pieceRest = root.worldToLocalMatrix * pieceNode.localToWorldMatrix;
                bool flipWinding = pieceRest.determinant < 0f;
                Vector3[] pieceVertices;
                Vector3[] pieceNormals;
                Vector2[] pieceUvs;
                int[] pieceTriangles;
                ReadPieceMesh(pieceMesh, out pieceVertices, out pieceNormals, out pieceUvs, out pieceTriangles);
                if (pieceVertices.Length == 0)
                {
                    failureReason = "Piece '" + piece.nodePath + "' has a mesh with no vertices.";
                    return false;
                }
                int firstVertex = positions.Count;
                for (int vertexIndex = 0; vertexIndex < pieceVertices.Length; vertexIndex++)
                {
                    positions.Add(pieceRest.MultiplyPoint3x4(pieceVertices[vertexIndex]));
                    normals.Add(pieceNormals.Length == pieceVertices.Length
                        ? pieceRest.MultiplyVector(pieceNormals[vertexIndex]).normalized
                        : Vector3.back);
                    uvs.Add(pieceUvs.Length == pieceVertices.Length ? pieceUvs[vertexIndex] : Vector2.zero);
                    boneIndexChannel.Add(new Vector4(boneIndex, 0f, 0f, 0f));
                    boneWeightChannel.Add(new Vector4(1f, 0f, 0f, 0f));
                    colourRegionChannel.Add(new Vector4(piece.colourRegionIndex, 0f, 0f, 0f));
                }

                for (int triangleStart = 0; triangleStart + 2 < pieceTriangles.Length; triangleStart += 3)
                {
                    triangles.Add(firstVertex + pieceTriangles[triangleStart]);
                    triangles.Add(firstVertex + pieceTriangles[flipWinding ? triangleStart + 2 : triangleStart + 1]);
                    triangles.Add(firstVertex + pieceTriangles[flipWinding ? triangleStart + 1 : triangleStart + 2]);
                }
            }

            target.Clear();
            target.indexFormat = positions.Count > 65535 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
            target.SetVertices(positions);
            target.SetNormals(normals);
            target.SetUVs(0, uvs);
            target.SetUVs(1, boneIndexChannel);
            target.SetUVs(2, boneWeightChannel);
            // UV3.x names the colour region; a shader reads it to pick that region's colour. Absent = one colour.
            if (hasColourRegions)
            {
                target.SetUVs(3, colourRegionChannel);
            }
            target.SetTriangles(triangles, 0);
            target.RecalculateBounds();

            restBoneMatrices = boneMatrices;
            return true;
        }
    }
}
