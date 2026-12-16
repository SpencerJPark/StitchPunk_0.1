using System.Text;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.UIElements;

// Top-centre label while camp build mode is open, plus the camera pull-up. Comes up on its own after scene load and
// borrows the scene's shared PanelSettings (same bootstrap as CommandFeedbackToastUI).
public class BuildModeHudPresenter : MonoBehaviour
{
    private const float SortingOrderBelowToast = 50f;
    private const int TakeDownBarSteps = 12;
    private const string HintText = "LMB place \u00B7 R rotate \u00B7 Space or mouse low: buildings \u00B7 Wheel next \u00B7 X take down \u00B7 B/Esc exit";

    private UIDocument hudDocument;
    private VisualElement panel;
    private Label titleLabel;
    private Label needLabel;
    private Label takeDownLabel;

    private World cachedWorld;
    private EntityQuery playerQuery;
    private EntityQuery libraryQuery;

    private bool wasBuildModeOpen;
    private bool rememberedStrategicTarget;
    private int lastDefinitionIndex = -1;
    private int lastShortfallSignature = int.MinValue;
    private string cachedShortfallText = string.Empty;
    private readonly StringBuilder textBuilder = new StringBuilder(64);
    private Entity lastHoveredBuilding;
    private int lastTakeDownSignature;
    private string cachedTakeDownText = string.Empty;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        if (FindFirstObjectByType<BuildModeHudPresenter>() != null)
            return;

        GameObject presenterObject = new GameObject("BuildModeHudPresenter");
        presenterObject.AddComponent<BuildModeHudPresenter>();
        DontDestroyOnLoad(presenterObject);
    }

    private void Update()
    {
        bool isBuildModeOpen = false;
        int definitionIndex = 0;
        BlobAssetReference<BuildingLibraryBlob> library = default;
        string shortfallText = string.Empty;
        string takeDownText = string.Empty;

        World world = World.DefaultGameObjectInjectionWorld;
        if (world != null && world.IsCreated)
        {
            if (world != cachedWorld)
            {
                cachedWorld = world;
                // Player only: a singleton lookup on a query holding the enableable PlayerBuildMode throws every frame.
                playerQuery = world.EntityManager.CreateEntityQuery(ComponentType.ReadOnly<Player>());
                libraryQuery = world.EntityManager.CreateEntityQuery(ComponentType.ReadOnly<BuildingLibrary>());
            }

            EntityManager entityManager = world.EntityManager;
            if (playerQuery.TryGetSingletonEntity<Player>(out Entity playerEntity)
                && entityManager.HasComponent<PlayerBuildMode>(playerEntity)
                && entityManager.IsComponentEnabled<PlayerBuildMode>(playerEntity))
            {
                isBuildModeOpen = true;
                definitionIndex = entityManager.GetComponentData<PlayerBuildMode>(playerEntity).selectedDefinitionIndex;
                if (entityManager.HasComponent<BuildPreview>(playerEntity))
                {
                    BuildPreview preview = entityManager.GetComponentData<BuildPreview>(playerEntity);
                    if (preview.hasPreview)
                        definitionIndex = preview.definitionIndex;
                }
                if (libraryQuery.TryGetSingleton(out BuildingLibrary buildingLibrary))
                    library = buildingLibrary.library;
                if (library.IsCreated && library.Value.definitions.Length > 0)
                    definitionIndex = BuildGridMath.WrapDefinitionIndex(definitionIndex, library.Value.definitions.Length);
                shortfallText = ShortfallText(entityManager, playerEntity, library, definitionIndex);
                takeDownText = TakeDownText(entityManager, playerEntity, library);
                if (entityManager.HasComponent<PlayerWireTool>(playerEntity))
                {
                    PlayerWireTool wireTool = entityManager.GetComponentData<PlayerWireTool>(playerEntity);
                    bool isTakingDown = entityManager.GetComponentData<BuildPreview>(playerEntity).takeDownHeldSeconds > 0f;
                    if (wireTool.isActive && !isTakingDown) takeDownText = PowerFeedbackRules.WireToolLine(in wireTool);
                }
            }
        }

        if (isBuildModeOpen != wasBuildModeOpen)
        {
            ApplyCamera(isBuildModeOpen);
            wasBuildModeOpen = isBuildModeOpen;
        }

        if (!EnsurePanel())
            return;

        panel.style.display = isBuildModeOpen ? DisplayStyle.Flex : DisplayStyle.None;
        if (isBuildModeOpen && definitionIndex != lastDefinitionIndex)
        {
            lastDefinitionIndex = definitionIndex;
            titleLabel.text = BuildTitle(library, definitionIndex);
        }
        else if (!isBuildModeOpen)
        {
            lastDefinitionIndex = -1;
            lastShortfallSignature = int.MinValue;
        }

        takeDownLabel.style.display = takeDownText.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
        if (takeDownLabel.text != takeDownText)
            takeDownLabel.text = takeDownText;

        // Pointing at a building means taking it down, so what the next one costs would only confuse.
        bool hasShortfall = isBuildModeOpen && shortfallText.Length > 0 && takeDownText.Length == 0;
        needLabel.style.display = hasShortfall ? DisplayStyle.Flex : DisplayStyle.None;
        if (hasShortfall && needLabel.text != shortfallText)
            needLabel.text = shortfallText;
    }

    // Drives the existing strategic zoom rather than adding a camera (OS-D14): holds the strategic rig at a partial mix, so the camp fills the screen.
    private void ApplyCamera(bool opening)
    {
        if (opening)
        {
            rememberedStrategicTarget = StrategicZoomState.IsStrategicTarget;
            if (ConstGameData.Building.CAMERA_PULL_UP_ON_ENTER)
                StrategicZoomState.SetHeldPartialMix(ConstGameData.Building.BUILD_CAMERA_MIX01);
        }
        else
        {
            StrategicZoomState.SetHeldPartialMix(0f);
            StrategicZoomState.SetStrategicTarget(rememberedStrategicTarget);
        }
    }

    // "Need 6 more wood, 2 more scrap" while unaffordable, else empty. The string is rebuilt only when the shortfalls change.
    private string ShortfallText(EntityManager entityManager, Entity playerEntity, BlobAssetReference<BuildingLibraryBlob> library, int definitionIndex)
    {
        if (!library.IsCreated || definitionIndex < 0 || definitionIndex >= library.Value.definitions.Length)
            return string.Empty;

        Entity holder = ResourceLedger.HolderOf(entityManager, playerEntity);
        bool hasStack = holder != Entity.Null && entityManager.HasBuffer<ResourceStack>(holder);
        ref BuildingDefinitionBlob definition = ref library.Value.definitions[definitionIndex];

        int signature = definitionIndex;
        for (int costIndex = 0; costIndex < definition.cost.Length; costIndex++)
        {
            int have = 0;
            if (hasStack)
            {
                DynamicBuffer<ResourceStack> stack = entityManager.GetBuffer<ResourceStack>(holder, true);
                have = ResourceLedger.Get(in stack, definition.cost[costIndex].resourceType);
            }
            int missing = math.max(0, definition.cost[costIndex].amount - have);
            signature = signature * 31 + missing;
        }

        if (signature == lastShortfallSignature)
            return cachedShortfallText;

        lastShortfallSignature = signature;
        textBuilder.Clear();
        for (int costIndex = 0; costIndex < definition.cost.Length; costIndex++)
        {
            int have = 0;
            if (hasStack)
            {
                DynamicBuffer<ResourceStack> stack = entityManager.GetBuffer<ResourceStack>(holder, true);
                have = ResourceLedger.Get(in stack, definition.cost[costIndex].resourceType);
            }
            int missing = definition.cost[costIndex].amount - have;
            if (missing <= 0)
                continue;
            textBuilder.Append(textBuilder.Length == 0 ? "Need " : ", ");
            textBuilder.Append(missing).Append(" more ").Append(ResourceNodeFeedbackRules.ResourceUnitName(definition.cost[costIndex].resourceType));
        }
        cachedShortfallText = textBuilder.ToString();
        return cachedShortfallText;
    }

    // "Hold X: take down Wood Store, get back 4 wood" over one of your buildings, with a bar that fills while X is held. Else empty.
    private string TakeDownText(EntityManager entityManager, Entity playerEntity, BlobAssetReference<BuildingLibraryBlob> library)
    {
        if (!library.IsCreated || !entityManager.HasComponent<BuildPreview>(playerEntity))
            return string.Empty;
        BuildPreview preview = entityManager.GetComponentData<BuildPreview>(playerEntity);
        Entity building = preview.hoveredBuilding;
        if (!entityManager.Exists(building) || !entityManager.HasComponent<PlacedBuilding>(building))
            return string.Empty;

        int barSteps = Mathf.Clamp(Mathf.FloorToInt(preview.takeDownHeldSeconds / ConstGameData.Building.TAKE_DOWN_HOLD_SECONDS * TakeDownBarSteps), 0, TakeDownBarSteps);
        ref BuildingDefinitionBlob definition = ref library.Value.definitions[entityManager.GetComponentData<PlacedBuilding>(building).definitionIndex];
        NativeList<BuildingTakeDown.Return> returns = new NativeList<BuildingTakeDown.Return>(8, Allocator.Temp);
        BuildingTakeDown.CollectReturns(entityManager, building, ref definition, returns);

        int signature = barSteps;
        for (int returnIndex = 0; returnIndex < returns.Length; returnIndex++)
            signature = (signature * 31 + (int)returns[returnIndex].resourceType) * 31 + returns[returnIndex].amount;
        if (building != lastHoveredBuilding || signature != lastTakeDownSignature)
        {
            lastHoveredBuilding = building;
            lastTakeDownSignature = signature;
            textBuilder.Clear();
            textBuilder.Append("Hold X: take down ").Append(definition.displayName.ToString());
            for (int returnIndex = 0; returnIndex < returns.Length; returnIndex++)
            {
                textBuilder.Append(returnIndex == 0 ? ", get back " : ", ");
                textBuilder.Append(returns[returnIndex].amount).Append(' ').Append(ResourceNodeFeedbackRules.ResourceUnitName(returns[returnIndex].resourceType));
            }
            if (barSteps > 0)
                textBuilder.Append("  ").Append('|', barSteps);
            cachedTakeDownText = textBuilder.ToString();
        }
        returns.Dispose();
        return cachedTakeDownText;
    }

    private string BuildTitle(BlobAssetReference<BuildingLibraryBlob> library, int definitionIndex)
    {
        if (!library.IsCreated || definitionIndex < 0 || definitionIndex >= library.Value.definitions.Length)
            return "Build";

        ref BuildingDefinitionBlob definition = ref library.Value.definitions[definitionIndex];
        textBuilder.Clear();
        textBuilder.Append(definition.displayName.ToString()).Append(" \u2014 ");
        for (int costIndex = 0; costIndex < definition.cost.Length; costIndex++)
        {
            if (costIndex > 0)
                textBuilder.Append(", ");
            textBuilder.Append(definition.cost[costIndex].amount).Append(' ').Append(ResourceNodeFeedbackRules.ResourceUnitName(definition.cost[costIndex].resourceType));
        }
        if (definition.cost.Length == 0)
            textBuilder.Append("Free");
        return textBuilder.ToString();
    }

    private bool EnsurePanel()
    {
        if (panel != null)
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
            hudDocument.sortingOrder = SortingOrderBelowToast;
        }

        VisualElement root = hudDocument.rootVisualElement;
        if (root == null)
            return false;

        panel = new VisualElement();
        panel.pickingMode = PickingMode.Ignore;
        panel.style.position = Position.Absolute;
        panel.style.top = 16f;
        panel.style.left = 0f;
        panel.style.right = 0f;
        panel.style.alignItems = Align.Center;
        panel.style.display = DisplayStyle.None;

        VisualElement box = new VisualElement();
        box.pickingMode = PickingMode.Ignore;
        box.style.backgroundColor = new Color(0.05f, 0.05f, 0.07f, 0.8f);
        box.style.paddingLeft = 16f;
        box.style.paddingRight = 16f;
        box.style.paddingTop = 8f;
        box.style.paddingBottom = 8f;
        box.style.borderTopLeftRadius = 8f;
        box.style.borderTopRightRadius = 8f;
        box.style.borderBottomLeftRadius = 8f;
        box.style.borderBottomRightRadius = 8f;
        box.style.alignItems = Align.Center;

        titleLabel = new Label();
        titleLabel.pickingMode = PickingMode.Ignore;
        titleLabel.style.fontSize = 20f;
        titleLabel.style.color = Color.white;
        box.Add(titleLabel);

        needLabel = new Label();
        needLabel.pickingMode = PickingMode.Ignore;
        needLabel.style.fontSize = 15f;
        needLabel.style.color = new Color(1f, 0.45f, 0.4f, 1f);
        needLabel.style.display = DisplayStyle.None;
        box.Add(needLabel);

        takeDownLabel = new Label();
        takeDownLabel.pickingMode = PickingMode.Ignore;
        takeDownLabel.style.fontSize = 15f;
        takeDownLabel.style.color = new Color(1f, 0.78f, 0.3f, 1f);
        takeDownLabel.style.display = DisplayStyle.None;
        box.Add(takeDownLabel);

        Label hintLabel = new Label(HintText);
        hintLabel.pickingMode = PickingMode.Ignore;
        hintLabel.style.fontSize = 13f;
        hintLabel.style.color = new Color(1f, 1f, 1f, 0.55f);
        box.Add(hintLabel);

        panel.Add(box);
        root.Add(panel);
        return true;
    }

    private void OnDestroy()
    {
        if (wasBuildModeOpen)
        {
            StrategicZoomState.SetHeldPartialMix(0f);
            StrategicZoomState.SetStrategicTarget(rememberedStrategicTarget);
        }
        if (hudDocument != null)
            Destroy(hudDocument);
    }
}
