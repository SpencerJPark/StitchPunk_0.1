using System.Collections.Generic;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
public class BuildGridOverlayPresenter : MonoBehaviour
{
    private const float CELL_INSET_FRACTION = 0.92f;
    private const int VERTICES_PER_QUAD = 4;

    [SerializeField] private Material overlayMaterial;
    [SerializeField] private Color freeColor = new Color(1f, 1f, 1f, 0.18f);
    [SerializeField] private Color blockedColor = new Color(1f, 0.2f, 0.1f, 0.55f);
    [SerializeField] private Color outsideZoneColor = new Color(0f, 0f, 0f, 0.15f);
    [SerializeField] private Color footprintValidColor = new Color(0.2f, 1f, 0.3f, 0.85f);
    [SerializeField] private Color footprintBlockedColor = new Color(1f, 0.15f, 0.1f, 0.85f);
    [SerializeField] private Color zoneEdgeColor = new Color(1f, 0.75f, 0f, 0.8f);

    private readonly List<Vector3> vertices = new List<Vector3>();
    private readonly List<Color32> colours = new List<Color32>();
    private readonly List<int> triangles = new List<int>();

    private EntityQuery playerQuery;
    private World queryWorld;
    private Mesh overlayMesh;
    private MeshRenderer meshRenderer;

    private void Awake()
    {
        // Vertices are authored in world space, so this object must stay at identity.
        transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        transform.localScale = Vector3.one;

        overlayMesh = new Mesh { name = "BuildGridOverlay" };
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
        if (!TryGetPlayerEntity(out EntityManager entityManager, out Entity playerEntity))
        {
            meshRenderer.enabled = false;
            return;
        }

        if (!IsBuildModeOpen(entityManager, playerEntity))
        {
            meshRenderer.enabled = false;
            return;
        }

        PlayerBuildMode buildMode = entityManager.GetComponentData<PlayerBuildMode>(playerEntity);
        BuildPreview preview = entityManager.GetComponentData<BuildPreview>(playerEntity);

        vertices.Clear();
        colours.Clear();
        triangles.Clear();

        if (preview.hasPreview)
        {
            DynamicBuffer<BuildOverlayCell> overlayCells = entityManager.GetBuffer<BuildOverlayCell>(playerEntity, true);
            AppendCellQuads(preview, overlayCells);
        }

        AppendZoneRing(buildMode.campCentre);
        UploadMesh();
        meshRenderer.enabled = true;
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

    private void AppendCellQuads(BuildPreview preview, DynamicBuffer<BuildOverlayCell> overlayCells)
    {
        int windowCells = preview.overlayWindowCells;
        if (windowCells <= 0 || overlayCells.Length < windowCells * windowCells)
            return;

        float cellSize = ConstGameData.Building.CELL_SIZE_METRES;
        float halfExtent = cellSize * CELL_INSET_FRACTION * 0.5f;

        for (int cellZ = 0; cellZ < windowCells; cellZ++)
        {
            for (int cellX = 0; cellX < windowCells; cellX++)
            {
                BuildOverlayCell overlayCell = overlayCells[cellZ * windowCells + cellX];
                Vector3 centre = new Vector3(
                    (preview.overlayOriginCell.x + cellX) * cellSize,
                    overlayCell.groundHeight + ConstGameData.Building.OVERLAY_HEIGHT_OFFSET_METRES,
                    (preview.overlayOriginCell.y + cellZ) * cellSize);
                AppendQuad(
                    centre + new Vector3(-halfExtent, 0f, -halfExtent),
                    centre + new Vector3(-halfExtent, 0f, halfExtent),
                    centre + new Vector3(halfExtent, 0f, halfExtent),
                    centre + new Vector3(halfExtent, 0f, -halfExtent),
                    ColourForState(overlayCell.state));
            }
        }
    }

    // Flat ring at the camp's height; following terrain is out of scope.
    private void AppendZoneRing(float3 campCentre)
    {
        int segmentCount = ConstGameData.Building.ZONE_EDGE_SEGMENT_COUNT;
        float halfWidth = ConstGameData.Building.ZONE_EDGE_LINE_WIDTH_METRES * 0.5f;
        float innerRadius = ConstGameData.Building.CAMP_ZONE_RADIUS_METRES - halfWidth;
        float outerRadius = ConstGameData.Building.CAMP_ZONE_RADIUS_METRES + halfWidth;
        float height = campCentre.y + ConstGameData.Building.OVERLAY_HEIGHT_OFFSET_METRES;
        Color32 ringColour = zoneEdgeColor;

        for (int segment = 0; segment < segmentCount; segment++)
        {
            float startAngle = segment * Mathf.PI * 2f / segmentCount;
            float endAngle = (segment + 1) * Mathf.PI * 2f / segmentCount;
            AppendQuad(
                RingPoint(campCentre, innerRadius, startAngle, height),
                RingPoint(campCentre, innerRadius, endAngle, height),
                RingPoint(campCentre, outerRadius, endAngle, height),
                RingPoint(campCentre, outerRadius, startAngle, height),
                ringColour);
        }
    }

    private static Vector3 RingPoint(float3 campCentre, float radius, float angle, float height)
    {
        return new Vector3(campCentre.x + Mathf.Cos(angle) * radius, height, campCentre.z + Mathf.Sin(angle) * radius);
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

    private Color32 ColourForState(BuildCellState state)
    {
        switch (state)
        {
            case BuildCellState.Blocked:
                return WithMinimumAlpha(blockedColor, ConstGameData.Building.OVERLAY_BLOCKED_MINIMUM_ALPHA);
            case BuildCellState.OutsideZone:
                return outsideZoneColor;
            case BuildCellState.FootprintValid:
                return WithMinimumAlpha(footprintValidColor, ConstGameData.Building.OVERLAY_FOOTPRINT_MINIMUM_ALPHA);
            case BuildCellState.FootprintBlocked:
                return WithMinimumAlpha(footprintBlockedColor, ConstGameData.Building.OVERLAY_FOOTPRINT_MINIMUM_ALPHA);
            default:
                return WithMinimumAlpha(freeColor, ConstGameData.Building.OVERLAY_FREE_MINIMUM_ALPHA);
        }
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
