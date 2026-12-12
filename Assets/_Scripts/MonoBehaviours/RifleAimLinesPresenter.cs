using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;
using UnityEngine;

// Two converging aim lines while the rifle quick-shot is held; they go solid in the power-shot window.
// Comes up on its own after scene load, no scene object needed.
public class RifleAimLinesPresenter : MonoBehaviour
{
    private const float FallbackStartHalfAngleDegrees = 25f;
    private const float FallbackCloseSeconds = 0.9f;
    private const float FallbackPowerMaxHalfAngleDegrees = 2f;
    private const float FallbackRangeMeters = 20f;
    private const float ChestHeightMeters = 1f;
    private const float LineWidthMeters = 0.07f;
    private const float DashLengthMeters = 0.4f;
    private const int DashTexturePixels = 16;

    private static readonly Color DottedColor = new Color(1f, 0.95f, 0.7f, 0.55f);
    private static readonly Color SolidColor = new Color(1f, 0.6f, 0.2f, 1f);

    private LineRenderer leftLine;
    private LineRenderer rightLine;
    private Material dottedMaterial;
    private Material solidMaterial;
    private Texture2D dashTexture;
    private Texture2D solidTexture;
    private bool isSolidApplied;

    private World queryWorld;
    private EntityQuery playerQuery;
    private EntityQuery libraryQuery;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        if (FindFirstObjectByType<RifleAimLinesPresenter>() != null)
            return;

        GameObject presenterObject = new GameObject("RifleAimLinesPresenter");
        presenterObject.AddComponent<RifleAimLinesPresenter>();
        DontDestroyOnLoad(presenterObject);
    }

    private void Awake()
    {
        dashTexture = BuildDashTexture();
        solidTexture = new Texture2D(1, 1, TextureFormat.RGBA32, false);
        solidTexture.SetPixel(0, 0, Color.white);
        solidTexture.Apply();

        Shader spriteShader = Shader.Find("Sprites/Default");
        dottedMaterial = new Material(spriteShader) { mainTexture = dashTexture };
        solidMaterial = new Material(spriteShader) { mainTexture = solidTexture };

        leftLine = CreateLine("LeftLine");
        rightLine = CreateLine("RightLine");
        ApplyLook(false);
        SetLinesVisible(false);
    }

    private void OnDestroy()
    {
        if (dottedMaterial != null) Destroy(dottedMaterial);
        if (solidMaterial != null) Destroy(solidMaterial);
        if (dashTexture != null) Destroy(dashTexture);
        if (solidTexture != null) Destroy(solidTexture);
    }

    private static Texture2D BuildDashTexture()
    {
        Texture2D texture = new Texture2D(DashTexturePixels, 1, TextureFormat.RGBA32, false);
        texture.wrapMode = TextureWrapMode.Repeat;
        texture.filterMode = FilterMode.Point;
        for (int pixelIndex = 0; pixelIndex < DashTexturePixels; pixelIndex++)
        {
            bool isDash = pixelIndex < DashTexturePixels / 2;
            texture.SetPixel(pixelIndex, 0, isDash ? Color.white : new Color(1f, 1f, 1f, 0f));
        }
        texture.Apply();
        return texture;
    }

    private LineRenderer CreateLine(string lineName)
    {
        GameObject lineObject = new GameObject(lineName);
        lineObject.transform.SetParent(transform, false);
        LineRenderer line = lineObject.AddComponent<LineRenderer>();
        line.useWorldSpace = true;
        line.positionCount = 2;
        line.widthMultiplier = LineWidthMeters;
        line.textureMode = LineTextureMode.Tile;
        line.alignment = LineAlignment.View;
        line.textureScale = new Vector2(1f / (DashLengthMeters * 2f), 1f);
        line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        line.receiveShadows = false;
        return line;
    }

    private void ApplyLook(bool solid)
    {
        Material material = solid ? solidMaterial : dottedMaterial;
        Color color = solid ? SolidColor : DottedColor;
        foreach (LineRenderer line in new[] { leftLine, rightLine })
        {
            line.sharedMaterial = material;
            line.startColor = color;
            line.endColor = color;
        }
        isSolidApplied = solid;
    }

    private void SetLinesVisible(bool visible)
    {
        if (leftLine.enabled != visible) leftLine.enabled = visible;
        if (rightLine.enabled != visible) rightLine.enabled = visible;
    }

    private void LateUpdate()
    {
        World world = World.DefaultGameObjectInjectionWorld;
        if (world == null || !world.IsCreated)
        {
            queryWorld = null;
            SetLinesVisible(false);
            return;
        }

        if (queryWorld != world)
        {
            queryWorld = world;
            playerQuery = new EntityQueryBuilder(Unity.Collections.Allocator.Temp)
                // No enableable types here: GetSingletonEntity throws on a query that contains one.
                .WithAll<Player, PlayerArsenal, AimDirection, LocalTransform>()
                .WithOptions(EntityQueryOptions.IncludeDisabledEntities)
                .Build(world.EntityManager);
            libraryQuery = world.EntityManager.CreateEntityQuery(ComponentType.ReadOnly<ItemLibrary>());
        }

        if (playerQuery.IsEmptyIgnoreFilter)
        {
            SetLinesVisible(false);
            return;
        }

        EntityManager entityManager = world.EntityManager;
        Entity playerEntity = playerQuery.GetSingletonEntity();
        bool isChargingRifle = entityManager.HasComponent<PlayerRifleCharge>(playerEntity)
            && entityManager.IsComponentEnabled<PlayerRifleCharge>(playerEntity)
            && entityManager.GetComponentData<PlayerArsenal>(playerEntity).equippedGun == ItemType.Rifle;
        if (!isChargingRifle)
        {
            SetLinesVisible(false);
            return;
        }

        ReadRifleTuning(libraryQuery, out float startHalfAngle, out float closeSeconds, out float powerMaxHalfAngle, out float rangeMeters);

        float elapsed = entityManager.GetComponentData<PlayerRifleCharge>(playerEntity).elapsed;
        float halfAngleDegrees = PlayerCombatRules.RifleLinesHalfAngle(elapsed, startHalfAngle, closeSeconds);

        float3 aimDirection = entityManager.GetComponentData<AimDirection>(playerEntity).direction;
        aimDirection.y = 0f;
        if (math.lengthsq(aimDirection) < 1e-6f)
        {
            SetLinesVisible(false);
            return;
        }
        aimDirection = math.normalize(aimDirection);

        float3 playerPosition = entityManager.GetComponentData<LocalTransform>(playerEntity).Position;
        Vector3 origin = new Vector3(playerPosition.x, playerPosition.y + ChestHeightMeters, playerPosition.z);

        DrawLine(leftLine, origin, aimDirection, halfAngleDegrees, rangeMeters);
        DrawLine(rightLine, origin, aimDirection, -halfAngleDegrees, rangeMeters);

        bool inPowerWindow = halfAngleDegrees <= powerMaxHalfAngle;
        if (inPowerWindow != isSolidApplied)
            ApplyLook(inPowerWindow);
        SetLinesVisible(true);
    }

    private void DrawLine(LineRenderer line, Vector3 origin, float3 aimDirection, float angleDegrees, float rangeMeters)
    {
        quaternion yaw = quaternion.AxisAngle(math.up(), math.radians(angleDegrees));
        float3 direction = math.mul(yaw, aimDirection);
        line.SetPosition(0, origin);
        line.SetPosition(1, origin + new Vector3(direction.x, direction.y, direction.z) * rangeMeters);
    }

    private static void ReadRifleTuning(EntityQuery libraryQuery, out float startHalfAngle, out float closeSeconds,
        out float powerMaxHalfAngle, out float rangeMeters)
    {
        startHalfAngle = FallbackStartHalfAngleDegrees;
        closeSeconds = FallbackCloseSeconds;
        powerMaxHalfAngle = FallbackPowerMaxHalfAngleDegrees;
        rangeMeters = FallbackRangeMeters;

        if (libraryQuery.IsEmptyIgnoreFilter)
            return;

        BlobAssetReference<ItemLibraryBlob> library = libraryQuery.GetSingleton<ItemLibrary>().library;
        int rifleIndex = (int)ItemType.Rifle;
        if (!library.IsCreated || rifleIndex >= library.Value.items.Length)
            return;

        ref ItemBlob rifle = ref library.Value.items[rifleIndex];
        if (rifle.aimLinesStartHalfAngleDegrees > 0f) startHalfAngle = rifle.aimLinesStartHalfAngleDegrees;
        if (rifle.aimLinesCloseSeconds > 0f) closeSeconds = rifle.aimLinesCloseSeconds;
        if (rifle.powerShotMaxHalfAngleDegrees > 0f) powerMaxHalfAngle = rifle.powerShotMaxHalfAngleDegrees;
        if (rifle.playerProjectileRange > 0f) rangeMeters = rifle.playerProjectileRange;
    }
}
