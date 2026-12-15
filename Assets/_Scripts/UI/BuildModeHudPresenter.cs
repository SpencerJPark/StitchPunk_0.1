using System.Text;
using Unity.Entities;
using UnityEngine;
using UnityEngine.UIElements;

// Top-centre label while camp build mode is open, plus the camera pull-up. Comes up on its own after scene load and
// borrows the scene's shared PanelSettings (same bootstrap as CommandFeedbackToastUI).
public class BuildModeHudPresenter : MonoBehaviour
{
    private const float SortingOrderBelowToast = 50f;
    private const string HintText = "LMB place \u00B7 R rotate \u00B7 Wheel cycle \u00B7 B/Esc exit";

    private UIDocument hudDocument;
    private VisualElement panel;
    private Label titleLabel;

    private World cachedWorld;
    private EntityQuery playerQuery;
    private EntityQuery libraryQuery;

    private bool wasBuildModeOpen;
    private bool rememberedStrategicTarget;
    private int lastDefinitionIndex = -1;
    private readonly StringBuilder textBuilder = new StringBuilder(64);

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
        }
    }

    // Drives the existing strategic zoom rather than adding a camera (OS-D14).
    private void ApplyCamera(bool opening)
    {
        if (opening)
        {
            rememberedStrategicTarget = StrategicZoomState.IsStrategicTarget;
            if (ConstGameData.Building.CAMERA_PULL_UP_ON_ENTER)
                StrategicZoomState.SetStrategicTarget(true);
        }
        else
        {
            StrategicZoomState.SetStrategicTarget(rememberedStrategicTarget);
        }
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
            textBuilder.Append(definition.cost[costIndex].amount).Append(' ').Append(definition.cost[costIndex].resourceType.ToString());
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
            StrategicZoomState.SetStrategicTarget(rememberedStrategicTarget);
        if (hudDocument != null)
            Destroy(hudDocument);
    }
}
