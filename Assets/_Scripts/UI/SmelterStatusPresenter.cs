using System.Collections.Generic;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.UIElements;

// World-anchored status panel over each smelter, camp store and generator near the player, and over what is left of a building lost while away. Comes up on its own after scene load and borrows
// the scene's shared PanelSettings (same bootstrap as BuildModeHudPresenter).
public class SmelterStatusPresenter : MonoBehaviour
{
    private const float SortingOrder = 44f;
    private const float ProgressBarHeight = 4f;
    private const float ProgressBarWidth = 120f;
    private const int NothingShownYet = int.MinValue;

    private static readonly Color AmberColor = new Color(1f, 0.78f, 0.3f, 1f);
    private static readonly Color AlertColor = new Color(1f, 0.45f, 0.4f, 1f);
    private static readonly Color SecondaryTextColor = new Color(1f, 1f, 1f, 0.8f);

    private sealed class SmelterPanel
    {
        public VisualElement root;
        public Label titleLabel;
        public Label hopperLabel;
        public Label scrapLabel;
        public Label workerLabel;
        public Label powerLabel;
        public VisualElement progressTrack;
        public VisualElement progressFill;
        public int shownState = -1;
        public int shownOre = -1;
        public int shownWood = -1;
        public int shownScrap = -1;
        public bool? shownHasWorker;
        public int shownPower = NothingShownYet;
    }

    private sealed class StorePanel
    {
        public VisualElement root;
        public Label titleLabel;
        public Label amountLabel;
        public Label newsLabel;
        public Label powerLabel;
        public ResourceType shownType;
        public BuildingFate shownNews;
        public int shownAmount = -1;
        public int shownCapacity = -1;
        public int shownPower = NothingShownYet;
    }

    private UIDocument hudDocument;
    private VisualElement layer;
    private readonly List<SmelterPanel> panels = new List<SmelterPanel>();
    private readonly List<StorePanel> storePanels = new List<StorePanel>();

    private World cachedWorld;
    private EntityQuery playerQuery;
    private EntityQuery smelterQuery;
    private EntityQuery storeQuery;
    private EntityQuery ruinQuery;
    private EntityQuery generatorQuery;
    private EntityQuery libraryQuery;
    private readonly List<StorePanel> ruinPanels = new List<StorePanel>();
    private readonly List<StorePanel> generatorPanels = new List<StorePanel>();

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
        int shownStoreCount = 0;
        int shownRuinCount = 0;
        int shownGeneratorCount = 0;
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
                storeQuery = world.EntityManager.CreateEntityQuery(
                    ComponentType.ReadOnly<CampStore>(),
                    ComponentType.ReadOnly<ResourceStack>(),
                    ComponentType.ReadOnly<StorageCapacity>());
                ruinQuery = world.EntityManager.CreateEntityQuery(ComponentType.ReadOnly<BuildingRuin>());
                generatorQuery = world.EntityManager.CreateEntityQuery(ComponentType.ReadOnly<PowerGenerator>(), ComponentType.ReadOnly<PowerNode>());
                libraryQuery = world.EntityManager.CreateEntityQuery(ComponentType.ReadOnly<BuildingLibrary>());
            }

            if (TryGetPlayerPositionOnFoot(world.EntityManager, out float3 playerPosition))
            {
                shownCount = UpdatePanels(world.EntityManager, mainCamera, playerPosition);
                shownStoreCount = UpdateStorePanels(world.EntityManager, mainCamera, playerPosition);
                shownRuinCount = UpdateRuinPanels(world.EntityManager, mainCamera, playerPosition);
                shownGeneratorCount = UpdateGeneratorPanels(world.EntityManager, mainCamera, playerPosition);
            }
        }

        for (int hideIndex = shownCount; hideIndex < panels.Count; hideIndex++)
            panels[hideIndex].root.style.display = DisplayStyle.None;
        for (int hideIndex = shownStoreCount; hideIndex < storePanels.Count; hideIndex++)
            storePanels[hideIndex].root.style.display = DisplayStyle.None;
        for (int hideIndex = shownRuinCount; hideIndex < ruinPanels.Count; hideIndex++)
            ruinPanels[hideIndex].root.style.display = DisplayStyle.None;
        for (int hideIndex = shownGeneratorCount; hideIndex < generatorPanels.Count; hideIndex++)
            generatorPanels[hideIndex].root.style.display = DisplayStyle.None;
    }

    private bool TryGetPlayerPositionOnFoot(EntityManager entityManager, out float3 playerPosition)
    {
        playerPosition = float3.zero;
        return playerQuery.TryGetSingletonEntity<Player>(out Entity playerEntity)
            && entityManager.HasComponent<PlayerActionMap>(playerEntity)
            && entityManager.GetComponentData<PlayerActionMap>(playerEntity).activeActionMap == ActionMaps.Player
            && EntityWorldPosition.TryGet(entityManager, playerEntity, out playerPosition);
    }

    private int UpdateStorePanels(EntityManager entityManager, Camera mainCamera, float3 playerPosition)
    {
        float rangeSquared = ConstGameData.Feedback.SMELTER_PANEL_RANGE_METRES * ConstGameData.Feedback.SMELTER_PANEL_RANGE_METRES;
        int shownCount = 0;
        NativeArray<Entity> storeEntities = storeQuery.ToEntityArray(Allocator.Temp);
        for (int storeIndex = 0; storeIndex < storeEntities.Length; storeIndex++)
        {
            Entity storeEntity = storeEntities[storeIndex];
            if (!EntityWorldPosition.TryGet(entityManager, storeEntity, out float3 storePosition)
                || math.distancesq(storePosition, playerPosition) > rangeSquared)
                continue;
            Vector3 anchor = (Vector3)storePosition + Vector3.up * ConstGameData.Feedback.STORE_PANEL_HEIGHT_METRES;
            if (mainCamera.WorldToViewportPoint(anchor).z <= 0f)
                continue;

            ResourceType storedType = entityManager.GetComponentData<CampStore>(storeEntity).resourceType;
            DynamicBuffer<ResourceStack> storedRows = entityManager.GetBuffer<ResourceStack>(storeEntity, true);
            DynamicBuffer<StorageCapacity> capacityRows = entityManager.GetBuffer<StorageCapacity>(storeEntity, true);
            StorePanel panel = GetStorePanel(storePanels, shownCount);
            shownCount++;
            ApplyStoreContent(panel, storedType, ResourceLedger.GetHeldHere(in storedRows, storedType), capacityRows.Length > 0 ? capacityRows[0].cap : 0);
            BuildingFate news = entityManager.HasComponent<BuildingNeglect>(storeEntity)
                ? entityManager.GetComponentData<BuildingNeglect>(storeEntity).news : BuildingFate.None;
            ApplyNews(panel, news);
            ApplyStorePower(panel, entityManager, storeEntity);
            PlacePanel(panel.root, anchor, mainCamera);
        }
        storeEntities.Dispose();
        return shownCount;
    }

    private int UpdateGeneratorPanels(EntityManager entityManager, Camera mainCamera, float3 playerPosition)
    {
        float rangeSquared = ConstGameData.Feedback.SMELTER_PANEL_RANGE_METRES * ConstGameData.Feedback.SMELTER_PANEL_RANGE_METRES;
        int shownCount = 0;
        NativeArray<Entity> generatorEntities = generatorQuery.ToEntityArray(Allocator.Temp);
        for (int generatorIndex = 0; generatorIndex < generatorEntities.Length; generatorIndex++)
        {
            Entity generatorEntity = generatorEntities[generatorIndex];
            if (!EntityWorldPosition.TryGet(entityManager, generatorEntity, out float3 generatorPosition)
                || math.distancesq(generatorPosition, playerPosition) > rangeSquared)
                continue;
            PowerNode node = entityManager.GetComponentData<PowerNode>(generatorEntity);
            Vector3 anchor = (Vector3)generatorPosition + Vector3.up * (node.wireAttachOffset.y + 0.3f);
            if (mainCamera.WorldToViewportPoint(anchor).z <= 0f)
                continue;

            StorePanel panel = GetStorePanel(generatorPanels, shownCount);
            shownCount++;
            ApplyGenerator(panel, entityManager, generatorEntity, in node);
            PlacePanel(panel.root, anchor, mainCamera);
        }
        generatorEntities.Dispose();
        return shownCount;
    }

    private static void ApplyGenerator(StorePanel panel, EntityManager entityManager, Entity generatorEntity, in PowerNode node)
    {
        PowerGenerator generator = entityManager.GetComponentData<PowerGenerator>(generatorEntity);
        bool burnsWood = entityManager.HasComponent<GeneratorFuel>(generatorEntity);
        GeneratorFuel fuel = burnsWood ? entityManager.GetComponentData<GeneratorFuel>(generatorEntity) : default;
        bool hasWorker = fuel.worker != Entity.Null;
        int signature = System.HashCode.Combine((int)generator.kind, (int)math.round(generator.currentPerMinute * 2f), fuel.woodInHopper,
            fuel.burnSecondsLeft > 0f, fuel.isSwitchedOff, hasWorker, node.wireCount, GridSignature(in node));
        if (panel.shownPower == signature)
            return;
        panel.shownPower = signature;

        string state = PowerFeedbackRules.GeneratorState(in generator, in fuel, node.wireCount, out bool isWorking);
        panel.titleLabel.text = PowerFeedbackRules.GeneratorName(generator.kind) + " \u00B7 " + state;
        panel.titleLabel.style.color = isWorking ? AmberColor : AlertColor;
        panel.amountLabel.style.display = burnsWood ? DisplayStyle.Flex : DisplayStyle.None;
        panel.amountLabel.text = "Wood " + fuel.woodInHopper + "/" + ConstGameData.Power.WOOD_GENERATOR_HOPPER_CAP
            + (hasWorker ? " \u00B7 Zombie assigned" : " \u00B7 No zombie assigned");
        ShowPowerLine(panel.powerLabel, node.wireCount > 0 ? PowerFeedbackRules.GridLine(in node) : string.Empty, true);
    }

    private static int GridSignature(in PowerNode node)
    {
        return (int)math.round(node.gridMakesPerMinute) * 1000 + (int)math.round(node.gridWantsPerMinute);
    }

    // A battery says what its wires do, a cooler whether its bodies keep. Other stores need no electricity.
    private static void ApplyStorePower(StorePanel panel, EntityManager entityManager, Entity storeEntity)
    {
        bool isOnTheGrid = entityManager.HasComponent<PowerNode>(storeEntity);
        bool isCooler = isOnTheGrid && entityManager.HasComponent<BodyCooler>(storeEntity) && entityManager.HasComponent<PowerConsumer>(storeEntity);
        PowerNode node = isOnTheGrid ? entityManager.GetComponentData<PowerNode>(storeEntity) : default;
        PowerConsumer consumer = isCooler ? entityManager.GetComponentData<PowerConsumer>(storeEntity) : default;
        BodyCooler cooler = isCooler ? entityManager.GetComponentData<BodyCooler>(storeEntity) : default;
        int signature = System.HashCode.Combine(isOnTheGrid, isCooler, node.wireCount, GridSignature(in node), consumer.isPowered, consumer.wantsPower,
            (int)cooler.warmSeconds);
        if (panel.shownPower == signature)
            return;
        panel.shownPower = signature;

        bool isFine = true;
        string line = string.Empty;
        if (isCooler) line = PowerFeedbackRules.CoolerLine(in consumer, in cooler, node.wireCount, out isFine);
        else if (isOnTheGrid) line = node.wireCount > 0 ? PowerFeedbackRules.GridLine(in node) : "Not wired";
        ShowPowerLine(panel.powerLabel, line, isFine);
    }

    private static void ShowPowerLine(Label powerLabel, string line, bool isFine)
    {
        powerLabel.text = line;
        powerLabel.style.color = isFine ? SecondaryTextColor : AlertColor;
        powerLabel.style.display = line.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
    }

    private int UpdateRuinPanels(EntityManager entityManager, Camera mainCamera, float3 playerPosition)
    {
        if (ruinQuery.IsEmptyIgnoreFilter || !libraryQuery.TryGetSingleton(out BuildingLibrary buildingLibrary) || !buildingLibrary.library.IsCreated)
            return 0;

        float rangeSquared = ConstGameData.Feedback.SMELTER_PANEL_RANGE_METRES * ConstGameData.Feedback.SMELTER_PANEL_RANGE_METRES;
        int shownCount = 0;
        NativeArray<Entity> ruinEntities = ruinQuery.ToEntityArray(Allocator.Temp);
        for (int ruinIndex = 0; ruinIndex < ruinEntities.Length; ruinIndex++)
        {
            if (!EntityWorldPosition.TryGet(entityManager, ruinEntities[ruinIndex], out float3 ruinPosition)
                || math.distancesq(ruinPosition, playerPosition) > rangeSquared)
                continue;
            Vector3 anchor = (Vector3)ruinPosition + Vector3.up * ConstGameData.Feedback.STORE_PANEL_HEIGHT_METRES;
            if (mainCamera.WorldToViewportPoint(anchor).z <= 0f)
                continue;

            BuildingRuin ruin = entityManager.GetComponentData<BuildingRuin>(ruinEntities[ruinIndex]);
            StorePanel panel = GetStorePanel(ruinPanels, shownCount);
            shownCount++;
            if (panel.shownAmount != ruin.definitionIndex)
            {
                panel.shownAmount = ruin.definitionIndex;
                panel.titleLabel.text = buildingLibrary.library.Value.definitions[ruin.definitionIndex].displayName.ToString();
                panel.titleLabel.style.color = SecondaryTextColor;
                panel.amountLabel.style.display = DisplayStyle.None;
            }
            ApplyNews(panel, ruin.fate);
            PlacePanel(panel.root, anchor, mainCamera);
        }
        ruinEntities.Dispose();
        return shownCount;
    }

    private static void ApplyNews(StorePanel panel, BuildingFate news)
    {
        if (panel.shownNews == news)
            return;
        panel.shownNews = news;
        panel.newsLabel.text = news switch
        {
            BuildingFate.Robbed => "Robbed while you were away",
            BuildingFate.Raided => "Raided while you were away",
            BuildingFate.Burnt  => "Burnt down while you were away",
            _                   => string.Empty,
        };
        panel.newsLabel.style.display = news == BuildingFate.None ? DisplayStyle.None : DisplayStyle.Flex;
    }

    private static void ApplyStoreContent(StorePanel panel, ResourceType storedType, int amount, int capacity)
    {
        if (panel.shownAmount == amount && panel.shownCapacity == capacity && panel.shownType == storedType)
            return;
        panel.shownType = storedType;
        panel.shownAmount = amount;
        panel.shownCapacity = capacity;
        bool isFull = amount >= capacity;
        string storeName = storedType == ResourceType.Electricity ? "Battery"
            : storedType == ResourceType.Corpse ? "Body cooler"
            : (storedType == ResourceType.ScrapMetal ? "Scrap" : storedType.ToString()) + " store";
        panel.titleLabel.text = storeName + (isFull ? " · Full" : "");
        panel.titleLabel.style.color = isFull ? AlertColor : AmberColor;
        panel.amountLabel.text = amount + "/" + capacity;
    }

    private StorePanel GetStorePanel(List<StorePanel> panelPool, int index)
    {
        while (panelPool.Count <= index)
        {
            StorePanel panel = new StorePanel
            {
                root = CreatePanelRoot(),
                titleLabel = CreateLabel(15f, Color.white, true),
                amountLabel = CreateLabel(13f, SecondaryTextColor, false),
                newsLabel = CreateLabel(13f, AlertColor, false),
                powerLabel = CreateLabel(13f, SecondaryTextColor, false)
            };
            panel.powerLabel.style.display = DisplayStyle.None;
            panel.newsLabel.style.display = DisplayStyle.None;
            panel.root.Add(panel.titleLabel);
            panel.root.Add(panel.amountLabel);
            panel.root.Add(panel.powerLabel);
            panel.root.Add(panel.newsLabel);
            layer.Add(panel.root);
            panelPool.Add(panel);
        }
        return panelPool[index];
    }

    private void PlacePanel(VisualElement panelRoot, Vector3 anchor, Camera mainCamera)
    {
        panelRoot.style.display = DisplayStyle.Flex;
        Vector2 panelPoint = RuntimePanelUtils.CameraTransformWorldToPanel(layer.panel, anchor, mainCamera);
        float panelWidth = panelRoot.resolvedStyle.width;
        float panelHeight = panelRoot.resolvedStyle.height;
        if (float.IsNaN(panelWidth)) panelWidth = 0f;
        if (float.IsNaN(panelHeight)) panelHeight = 0f;
        panelRoot.style.left = panelPoint.x - panelWidth * 0.5f;
        panelRoot.style.top = panelPoint.y - panelHeight;
    }

    private int UpdatePanels(EntityManager entityManager, Camera mainCamera, float3 playerPosition)
    {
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

            ApplyContent(panel, smelter, outputPile.remaining);
            if (entityManager.HasComponent<PowerConsumer>(smelterEntity) && entityManager.HasComponent<PowerNode>(smelterEntity))
                ApplySmelterPower(panel, entityManager.GetComponentData<PowerConsumer>(smelterEntity), entityManager.GetComponentData<PowerNode>(smelterEntity).wireCount);
            PlacePanel(panel.root, anchor, mainCamera);
        }
        smelterEntities.Dispose();
        return shownCount;
    }

    private void ApplyContent(SmelterPanel panel, Smelter smelter, int scrapWaiting)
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

        bool hasWorker = smelter.worker != Entity.Null;
        if (panel.shownHasWorker != hasWorker)
        {
            panel.shownHasWorker = hasWorker;
            panel.workerLabel.text = hasWorker ? "Zombie assigned" : "No zombie assigned";
        }

        if (displayState == SmelterDisplayState.Smelting)
        {
            // cycleTimer counts up from 0 to SMELTER_CYCLE_SECONDS.
            float fraction = Mathf.Clamp01(smelter.cycleTimer / ConstGameData.Gathering.SMELTER_CYCLE_SECONDS);
            panel.progressFill.style.width = ProgressBarWidth * fraction;
        }
    }

    private static void ApplySmelterPower(SmelterPanel panel, PowerConsumer consumer, int wireCount)
    {
        int signature = System.HashCode.Combine(consumer.isPowered, consumer.wantsPower, wireCount);
        if (panel.shownPower == signature)
            return;
        panel.shownPower = signature;
        string line = PowerFeedbackRules.SmelterLine(in consumer, wireCount, out bool isFine);
        ShowPowerLine(panel.powerLabel, line, isFine);
    }

    private SmelterPanel GetPanel(int index)
    {
        while (panels.Count <= index)
            panels.Add(CreatePanel());
        return panels[index];
    }

    private static VisualElement CreatePanelRoot()
    {
        VisualElement panelRoot = new VisualElement();
        panelRoot.pickingMode = PickingMode.Ignore;
        panelRoot.style.position = Position.Absolute;
        panelRoot.style.display = DisplayStyle.None;
        panelRoot.style.backgroundColor = new Color(0.05f, 0.05f, 0.07f, 0.8f);
        panelRoot.style.paddingLeft = 8f;
        panelRoot.style.paddingRight = 8f;
        panelRoot.style.paddingTop = 4f;
        panelRoot.style.paddingBottom = 4f;
        panelRoot.style.borderTopLeftRadius = 6f;
        panelRoot.style.borderTopRightRadius = 6f;
        panelRoot.style.borderBottomLeftRadius = 6f;
        panelRoot.style.borderBottomRightRadius = 6f;
        return panelRoot;
    }

    private SmelterPanel CreatePanel()
    {
        SmelterPanel panel = new SmelterPanel();

        panel.root = CreatePanelRoot();

        panel.titleLabel = CreateLabel(15f, Color.white, true);
        panel.hopperLabel = CreateLabel(13f, SecondaryTextColor, false);
        panel.scrapLabel = CreateLabel(13f, SecondaryTextColor, false);
        panel.workerLabel = CreateLabel(13f, SecondaryTextColor, false);
        panel.powerLabel = CreateLabel(13f, SecondaryTextColor, false);
        panel.powerLabel.style.display = DisplayStyle.None;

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
        panel.root.Add(panel.workerLabel);
        panel.root.Add(panel.powerLabel);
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
