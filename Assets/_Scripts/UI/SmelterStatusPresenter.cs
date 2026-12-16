using System.Collections.Generic;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.UIElements;

// World-anchored status panel over each smelter near the player. Comes up on its own after scene load and borrows
// the scene's shared PanelSettings (same bootstrap as BuildModeHudPresenter).
public class SmelterStatusPresenter : MonoBehaviour
{
    private const float SortingOrder = 44f;
    private const float ProgressBarHeight = 4f;
    private const float ProgressBarWidth = 120f;

    private static readonly Color AmberColor = new Color(1f, 0.78f, 0.3f, 1f);
    private static readonly Color AlertColor = new Color(1f, 0.45f, 0.4f, 1f);
    private static readonly Color SecondaryTextColor = new Color(1f, 1f, 1f, 0.8f);

    private sealed class SmelterPanel
    {
        public VisualElement root;
        public Label titleLabel;
        public Label hopperLabel;
        public Label scrapLabel;
        public Label feedersLabel;
        public VisualElement progressTrack;
        public VisualElement progressFill;
        public int shownState = -1;
        public int shownOre = -1;
        public int shownWood = -1;
        public int shownScrap = -1;
        public int shownFeeders = -1;
    }

    private UIDocument hudDocument;
    private VisualElement layer;
    private readonly List<SmelterPanel> panels = new List<SmelterPanel>();

    private World cachedWorld;
    private EntityQuery playerQuery;
    private EntityQuery smelterQuery;
    private EntityQuery gathererQuery;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        if (FindFirstObjectByType<SmelterStatusPresenter>() != null)
            return;

        GameObject presenterObject = new GameObject("SmelterStatusPresenter");
        presenterObject.AddComponent<SmelterStatusPresenter>();
        DontDestroyOnLoad(presenterObject);
    }

    private void LateUpdate()
    {
        if (!EnsureLayer())
            return;

        int shownCount = 0;
        World world = World.DefaultGameObjectInjectionWorld;
        Camera mainCamera = Camera.main;
        if (world != null && world.IsCreated && mainCamera != null)
        {
            if (world != cachedWorld)
            {
                cachedWorld = world;
                // Player only: a singleton lookup on a query holding an enableable component throws every frame.
                playerQuery = world.EntityManager.CreateEntityQuery(ComponentType.ReadOnly<Player>());
                smelterQuery = world.EntityManager.CreateEntityQuery(
                    ComponentType.ReadOnly<Smelter>(),
                    ComponentType.ReadOnly<ResourceNode>());
                // PlayerUnitBrain keeps this to raised zombies: every citizen body carries an idle MinionGatherOrder.
                gathererQuery = world.EntityManager.CreateEntityQuery(
                    ComponentType.ReadOnly<MinionGatherOrder>(),
                    ComponentType.ReadOnly<PlayerUnitBrain>());
            }

            shownCount = UpdatePanels(world.EntityManager, mainCamera);
        }

        for (int hideIndex = shownCount; hideIndex < panels.Count; hideIndex++)
            panels[hideIndex].root.style.display = DisplayStyle.None;
    }

    private int UpdatePanels(EntityManager entityManager, Camera mainCamera)
    {
        if (!playerQuery.TryGetSingletonEntity<Player>(out Entity playerEntity))
            return 0;
        if (!entityManager.HasComponent<PlayerActionMap>(playerEntity)
            || entityManager.GetComponentData<PlayerActionMap>(playerEntity).activeActionMap != ActionMaps.Player)
            return 0;
        if (!EntityWorldPosition.TryGet(entityManager, playerEntity, out float3 playerPosition))
            return 0;

        float rangeSquared = ConstGameData.Feedback.SMELTER_PANEL_RANGE_METRES * ConstGameData.Feedback.SMELTER_PANEL_RANGE_METRES;

        int shownCount = 0;
        NativeArray<Entity> smelterEntities = smelterQuery.ToEntityArray(Allocator.Temp);
        for (int smelterIndex = 0; smelterIndex < smelterEntities.Length; smelterIndex++)
        {
            Entity smelterEntity = smelterEntities[smelterIndex];
            if (!EntityWorldPosition.TryGet(entityManager, smelterEntity, out float3 smelterPosition))
                continue;
            if (math.distancesq(smelterPosition, playerPosition) > rangeSquared)
                continue;

            Vector3 anchor = (Vector3)smelterPosition + Vector3.up * ConstGameData.Feedback.SMELTER_PANEL_HEIGHT_METRES;
            if (mainCamera.WorldToViewportPoint(anchor).z <= 0f)
                continue;

            Smelter smelter = entityManager.GetComponentData<Smelter>(smelterEntity);
            ResourceNode outputPile = entityManager.GetComponentData<ResourceNode>(smelterEntity);
            SmelterPanel panel = GetPanel(shownCount);
            shownCount++;

            ApplyContent(panel, smelter, outputPile.remaining, CountFeeders(smelterEntity));
            panel.root.style.display = DisplayStyle.Flex;

            Vector2 panelPoint = RuntimePanelUtils.CameraTransformWorldToPanel(layer.panel, anchor, mainCamera);
            float panelWidth = panel.root.resolvedStyle.width;
            float panelHeight = panel.root.resolvedStyle.height;
            if (float.IsNaN(panelWidth)) panelWidth = 0f;
            if (float.IsNaN(panelHeight)) panelHeight = 0f;
            panel.root.style.left = panelPoint.x - panelWidth * 0.5f;
            panel.root.style.top = panelPoint.y - panelHeight;
        }
        smelterEntities.Dispose();
        return shownCount;
    }

    private int CountFeeders(Entity smelterEntity)
    {
        NativeArray<MinionGatherOrder> gatherOrders = gathererQuery.ToComponentDataArray<MinionGatherOrder>(Allocator.Temp);
        int feederCount = 0;
        for (int orderIndex = 0; orderIndex < gatherOrders.Length; orderIndex++)
        {
            MinionGatherOrder gatherOrder = gatherOrders[orderIndex];
            if (GatherDeliveryRules.IsFeedingSmelter(in gatherOrder, smelterEntity))
                feederCount++;
        }
        gatherOrders.Dispose();
        return feederCount;
    }

    private void ApplyContent(SmelterPanel panel, Smelter smelter, int scrapWaiting, int feederCount)
    {
        SmelterDisplayState displayState = ResourceNodeFeedbackRules.ResolveSmelterState(
            smelter.oreInHopper, smelter.woodInHopper, scrapWaiting, ConstGameData.Gathering.SMELTER_OUTPUT_CAP);

        if (panel.shownState != (int)displayState)
        {
            panel.shownState = (int)displayState;
            panel.titleLabel.text = "Smelter · " + ResourceNodeFeedbackRules.SmelterStateWord(displayState);
            panel.titleLabel.style.color = displayState == SmelterDisplayState.Smelting ? AmberColor : AlertColor;
            panel.progressTrack.style.display = displayState == SmelterDisplayState.Smelting ? DisplayStyle.Flex : DisplayStyle.None;
        }

        if (panel.shownOre != smelter.oreInHopper || panel.shownWood != smelter.woodInHopper)
        {
            panel.shownOre = smelter.oreInHopper;
            panel.shownWood = smelter.woodInHopper;
            panel.hopperLabel.text = "Ore " + smelter.oreInHopper + "/" + ConstGameData.Gathering.SMELTER_HOPPER_CAP
                + "   Wood " + smelter.woodInHopper + "/" + ConstGameData.Gathering.SMELTER_HOPPER_CAP;
        }

        if (panel.shownScrap != scrapWaiting)
        {
            panel.shownScrap = scrapWaiting;
            panel.scrapLabel.text = "Scrap waiting " + scrapWaiting;
            panel.scrapLabel.style.display = scrapWaiting > 0 ? DisplayStyle.Flex : DisplayStyle.None;
        }

        if (panel.shownFeeders != feederCount)
        {
            panel.shownFeeders = feederCount;
            panel.feedersLabel.text = "Fed by " + feederCount;
            panel.feedersLabel.style.display = feederCount > 0 ? DisplayStyle.Flex : DisplayStyle.None;
        }

        if (displayState == SmelterDisplayState.Smelting)
        {
            // cycleTimer counts up from 0 to SMELTER_CYCLE_SECONDS.
            float fraction = Mathf.Clamp01(smelter.cycleTimer / ConstGameData.Gathering.SMELTER_CYCLE_SECONDS);
            panel.progressFill.style.width = ProgressBarWidth * fraction;
        }
    }

    private SmelterPanel GetPanel(int index)
    {
        while (panels.Count <= index)
            panels.Add(CreatePanel());
        return panels[index];
    }

    private SmelterPanel CreatePanel()
    {
        SmelterPanel panel = new SmelterPanel();

        panel.root = new VisualElement();
        panel.root.pickingMode = PickingMode.Ignore;
        panel.root.style.position = Position.Absolute;
        panel.root.style.display = DisplayStyle.None;
        panel.root.style.backgroundColor = new Color(0.05f, 0.05f, 0.07f, 0.8f);
        panel.root.style.paddingLeft = 8f;
        panel.root.style.paddingRight = 8f;
        panel.root.style.paddingTop = 4f;
        panel.root.style.paddingBottom = 4f;
        panel.root.style.borderTopLeftRadius = 6f;
        panel.root.style.borderTopRightRadius = 6f;
        panel.root.style.borderBottomLeftRadius = 6f;
        panel.root.style.borderBottomRightRadius = 6f;

        panel.titleLabel = CreateLabel(15f, Color.white, true);
        panel.hopperLabel = CreateLabel(13f, SecondaryTextColor, false);
        panel.scrapLabel = CreateLabel(13f, SecondaryTextColor, false);
        panel.feedersLabel = CreateLabel(13f, SecondaryTextColor, false);

        panel.progressTrack = new VisualElement();
        panel.progressTrack.pickingMode = PickingMode.Ignore;
        panel.progressTrack.style.height = ProgressBarHeight;
        panel.progressTrack.style.width = ProgressBarWidth;
        panel.progressTrack.style.marginTop = 3f;
        panel.progressTrack.style.backgroundColor = new Color(1f, 1f, 1f, 0.15f);

        panel.progressFill = new VisualElement();
        panel.progressFill.pickingMode = PickingMode.Ignore;
        panel.progressFill.style.height = ProgressBarHeight;
        panel.progressFill.style.width = 0f;
        panel.progressFill.style.backgroundColor = AmberColor;
        panel.progressTrack.Add(panel.progressFill);

        panel.root.Add(panel.titleLabel);
        panel.root.Add(panel.hopperLabel);
        panel.root.Add(panel.scrapLabel);
        panel.root.Add(panel.feedersLabel);
        panel.root.Add(panel.progressTrack);
        layer.Add(panel.root);
        return panel;
    }

    private static Label CreateLabel(float fontSize, Color color, bool bold)
    {
        Label label = new Label();
        label.pickingMode = PickingMode.Ignore;
        label.style.fontSize = fontSize;
        label.style.color = color;
        if (bold)
            label.style.unityFontStyleAndWeight = FontStyle.Bold;
        return label;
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
        documentRoot.Add(layer);
        return true;
    }

    private void OnDestroy()
    {
        if (hudDocument != null)
            Destroy(hudDocument);
    }
}
