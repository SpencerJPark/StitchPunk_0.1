using System.Collections.Generic;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
public class BuildGridOverlayPresenter : MonoBehaviour
{
    private const int VERTICES_PER_QUAD = 4;
    private const int NEVER_DRAWN_VERSION = -1;

    [SerializeField] private Material overlayMaterial;
    [SerializeField] private Color footprintValidColor = new Color(0.2f, 1f, 0.3f, 0.85f);
    [SerializeField] private Color footprintBlockedColor = new Color(1f, 0.15f, 0.1f, 0.85f);
    [SerializeField] private Color zoneEdgeColor = new Color(1f, 0.75f, 0f, 0.8f);
    [SerializeField] private Color gridLineColor = new Color(1f, 1f, 1f, 0.18f);

    private readonly List<Vector3> vertices = new List<Vector3>();
    private readonly List<Color32> colours = new List<Color32>();
    private readonly List<int> triangles = new List<int>();
    private readonly List<BuildPreviewFootprintCell> lastDrawnFootprint = new List<BuildPreviewFootprintCell>();

    private EntityQuery playerQuery;
    private World queryWorld;
    private Mesh overlayMesh;
    private MeshRenderer meshRenderer;

    private int lastDrawnCornerHeightsVersion = NEVER_DRAWN_VERSION;
    private int2 lastDrawnZoneCentreCell;
    private bool lastDrawnHasPreview;

    private void Awake()
    {
        // Vertices are authored in world space, so this object must stay at identity.
        transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        transform.localScale = Vector3.one;

        overlayMesh = new Mesh { name = "BuildGridOverlay" };
        overlayMesh.indexFormat = IndexFormat.UInt32;
        overlayMesh.MarkDynamic();
        GetComponent<MeshFilter>().sharedMesh = overlayMesh;

        meshRenderer = GetComponent<MeshRenderer>();
        meshRenderer.sharedMaterial = overlayMaterial != null ? overlayMaterial : CreateFallbackMaterial();
        meshRenderer.enabled = false;
    }

    private void OnDestroy()
    {
        if (overlayMesh != null)
            Destroy(overlayMesh);
    }

    private void LateUpdate()
    {
        if (!TryGetPlayerEntity(out EntityManager entityManager, out Entity playerEntity)
            || !IsBuildModeOpen(entityManager, playerEntity))
        {
            HideOverlay();
            return;
        }

        BuildPreview preview = entityManager.GetComponentData<BuildPreview>(playerEntity);
        DynamicBuffer<BuildGridCornerHeight> cornerHeights = entityManager.GetBuffer<BuildGridCornerHeight>(playerEntity, true);
        DynamicBuffer<BuildPreviewFootprintCell> footprintCells = entityManager.GetBuffer<BuildPreviewFootprintCell>(playerEntity, true);

        int halfSizeCells = ConstGameData.Building.CAMP_ZONE_HALF_SIZE_CELLS;
        int cornersPerSide = BuildGridMath.ZoneCornersPerSide(halfSizeCells);
        if (!preview.hasCornerHeights || cornerHeights.Length != cornersPerSide * cornersPerSide)
        {
            HideOverlay();
            return;
        }

        if (HasDrawnStateChanged(preview, footprintCells))
        {
            RebuildMesh(preview, cornerHeights, footprintCells, halfSizeCells, cornersPerSide);
            RememberDrawnState(preview, footprintCells);
        }

        meshRenderer.enabled = true;
    }

    private void HideOverlay()
    {
        meshRenderer.enabled = false;
        // Forces a rebuild when build mode reopens, since the mesh may be stale by then.
        lastDrawnCornerHeightsVersion = NEVER_DRAWN_VERSION;
    }

    private bool HasDrawnStateChanged(BuildPreview preview, DynamicBuffer<BuildPreviewFootprintCell> footprintCells)
    {
        if (preview.cornerHeightsVersion != lastDrawnCornerHeightsVersion
            || !preview.zoneCentreCell.Equals(lastDrawnZoneCentreCell)
            || preview.hasPreview != lastDrawnHasPreview
            || footprintCells.Length != lastDrawnFootprint.Count)
            return true;

        for (int footprintIndex = 0; footprintIndex < footprintCells.Length; footprintIndex++)
        {
            BuildPreviewFootprintCell current = footprintCells[footprintIndex];
            BuildPreviewFootprintCell previous = lastDrawnFootprint[footprintIndex];
            if (!current.cell.Equals(previous.cell) || current.isValid != previous.isValid)
                return true;
        }

        return false;
    }

    private void RememberDrawnState(BuildPreview preview, DynamicBuffer<BuildPreviewFootprintCell> footprintCells)
    {
        lastDrawnCornerHeightsVersion = preview.cornerHeightsVersion;
        lastDrawnZoneCentreCell = preview.zoneCentreCell;
        lastDrawnHasPreview = preview.hasPreview;
        lastDrawnFootprint.Clear();
        for (int footprintIndex = 0; footprintIndex < footprintCells.Length; footprintIndex++)
        {
            lastDrawnFootprint.Add(footprintCells[footprintIndex]);
        }
    }

    private void RebuildMesh(
        BuildPreview preview,
        DynamicBuffer<BuildGridCornerHeight> cornerHeights,
        DynamicBuffer<BuildPreviewFootprintCell> footprintCells,
        int halfSizeCells,
        int cornersPerSide)
    {
        vertices.Clear();
        colours.Clear();
        triangles.Clear();

        AppendGridLines(preview, cornerHeights, halfSizeCells, cornersPerSide);
        if (preview.hasPreview)
            AppendFootprint(preview, cornerHeights, footprintCells, halfSizeCells);

        UploadMesh();
    }

    private void AppendGridLines(
        BuildPreview preview,
        DynamicBuffer<BuildGridCornerHeight> cornerHeights,
        int halfSizeCells,
        int cornersPerSide)
    {
        float cellSize = ConstGameData.Building.CELL_SIZE_METRES;
        float heightOffset = ConstGameData.Building.OVERLAY_HEIGHT_OFFSET_METRES;
        float outlineHalfWidth = ConstGameData.Building.ZONE_EDGE_LINE_WIDTH_METRES * 0.5f;
        float gridHalfWidth = ConstGameData.Building.GRID_LINE_WIDTH_METRES * 0.5f;
        Color32 outlineColour = zoneEdgeColor;
        Color32 gridColour = gridLineColor;
        int lastCornerIndex = cornersPerSide - 1;

        for (int cornerZ = 0; cornerZ < cornersPerSide; cornerZ++)
        {
            for (int cornerX = 0; cornerX < cornersPerSide; cornerX++)
            {
                int2 startCorner = new int2(cornerX, cornerZ);
                Vector3 startPosition = ZoneCornerPosition(startCorner, preview, cornerHeights, halfSizeCells, cellSize, heightOffset);

                if (cornerX < lastCornerIndex)
                {
                    Vector3 endPosition = ZoneCornerPosition(new int2(cornerX + 1, cornerZ), preview, cornerHeights, halfSizeCells, cellSize, heightOffset);
                    bool isOutline = cornerZ == 0 || cornerZ == lastCornerIndex;
                    AppendDrapedSegment(startPosition, endPosition, true, isOutline ? outlineHalfWidth : gridHalfWidth, isOutline ? outlineColour : gridColour);
                }

                if (cornerZ < lastCornerIndex)
                {
                    Vector3 endPosition = ZoneCornerPosition(new int2(cornerX, cornerZ + 1), preview, cornerHeights, halfSizeCells, cellSize, heightOffset);
                    bool isOutline = cornerX == 0 || cornerX == lastCornerIndex;
                    AppendDrapedSegment(startPosition, endPosition, false, isOutline ? outlineHalfWidth : gridHalfWidth, isOutline ? outlineColour : gridColour);
                }
            }
        }
    }

    private static Vector3 ZoneCornerPosition(
        int2 cornerCoordinate,
        BuildPreview preview,
        DynamicBuffer<BuildGridCornerHeight> cornerHeights,
        int halfSizeCells,
        float cellSize,
        float heightOffset)
    {
        float cornerHeight = cornerHeights[BuildGridMath.ZoneCornerIndex(cornerCoordinate, halfSizeCells)].height;
        return BuildGridMath.ZoneCornerWorldPosition(cornerCoordinate, preview.zoneCentreCell, halfSizeCells, cellSize, cornerHeight + heightOffset);
    }

    private void AppendFootprint(
        BuildPreview preview,
        DynamicBuffer<BuildGridCornerHeight> cornerHeights,
        DynamicBuffer<BuildPreviewFootprintCell> footprintCells,
        int halfSizeCells)
    {
        float cellSize = ConstGameData.Building.CELL_SIZE_METRES;
        float halfCell = cellSize * 0.5f;
        float heightOffset = ConstGameData.Building.OVERLAY_HEIGHT_OFFSET_METRES;
        Color32 validColour = WithMinimumAlpha(footprintValidColor, ConstGameData.Building.OVERLAY_FOOTPRINT_MINIMUM_ALPHA);
        Color32 blockedColour = WithMinimumAlpha(footprintBlockedColor, ConstGameData.Building.OVERLAY_FOOTPRINT_MINIMUM_ALPHA);

        for (int footprintIndex = 0; footprintIndex < footprintCells.Length; footprintIndex++)
        {
            BuildPreviewFootprintCell footprintCell = footprintCells[footprintIndex];
            float minX = footprintCell.cell.x * cellSize - halfCell;
            float maxX = footprintCell.cell.x * cellSize + halfCell;
            float minZ = footprintCell.cell.y * cellSize - halfCell;
            float maxZ = footprintCell.cell.y * cellSize + halfCell;

            // Cells outside the zone have no cached corners, so they fall back to their own ground height.
            float heightMinXMinZ = footprintCell.groundHeight + heightOffset;
            float heightMinXMaxZ = heightMinXMinZ;
            float heightMaxXMaxZ = heightMinXMinZ;
            float heightMaxXMinZ = heightMinXMinZ;
            if (BuildGridMath.TryGetCellCornerIndices(footprintCell.cell, preview.zoneCentreCell, halfSizeCells, out int4 cornerIndices))
            {
                heightMinXMinZ = cornerHeights[cornerIndices.x].height + heightOffset;
                heightMinXMaxZ = cornerHeights[cornerIndices.y].height + heightOffset;
                heightMaxXMaxZ = cornerHeights[cornerIndices.z].height + heightOffset;
                heightMaxXMinZ = cornerHeights[cornerIndices.w].height + heightOffset;
            }

            AppendQuad(
                new Vector3(minX, heightMinXMinZ, minZ),
                new Vector3(minX, heightMinXMaxZ, maxZ),
                new Vector3(maxX, heightMaxXMaxZ, maxZ),
                new Vector3(maxX, heightMaxXMinZ, minZ),
                footprintCell.isValid ? validColour : blockedColour);
        }
    }

    // A thin quad between two corners; end has the larger x (runsAlongX) or the larger z.
    private void AppendDrapedSegment(Vector3 start, Vector3 end, bool runsAlongX, float halfWidth, Color32 colour)
    {
        if (runsAlongX)
        {
            Vector3 sideways = new Vector3(0f, 0f, halfWidth);
            AppendQuad(start - sideways, start + sideways, end + sideways, end - sideways, colour);
        }
        else
        {
            Vector3 sideways = new Vector3(halfWidth, 0f, 0f);
            AppendQuad(start - sideways, end - sideways, end + sideways, start + sideways, colour);
        }
    }

    private bool TryGetPlayerEntity(out EntityManager entityManager, out Entity playerEntity)
    {
        entityManager = default;
        playerEntity = Entity.Null;

        World world = World.DefaultGameObjectInjectionWorld;
        if (world == null || !world.IsCreated)
            return false;

        if (queryWorld != world)
        {
            queryWorld = world;
            playerQuery = world.EntityManager.CreateEntityQuery(ComponentType.ReadOnly<Player>());
        }

        if (playerQuery.IsEmptyIgnoreFilter)
            return false;

        entityManager = world.EntityManager;
        playerEntity = playerQuery.GetSingletonEntity();
        return true;
    }

    private static bool IsBuildModeOpen(EntityManager entityManager, Entity playerEntity)
    {
        return entityManager.HasComponent<PlayerBuildMode>(playerEntity)
            && entityManager.IsComponentEnabled<PlayerBuildMode>(playerEntity)
            && entityManager.HasComponent<BuildPreview>(playerEntity);
    }

    // Corners are given so the quad faces up (+Y) when viewed with this winding.
    private void AppendQuad(Vector3 cornerA, Vector3 cornerB, Vector3 cornerC, Vector3 cornerD, Color32 colour)
    {
        int firstIndex = vertices.Count;
        vertices.Add(cornerA);
        vertices.Add(cornerB);
        vertices.Add(cornerC);
        vertices.Add(cornerD);
        for (int corner = 0; corner < VERTICES_PER_QUAD; corner++)
        {
            colours.Add(colour);
        }

        triangles.Add(firstIndex);
        triangles.Add(firstIndex + 1);
        triangles.Add(firstIndex + 2);
        triangles.Add(firstIndex);
        triangles.Add(firstIndex + 2);
        triangles.Add(firstIndex + 3);
    }

    private void UploadMesh()
    {
        overlayMesh.Clear();
        overlayMesh.SetVertices(vertices);
        overlayMesh.SetColors(colours);
        overlayMesh.SetTriangles(triangles, 0);
        overlayMesh.RecalculateBounds();
    }

    // Alpha floors: the scene instance carries its own serialized colours, so code defaults alone would not make the footprint read.
    private static Color WithMinimumAlpha(Color colour, float minimumAlpha)
    {
        colour.a = Mathf.Max(colour.a, minimumAlpha);
        return colour;
    }

    private static Material CreateFallbackMaterial()
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (shader == null)
            return new Material(Shader.Find("Sprites/Default"));

        Material material = new Material(shader);
        material.SetFloat("_Surface", 1f);
        material.SetFloat("_Blend", 0f);
        // Setting _Surface alone leaves the opaque blend state: the cells drew solid white (2026-12-15 play check).
        material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
        material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
        material.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
        material.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
        material.SetFloat("_ZWrite", 0f);
        material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        material.renderQueue = (int)RenderQueue.Transparent;
        return material;
    }
}
