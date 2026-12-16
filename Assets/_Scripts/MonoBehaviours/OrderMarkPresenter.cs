using System.Collections.Generic;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;
using UnityEngine;
using UnityEngine.UIElements;

// Orders and threats shown in the world instead of as text lines (OpenWorldSlice OS-D18): a squad-coloured ring and a word where units
// were sent, and an arrow at the screen edge toward raiders that are out of view. Comes up on its own after scene load.
public class OrderMarkPresenter : MonoBehaviour
{
    private const float SortingOrder = 43f;
    private static readonly Color ThreatColor = new Color(1f, 0.25f, 0.2f, 0.95f);

    private sealed class MarkView
    {
        public LineRenderer ring;
        public Label label;
    }

    private readonly List<MarkView> markViews = new List<MarkView>();
    private UIDocument hudDocument;
    private VisualElement layer;
    private VisualElement threatArrow;
    private Label threatLabel;
    private Material ringMaterial;
    private World cachedWorld;
    private EntityQuery raiderQuery;
    private EntityQuery playerQuery;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        if (FindFirstObjectByType<OrderMarkPresenter>() != null)
            return;
        GameObject presenterObject = new GameObject("OrderMarkPresenter");
        presenterObject.AddComponent<OrderMarkPresenter>();
        DontDestroyOnLoad(presenterObject);
    }

    private void Awake()
    {
        ringMaterial = new Material(Shader.Find("Sprites/Default"));
    }

    private void LateUpdate()
    {
        World world = World.DefaultGameObjectInjectionWorld;
        Camera mainCamera = Camera.main;
        if (world == null || !world.IsCreated || mainCamera == null || !EnsureLayer())
        {
            HideMarksFrom(0);
            return;
        }
        if (world != cachedWorld)
        {
            cachedWorld = world;
            raiderQuery = world.EntityManager.CreateEntityQuery(ComponentType.ReadOnly<RaidAttacker>(), ComponentType.ReadOnly<LocalTransform>());
            playerQuery = world.EntityManager.CreateEntityQuery(ComponentType.ReadOnly<Player>(), ComponentType.ReadOnly<LocalTransform>());
        }

        OrderMarks.Refresh(world.EntityManager, Time.realtimeSinceStartup);
        for (int markIndex = 0; markIndex < OrderMarks.Active.Count; markIndex++)
            ShowMark(GetMarkView(markIndex), OrderMarks.Active[markIndex], mainCamera);
        HideMarksFrom(OrderMarks.Active.Count);
        ShowThreat(world.EntityManager, mainCamera);
    }

    private void ShowMark(MarkView markView, OrderMarks.Mark mark, Camera mainCamera)
    {
        int segments = ConstGameData.Markers.COMMAND_TARGET_RING_SEGMENTS;
        float height = mark.position.y + ConstGameData.Markers.COMMAND_TARGET_RING_GROUND_LIFT_METRES;
        for (int segmentIndex = 0; segmentIndex < segments; segmentIndex++)
        {
            float angleRadians = segmentIndex * (2f * Mathf.PI / segments);
            markView.ring.SetPosition(segmentIndex, new Vector3(
                mark.position.x + Mathf.Cos(angleRadians) * ConstGameData.Markers.COMMAND_TARGET_RING_RADIUS_METRES,
                height,
                mark.position.z + Mathf.Sin(angleRadians) * ConstGameData.Markers.COMMAND_TARGET_RING_RADIUS_METRES));
        }
        markView.ring.startColor = mark.colour;
        markView.ring.endColor = mark.colour;
        markView.ring.enabled = true;

        Vector3 labelAnchor = (Vector3)mark.position + Vector3.up * ConstGameData.Markers.ORDER_MARK_LABEL_HEIGHT_METRES;
        bool isInFront = mainCamera.WorldToViewportPoint(labelAnchor).z > 0f;
        markView.label.style.display = isInFront ? DisplayStyle.Flex : DisplayStyle.None;
        if (!isInFront) return;
        if (markView.label.text != mark.action) markView.label.text = mark.action;
        markView.label.style.color = mark.colour;
        Vector2 panelPoint = RuntimePanelUtils.CameraTransformWorldToPanel(layer.panel, labelAnchor, mainCamera);
        markView.label.style.left = panelPoint.x;
        markView.label.style.top = panelPoint.y;
    }

    // Toward the nearest living raider while none of them is on screen.
    private void ShowThreat(EntityManager entityManager, Camera mainCamera)
    {
        bool found = false;
        float nearestDistance = float.MaxValue;
        float3 nearestPosition = float3.zero;
        if (!raiderQuery.IsEmptyIgnoreFilter && playerQuery.TryGetSingletonEntity<Player>(out Entity playerEntity))
        {
            float3 playerPosition = entityManager.GetComponentData<LocalTransform>(playerEntity).Position;
            NativeArray<Entity> raiders = raiderQuery.ToEntityArray(Allocator.Temp);
            for (int raiderIndex = 0; raiderIndex < raiders.Length; raiderIndex++)
            {
                if (entityManager.HasComponent<Dead>(raiders[raiderIndex]) && entityManager.IsComponentEnabled<Dead>(raiders[raiderIndex])) continue;
                float3 raiderPosition = entityManager.GetComponentData<LocalTransform>(raiders[raiderIndex]).Position;
                Vector3 viewport = mainCamera.WorldToViewportPoint(raiderPosition);
                if (viewport.z > 0f && viewport.x > 0f && viewport.x < 1f && viewport.y > 0f && viewport.y < 1f)
                {
                    found = false;
                    nearestDistance = float.MaxValue;
                    break;
                }
                float distance = math.distance(playerPosition.xz, raiderPosition.xz);
                if (distance >= nearestDistance) continue;
                nearestDistance = distance;
                nearestPosition = raiderPosition;
                found = true;
            }
            raiders.Dispose();
        }

        bool isShown = found && nearestDistance <= ConstGameData.Markers.THREAT_ARROW_RANGE_METRES;
        threatArrow.style.display = isShown ? DisplayStyle.Flex : DisplayStyle.None;
        threatLabel.style.display = threatArrow.style.display;
        if (!isShown) return;

        Vector3 threatViewport = mainCamera.WorldToViewportPoint(nearestPosition);
        Vector2 direction = new Vector2(threatViewport.x - 0.5f, threatViewport.y - 0.5f);
        if (threatViewport.z < 0f) direction = -direction;
        direction.x *= mainCamera.aspect;
        direction = direction.sqrMagnitude < 1e-6f ? Vector2.up : direction.normalized;

        float panelWidth = layer.resolvedStyle.width;
        float panelHeight = layer.resolvedStyle.height;
        float halfWidth = panelWidth * 0.5f - ConstGameData.Markers.THREAT_ARROW_EDGE_PIXELS;
        float halfHeight = panelHeight * 0.5f - ConstGameData.Markers.THREAT_ARROW_EDGE_PIXELS;
        float reach = Mathf.Min(halfWidth / Mathf.Max(Mathf.Abs(direction.x), 1e-4f), halfHeight / Mathf.Max(Mathf.Abs(direction.y), 1e-4f));
        float arrowX = panelWidth * 0.5f + direction.x * reach;
        float arrowY = panelHeight * 0.5f - direction.y * reach;
        threatArrow.style.left = arrowX - ConstGameData.Markers.THREAT_ARROW_SIZE_PIXELS * 0.5f;
        threatArrow.style.top = arrowY - ConstGameData.Markers.THREAT_ARROW_SIZE_PIXELS * 0.5f;
        threatArrow.style.rotate = new Rotate(Angle.Degrees(Mathf.Atan2(direction.x, direction.y) * Mathf.Rad2Deg));

        string threatText = "Raiders " + Mathf.RoundToInt(nearestDistance) + " m";
        if (threatLabel.text != threatText) threatLabel.text = threatText;
        threatLabel.style.left = arrowX - direction.x * ConstGameData.Markers.THREAT_LABEL_INSET_PIXELS;
        threatLabel.style.top = arrowY + direction.y * ConstGameData.Markers.THREAT_LABEL_INSET_PIXELS * 0.5f;
    }

    private MarkView GetMarkView(int index)
    {
        while (markViews.Count <= index)
        {
            GameObject ringObject = new GameObject("OrderMarkRing");
            ringObject.transform.SetParent(transform, false);
            LineRenderer ring = ringObject.AddComponent<LineRenderer>();
            ring.useWorldSpace = true;
            ring.loop = true;
            ring.positionCount = ConstGameData.Markers.COMMAND_TARGET_RING_SEGMENTS;
            ring.alignment = LineAlignment.TransformZ;
            ring.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            ring.sharedMaterial = ringMaterial;
            ring.widthMultiplier = ConstGameData.Markers.COMMAND_TARGET_RING_BASE_WIDTH_METRES;
            ring.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            ring.receiveShadows = false;
            Label label = CreateLabel(15f);
            layer.Add(label);
            markViews.Add(new MarkView { ring = ring, label = label });
        }
        return markViews[index];
    }

    private void HideMarksFrom(int firstHiddenIndex)
    {
        for (int markIndex = firstHiddenIndex; markIndex < markViews.Count; markIndex++)
        {
            markViews[markIndex].ring.enabled = false;
            markViews[markIndex].label.style.display = DisplayStyle.None;
        }
    }

    // Centred on its left/top point.
    private static Label CreateLabel(float fontSize)
    {
        Label label = new Label();
        label.pickingMode = PickingMode.Ignore;
        label.style.position = Position.Absolute;
        label.style.translate = new Translate(Length.Percent(-50f), Length.Percent(-50f));
        label.style.fontSize = fontSize;
        label.style.unityFontStyleAndWeight = FontStyle.Bold;
        label.style.backgroundColor = new Color(0.08f, 0.07f, 0.06f, 0.8f);
        label.style.paddingLeft = 8f;
        label.style.paddingRight = 8f;
        label.style.paddingTop = 3f;
        label.style.paddingBottom = 3f;
        label.style.borderTopLeftRadius = 4f;
        label.style.borderTopRightRadius = 4f;
        label.style.borderBottomLeftRadius = 4f;
        label.style.borderBottomRightRadius = 4f;
        return label;
    }

    private static void DrawArrow(MeshGenerationContext context)
    {
        float size = ConstGameData.Markers.THREAT_ARROW_SIZE_PIXELS;
        Painter2D painter = context.painter2D;
        painter.fillColor = ThreatColor;
        painter.BeginPath();
        painter.MoveTo(new Vector2(size * 0.5f, 0f));
        painter.LineTo(new Vector2(size * 0.9f, size));
        painter.LineTo(new Vector2(size * 0.5f, size * 0.75f));
        painter.LineTo(new Vector2(size * 0.1f, size));
        painter.ClosePath();
        painter.Fill();
    }

    private bool EnsureLayer()
    {
        if (layer != null)
            return true;

        PanelSettings sharedPanelSettings = null;
        foreach (UIDocument candidateDocument in FindObjectsByType<UIDocument>(FindObjectsInactive.Include))
        {
            if (candidateDocument != hudDocument && candidateDocument.panelSettings != null)
            {
                sharedPanelSettings = candidateDocument.panelSettings;
                break;
            }
        }
        if (sharedPanelSettings == null)
            return false;

        if (hudDocument == null)
        {
            hudDocument = gameObject.AddComponent<UIDocument>();
            hudDocument.panelSettings = sharedPanelSettings;
            hudDocument.sortingOrder = SortingOrder;
        }
        VisualElement documentRoot = hudDocument.rootVisualElement;
        if (documentRoot == null)
            return false;

        layer = new VisualElement();
        layer.pickingMode = PickingMode.Ignore;
        layer.style.position = Position.Absolute;
        layer.style.left = 0f;
        layer.style.top = 0f;
        layer.style.right = 0f;
        layer.style.bottom = 0f;

        threatArrow = new VisualElement();
        threatArrow.pickingMode = PickingMode.Ignore;
        threatArrow.style.position = Position.Absolute;
        threatArrow.style.width = ConstGameData.Markers.THREAT_ARROW_SIZE_PIXELS;
        threatArrow.style.height = ConstGameData.Markers.THREAT_ARROW_SIZE_PIXELS;
        threatArrow.style.display = DisplayStyle.None;
        threatArrow.generateVisualContent += DrawArrow;
        layer.Add(threatArrow);
        threatLabel = CreateLabel(15f);
        threatLabel.style.color = ThreatColor;
        threatLabel.style.display = DisplayStyle.None;
        layer.Add(threatLabel);

        documentRoot.Add(layer);
        return true;
    }

    private void OnDestroy()
    {
        if (ringMaterial != null) Destroy(ringMaterial);
        if (hudDocument != null) Destroy(hudDocument);
    }
}
