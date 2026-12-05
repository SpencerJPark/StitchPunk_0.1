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
    public const string EdgeTuftsChildName = "EdgeTufts";
    public const string EdgeTuftsMeshName = "EdgeTuftsMesh";
    const int TuftLayerCount = 5;
    static readonly string[] TuftLayerNames = { "Dirt", "Grass", "Forest", "Stone", "Special1" };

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

    public static void ApplySurfaceChildren(TerrainTile tile, Mesh tileMesh, TerrainSurfaceTileBuild build, bool persist)
    {
        Mesh tallWallColliderMesh = build.tallWallColliderMesh;
        TerraceTileAssembly.RemoveTerraceChildren(tile, persist);
        Material wallMaterial = TerraceTileAssembly.GetOrCreateWallMaterial();
        BindDrawnFormation(wallMaterial);
        TerraceTileAssembly.ApplyWallsChild(tile, tileMesh, wallMaterial, persist);
        ApplyEdgeTuftsChild(tile, build, persist);
        ApplyTransitionStripsChild(tile, build, persist);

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

    const string DrawnFormationAtlasPath = "Assets/Textures/Terrain/CliffFormations/CliffFormation_Drawn.png";

    // The drawn block formation (Tools/terrain_edge_mock/rock_block_formation.py) is laid out like the mesh relief map; binding it switches the wall shader to it.
    public static void BindDrawnFormation(Material wallMaterial)
    {
        if (wallMaterial == null || !wallMaterial.HasProperty("_FormationAtlas"))
            return;
        EnsureLinearMaskImport(DrawnFormationAtlasPath, 4096, TextureWrapMode.Repeat, TextureWrapMode.Clamp);
        Texture2D formationAtlas = AssetDatabase.LoadAssetAtPath<Texture2D>(DrawnFormationAtlasPath);
        EnsureLinearMaskImport(TransitionStripAtlasPath, 4096, TextureWrapMode.Repeat, TextureWrapMode.Clamp);
        Texture2D capEdgeAtlas = AssetDatabase.LoadAssetAtPath<Texture2D>(TransitionStripAtlasPath);
        bool capEdgeBound = !wallMaterial.HasProperty("_CapEdgeAtlas") || wallMaterial.GetTexture("_CapEdgeAtlas") == capEdgeAtlas;
        if (capEdgeBound && wallMaterial.GetTexture("_FormationAtlas") == formationAtlas && wallMaterial.GetFloat("_DrawnFormation") == (formationAtlas != null ? 1f : 0f))
            return;
        if (wallMaterial.HasProperty("_CapEdgeAtlas")) wallMaterial.SetTexture("_CapEdgeAtlas", capEdgeAtlas);
        wallMaterial.SetTexture("_FormationAtlas", formationAtlas);
        wallMaterial.SetFloat("_DrawnFormation", formationAtlas != null ? 1f : 0f);
        EditorUtility.SetDirty(wallMaterial);
    }

    public static void EnsureLinearMaskImport(string texturePath, int maxTextureSize, TextureWrapMode wrapModeU, TextureWrapMode wrapModeV)
    {
        TextureImporter importer = AssetImporter.GetAtPath(texturePath) as TextureImporter;
        if (importer == null)
            return;
        bool differs = importer.sRGBTexture || importer.alphaIsTransparency || importer.maxTextureSize != maxTextureSize
            || importer.wrapModeU != wrapModeU || importer.wrapModeV != wrapModeV || importer.filterMode != FilterMode.Trilinear
            || importer.textureCompression != TextureImporterCompression.Uncompressed || !importer.mipmapEnabled || importer.anisoLevel != 8;
        if (!differs)
            return;
        importer.sRGBTexture = false;
        importer.alphaIsTransparency = false;
        importer.maxTextureSize = maxTextureSize;
        importer.wrapModeU = wrapModeU;
        importer.wrapModeV = wrapModeV;
        importer.filterMode = FilterMode.Trilinear;
        importer.textureCompression = TextureImporterCompression.Uncompressed;
        importer.mipmapEnabled = true;
        importer.anisoLevel = 8;
        importer.SaveAndReimport();
    }

    public static void RemoveSurfaceChildren(TerrainTile tile, bool persist)
    {
        if (tile == null)
            return;
        RemoveWallColliderChild(tile, tile.transform.Find(WallColliderChildName), persist);
        RemoveEdgeTuftsChild(tile, tile.transform.Find(EdgeTuftsChildName), persist);
        RemoveTransitionStripsChild(tile, tile.transform.Find(TransitionStripsChildName), persist);
    }

    public const string TransitionStripsChildName = "CliffTransitionStrips";
    public const string TransitionStripsMeshName = "CliffTransitionStripsMesh";
    const string TransitionStripMaterialPath = TerraceTileAssembly.MaterialFolder + "/M_CliffTransitionStrip.mat";
    const string TransitionStripAtlasPath = "Assets/Textures/Terrain/CapEdges/CliffTransition_Drawn.png";

    static void RemoveTransitionStripsChild(TerrainTile tile, Transform stripChild, bool persist)
    {
        if (stripChild != null)
            TerraceTileAssembly.DestroyChildAndMeshes(stripChild.gameObject, persist);
        if (persist)
            TerraceTileAssembly.RemoveSubAssetByName(tile.tileData, TransitionStripsMeshName);
    }

    static void ApplyTransitionStripsChild(TerrainTile tile, TerrainSurfaceTileBuild build, bool persist)
    {
        Transform existingChild = tile.transform.Find(TransitionStripsChildName);
        Material stripMaterial = build.transitionStripMesh != null ? GetOrCreateTransitionStripMaterial() : null;
        if (build.transitionStripMesh == null || stripMaterial == null)
        {
            RemoveTransitionStripsChild(tile, existingChild, persist);
            return;
        }

        Transform child = existingChild != null ? existingChild : TerraceTileAssembly.CreateChild(tile.transform, TransitionStripsChildName);
        child.gameObject.layer = 0;
        MeshFilter filter = TerraceTileAssembly.GetOrAdd<MeshFilter>(child.gameObject);
        MeshRenderer meshRenderer = TerraceTileAssembly.GetOrAdd<MeshRenderer>(child.gameObject);
        filter.sharedMesh = TerraceTileAssembly.ResolveMeshForChild(tile, filter.sharedMesh, build.transitionStripMesh, TransitionStripsMeshName, persist);
        meshRenderer.sharedMaterial = stripMaterial;
        meshRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        meshRenderer.receiveShadows = true;
    }

    static Material GetOrCreateTransitionStripMaterial()
    {
        EnsureLinearMaskImport(TransitionStripAtlasPath, 4096, TextureWrapMode.Repeat, TextureWrapMode.Clamp);
        Texture2D stripAtlas = AssetDatabase.LoadAssetAtPath<Texture2D>(TransitionStripAtlasPath);
        Material material = AssetDatabase.LoadAssetAtPath<Material>(TransitionStripMaterialPath);
        if (material == null)
        {
            Shader stripShader = Shader.Find("Painted/CliffTransitionStrip");
            if (stripShader == null)
            {
                Debug.LogWarning("Shader 'Painted/CliffTransitionStrip' not found; cliff transition strips skipped.");
                return null;
            }
            material = new Material(stripShader);
            material.SetTexture("_StripAtlas", stripAtlas);
            AssetDatabase.CreateAsset(material, TransitionStripMaterialPath);
            return material;
        }
        if (material.GetTexture("_StripAtlas") != stripAtlas)
        {
            material.SetTexture("_StripAtlas", stripAtlas);
            EditorUtility.SetDirty(material);
        }
        // In a world with no grade preset the skirt takes the wall material's own face colour, so the foot is always the wall's rock.
        Material wallMaterial = TerraceTileAssembly.GetOrCreateWallMaterial();
        if (wallMaterial != null && wallMaterial.HasProperty("_FaceColour") && material.GetColor("_LipColour") != wallMaterial.GetColor("_FaceColour"))
        {
            material.SetColor("_LipColour", wallMaterial.GetColor("_FaceColour"));
            EditorUtility.SetDirty(material);
        }
        return material;
    }

    static void RemoveEdgeTuftsChild(TerrainTile tile, Transform tuftChild, bool persist)
    {
        if (tuftChild != null)
            TerraceTileAssembly.DestroyChildAndMeshes(tuftChild.gameObject, persist);
        if (persist)
            TerraceTileAssembly.RemoveSubAssetByName(tile.tileData, EdgeTuftsMeshName);
    }

    static void ApplyEdgeTuftsChild(TerrainTile tile, TerrainSurfaceTileBuild build, bool persist)
    {
        Transform existingChild = tile.transform.Find(EdgeTuftsChildName);
        Material[] layerMaterials = new Material[TuftLayerCount];
        Mesh tuftMesh = BuildEdgeTuftMesh(tile, build, layerMaterials);
        if (tuftMesh == null)
        {
            RemoveEdgeTuftsChild(tile, existingChild, persist);
            return;
        }

        Transform child = existingChild != null ? existingChild : TerraceTileAssembly.CreateChild(tile.transform, EdgeTuftsChildName);
        child.gameObject.layer = 0;
        MeshFilter filter = TerraceTileAssembly.GetOrAdd<MeshFilter>(child.gameObject);
        MeshRenderer meshRenderer = TerraceTileAssembly.GetOrAdd<MeshRenderer>(child.gameObject);
        filter.sharedMesh = TerraceTileAssembly.ResolveMeshForChild(tile, filter.sharedMesh, tuftMesh, EdgeTuftsMeshName, persist);

        List<Material> usedMaterials = new List<Material>();
        for (int layerIndex = 0; layerIndex < TuftLayerCount; layerIndex++)
        {
            if (layerMaterials[layerIndex] != null)
                usedMaterials.Add(layerMaterials[layerIndex]);
        }
        meshRenderer.sharedMaterials = usedMaterials.ToArray();
        meshRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
        meshRenderer.receiveShadows = true;
    }

    // Placement puts cards on the flat outline; the wall mesh bulges by lean + relief, which would bury them.
    static float3 ShiftCardCornerOntoWallSurface(float3 corner, bool isFoot, TerrainSurfaceWallEdge wallEdge, float2 tangent, float wallHeightMetres)
    {
        float heightAboveFootMetres = Mathf.Clamp(corner.y - wallEdge.footHeightMetres + TerrainSurfaceTileMeshBuilder.WallOverlapMetres, 0f, wallHeightMetres);
        float alongMetres = math.dot(corner.xz, tangent);
        float shiftMetres = TerrainRockReliefMap.CappedOutwardReliefMetres(alongMetres, heightAboveFootMetres, wallHeightMetres);
        if (!isFoot)
            shiftMetres += TerrainRockReliefMap.LeanOutwardMetres(heightAboveFootMetres, wallHeightMetres);
        float2 shiftedXZ = corner.xz + wallEdge.lowerNormal * shiftMetres;
        return new float3(shiftedXZ.x, corner.y, shiftedXZ.y);
    }

    // layerMaterialsOut gets a material per layer that has cards; the mesh's submeshes follow the same layer order.
    static Mesh BuildEdgeTuftMesh(TerrainTile tile, TerrainSurfaceTileBuild build, Material[] layerMaterialsOut)
    {
        if (tile.palette == null || build == null || build.wallEdges == null || build.wallEdges.Count == 0)
            return null;

        byte[] layerOfTexel = ReadCompositeLayerPerTexel(tile, out int resolution);
        if (layerOfTexel == null)
            return null;

        uint seed = unchecked((uint)(tile.tileCoordinate.x * 73856093) ^ (uint)(tile.tileCoordinate.y * 19349663)) | 1u;
        List<TerrainEdgeTuftCard>[] cardsByLayer = new List<TerrainEdgeTuftCard>[TuftLayerCount];
        bool anyCardPlaced = false;
        for (int placementLayerIndex = 0; placementLayerIndex < TuftLayerCount; placementLayerIndex++)
        {
            TerrainPaletteLayer paletteLayer = tile.palette.GetLayer(placementLayerIndex);
            if (paletteLayer.edgeTuftAtlas == null)
                continue;

            float sizeScale = paletteLayer.edgeTuftSizeScale > 0f ? paletteLayer.edgeTuftSizeScale : 1f;
            TerrainEdgeTuftSettings layerSettings = TerrainEdgeTuftSettings.Default;
            layerSettings.rimHangMinMetres *= sizeScale;
            layerSettings.rimHangMaxMetres *= sizeScale;
            layerSettings.footRiseMinMetres *= sizeScale;
            layerSettings.footRiseMaxMetres *= sizeScale;
            layerSettings.cardWidthMinMetres *= sizeScale;
            layerSettings.cardWidthMaxMetres *= sizeScale;
            if (paletteLayer.edgeTuftCoverageMin > 0f)
                layerSettings.coverageMin = paletteLayer.edgeTuftCoverageMin;
            layerSettings.coverageMax = Mathf.Max(layerSettings.coverageMax, layerSettings.coverageMin);

            List<TerrainEdgeTuftCard> placedCards = new List<TerrainEdgeTuftCard>();
            List<TerrainSurfaceWallEdge> singleEdgeList = new List<TerrainSurfaceWallEdge>(1) { default };
            List<TerrainEdgeTuftCard> edgeCards = new List<TerrainEdgeTuftCard>();
            for (int edgeIndex = 0; edgeIndex < build.wallEdges.Count; edgeIndex++)
            {
                TerrainSurfaceWallEdge wallEdge = build.wallEdges[edgeIndex];
                singleEdgeList[0] = wallEdge;
                edgeCards.Clear();
                TerrainEdgeTuftPlacement.PlaceCards(singleEdgeList, seed, in layerSettings, edgeCards);
                float wallHeightMetres = wallEdge.rimHeightMetres - wallEdge.footHeightMetres + 2f * TerrainSurfaceTileMeshBuilder.WallOverlapMetres;
                float2 tangent = math.normalizesafe(wallEdge.end - wallEdge.start);
                for (int edgeCardIndex = 0; edgeCardIndex < edgeCards.Count; edgeCardIndex++)
                {
                    TerrainEdgeTuftCard card = edgeCards[edgeCardIndex];
                    card.bottomLeft = ShiftCardCornerOntoWallSurface(card.bottomLeft, card.isFoot, wallEdge, tangent, wallHeightMetres);
                    card.bottomRight = ShiftCardCornerOntoWallSurface(card.bottomRight, card.isFoot, wallEdge, tangent, wallHeightMetres);
                    card.topRight = ShiftCardCornerOntoWallSurface(card.topRight, card.isFoot, wallEdge, tangent, wallHeightMetres);
                    card.topLeft = ShiftCardCornerOntoWallSurface(card.topLeft, card.isFoot, wallEdge, tangent, wallHeightMetres);
                    placedCards.Add(card);
                }
            }
            for (int cardIndex = 0; cardIndex < placedCards.Count; cardIndex++)
            {
                if (LayerAtWorldPoint(tile, layerOfTexel, resolution, placedCards[cardIndex].layerSamplePointWorld) != placementLayerIndex)
                    continue;
                if (cardsByLayer[placementLayerIndex] == null)
                    cardsByLayer[placementLayerIndex] = new List<TerrainEdgeTuftCard>();
                cardsByLayer[placementLayerIndex].Add(placedCards[cardIndex]);
                anyCardPlaced = true;
            }
        }
        if (!anyCardPlaced)
            return null;

        float tileRootX = tile.tileCoordinate.x * TerrainTile.TileSizeMetres;
        float tileRootZ = tile.tileCoordinate.y * TerrainTile.TileSizeMetres;
        List<Vector3> positions = new List<Vector3>();
        List<Vector3> normals = new List<Vector3>();
        List<Vector2> cardUvs = new List<Vector2>();
        List<Vector2> variantUvs = new List<Vector2>();
        List<List<int>> indicesBySubmesh = new List<List<int>>();
        for (int layerIndex = 0; layerIndex < TuftLayerCount; layerIndex++)
        {
            List<TerrainEdgeTuftCard> layerCards = cardsByLayer[layerIndex];
            if (layerCards == null || layerCards.Count == 0)
                continue;

            List<int> submeshIndices = new List<int>(layerCards.Count * 6);
            for (int cardIndex = 0; cardIndex < layerCards.Count; cardIndex++)
            {
                TerrainEdgeTuftCard card = layerCards[cardIndex];
                int firstVertex = positions.Count;
                positions.Add(CardCornerToTileLocal(card.bottomLeft, tileRootX, tileRootZ));
                positions.Add(CardCornerToTileLocal(card.bottomRight, tileRootX, tileRootZ));
                positions.Add(CardCornerToTileLocal(card.topRight, tileRootX, tileRootZ));
                positions.Add(CardCornerToTileLocal(card.topLeft, tileRootX, tileRootZ));

                Vector3 tangent = (positions[firstVertex + 1] - positions[firstVertex]).normalized;
                Vector3 outward = Vector3.Cross(tangent, Vector3.up);
                for (int cornerIndex = 0; cornerIndex < 4; cornerIndex++)
                {
                    normals.Add(outward);
                    variantUvs.Add(new Vector2(card.variantIndex, card.isFoot ? 1f : 0f));
                }
                cardUvs.Add(new Vector2(0f, 0f));
                cardUvs.Add(new Vector2(1f, 0f));
                cardUvs.Add(new Vector2(1f, 1f));
                cardUvs.Add(new Vector2(0f, 1f));

                submeshIndices.Add(firstVertex);
                submeshIndices.Add(firstVertex + 3);
                submeshIndices.Add(firstVertex + 2);
                submeshIndices.Add(firstVertex);
                submeshIndices.Add(firstVertex + 2);
                submeshIndices.Add(firstVertex + 1);
            }
            indicesBySubmesh.Add(submeshIndices);
            layerMaterialsOut[layerIndex] = GetOrCreateEdgeTuftMaterial(tile.palette, layerIndex);
        }

        if (indicesBySubmesh.Count == 0)
            return null;

        Mesh mesh = new Mesh();
        mesh.indexFormat = positions.Count > 65535 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
        mesh.SetVertices(positions);
        mesh.SetNormals(normals);
        mesh.SetUVs(0, cardUvs);
        mesh.SetUVs(1, variantUvs);
        mesh.subMeshCount = indicesBySubmesh.Count;
        for (int submeshIndex = 0; submeshIndex < indicesBySubmesh.Count; submeshIndex++)
            mesh.SetTriangles(indicesBySubmesh[submeshIndex], submeshIndex);
        mesh.RecalculateBounds();
        return mesh;
    }

    static Vector3 CardCornerToTileLocal(float3 worldCorner, float tileRootX, float tileRootZ)
    {
        return new Vector3(worldCorner.x - tileRootX, worldCorner.y, worldCorner.z - tileRootZ);
    }

    static int LayerAtWorldPoint(TerrainTile tile, byte[] layerOfTexel, int resolution, float2 worldPoint)
    {
        float tileMinX = tile.tileCoordinate.x * TerrainTile.TileSizeMetres - TerrainTile.TileSizeMetres * 0.5f;
        float tileMinZ = tile.tileCoordinate.y * TerrainTile.TileSizeMetres - TerrainTile.TileSizeMetres * 0.5f;
        float texelsPerMetre = resolution / TerrainTile.TileSizeMetres;
        int texelX = Mathf.Clamp(Mathf.FloorToInt((worldPoint.x - tileMinX) * texelsPerMetre), 0, resolution - 1);
        int texelY = Mathf.Clamp(Mathf.FloorToInt((worldPoint.y - tileMinZ) * texelsPerMetre), 0, resolution - 1);
        return layerOfTexel[texelY * resolution + texelX];
    }

    // Mirrors TerrainCompositor.Composite's layering; the composite itself is only stored as a signed-distance field.
    static byte[] ReadCompositeLayerPerTexel(TerrainTile tile, out int resolution)
    {
        resolution = 0;
        if (tile.tileData == null)
            return null;

        Vector2Int coordinate = tile.tileCoordinate;
        string baseMaskPath = tile.tileData.baseMask != null ? AssetDatabase.GetAssetPath(tile.tileData.baseMask) : null;
        if (string.IsNullOrEmpty(baseMaskPath))
            baseMaskPath = TerrainTileAssets.MaskPath(coordinate);
        if (!System.IO.File.Exists(baseMaskPath))
            return null;

        Color32[] baseMask = TerrainSplatCodec.ReadPng(baseMaskPath, out resolution);
        Color32[] paintOverlay = ReadSameResolutionPng(TerrainTileAssets.PaintOverlayPath(coordinate), resolution);
        Color32[] surfaceOverlay = ReadSameResolutionPng(TerrainTileAssets.SurfaceOverlayPath(coordinate), resolution);
        Color32[] roadMask = ReadSameResolutionPng(TerrainTileAssets.RoadMaskPath(coordinate), resolution);
        Color32[] areaMask = TerrainCompositor.ReadAreaMask(tile.tileData, resolution);
        Color32[] areaLayerColourByIndex = TerrainCompositor.AreaLayerColoursFor(tile.tileData);

        Color32[] composite = new Color32[resolution * resolution];
        TerrainCompositor.CompositeTexels(baseMask, areaMask, areaLayerColourByIndex, paintOverlay, surfaceOverlay, roadMask,
            resolution, new RectInt(0, 0, resolution, resolution), composite);

        byte[] layerOfTexel = new byte[composite.Length];
        for (int texelIndex = 0; texelIndex < composite.Length; texelIndex++)
        {
            Color32 texel = composite[texelIndex];
            // Special1 is white (r, g, b all set), so it must be tested before the single-channel layers.
            layerOfTexel[texelIndex] = (byte)(TerrainSplatCodec.IsSpecial1Texel(texel) ? 4 : texel.r > 0 ? 1 : texel.g > 0 ? 2 : texel.b > 0 ? 3 : 0);
        }
        return layerOfTexel;
    }

    static Color32[] ReadSameResolutionPng(string assetPath, int expectedResolution)
    {
        if (!System.IO.File.Exists(assetPath))
            return null;
        int sourceResolution;
        Color32[] pixels = TerrainSplatCodec.ReadPng(assetPath, out sourceResolution);
        return sourceResolution == expectedResolution ? pixels : null;
    }

    static Material GetOrCreateEdgeTuftMaterial(TerrainPalette palette, int layerIndex)
    {
        string paletteFolder = System.IO.Path.GetDirectoryName(AssetDatabase.GetAssetPath(palette)).Replace('\\', '/');
        string materialPath = paletteFolder + "/M_EdgeTufts_" + palette.name + "_" + TuftLayerNames[layerIndex] + ".mat";
        Texture2D atlas = palette.GetLayer(layerIndex).edgeTuftAtlas;

        Material material = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
        if (material == null)
        {
            Shader tuftShader = Shader.Find("Painted/EdgeTuft");
            if (tuftShader == null)
            {
                Debug.LogWarning("Shader 'Painted/EdgeTuft' not found; edge tufts skipped.");
                return null;
            }
            material = new Material(tuftShader);
            material.SetTexture("_TuftAtlas", atlas);
            AssetDatabase.CreateAsset(material, materialPath);
            return material;
        }

        if (material.GetTexture("_TuftAtlas") != atlas)
        {
            material.SetTexture("_TuftAtlas", atlas);
            EditorUtility.SetDirty(material);
        }
        return material;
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
