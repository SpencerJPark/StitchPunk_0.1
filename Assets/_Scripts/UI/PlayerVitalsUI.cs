using System.Collections.Generic;
using Unity.Entities;
using UnityEngine;
using UnityEngine.UIElements;

// Placeholder until the Rive HUD exists; heart row built in code. Health is stored in half-hearts.
public class PlayerVitalsUI : MonoBehaviour
{
    private const float HeartSizePixels = 32f;
    private const float HeartGapPixels = 6f;
    private const float HudEdgePixels = 16f;
    private const int HalfHeartsPerHeart = 2;
    private const float HurtBlinkHertz = 8f;
    private const float HurtBlinkLowOpacity = 0.25f;

    private static readonly Color HeartFullColor = new Color(0.78f, 0.18f, 0.16f);
    private static readonly Color HeartEmptyColor = new Color(0.12f, 0.1f, 0.1f, 0.9f);

    [SerializeField] private UIDocument vitalsDocument;

    private VisualElement heartRowRoot;
    private readonly List<VisualElement> heartElements = new List<VisualElement>();
    private readonly List<VisualElement> heartHalfFillElements = new List<VisualElement>();
    private bool elementsBuilt;

    private EntityQuery playerQuery;
    private World queryWorld;
    private int lastHealthAmount = int.MinValue;
    private int builtHeartCount = -1;
    private bool lastHealthBarVisible;
    private bool lastBlinkLow;

    private void OnEnable()
    {
        TryBuildElements();
    }

    private void OnDisable()
    {
        if (heartRowRoot != null && heartRowRoot.parent != null)
            heartRowRoot.RemoveFromHierarchy();

        heartRowRoot = null;
        heartElements.Clear();
        heartHalfFillElements.Clear();
        elementsBuilt = false;
        lastHealthAmount = int.MinValue;
        builtHeartCount = -1;
        lastHealthBarVisible = false;
        lastBlinkLow = false;
    }

    private void LateUpdate()
    {
        if (!elementsBuilt && !TryBuildElements())
            return;

        World world = World.DefaultGameObjectInjectionWorld;
        if (world == null || !world.IsCreated)
            return;

        if (queryWorld != world)
        {
            queryWorld = world;
            playerQuery = world.EntityManager.CreateEntityQuery(ComponentType.ReadOnly<Player>());
        }

        if (playerQuery.IsEmptyIgnoreFilter)
            return;

        EntityManager entityManager = world.EntityManager;
        Entity playerEntity = playerQuery.GetSingletonEntity();
        UpdateHearts(entityManager, playerEntity);
        UpdateHurtBlink(entityManager, playerEntity);
    }

    private bool TryBuildElements()
    {
        if (elementsBuilt || vitalsDocument == null)
            return elementsBuilt;

        VisualElement root = vitalsDocument.rootVisualElement;
        if (root == null)
            return false;

        heartRowRoot = new VisualElement();
        heartRowRoot.pickingMode = PickingMode.Ignore;
        heartRowRoot.style.position = Position.Absolute;
        heartRowRoot.style.left = HudEdgePixels;
        heartRowRoot.style.top = HudEdgePixels;
        heartRowRoot.style.flexDirection = FlexDirection.Row;
        heartRowRoot.style.alignItems = Align.Center;
        heartRowRoot.style.display = DisplayStyle.None;
        root.Add(heartRowRoot);
        elementsBuilt = true;
        return true;
    }

    private void RebuildHeartElements(int heartCount)
    {
        heartRowRoot.Clear();
        heartElements.Clear();
        heartHalfFillElements.Clear();

        for (int heartIndex = 0; heartIndex < heartCount; heartIndex++)
        {
            VisualElement heart = new VisualElement();
            heart.pickingMode = PickingMode.Ignore;
            heart.style.width = HeartSizePixels;
            heart.style.height = HeartSizePixels;
            heart.style.marginRight = HeartGapPixels;
            heart.style.borderTopLeftRadius = HeartSizePixels * 0.5f;
            heart.style.borderTopRightRadius = HeartSizePixels * 0.5f;
            heart.style.borderBottomLeftRadius = HeartSizePixels * 0.25f;
            heart.style.borderBottomRightRadius = HeartSizePixels * 0.25f;
            heart.style.backgroundColor = HeartEmptyColor;
            heart.style.overflow = Overflow.Hidden;

            VisualElement halfFill = new VisualElement();
            halfFill.pickingMode = PickingMode.Ignore;
            halfFill.style.position = Position.Absolute;
            halfFill.style.left = 0f;
            halfFill.style.top = 0f;
            halfFill.style.bottom = 0f;
            halfFill.style.width = new Length(0f, LengthUnit.Percent);
            halfFill.style.backgroundColor = HeartFullColor;
            heart.Add(halfFill);

            heartRowRoot.Add(heart);
            heartElements.Add(heart);
            heartHalfFillElements.Add(halfFill);
        }

        builtHeartCount = heartCount;
        lastHealthAmount = int.MinValue;
    }

    private void UpdateHearts(EntityManager entityManager, Entity playerEntity)
    {
        bool hasHealth = entityManager.HasComponent<Health>(playerEntity);
        if (hasHealth != lastHealthBarVisible)
        {
            lastHealthBarVisible = hasHealth;
            heartRowRoot.style.display = hasHealth ? DisplayStyle.Flex : DisplayStyle.None;
        }

        if (!hasHealth)
            return;

        Health health = entityManager.GetComponentData<Health>(playerEntity);
        int heartCount = Mathf.Max(0, (health.healthAmountMax + HalfHeartsPerHeart - 1) / HalfHeartsPerHeart);
        if (heartCount != builtHeartCount)
            RebuildHeartElements(heartCount);

        if (health.healthAmount == lastHealthAmount)
            return;
        lastHealthAmount = health.healthAmount;

        for (int heartIndex = 0; heartIndex < heartCount; heartIndex++)
        {
            int halfHeartsInThisHeart = Mathf.Clamp(health.healthAmount - heartIndex * HalfHeartsPerHeart, 0, HalfHeartsPerHeart);
            float fillPercent = halfHeartsInThisHeart * 100f / HalfHeartsPerHeart;
            heartHalfFillElements[heartIndex].style.width = new Length(fillPercent, LengthUnit.Percent);
        }
    }

    private void UpdateHurtBlink(EntityManager entityManager, Entity playerEntity)
    {
        bool isHurtInvulnerable = entityManager.HasComponent<HurtInvulnerable>(playerEntity)
            && entityManager.IsComponentEnabled<HurtInvulnerable>(playerEntity);
        bool blinkLow = isHurtInvulnerable
            && Mathf.FloorToInt(Time.unscaledTime * HurtBlinkHertz * 2f) % 2 == 1;
        if (blinkLow == lastBlinkLow)
            return;
        lastBlinkLow = blinkLow;
        heartRowRoot.style.opacity = blinkLow ? HurtBlinkLowOpacity : 1f;
    }
}
