using System.Collections.Generic;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;
using UnityEngine;
using UnityEngine.Rendering;

// Draws the wires between buildings (CampPower_System.md), and while the wire tool is out a marker on everything that takes a wire and the
// one being strung. One mesh, uploaded again only when what it shows changes. Comes up on its own after scene load.
public class PowerWirePresenter : MonoBehaviour
{
    private const int PiecesPerWire = 14;
    private const float WidthScaleWhileBuilding = 2.6f; // the build camera is far away

    private static readonly Color32 WireColour = new Color32(38, 30, 28, 255);
    private static readonly Color32 WireColourWhileBuilding = new Color32(235, 190, 90, 255);
    private static readonly Color32 MarkerColour = new Color32(120, 220, 255, 220);
    private static readonly Color32 GoodColour = new Color32(90, 255, 120, 255);
    private static readonly Color32 BadColour = new Color32(255, 80, 60, 255);
    private static readonly Color32 TakeOffColour = new Color32(255, 200, 70, 255);

    private readonly List<Vector3> vertices = new List<Vector3>();
    private readonly List<Color32> colours = new List<Color32>();
    private readonly List<int> triangles = new List<int>();

    private Mesh wireMesh;
    private MeshRenderer meshRenderer;
    private World cachedWorld;
    private EntityQuery wireQuery;
    private EntityQuery nodeQuery;
    private EntityQuery toolQuery;
    private int drawnSignature;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        GameObject presenterObject = new GameObject("PowerWirePresenter");
        presenterObject.AddComponent<PowerWirePresenter>();
        DontDestroyOnLoad(presenterObject);
    }

    private void Awake()
    {
        wireMesh = new Mesh { name = "PowerWires", indexFormat = IndexFormat.UInt32 };
        wireMesh.MarkDynamic();
        gameObject.AddComponent<MeshFilter>().sharedMesh = wireMesh;
        meshRenderer = gameObject.AddComponent<MeshRenderer>();
        meshRenderer.sharedMaterial = OverlayMaterials.CreateVertexColoured();
        meshRenderer.shadowCastingMode = ShadowCastingMode.Off;
    }

    private void OnDestroy()
    {
        if (wireMesh != null) Destroy(wireMesh);
    }

    private void LateUpdate()
    {
        World world = World.DefaultGameObjectInjectionWorld;
        if (world == null || !world.IsCreated)
        {
            meshRenderer.enabled = false;
            return;
        }
        EntityManager entityManager = world.EntityManager;
        if (world != cachedWorld)
        {
            cachedWorld = world;
            wireQuery = entityManager.CreateEntityQuery(ComponentType.ReadOnly<PowerWire>());
            nodeQuery = entityManager.CreateEntityQuery(ComponentType.ReadOnly<PowerNode>(), ComponentType.ReadOnly<LocalTransform>());
            toolQuery = entityManager.CreateEntityQuery(ComponentType.ReadOnly<PlayerWireTool>());
        }

        PlayerWireTool tool = default;
        float3 campCentre = default;
        if (toolQuery.TryGetSingletonEntity<PlayerWireTool>(out Entity playerEntity))
        {
            tool = entityManager.GetComponentData<PlayerWireTool>(playerEntity);
            campCentre = entityManager.GetComponentData<PlayerBuildMode>(playerEntity).campCentre;
        }

        bool hasSomethingToDraw = tool.isActive || !wireQuery.IsEmptyIgnoreFilter;
        meshRenderer.enabled = hasSomethingToDraw;
        if (!hasSomethingToDraw) return;

        vertices.Clear();
        colours.Clear();
        triangles.Clear();
        NativeArray<PowerWire> wires = wireQuery.ToComponentDataArray<PowerWire>(Allocator.Temp);
        for (int wireIndex = 0; wireIndex < wires.Length; wireIndex++)
        {
            if (TryGetAttachPoint(entityManager, wires[wireIndex].firstNode, out Vector3 firstPoint)
                && TryGetAttachPoint(entityManager, wires[wireIndex].secondNode, out Vector3 secondPoint))
                AppendWire(firstPoint, secondPoint, tool.isActive ? WireColourWhileBuilding : WireColour, tool.isActive ? WidthScaleWhileBuilding : 1f);
        }
        wires.Dispose();
        if (tool.isActive) AppendTool(entityManager, in tool, campCentre);

        int signature = vertices.Count;
        for (int vertexIndex = 0; vertexIndex < vertices.Count; vertexIndex += 4)
            signature = signature * 31 + vertices[vertexIndex].GetHashCode() + colours[vertexIndex].GetHashCode();
        if (signature == drawnSignature) return;
        drawnSignature = signature;
        wireMesh.Clear();
        wireMesh.SetVertices(vertices);
        wireMesh.SetColors(colours);
        wireMesh.SetTriangles(triangles, 0);
        wireMesh.RecalculateBounds();
    }

    private void AppendTool(EntityManager entityManager, in PlayerWireTool tool, float3 campCentre)
    {
        NativeArray<Entity> nodeEntities = nodeQuery.ToEntityArray(Allocator.Temp);
        for (int nodeIndex = 0; nodeIndex < nodeEntities.Length; nodeIndex++)
        {
            Entity nodeEntity = nodeEntities[nodeIndex];
            if (!CampStorage.IsInCamp(campCentre, entityManager.GetComponentData<LocalTransform>(nodeEntity).Position)
                || !TryGetAttachPoint(entityManager, nodeEntity, out Vector3 attachPoint)) continue;
            bool isPointedAt = nodeEntity == tool.hoveredNode || nodeEntity == tool.startNode;
            AppendMarker(attachPoint, ConstGameData.Power.WIRE_MARKER_SIZE_METRES * (isPointedAt ? 1.6f : 1f), isPointedAt ? GoodColour : MarkerColour);
        }
        nodeEntities.Dispose();

        if (tool.startNode == Entity.Null || tool.startNode == tool.hoveredNode
            || !TryGetAttachPoint(entityManager, tool.startNode, out Vector3 startPoint)) return;
        if (!TryGetAttachPoint(entityManager, tool.hoveredNode, out Vector3 endPoint)) endPoint = (Vector3)tool.pointerPosition + Vector3.up;
        Color32 colour = tool.problem == WireProblem.TooFar ? BadColour : tool.wouldRemoveWire ? TakeOffColour : GoodColour;
        AppendWire(startPoint, endPoint, colour, WidthScaleWhileBuilding);
    }

    private static bool TryGetAttachPoint(EntityManager entityManager, Entity nodeEntity, out Vector3 attachPoint)
    {
        attachPoint = default;
        if (!entityManager.Exists(nodeEntity) || !entityManager.HasComponent<PowerNode>(nodeEntity) || !entityManager.HasComponent<LocalTransform>(nodeEntity)) return false;
        attachPoint = entityManager.GetComponentData<LocalTransform>(nodeEntity).TransformPoint(entityManager.GetComponentData<PowerNode>(nodeEntity).wireAttachOffset);
        return true;
    }

    // Two crossed ribbons along a hanging curve, so it reads from any side without turning with the camera.
    private void AppendWire(Vector3 start, Vector3 end, Color32 colour, float widthScale)
    {
        Vector3 along = end - start;
        Vector3 sideways = Vector3.Cross(Vector3.up, along).normalized;
        if (sideways == Vector3.zero) sideways = Vector3.right;
        float halfWidth = ConstGameData.Power.WIRE_WIDTH_METRES * widthScale * 0.5f;
        float sagMetres = along.magnitude * ConstGameData.Power.WIRE_SAG_SHARE_OF_LENGTH;
        Vector3 previousPoint = start;
        for (int pieceIndex = 1; pieceIndex <= PiecesPerWire; pieceIndex++)
        {
            float fraction = pieceIndex / (float)PiecesPerWire;
            Vector3 point = Vector3.Lerp(start, end, fraction) + Vector3.down * (sagMetres * 4f * fraction * (1f - fraction));
            AppendQuad(previousPoint, point, sideways * halfWidth, colour);
            AppendQuad(previousPoint, point, Vector3.up * halfWidth, colour);
            previousPoint = point;
        }
    }

    private void AppendMarker(Vector3 centre, float size, Color32 colour)
    {
        float halfSize = size * 0.5f;
        AppendQuad(centre + Vector3.down * halfSize, centre + Vector3.up * halfSize, Vector3.right * halfSize, colour);
        AppendQuad(centre + Vector3.down * halfSize, centre + Vector3.up * halfSize, Vector3.forward * halfSize, colour);
        AppendQuad(centre + Vector3.back * halfSize, centre + Vector3.forward * halfSize, Vector3.right * halfSize, colour);
    }

    // Both faces: the material hides back faces.
    private void AppendQuad(Vector3 start, Vector3 end, Vector3 halfWidth, Color32 colour)
    {
        int firstIndex = vertices.Count;
        vertices.Add(start - halfWidth);
        vertices.Add(start + halfWidth);
        vertices.Add(end + halfWidth);
        vertices.Add(end - halfWidth);
        for (int cornerIndex = 0; cornerIndex < 4; cornerIndex++) colours.Add(colour);
        for (int cornerIndex = 1; cornerIndex < 3; cornerIndex++)
        {
            triangles.Add(firstIndex);
            triangles.Add(firstIndex + cornerIndex);
            triangles.Add(firstIndex + cornerIndex + 1);
            triangles.Add(firstIndex);
            triangles.Add(firstIndex + cornerIndex + 1);
            triangles.Add(firstIndex + cornerIndex);
        }
    }
}
