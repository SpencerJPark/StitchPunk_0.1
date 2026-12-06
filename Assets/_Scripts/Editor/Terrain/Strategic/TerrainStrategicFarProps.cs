#if UNITY_EDITOR
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

public static class TerrainStrategicFarProps
{
    public const string FarPropsRootName = "FarViewProps";

    // Smallest size, in metres along its largest side, that still reads from the far camera (887 m away, 20 degree lens: 4 m is about 14 pixels).
    public const float MinimumLargestSideMetres = 4f;

    // The coarse ground already carries these, or they are too small to read from far away.
    private static readonly HashSet<string> ShadersLeftToTheCoarseGround = new HashSet<string>
    {
        "Painted/Ground",
        "Painted/CliffFace",
        "Painted/Cliff",
        "Painted/CliffTransitionStrip",
        "Painted/CliffEdgeRibbon",
        "Painted/Decal",
        "Painted/EdgeTuft",
        "Painted/Grass",
        "Painted/Card",
    };

    public static int AddFarPropsToChunkScene(Scene chunkScene, Vector2 chunkMinMetres, float chunkSizeMetres, IReadOnlyDictionary<Vector2Int, TerrainTile> tilesInOpenScene)
    {
        GameObject farPropsRoot = new GameObject(FarPropsRootName);
        SceneManager.MoveGameObjectToScene(farPropsRoot, chunkScene);

        int copiedCount = 0;
        Dictionary<string, int> copiedPerShader = new Dictionary<string, int>();
        foreach (TerrainTile tile in tilesInOpenScene.Values)
        {
            if (tile == null) continue;
            Vector2 tileCenter = TerrainTile.CenterOfTile(tile.tileCoordinate);
            bool insideChunk = tileCenter.x >= chunkMinMetres.x && tileCenter.x < chunkMinMetres.x + chunkSizeMetres
                && tileCenter.y >= chunkMinMetres.y && tileCenter.y < chunkMinMetres.y + chunkSizeMetres;
            if (!insideChunk) continue;

            foreach (GameObject sceneRoot in tile.gameObject.scene.GetRootGameObjects())
            {
                foreach (MeshRenderer sourceRenderer in sceneRoot.GetComponentsInChildren<MeshRenderer>(false))
                {
                    if (!IsFarReadable(sourceRenderer, tile)) continue;
                    CopyRendererUnderRoot(sourceRenderer, farPropsRoot.transform, tile.tileCoordinate);
                    copiedCount++;
                    string shaderName = FirstMaterial(sourceRenderer).shader.name;
                    int previousCount;
                    copiedPerShader.TryGetValue(shaderName, out previousCount);
                    copiedPerShader[shaderName] = previousCount + 1;
                }
            }
        }

        StringBuilder perShaderSummary = new StringBuilder();
        foreach (KeyValuePair<string, int> shaderCount in copiedPerShader)
        {
            if (perShaderSummary.Length > 0) perShaderSummary.Append(", ");
            perShaderSummary.Append(shaderCount.Key).Append(" x").Append(shaderCount.Value);
        }
        Debug.Log("[Terrain] Far-view props: " + copiedCount + " copied into " + chunkScene.name + " (" + perShaderSummary + ")");
        return copiedCount;
    }

    private static Material FirstMaterial(MeshRenderer renderer)
    {
        foreach (Material material in renderer.sharedMaterials)
        {
            if (material != null) return material;
        }
        return null;
    }

    private static bool IsFarReadable(MeshRenderer renderer, TerrainTile owningTile)
    {
        if (!renderer.enabled) return false;
        if (renderer.GetComponent<TerrainTile>() != null) return false;
        // A stump stays hidden until its tree is cut; a far copy has no system hiding it and would stand beside every tree.
        HarvestedNodeVisualPartAuthoring harvestedPart = renderer.GetComponent<HarvestedNodeVisualPartAuthoring>();
        if (harvestedPart != null && harvestedPart.showWhenStump) return false;
        MeshFilter meshFilter = renderer.GetComponent<MeshFilter>();
        if (meshFilter == null || meshFilter.sharedMesh == null) return false;
        Material firstMaterial = FirstMaterial(renderer);
        if (firstMaterial == null || firstMaterial.shader == null) return false;
        if (ShadersLeftToTheCoarseGround.Contains(firstMaterial.shader.name)) return false;
        Vector3 size = renderer.bounds.size;
        return Mathf.Max(size.x, size.y, size.z) >= MinimumLargestSideMetres;
    }

    private static void CopyRendererUnderRoot(MeshRenderer sourceRenderer, Transform farPropsRoot, Vector2Int owningTileCoordinate)
    {
        GameObject copy = new GameObject(sourceRenderer.gameObject.name);
        copy.transform.SetParent(farPropsRoot, false);
        copy.transform.position = sourceRenderer.transform.position;
        copy.transform.rotation = sourceRenderer.transform.rotation;
        copy.transform.localScale = sourceRenderer.transform.lossyScale;

        MeshFilter copiedFilter = copy.AddComponent<MeshFilter>();
        copiedFilter.sharedMesh = sourceRenderer.GetComponent<MeshFilter>().sharedMesh;
        MeshRenderer copiedRenderer = copy.AddComponent<MeshRenderer>();
        copiedRenderer.sharedMaterials = sourceRenderer.sharedMaterials;
        copiedRenderer.shadowCastingMode = sourceRenderer.shadowCastingMode;
        copiedRenderer.receiveShadows = sourceRenderer.receiveShadows;

        FarViewPropAuthoring authoring = copy.AddComponent<FarViewPropAuthoring>();
        authoring.tileCoordinate = owningTileCoordinate;
    }
}
#endif
