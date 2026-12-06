#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Turns a tile's height data into the mesh and MeshCollider the tile renders and collides with.
public static class TerrainTileBuilder
{
    public const string TerrainMeshName = "TerrainMesh";

    static bool lastBuildWasSurface;
    static TerrainSurfaceTileBuild lastSurfaceBuild;

    public static bool LastBuildWasSurface => lastBuildWasSurface;

    public static Mesh BuildMeshInMemory(TerrainTile tile)
    {
        TerrainTileData tileData = tile.tileData != null ? tile.tileData : TerrainTileAssets.EnsureTileData(tile);
        MakeTransformTerrainReady(tile);

        Mesh newMesh;
        if (TerrainSurfaceTileAssembly.TryBuildFieldForTile(tile, out TerrainSurfaceField surfaceField))
        {
            lastSurfaceBuild = TerrainSurfaceTileMeshBuilder.Build(tileData, surfaceField, TerrainTileCreator.GroundTopHeight);
            newMesh = lastSurfaceBuild.tileMesh;
            // Both meshes sit at the tile's root, so one matrix places them; the foot skirt must take the wall's tint or it reads as a second rock.
            TerrainGenerationProfile coveringProfile = TerrainGenerateTool.ProfileCoveringTile(tile.tileCoordinate);
            TerrainBiomeCliffTint.ApplyToMesh(newMesh, tile.transform.localToWorldMatrix, coveringProfile);
            TerrainBiomeCliffTint.ApplyToMesh(lastSurfaceBuild.transitionStripMesh, tile.transform.localToWorldMatrix, coveringProfile);
            lastBuildWasSurface = true;
        }
        else
        {
            lastBuildWasSurface = false;
            lastSurfaceBuild = null;
            newMesh = TerrainMeshBuilder.BuildTileMesh(
                tileData,
                1,
                LookUpNeighbourData,
                TerrainTileCreator.GroundTopHeight);
        }

        MeshFilter meshFilter = tile.GetComponent<MeshFilter>();
        if (meshFilter == null) meshFilter = tile.gameObject.AddComponent<MeshFilter>();

        Mesh existingMesh = meshFilter.sharedMesh;
        if (IsTerrainSubAssetOf(existingMesh, tile))
        {
            // CopySerialized left the GPU copy stale (old flat mesh kept drawing); the Mesh API re-uploads
            TerrainMeshCopy.CopyGeometryInto(newMesh, existingMesh);
            // the sub-asset lookup keys on the name, so keep it pinned
            existingMesh.name = TerrainMeshName;
            Object.DestroyImmediate(newMesh);
            ApplyOrRemoveTerraceChildren(tile, existingMesh, false);
            return existingMesh;
        }

        meshFilter.sharedMesh = newMesh;
        ApplyOrRemoveTerraceChildren(tile, newMesh, false);
        return newMesh;
    }

    static void ApplyOrRemoveTerraceChildren(TerrainTile tile, Mesh meshUsed, bool persist)
    {
        if (lastBuildWasSurface)
        {
            TerrainSurfaceTileAssembly.ApplySurfaceChildren(tile, meshUsed, lastSurfaceBuild, persist);
            return;
        }

        TerraceTileAssembly.RemoveTerraceChildren(tile, persist);
        TerrainSurfaceTileAssembly.RemoveSurfaceChildren(tile, persist);
    }

    public static void Rebuild(TerrainTile tile)
    {
        Mesh mesh = BuildMeshInMemory(tile);
        TerrainTileData tileData = tile.tileData != null ? tile.tileData : TerrainTileAssets.EnsureTileData(tile);
        MeshFilter meshFilter = tile.GetComponent<MeshFilter>();

        // A mesh that is not yet a sub-asset must be saved into the data asset or the subscene cannot bake it.
        if (!IsTerrainSubAssetOf(mesh, tile))
        {
            mesh.name = TerrainMeshName;
            Mesh persistedMesh = FindTerrainSubAsset(tile.tileCoordinate);
            if (persistedMesh == null)
            {
                AssetDatabase.AddObjectToAsset(mesh, tileData);
            }
            else if (persistedMesh != mesh)
            {
                TerrainMeshCopy.CopyGeometryInto(mesh, persistedMesh);
                Object.DestroyImmediate(mesh);
                mesh = persistedMesh;
            }
            meshFilter.sharedMesh = mesh;
        }

        EnsureMeshCollider(tile, mesh);
        ClearStaticBatching(tile.gameObject);
        ApplyOrRemoveTerraceChildren(tile, mesh, true);

        tileData.surfaceOffsetMetres = lastBuildWasSurface ? lastSurfaceBuild.surfaceOffsetMetres : null;
        tileData.BumpRevision();
        EditorUtility.SetDirty(tileData);
        EditorUtility.SetDirty(mesh);
        EditorUtility.SetDirty(tile);
        ApplyWallFieldTexture(tile, tileData);
        AssetDatabase.SaveAssetIfDirty(tileData);
        EditorSceneManager.MarkSceneDirty(tile.gameObject.scene);
    }

    const string WallFieldTextureName = "WallField";

    static void ApplyWallFieldTexture(TerrainTile tile, TerrainTileData tileData)
    {
        MeshRenderer tileRenderer = tile.GetComponent<MeshRenderer>();
        Material groundMaterial = tileRenderer != null ? tileRenderer.sharedMaterial : null;

        if (!lastBuildWasSurface || lastSurfaceBuild.wallFieldPixels == null)
        {
            if (groundMaterial != null && groundMaterial.HasProperty("_WallFieldBounds"))
            {
                groundMaterial.SetVector("_WallFieldBounds", Vector4.zero);
                groundMaterial.SetTexture("_WallFieldTex", null);
                EditorUtility.SetDirty(groundMaterial);
            }
            return;
        }

        int resolution = TerrainSurfaceTileMeshBuilder.WallFieldResolution;
        Texture2D texture = null;
        foreach (Object asset in AssetDatabase.LoadAllAssetsAtPath(AssetDatabase.GetAssetPath(tileData)))
        {
            Texture2D candidate = asset as Texture2D;
            if (candidate != null && candidate.name == WallFieldTextureName)
            {
                texture = candidate;
                break;
            }
        }

        if (texture == null)
        {
            texture = new Texture2D(resolution, resolution, TextureFormat.RGBAHalf, false, true);
            texture.name = WallFieldTextureName;
            texture.wrapMode = TextureWrapMode.Clamp;
            texture.filterMode = FilterMode.Bilinear;
            AssetDatabase.AddObjectToAsset(texture, tileData);
        }
        else if (texture.width != resolution || texture.height != resolution || texture.format != TextureFormat.RGBAHalf)
        {
            texture.Reinitialize(resolution, resolution, TextureFormat.RGBAHalf, false);
        }

        texture.SetPixels(lastSurfaceBuild.wallFieldPixels);
        texture.Apply(false, false);
        EditorUtility.SetDirty(texture);

        if (groundMaterial == null || !groundMaterial.HasProperty("_WallFieldTex")) return;
        Vector2 minCorner = tileData.WorldMinCorner();
        groundMaterial.SetTexture("_WallFieldTex", texture);
        groundMaterial.SetVector("_WallFieldBounds",
            new Vector4(minCorner.x, minCorner.y, TerrainTileData.TileSizeMetres, TerrainTileData.TileSizeMetres));
        EditorUtility.SetDirty(groundMaterial);
    }

    [MenuItem("Stitch Punk/Terrain/Dev/Rebuild Selected Tile Mesh")]
    static void RebuildSelectedTile()
    {
        TerrainTile tile = Selection.activeGameObject != null ? Selection.activeGameObject.GetComponent<TerrainTile>() : null;
        if (tile == null)
        {
            EditorUtility.DisplayDialog("Terrain", "Select a terrain tile.", "OK");
            return;
        }
        Rebuild(tile);
    }

    static TerrainTileData LookUpNeighbourData(Vector2Int coordinate)
    {
        TerrainTile neighbour = TerrainTileCreator.FindTileAt(coordinate);
        return neighbour != null ? neighbour.tileData : null;
    }

    static Mesh FindTerrainSubAsset(Vector2Int coordinate)
    {
        Object[] allAssets = AssetDatabase.LoadAllAssetsAtPath(TerrainTileAssets.TileDataPath(coordinate));
        foreach (Object asset in allAssets)
        {
            Mesh candidate = asset as Mesh;
            if (candidate != null && candidate.name == TerrainMeshName) return candidate;
        }
        return null;
    }

    static bool IsTerrainSubAssetOf(Mesh mesh, TerrainTile tile)
    {
        if (mesh == null || mesh.name != TerrainMeshName) return false;
        if (!AssetDatabase.Contains(mesh)) return false;
        return AssetDatabase.GetAssetPath(mesh) == TerrainTileAssets.TileDataPath(tile.tileCoordinate);
    }

    // Entities Graphics draws the tile. A static batch bakes the mesh into world space in Play, and the tile transform
    // is then applied a second time: every tile away from the origin drew at twice its position, off screen.
    public static void ClearStaticBatching(GameObject tileObject)
    {
        StaticEditorFlags flags = GameObjectUtility.GetStaticEditorFlags(tileObject);
        if ((flags & StaticEditorFlags.BatchingStatic) == 0) return;
        GameObjectUtility.SetStaticEditorFlags(tileObject, flags & ~StaticEditorFlags.BatchingStatic);
    }

    static void EnsureMeshCollider(TerrainTile tile, Mesh mesh)
    {
        foreach (Collider existingCollider in tile.GetComponents<Collider>())
            if (!(existingCollider is MeshCollider)) Object.DestroyImmediate(existingCollider);

        MeshCollider meshCollider = tile.GetComponent<MeshCollider>();
        if (meshCollider == null) meshCollider = tile.gameObject.AddComponent<MeshCollider>();
        meshCollider.sharedMesh = null;
        meshCollider.sharedMesh = mesh;
        meshCollider.convex = false;
    }

    // The adopted Ground cube carries a big scale; reset it without dragging children along.
    static void MakeTransformTerrainReady(TerrainTile tile)
    {
        Transform tileTransform = tile.transform;
        if (tileTransform.localScale == Vector3.one) return;

        List<Transform> children = new List<Transform>();
        List<Vector3> worldPositions = new List<Vector3>();
        List<Quaternion> worldRotations = new List<Quaternion>();
        List<Vector3> worldScales = new List<Vector3>();
        foreach (Transform child in tileTransform)
        {
            children.Add(child);
            worldPositions.Add(child.position);
            worldRotations.Add(child.rotation);
            worldScales.Add(child.lossyScale);
        }

        Vector2 centre = TerrainTile.CenterOfTile(tile.tileCoordinate);
        tileTransform.position = new Vector3(centre.x, 0f, centre.y);
        tileTransform.rotation = Quaternion.identity;
        tileTransform.localScale = Vector3.one;

        // With an identity parent, local scale equals the recorded lossy scale.
        for (int childIndex = 0; childIndex < children.Count; childIndex++)
        {
            children[childIndex].SetPositionAndRotation(worldPositions[childIndex], worldRotations[childIndex]);
            children[childIndex].localScale = worldScales[childIndex];
        }
    }
}
#endif
