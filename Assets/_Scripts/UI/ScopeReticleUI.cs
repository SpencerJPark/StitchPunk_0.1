using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.UIElements;

// Crosshair at the scoped aim point. Comes up on its own after scene load and borrows the scene's shared
// PanelSettings from the first UIDocument it finds (retries each frame until one exists).
public class ScopeReticleUI : MonoBehaviour
{
    private const float SortingOrderAboveHud = 50f;

    private static readonly Color ReticleColor = new Color(1f, 0.95f, 0.75f, 0.95f);

    private UIDocument reticleDocument;
    private VisualElement reticleRoot;
    private bool isReticleShown;

    private World queryWorld;
    private EntityQuery playerQuery;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        if (FindFirstObjectByType<ScopeReticleUI>() != null)
            return;

        GameObject reticleObject = new GameObject("ScopeReticleUI");
        reticleObject.AddComponent<ScopeReticleUI>();
        DontDestroyOnLoad(reticleObject);
    }

    private bool TryBuildReticle()
    {
        PanelSettings sharedPanelSettings = null;
        foreach (UIDocument candidateDocument in FindObjectsByType<UIDocument>(FindObjectsInactive.Include))
        {
            if (candidateDocument != reticleDocument && candidateDocument.panelSettings != null)
            {
                sharedPanelSettings = candidateDocument.panelSettings;
                break;
            }
        }
        if (sharedPanelSettings == null)
            return false;

        if (reticleDocument == null)
        {
            reticleDocument = gameObject.AddComponent<UIDocument>();
            reticleDocument.panelSettings = sharedPanelSettings;
            reticleDocument.sortingOrder = SortingOrderAboveHud;
        }

        VisualElement root = reticleDocument.rootVisualElement;
        if (root == null)
            return false;

        reticleRoot = new VisualElement();
        reticleRoot.pickingMode = PickingMode.Ignore;
        reticleRoot.style.position = Position.Absolute;
        reticleRoot.style.width = ConstGameData.Hud.SCOPE_RETICLE_SIZE_PIXELS;
        reticleRoot.style.height = ConstGameData.Hud.SCOPE_RETICLE_SIZE_PIXELS;
        reticleRoot.style.display = DisplayStyle.None;

        float armLength = (ConstGameData.Hud.SCOPE_RETICLE_SIZE_PIXELS - ConstGameData.Hud.SCOPE_CENTRE_GAP_PIXELS) * 0.5f;
        float farOffset = armLength + ConstGameData.Hud.SCOPE_CENTRE_GAP_PIXELS;
        reticleRoot.Add(BuildBar(0f, (ConstGameData.Hud.SCOPE_RETICLE_SIZE_PIXELS - ConstGameData.Hud.SCOPE_LINE_THICKNESS_PIXELS) * 0.5f, armLength, ConstGameData.Hud.SCOPE_LINE_THICKNESS_PIXELS));
        reticleRoot.Add(BuildBar(farOffset, (ConstGameData.Hud.SCOPE_RETICLE_SIZE_PIXELS - ConstGameData.Hud.SCOPE_LINE_THICKNESS_PIXELS) * 0.5f, armLength, ConstGameData.Hud.SCOPE_LINE_THICKNESS_PIXELS));
        reticleRoot.Add(BuildBar((ConstGameData.Hud.SCOPE_RETICLE_SIZE_PIXELS - ConstGameData.Hud.SCOPE_LINE_THICKNESS_PIXELS) * 0.5f, 0f, ConstGameData.Hud.SCOPE_LINE_THICKNESS_PIXELS, armLength));
        reticleRoot.Add(BuildBar((ConstGameData.Hud.SCOPE_RETICLE_SIZE_PIXELS - ConstGameData.Hud.SCOPE_LINE_THICKNESS_PIXELS) * 0.5f, farOffset, ConstGameData.Hud.SCOPE_LINE_THICKNESS_PIXELS, armLength));
        root.Add(reticleRoot);
        return true;
    }

    private static VisualElement BuildBar(float left, float top, float width, float height)
    {
        VisualElement bar = new VisualElement();
        bar.pickingMode = PickingMode.Ignore;
        bar.style.position = Position.Absolute;
        bar.style.left = left;
        bar.style.top = top;
        bar.style.width = width;
        bar.style.height = height;
        bar.style.backgroundColor = ReticleColor;
        return bar;
    }

    private void OnDestroy()
    {
        if (reticleDocument != null)
            Destroy(reticleDocument);
    }

    private void LateUpdate()
    {
        if (reticleRoot == null && !TryBuildReticle())
            return;

        World world = World.DefaultGameObjectInjectionWorld;
        if (world == null || !world.IsCreated)
        {
            SetReticleShown(false);
            queryWorld = null;
            return;
        }

        if (queryWorld != world)
        {
            queryWorld = world;
            playerQuery = new EntityQueryBuilder(Unity.Collections.Allocator.Temp)
                // No enableable types here: GetSingletonEntity throws on a query that contains one.
                .WithAll<Player, PlayerArsenal, PlayerAimPoint>()
                .WithOptions(EntityQueryOptions.IncludeDisabledEntities)
                .Build(world.EntityManager);
        }

        Camera mainCamera = Camera.main;
        if (playerQuery.IsEmptyIgnoreFilter || mainCamera == null)
        {
            SetReticleShown(false);
            return;
        }

        EntityManager entityManager = world.EntityManager;
        Entity playerEntity = playerQuery.GetSingletonEntity();
        bool isScopingRifle = entityManager.HasComponent<ScopePlayerInput>(playerEntity)
            && entityManager.IsComponentEnabled<ScopePlayerInput>(playerEntity)
            && entityManager.GetComponentData<PlayerArsenal>(playerEntity).equippedGun == ItemType.Rifle;
        if (!isScopingRifle)
        {
            SetReticleShown(false);
            return;
        }

        float3 aimWorldPoint = entityManager.GetComponentData<PlayerAimPoint>(playerEntity).worldPoint;
        Vector3 screenPoint = mainCamera.WorldToScreenPoint(new Vector3(aimWorldPoint.x, aimWorldPoint.y, aimWorldPoint.z));
        if (screenPoint.z <= 0f)
        {
            SetReticleShown(false);
            return;
        }

        // Screen space is bottom-up, panel space is top-down.
        Vector2 panelPoint = RuntimePanelUtils.ScreenToPanel(reticleRoot.panel, new Vector2(screenPoint.x, Screen.height - screenPoint.y));
        reticleRoot.style.left = panelPoint.x - ConstGameData.Hud.SCOPE_RETICLE_SIZE_PIXELS * 0.5f;
        reticleRoot.style.top = panelPoint.y - ConstGameData.Hud.SCOPE_RETICLE_SIZE_PIXELS * 0.5f;
        SetReticleShown(true);
    }

    private void SetReticleShown(bool shown)
    {
        if (shown == isReticleShown)
            return;
        isReticleShown = shown;
        reticleRoot.style.display = shown ? DisplayStyle.Flex : DisplayStyle.None;
    }
}
