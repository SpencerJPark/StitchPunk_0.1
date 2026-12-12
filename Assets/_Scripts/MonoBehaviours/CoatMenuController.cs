using Unity.Cinemachine;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;
using UnityEngine;

public enum CoatMenuPhase { Closed, Opening, Open, Closing }

public class CoatMenuController : MonoBehaviour
{
    private const float MaximumStrategicMixForOpening01 = 0.05f;

    [SerializeField] private Transform stageRoot;
    [SerializeField] private CinemachineCamera coatCamera;
    [SerializeField] private float openingSeconds = 0.6f;
    [SerializeField] private float closingSeconds = 0.35f;
    [SerializeField] private float stageHeightAbovePlayerFeetMetres = 1.2f;
    [SerializeField] private float stageDistanceTowardsCameraMetres = 0.6f;
    [Tooltip("Downward tilt of the coat view. Shallower than the gameplay camera so the world behind the player shows, not the ground.")]
    [SerializeField] private float coatViewPitchDegrees = 8f;
    [Tooltip("CameraManager's active priority is 20, inactive 1.")]
    [SerializeField] private int coatCameraLivePriority = 40;
    [SerializeField] private float viewCorridorRadiusMetres = 1.5f;
    [SerializeField] private float playerChestHeightAbovePlayerFeetMetres = 1.1f;
    [Tooltip("When >= 0 the opening stops advancing at this progress, for mid-open captures.")]
    [SerializeField] private float debugHoldOpeningAtProgress01 = -1f;

    private EntityManager entityManager;
    private EntityQuery playerQuery;
    private EntityQuery activeDialogueQuery;
    private bool queriesCreated;

    private CinemachineBrain rememberedBrain;
    private bool rememberedBrainIgnoredTimeScale;
    private CinemachineBlendDefinition rememberedBrainDefaultBlend;
    private bool brainValuesRemembered;

    public CoatMenuPhase CurrentPhase { get; private set; } = CoatMenuPhase.Closed;
    public float OpenProgress01 { get; private set; }

    public void SetDebugHoldOpeningAtProgress01(float progress01) => debugHoldOpeningAtProgress01 = progress01;

    private void Awake()
    {
        stageRoot.gameObject.SetActive(false);
        coatCamera.Priority = 0;
        TryCreateQueries();
    }

    private void OnDisable() => AbandonOpenCoatAndRestoreWorld();

    private void OnDestroy() => AbandonOpenCoatAndRestoreWorld();

    private void Update()
    {
        PlayerInputManager input = PlayerInputManager.Instance;

        if (CurrentPhase == CoatMenuPhase.Closed)
        {
            if (input != null && input.OpenCoatPressedThisFrame())
                RequestOpen();
            return;
        }

        if ((CurrentPhase == CoatMenuPhase.Opening || CurrentPhase == CoatMenuPhase.Open)
            && input != null && input.CloseCoatPressedThisFrame())
            RequestClose();

        bool pauseMenuOpen = input != null && input.IsPauseMenuOpen;
        if (!pauseMenuOpen)
        {
            AdvanceProgress();
            // StrategicLodDriver leaves Time.timeScale alone when it does not own it and it is not 1, so this ramp is not fought.
            if (CurrentPhase != CoatMenuPhase.Closed)
                Time.timeScale = CoatMenuMath.TimeScaleForOpenProgress(OpenProgress01);
        }
    }

    public bool RequestOpen()
    {
        if (CurrentPhase != CoatMenuPhase.Closed) return false;
        if (!TryGetPlayerEntity(out Entity playerEntity)) return false;
        if (IsPlayerBlockingTheCoat(playerEntity)) return false;
        if (!activeDialogueQuery.IsEmpty) return false;
        if (StrategicZoomState.Mix01 > MaximumStrategicMixForOpening01) return false;
        if (!Mathf.Approximately(Time.timeScale, 1f)) return false;

        Camera mainCamera = Camera.main;
        if (mainCamera == null) return false;
        if (PlayerInputManager.Instance == null || !PlayerInputManager.Instance.OpenCoatMenu()) return false;

        if (entityManager.HasComponent<CoatMenuOpen>(playerEntity))
            entityManager.SetComponentEnabled<CoatMenuOpen>(playerEntity, true);

        PlaceStageInFrontOfPlayer(playerEntity, mainCamera);
        SwitchOnViewCorridor(playerEntity);
        BlendBrainTo(openingSeconds);
        coatCamera.Priority = coatCameraLivePriority;
        OpenProgress01 = 0f;
        CurrentPhase = CoatMenuPhase.Opening;
        return true;
    }

    public void RequestClose()
    {
        if (CurrentPhase != CoatMenuPhase.Opening && CurrentPhase != CoatMenuPhase.Open) return;

        SetBrainBlend(closingSeconds);
        coatCamera.Priority = 0;
        CurrentPhase = CoatMenuPhase.Closing;
    }

    private void AdvanceProgress()
    {
        if (CurrentPhase == CoatMenuPhase.Opening)
        {
            float cap = debugHoldOpeningAtProgress01 >= 0f ? Mathf.Min(1f, debugHoldOpeningAtProgress01) : 1f;
            OpenProgress01 = Mathf.Min(cap, OpenProgress01 + Time.unscaledDeltaTime / openingSeconds);
            if (OpenProgress01 >= 1f)
                CurrentPhase = CoatMenuPhase.Open;
        }
        else if (CurrentPhase == CoatMenuPhase.Closing)
        {
            OpenProgress01 = Mathf.Max(0f, OpenProgress01 - Time.unscaledDeltaTime / closingSeconds);
            if (OpenProgress01 <= 0f)
                FinishClosing();
        }
    }

    private void FinishClosing()
    {
        Time.timeScale = 1f;
        RestoreBrain();
        stageRoot.gameObject.SetActive(false);
        DisableCoatMenuOpenOnPlayer();
        PlayerInputManager.Instance?.CloseCoatMenu();
        CurrentPhase = CoatMenuPhase.Closed;
    }

    private void AbandonOpenCoatAndRestoreWorld()
    {
        if (CurrentPhase == CoatMenuPhase.Closed) return;

        Time.timeScale = 1f;
        RestoreBrain();
        if (coatCamera != null) coatCamera.Priority = 0;
        if (stageRoot != null) stageRoot.gameObject.SetActive(false);
        // Input first: on play-mode exit the world may already be gone and the entity call below can throw.
        if (PlayerInputManager.Instance != null) PlayerInputManager.Instance.CloseCoatMenu();
        DisableCoatMenuOpenOnPlayer();
        OpenProgress01 = 0f;
        CurrentPhase = CoatMenuPhase.Closed;
    }

    private void PlaceStageInFrontOfPlayer(Entity playerEntity, Camera mainCamera)
    {
        Vector3 playerPosition = entityManager.GetComponentData<LocalTransform>(playerEntity).Position;
        // Keeps the gameplay camera's heading, so the push-in stays on one side of the player.
        float gameplayCameraYawDegrees = mainCamera.transform.eulerAngles.y;
        Vector3 levelDirectionAwayFromCamera = Quaternion.Euler(0f, gameplayCameraYawDegrees, 0f) * Vector3.forward;
        stageRoot.rotation = Quaternion.Euler(coatViewPitchDegrees, gameplayCameraYawDegrees, 0f);
        stageRoot.position = playerPosition
            + Vector3.up * stageHeightAbovePlayerFeetMetres
            - levelDirectionAwayFromCamera * stageDistanceTowardsCameraMetres;
        stageRoot.gameObject.SetActive(true);
    }

    private void BlendBrainTo(float blendSeconds)
    {
        if (CinemachineBrain.ActiveBrainCount <= 0) return;

        rememberedBrain = CinemachineBrain.GetActiveBrain(0);
        rememberedBrainIgnoredTimeScale = rememberedBrain.IgnoreTimeScale;
        rememberedBrainDefaultBlend = rememberedBrain.DefaultBlend;
        brainValuesRemembered = true;

        // The blend must keep moving while the world stops.
        rememberedBrain.IgnoreTimeScale = true;
        SetBrainBlend(blendSeconds);
    }

    private void SetBrainBlend(float blendSeconds)
    {
        if (!brainValuesRemembered || rememberedBrain == null) return;
        rememberedBrain.DefaultBlend = new CinemachineBlendDefinition(CinemachineBlendDefinition.Styles.EaseInOut, blendSeconds);
    }

    private void RestoreBrain()
    {
        if (brainValuesRemembered && rememberedBrain != null)
        {
            rememberedBrain.IgnoreTimeScale = rememberedBrainIgnoredTimeScale;
            rememberedBrain.DefaultBlend = rememberedBrainDefaultBlend;
        }
        brainValuesRemembered = false;
        rememberedBrain = null;
    }

    private bool IsPlayerBlockingTheCoat(Entity playerEntity)
    {
        return IsEnabledIfPresent<PlayerKnockedOut>(playerEntity) || IsEnabledIfPresent<CutsceneActor>(playerEntity);
    }

    private bool IsEnabledIfPresent<TComponent>(Entity entity) where TComponent : unmanaged, IComponentData, IEnableableComponent
    {
        return entityManager.HasComponent<TComponent>(entity) && entityManager.IsComponentEnabled<TComponent>(entity);
    }

    private void DisableCoatMenuOpenOnPlayer()
    {
        // Before the entity lookup: on play-mode exit the world may be gone.
        DollhouseViewCorridorState.SwitchOff();
        if (!TryGetPlayerEntity(out Entity playerEntity)) return;

        if (entityManager.HasComponent<CoatMenuOpen>(playerEntity))
            entityManager.SetComponentEnabled<CoatMenuOpen>(playerEntity, false);
        if (entityManager.HasComponent<PlayerViewCorridor>(playerEntity))
            entityManager.SetComponentEnabled<PlayerViewCorridor>(playerEntity, false);
    }

    private void SwitchOnViewCorridor(Entity playerEntity)
    {
        Vector3 viewerPosition = coatCamera.transform.position;
        Vector3 playerFeetPosition = entityManager.GetComponentData<LocalTransform>(playerEntity).Position;
        Vector3 playerChestPosition = playerFeetPosition + Vector3.up * playerChestHeightAbovePlayerFeetMetres;

        if (entityManager.HasComponent<PlayerViewCorridor>(playerEntity))
        {
            entityManager.SetComponentData(playerEntity, new PlayerViewCorridor
            {
                viewerPosition = viewerPosition,
                playerChestPosition = playerChestPosition,
                radiusMetres = viewCorridorRadiusMetres
            });
            entityManager.SetComponentEnabled<PlayerViewCorridor>(playerEntity, true);
        }
        DollhouseViewCorridorState.SwitchOn(viewerPosition, playerChestPosition, viewCorridorRadiusMetres);
    }

    private bool TryGetPlayerEntity(out Entity playerEntity)
    {
        playerEntity = Entity.Null;
        if (!TryCreateQueries() || playerQuery.IsEmpty) return false;

        playerEntity = playerQuery.GetSingletonEntity();
        return true;
    }

    private bool TryCreateQueries()
    {
        if (queriesCreated) return true;

        World world = World.DefaultGameObjectInjectionWorld;
        if (world == null || !world.IsCreated) return false;

        entityManager = world.EntityManager;
        playerQuery = entityManager.CreateEntityQuery(ComponentType.ReadOnly<Player>());
        activeDialogueQuery = entityManager.CreateEntityQuery(ComponentType.ReadOnly<ActiveDialogue>());
        queriesCreated = true;
        return true;
    }
}

// The coat's view corridor for MonoBehaviour renderers (grass); the ECS side reads PlayerViewCorridor on the player.
public static class DollhouseViewCorridorState
{
    public static bool IsOn { get; private set; }
    public static Vector3 ViewerPosition { get; private set; }
    public static Vector3 PlayerChestPosition { get; private set; }
    public static float RadiusMetres { get; private set; }

    public static void SwitchOn(Vector3 viewerPosition, Vector3 playerChestPosition, float radiusMetres)
    {
        IsOn = true;
        ViewerPosition = viewerPosition;
        PlayerChestPosition = playerChestPosition;
        RadiusMetres = radiusMetres;
    }

    public static void SwitchOff() { IsOn = false; }
}
