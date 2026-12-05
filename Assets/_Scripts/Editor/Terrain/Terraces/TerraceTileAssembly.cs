#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

public static class TerraceTileAssembly
{
    public const string DressingChildName = "TerraceDressing";
    public const string RampChildPrefix = "TerraceRamp_";
    public const string DressingMeshName = "TerraceDressingMesh";
    public const string WallsChildName = "TerraceWalls";
    public const string WallsMeshName = "TerraceWallsMesh";
    public const string RampMeshNamePrefix = "TerraceRampMesh_";
    public const string MaterialFolder = "Assets/Materials/Terrain/Terraces";

    const string CliffShaderName = "Painted/CliffFace";
    const string FallbackCliffShaderName = "Painted/Cliff";
    const string WallTexturePath = "Assets/Textures/Terrain/GroundFills/T_Cliff.png";
    const string WallsLayerName = "Structures";
    static bool loggedMissingCliffFaceShader;

    public static Material GetOrCreateWallMaterial()
    {
        return GetOrCreateMaterial("M_CliffFace_Rock.mat", 0, 1, 0, 1, WallTexturePath, 2000, false);
    }

    static Material GetOrCreateMaterial(
        string fileName, int mode, int sourceBlend, int destinationBlend, int depthWrite,
        string surfaceTexturePath, int renderQueue, bool transparent)
    {
        string assetPath = MaterialFolder + "/" + fileName;
        Material existing = AssetDatabase.LoadAssetAtPath<Material>(assetPath);
        if (existing != null)
            return existing;

        Shader shader = Shader.Find(CliffShaderName);
        if (shader == null)
        {
            if (!loggedMissingCliffFaceShader)
            {
                loggedMissingCliffFaceShader = true;
                Debug.LogWarning("TerraceTileAssembly: shader '" + CliffShaderName + "' not found; falling back to '" + FallbackCliffShaderName + "'.");
            }
            shader = Shader.Find(FallbackCliffShaderName);
        }
        if (shader == null)
        {
            Debug.LogError("TerraceTileAssembly: shader '" + FallbackCliffShaderName + "' not found; terrace materials were not created.");
            return null;
        }

        EnsureMaterialFolderExists();
        Material material = new Material(shader);
        material.name = System.IO.Path.GetFileNameWithoutExtension(fileName);
        material.SetFloat("_Mode", mode);
        material.SetFloat("_SrcBlend", sourceBlend);
        material.SetFloat("_DstBlend", destinationBlend);
        material.SetFloat("_ZWrite", depthWrite);
        material.SetFloat("_Cull", 0f);
        if (surfaceTexturePath != null)
        {
            Texture surfaceTexture = AssetDatabase.LoadAssetAtPath<Texture>(surfaceTexturePath);
            if (surfaceTexture != null)
                material.SetTexture("_SurfaceTex", surfaceTexture);
        }
        material.renderQueue = renderQueue;
        if (transparent)
            material.SetOverrideTag("RenderType", "Transparent");

        AssetDatabase.CreateAsset(material, assetPath);
        return material;
    }

    static void EnsureMaterialFolderExists()
    {
        string[] segments = MaterialFolder.Split('/');
        string current = segments[0];
        for (int segmentIndex = 1; segmentIndex < segments.Length; segmentIndex++)
        {
            string next = current + "/" + segments[segmentIndex];
            if (!AssetDatabase.IsValidFolder(next))
                AssetDatabase.CreateFolder(current, segments[segmentIndex]);
            current = next;
        }
    }

    internal static void ApplyWallsChild(TerrainTile tile, Mesh tileMesh, Material wallMaterial, bool persist)
    {
        Transform existingChild = tile.transform.Find(WallsChildName);
        Mesh wallsMesh = BuildWallsMeshFromProfileSubMesh(tileMesh);
        if (wallsMesh == null)
        {
            if (existingChild != null)
                DestroyChildAndMeshes(existingChild.gameObject, persist);
            if (persist)
                RemoveSubAssetByName(tile.tileData, WallsMeshName);
            return;
        }

        Transform child = existingChild != null ? existingChild : CreateChild(tile.transform, WallsChildName);
        MeshFilter filter = GetOrAdd<MeshFilter>(child.gameObject);
        MeshRenderer meshRenderer = GetOrAdd<MeshRenderer>(child.gameObject);
        filter.sharedMesh = ResolveMeshForChild(tile, filter.sharedMesh, wallsMesh, WallsMeshName, persist);
        meshRenderer.sharedMaterials = new Material[] { wallMaterial };
        int structuresLayer = LayerMask.NameToLayer(WallsLayerName);
        if (structuresLayer < 0)
            Debug.LogWarning("TerraceTileAssembly: layer '" + WallsLayerName + "' does not exist; cliff walls stay off the outline mask.");
        else
            child.gameObject.layer = structuresLayer;
    }

    // Compacts submesh 1 of the combined tile mesh into a standalone single-submesh mesh, keeping the float4 uv0.
    static Mesh BuildWallsMeshFromProfileSubMesh(Mesh tileMesh)
    {
        if (tileMesh == null || tileMesh.subMeshCount < 2)
            return null;
        int[] profileIndices = tileMesh.GetTriangles(1);
        if (profileIndices.Length == 0)
            return null;

        Vector3[] tilePositions = tileMesh.vertices;
        Vector3[] tileNormals = tileMesh.normals;
        List<Vector4> tileUvs = new List<Vector4>();
        tileMesh.GetUVs(0, tileUvs);
        List<Vector4> tileUvs1 = new List<Vector4>();
        tileMesh.GetUVs(1, tileUvs1);
        // uv2.x carries the wall skin id (rock / earth bank); without it the wall shader reads an undefined channel.
        List<Vector4> tileUvs2 = new List<Vector4>();
        tileMesh.GetUVs(2, tileUvs2);
        bool hasNormals = tileNormals != null && tileNormals.Length == tilePositions.Length;
        bool hasUvs = tileUvs.Count == tilePositions.Length;
        bool hasUvs1 = tileUvs1.Count == tilePositions.Length;
        bool hasUvs2 = tileUvs2.Count == tilePositions.Length;
        // The per-vertex biome tint (TerrainBiomeCliffTint); absent in a world whose biomes leave their cliffs alone.
        Color32[] tileColours = tileMesh.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.Color) ? tileMesh.colors32 : null;
        bool hasColours = tileColours != null && tileColours.Length == tilePositions.Length;
        List<Color32> wallsColours = new List<Color32>();

        Dictionary<int, int> tileToWallsVertex = new Dictionary<int, int>();
        List<Vector3> wallsPositions = new List<Vector3>();
        List<Vector3> wallsNormals = new List<Vector3>();
        List<Vector4> wallsUvs = new List<Vector4>();
        List<Vector4> wallsUvs1 = new List<Vector4>();
        List<Vector4> wallsUvs2 = new List<Vector4>();
        int[] wallsIndices = new int[profileIndices.Length];
        for (int indexPosition = 0; indexPosition < profileIndices.Length; indexPosition++)
        {
            int tileVertex = profileIndices[indexPosition];
            if (!tileToWallsVertex.TryGetValue(tileVertex, out int wallsVertex))
            {
                wallsVertex = wallsPositions.Count;
                tileToWallsVertex.Add(tileVertex, wallsVertex);
                wallsPositions.Add(tilePositions[tileVertex]);
                wallsNormals.Add(hasNormals ? tileNormals[tileVertex] : Vector3.up);
                wallsUvs.Add(hasUvs ? tileUvs[tileVertex] : Vector4.zero);
                wallsUvs1.Add(hasUvs1 ? tileUvs1[tileVertex] : Vector4.zero);
                wallsUvs2.Add(hasUvs2 ? tileUvs2[tileVertex] : Vector4.zero);
                if (hasColours) wallsColours.Add(tileColours[tileVertex]);
            }
            wallsIndices[indexPosition] = wallsVertex;
        }

        Mesh wallsMesh = new Mesh();
        wallsMesh.indexFormat = wallsPositions.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16;
        wallsMesh.SetVertices(wallsPositions);
        wallsMesh.SetNormals(wallsNormals);
        wallsMesh.SetUVs(0, wallsUvs);
        wallsMesh.SetUVs(1, wallsUvs1);
        wallsMesh.SetUVs(2, wallsUvs2);
        if (hasColours) wallsMesh.SetColors(wallsColours);
        wallsMesh.SetTriangles(wallsIndices, 0);
        wallsMesh.RecalculateBounds();
        return wallsMesh;
    }

    internal static Mesh ResolveMeshForChild(TerrainTile tile, Mesh previousMesh, Mesh newMesh, string meshName, bool persist)
    {
        if (newMesh == null)
            return previousMesh;

        if (!persist)
        {
            if (previousMesh != null && !AssetDatabase.Contains(previousMesh))
                UnityEngine.Object.DestroyImmediate(previousMesh);
            newMesh.name = meshName;
            return newMesh;
        }

        Mesh persisted = FindSubAssetMesh(tile.tileData, meshName);
        if (persisted != null)
        {
            TerrainMeshCopy.CopyGeometryInto(newMesh, persisted);
            persisted.name = meshName;
            UnityEngine.Object.DestroyImmediate(newMesh);
        }
        else
        {
            persisted = newMesh;
            persisted.name = meshName;
            AssetDatabase.AddObjectToAsset(persisted, tile.tileData);
        }
        EditorUtility.SetDirty(persisted);
        return persisted;
    }

    static Mesh FindSubAssetMesh(TerrainTileData tileData, string meshName)
    {
        if (tileData == null)
            return null;

        UnityEngine.Object[] subAssets = AssetDatabase.LoadAllAssetsAtPath(AssetDatabase.GetAssetPath(tileData));
        for (int assetIndex = 0; assetIndex < subAssets.Length; assetIndex++)
        {
            Mesh mesh = subAssets[assetIndex] as Mesh;
            if (mesh != null && mesh.name == meshName)
                return mesh;
        }
        return null;
    }

    internal static void RemoveSubAssetByName(TerrainTileData tileData, string meshName)
    {
        Mesh stale = FindSubAssetMesh(tileData, meshName);
        if (stale == null)
            return;

        AssetDatabase.RemoveObjectFromAsset(stale);
        UnityEngine.Object.DestroyImmediate(stale);
    }

    static void RemoveStaleRampSubAssets(TerrainTileData tileData, int keepCount)
    {
        if (tileData == null)
            return;

        UnityEngine.Object[] subAssets = AssetDatabase.LoadAllAssetsAtPath(AssetDatabase.GetAssetPath(tileData));
        for (int assetIndex = 0; assetIndex < subAssets.Length; assetIndex++)
        {
            Mesh mesh = subAssets[assetIndex] as Mesh;
            if (mesh == null || !mesh.name.StartsWith(RampMeshNamePrefix, StringComparison.Ordinal))
                continue;

            int meshIndex;
            string suffix = mesh.name.Substring(RampMeshNamePrefix.Length);
            if (int.TryParse(suffix, out meshIndex) && meshIndex >= keepCount)
            {
                AssetDatabase.RemoveObjectFromAsset(mesh);
                UnityEngine.Object.DestroyImmediate(mesh);
            }
        }
    }

    static void RemoveRampChildrenFrom(TerrainTile tile, int keepCount, bool persist)
    {
        List<GameObject> doomed = new List<GameObject>();
        for (int childIndex = 0; childIndex < tile.transform.childCount; childIndex++)
        {
            Transform child = tile.transform.GetChild(childIndex);
            if (!child.name.StartsWith(RampChildPrefix, StringComparison.Ordinal))
                continue;

            int rampIndex;
            if (!int.TryParse(child.name.Substring(RampChildPrefix.Length), out rampIndex) || rampIndex >= keepCount)
                doomed.Add(child.gameObject);
        }
        for (int doomedIndex = 0; doomedIndex < doomed.Count; doomedIndex++)
            DestroyChildAndMeshes(doomed[doomedIndex], persist);

        if (persist)
            RemoveStaleRampSubAssets(tile.tileData, keepCount);
    }

    public static void RemoveTerraceChildren(TerrainTile tile, bool persist)
    {
        if (tile == null)
            return;

        Transform dressing = tile.transform.Find(DressingChildName);
        if (dressing != null)
            DestroyChildAndMeshes(dressing.gameObject, persist);

        Transform walls = tile.transform.Find(WallsChildName);
        if (walls != null)
            DestroyChildAndMeshes(walls.gameObject, persist);

        RemoveRampChildrenFrom(tile, 0, persist);

        if (persist)
        {
            RemoveSubAssetByName(tile.tileData, DressingMeshName);
            RemoveSubAssetByName(tile.tileData, WallsMeshName);
        }

        MeshRenderer tileRenderer = tile.GetComponent<MeshRenderer>();
        if (tileRenderer != null && tileRenderer.sharedMaterials.Length > 1)
            tileRenderer.sharedMaterials = new Material[] { tileRenderer.sharedMaterials[0] };
    }

    internal static void DestroyChildAndMeshes(GameObject child, bool persist)
    {
        MeshFilter filter = child.GetComponent<MeshFilter>();
        if (filter != null && filter.sharedMesh != null && !AssetDatabase.Contains(filter.sharedMesh))
            UnityEngine.Object.DestroyImmediate(filter.sharedMesh);
        UnityEngine.Object.DestroyImmediate(child);
    }

    internal static Transform CreateChild(Transform parent, string childName)
    {
        GameObject childObject = new GameObject(childName);
        childObject.transform.SetParent(parent, false);
        childObject.transform.localPosition = Vector3.zero;
        childObject.transform.localRotation = Quaternion.identity;
        childObject.transform.localScale = Vector3.one;
        return childObject.transform;
    }

    internal static ComponentType GetOrAdd<ComponentType>(GameObject target) where ComponentType : Component
    {
        ComponentType existing = target.GetComponent<ComponentType>();
        return existing != null ? existing : target.AddComponent<ComponentType>();
    }
}
#endif
