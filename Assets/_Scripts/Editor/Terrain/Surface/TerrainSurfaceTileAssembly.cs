#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using Unity.Mathematics;
using UnityEditor;
using UnityEngine;

public static class TerrainSurfaceTileAssembly
{
    public const string WallColliderChildName = "CliffWallColliders";
    public const string WallColliderMeshName = "CliffWallColliderMesh";
    public const string WallColliderLayerName = "PathfindingWalls";
    public const float FieldMarginMetres = 12f;

    public static List<TerrainPlateau> FindLoadedPlateaus()
    {
        TerrainPlateau[] found = UnityEngine.Object.FindObjectsByType<TerrainPlateau>(FindObjectsInactive.Exclude);
        List<TerrainPlateau> plateaus = new List<TerrainPlateau>(found.Length);
        for (int plateauIndex = 0; plateauIndex < found.Length; plateauIndex++)
        {
            if (found[plateauIndex].enabled)
                plateaus.Add(found[plateauIndex]);
        }

        plateaus.Sort(ComparePlateausByStableKey);
        return plateaus;
    }

    static int ComparePlateausByStableKey(TerrainPlateau left, TerrainPlateau right)
    {
        int scenePathOrder = string.CompareOrdinal(left.gameObject.scene.path, right.gameObject.scene.path);
        if (scenePathOrder != 0)
            return scenePathOrder;
        return string.CompareOrdinal(HierarchyPathOf(left.transform), HierarchyPathOf(right.transform));
    }

    static string HierarchyPathOf(Transform target)
    {
        string path = target.name;
        Transform current = target.parent;
        while (current != null)
        {
            path = current.name + "/" + path;
            current = current.parent;
        }
        return path;
    }

    public static bool TryBuildFieldForTile(TerrainTile tile, out TerrainSurfaceField field)
    {
        field = null;
        List<TerrainPlateau> plateaus = FindLoadedPlateaus();
        if (plateaus.Count == 0)
            return false;

        List<TerrainSurfacePlateauInput> plateauInputs = new List<TerrainSurfacePlateauInput>();
        List<TerrainSurfaceRampInput> rampInputs = new List<TerrainSurfaceRampInput>();
        TerrainPlateau.CollectSurfaceInputs(plateaus, plateauInputs, rampInputs);

        Vector2 tileCentre = TerrainTile.CenterOfTile(tile.tileCoordinate);
        float halfTile = TerrainTile.TileSizeMetres * 0.5f;
        float2 tileMin = new float2(tileCentre.x - halfTile, tileCentre.y - halfTile);
        float2 tileMax = new float2(tileCentre.x + halfTile, tileCentre.y + halfTile);

        TerrainSurfaceField candidate = TerrainSurfaceField.BuildForRect(plateauInputs, rampInputs, tileMin, tileMax, FieldMarginMetres);
        for (int plateauIndex = 0; plateauIndex < candidate.PlateauCount; plateauIndex++)
        {
            if (candidate.IsPlateauActive(plateauIndex))
            {
                field = candidate;
                return true;
            }
        }
        return false;
    }

    public static void ApplySurfaceChildren(TerrainTile tile, Mesh tileMesh, Mesh tallWallColliderMesh, bool persist)
    {
        TerraceTileAssembly.RemoveTerraceChildren(tile, persist);
        TerraceTileAssembly.ApplyWallsChild(tile, tileMesh, TerraceTileAssembly.GetOrCreateWallMaterial(), persist);

        Transform colliderChild = tile.transform.Find(WallColliderChildName);
        if (tallWallColliderMesh == null)
        {
            RemoveWallColliderChild(tile, colliderChild, persist);
            return;
        }

        if (colliderChild == null)
            colliderChild = TerraceTileAssembly.CreateChild(tile.transform, WallColliderChildName);

        int wallLayer = LayerMask.NameToLayer(WallColliderLayerName);
        if (wallLayer < 0)
            Debug.LogWarning("Layer '" + WallColliderLayerName + "' is missing; cliff wall colliders stay on the default layer.");
        else
            colliderChild.gameObject.layer = wallLayer;
        colliderChild.gameObject.isStatic = true;

        MeshCollider wallCollider = TerraceTileAssembly.GetOrAdd<MeshCollider>(colliderChild.gameObject);
        wallCollider.convex = false;
        Mesh previousMesh = wallCollider.sharedMesh;
        wallCollider.sharedMesh = null;
        wallCollider.sharedMesh = TerraceTileAssembly.ResolveMeshForChild(tile, previousMesh, tallWallColliderMesh, WallColliderMeshName, persist);
    }

    public static void RemoveSurfaceChildren(TerrainTile tile, bool persist)
    {
        if (tile == null)
            return;
        RemoveWallColliderChild(tile, tile.transform.Find(WallColliderChildName), persist);
    }

    static void RemoveWallColliderChild(TerrainTile tile, Transform colliderChild, bool persist)
    {
        if (colliderChild != null)
        {
            MeshCollider wallCollider = colliderChild.GetComponent<MeshCollider>();
            if (wallCollider != null && wallCollider.sharedMesh != null && !AssetDatabase.Contains(wallCollider.sharedMesh))
                UnityEngine.Object.DestroyImmediate(wallCollider.sharedMesh);
            TerraceTileAssembly.DestroyChildAndMeshes(colliderChild.gameObject, persist);
        }

        if (persist)
            TerraceTileAssembly.RemoveSubAssetByName(tile.tileData, WallColliderMeshName);
    }
}
#endif
