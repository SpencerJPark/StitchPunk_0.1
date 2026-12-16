using System.Collections.Generic;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.UIElements;

// World-anchored "[E] verb" prompt for the on-foot player's target node, a harvest progress bar and "+1 Wood" pops.
// Comes up on its own after scene load and borrows the scene's shared PanelSettings (same bootstrap as BuildModeHudPresenter).
public class InteractPromptPresenter : MonoBehaviour
{
    private const float SortingOrderBelowBuildHud = 45f;
    private const float ProgressBarHeight = 4f;
    private const int PopPoolSize = 6;
    // Clears the store's own name and amount label (SmelterStatusPresenter).
    private const float StoreLabelHeight = 58f;
    // A person is taller than the things the prompt height was set for.
    private const float PersonHeadHeight = 16f;

    private sealed class Pop
    {
        public Label label;
        public float age;
        public bool active;
        public Vector3 anchor;
    }

    private UIDocument promptDocument;
    private VisualElement root;
    private VisualElement box;
    private Label verbLabel;
    private Label detailLabel;
    private VisualElement progressTrack;
    private VisualElement progressFill;
    private readonly List<Pop> pops = new List<Pop>(PopPoolSize);

    private World cachedWorld;
    private EntityQuery playerQuery;
    private EntityQuery worldClockQuery;
    private EntityQuery unitLibraryQuery;

    private Entity lastTargetEntity;
    private string lastVerb;
    private string lastName;
    private int lastRemaining = int.MinValue;
    private bool lastSmelter;
    private Vector4 lastStoreNumbers;

    private Entity harvestedNode;
    private int harvestedLastRemaining;
    private Vector3 harvestedLastPosition;
    private ResourceType harvestedType;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        if (FindFirstObjectByType<InteractPromptPresenter>() != null)
            return;

        GameObject presenterObject = new GameObject("InteractPromptPresenter");
        presenterObject.AddComponent<InteractPromptPresenter>();
        DontDestroyOnLoad(presenterObject);
    }

    private void LateUpdate()
    {
        if (!EnsurePanel())
            return;

        UpdatePops(Time.deltaTime);

        bool showPrompt = false;
        World world = World.DefaultGameObjectInjectionWorld;
        if (world != null && world.IsCreated)
        {
            if (world != cachedWorld)
            {
                cachedWorld = world;
                // Player only: a singleton lookup on a query holding an enableable throws every frame.
                playerQuery = world.EntityManager.CreateEntityQuery(ComponentType.ReadOnly<Player>());
                worldClockQuery = world.EntityManager.CreateEntityQuery(ComponentType.ReadOnly<WorldClock>());
                unitLibraryQuery = world.EntityManager.CreateEntityQuery(ComponentType.ReadOnly<UnitDataLibrary>());
                harvestedNode = Entity.Null;
            }
            showPrompt = TickWorld(world.EntityManager);
        }
        else
        {
            harvestedNode = Entity.Null;
        }

        if (!showPrompt)
            box.style.display = DisplayStyle.None;
    }

    private bool TickWorld(EntityManager entityManager)
    {
        if (!playerQuery.TryGetSingletonEntity<Player>(out Entity playerEntity))
            return false;

        bool harvesting = entityManager.HasComponent<PlayerHarvest>(playerEntity)
            && entityManager.IsComponentEnabled<PlayerHarvest>(playerEntity);
        PlayerHarvest harvest = default;
        if (harvesting)
            harvest = entityManager.GetComponentData<PlayerHarvest>(playerEntity);
        TrackYield(entityManager, harvesting, harvest);

        if (!entityManager.HasComponent<PlayerActionMap>(playerEntity)
            || entityManager.GetComponentData<PlayerActionMap>(playerEntity).activeActionMap != ActionMaps.Player)
            return false;
        if (entityManager.HasComponent<PlayerBuildMode>(playerEntity) && entityManager.IsComponentEnabled<PlayerBuildMode>(playerEntity))
            return false;
        // With a body on the shoulder E only unloads it (PlayerBodyCarrySystem).
        if (entityManager.HasComponent<PlayerBodyCarry>(playerEntity) && entityManager.IsComponentEnabled<PlayerBodyCarry>(playerEntity))
            return TryShowCarryPrompt(entityManager, playerEntity);
        // Before the target: ShopTalkSystem takes the press first, so this is what E will do.
        if (TryShowTalkPrompt(entityManager, playerEntity))
            return true;
        if (!entityManager.HasComponent<Target>(playerEntity) || !entityManager.IsComponentEnabled<Target>(playerEntity))
            return false;

        Entity targetEntity = entityManager.GetComponentData<Target>(playerEntity).entity;
        if (targetEntity == Entity.Null || !EntityWorldPosition.TryGet(entityManager, targetEntity, out float3 position))
            return false;
        if (entityManager.HasComponent<CampLootLocked>(targetEntity))
            return false;

        if (BodySackRules.CanBeBagged(entityManager, targetEntity))
        {
            ShowBodyPrompt(entityManager, playerEntity, targetEntity);
            return PlaceBoxAbove(position, 0f);
        }

        if (entityManager.HasComponent<CampStore>(targetEntity))
        {
            ShowStorePrompt(entityManager, playerEntity, targetEntity, harvesting && harvest.node == targetEntity);
            return PlaceBoxAbove(position, StoreLabelHeight);
        }

        if (entityManager.HasComponent<GeneratorFuel>(targetEntity))
        {
            ShowGeneratorPrompt(entityManager, targetEntity);
            return PlaceBoxAbove(position, StoreLabelHeight);
        }

        bool isSmelter = entityManager.HasComponent<Smelter>(targetEntity);
        bool isNode = entityManager.HasComponent<ResourceNode>(targetEntity);
        if (!isSmelter && !isNode)
            return false;

        ResourceNode node = default;
        if (isNode)
        {
            node = entityManager.GetComponentData<ResourceNode>(targetEntity);
            if (!isSmelter && node.remaining <= 0)
                return false;
        }

        string verb;
        string nodeName = null;
        int remaining = 0;
        if (isSmelter)
        {
            verb = "Tend smelter";
        }
        else
        {
            FixedString32Bytes presentationVerb = default;
            FixedString32Bytes presentationName = default;
            if (entityManager.HasComponent<ResourceNodePresentation>(targetEntity))
            {
                ResourceNodePresentation presentation = entityManager.GetComponentData<ResourceNodePresentation>(targetEntity);
                presentationVerb = presentation.interactVerb;
                presentationName = presentation.nodeName;
            }
            verb = presentationVerb.Length > 0 ? presentationVerb.ToString() : ResourceNodeFeedbackRules.DefaultInteractVerb(node.resourceType);
            nodeName = presentationName.Length > 0 ? presentationName.ToString() : ResourceNodeFeedbackRules.DefaultNodeName(node.resourceType);
            remaining = node.remaining;
        }

        // Rebuild strings only on change, to avoid per-frame garbage.
        if (targetEntity != lastTargetEntity || isSmelter != lastSmelter || verb != lastVerb || nodeName != lastName || remaining != lastRemaining)
        {
            lastTargetEntity = targetEntity;
            lastSmelter = isSmelter;
            lastVerb = verb;
            lastName = nodeName;
            lastRemaining = remaining;
            verbLabel.text = "[E] " + verb;
            if (isSmelter)
            {
                detailLabel.style.display = DisplayStyle.None;
            }
            else
            {
                detailLabel.style.display = DisplayStyle.Flex;
                detailLabel.text = nodeName + " · " + remaining + " " + ResourceNodeFeedbackRules.ResourceUnitName(node.resourceType);
            }
        }

        float fraction = 0f;
        bool showProgress = harvesting && harvest.node == targetEntity;
        if (showProgress)
        {
            if (!isSmelter && entityManager.HasComponent<TreeFelling>(targetEntity))
            {
                // A tree fills one bar over the whole chop rather than one per wood (OS-D30).
                fraction = TreeFellingRules.ChopFraction(entityManager.GetComponentData<TreeFelling>(targetEntity), node.remaining);
            }
            else
            {
                float duration = isSmelter ? ConstGameData.Gathering.SMELTER_TEND_TICK_SECONDS : ConstGameData.Gathering.PLAYER_HARVEST_SECONDS;
                fraction = Mathf.Clamp01(harvest.timer / duration);
            }
        }
        ShowProgress(showProgress, fraction);
        return PlaceBoxAbove(position, 0f);
    }

    private bool TryShowTalkPrompt(EntityManager entityManager, Entity playerEntity)
    {
        if (!entityManager.HasComponent<PlayerTalkTarget>(playerEntity))
            return false;
        PlayerTalkTarget talkTarget = entityManager.GetComponentData<PlayerTalkTarget>(playerEntity);
        bool someoneIsThere = talkTarget.person != Entity.Null;
        Entity shownEntity = someoneIsThere ? talkTarget.person : talkTarget.shop;
        if (!entityManager.Exists(talkTarget.shop) || !EntityWorldPosition.TryGet(entityManager, shownEntity, out float3 position))
            return false;

        if (shownEntity != lastTargetEntity)
        {
            lastTargetEntity = shownEntity;
            detailLabel.style.display = DisplayStyle.Flex;
            if (someoneIsThere) verbLabel.text = "[E] Talk";
            if (someoneIsThere) detailLabel.text = ShopPeople.NameAndTrade(entityManager, talkTarget.shop, talkTarget.person);
        }
        // Every frame: the shop can shut, or change hands, while the player stands there.
        if (!someoneIsThere) DescribeCounter(entityManager, playerEntity, talkTarget.shop);
        ShowProgress(false, 0f);
        return PlaceBoxAbove(position, PersonHeadHeight);
    }

    private bool TryShowCarryPrompt(EntityManager entityManager, Entity playerEntity)
    {
        Entity unloadPlace = entityManager.GetComponentData<PlayerBodyCarry>(playerEntity).unloadPlace;
        if (!EntityWorldPosition.TryGet(entityManager, playerEntity, out float3 position))
            return false;

        bool hasRoom = unloadPlace != Entity.Null && entityManager.Exists(unloadPlace)
            && PlayerCargo.RoomFor(entityManager, BodySackRules.LedgerOf(entityManager, playerEntity, unloadPlace), ResourceType.Corpse) > 0;
        Vector4 carryNumbers = new Vector4(hasRoom ? 1f : 0f, unloadPlace.Index, 0f, 0f);
        if (lastTargetEntity != playerEntity || carryNumbers != lastStoreNumbers)
        {
            lastTargetEntity = playerEntity;
            lastStoreNumbers = carryNumbers;
            bool isStore = unloadPlace != Entity.Null && entityManager.HasComponent<CampStore>(unloadPlace);
            verbLabel.text = !hasRoom ? "[G] Put down" : (isStore ? "[E] Store body" : "[E] Load body") + " \u00B7 [G] Put down";
            detailLabel.style.display = DisplayStyle.Flex;
            detailLabel.text = unloadPlace == Entity.Null || hasRoom ? "Carrying a body"
                : isStore ? "This store is full" : PlayerCargo.NoRoomMessage(ResourceType.Corpse);
        }
        ShowProgress(false, 0f);
        return PlaceBoxAbove(position, PersonHeadHeight);
    }

    // The choice over a dead NPC: bag it, or spend a round to raise it on the spot.
    private void ShowBodyPrompt(EntityManager entityManager, Entity playerEntity, Entity bodyEntity)
    {
        int reviverSlot = 0;
        int revivalRounds = 0;
        if (entityManager.HasComponent<PlayerEquipmentSlots>(playerEntity)
            && unitLibraryQuery.TryGetSingleton(out UnitDataLibrary unitLibrary)
            && BodySackRules.CanBeRevived(entityManager, bodyEntity, in unitLibrary))
        {
            reviverSlot = BodySackRules.ReviverSlot(entityManager.GetComponentData<PlayerEquipmentSlots>(playerEntity));
            DynamicBuffer<ResourceStack> stack = entityManager.GetBuffer<ResourceStack>(ResourceLedger.HolderOf(entityManager, playerEntity), true);
            revivalRounds = ResourceLedger.Get(in stack, ResourceType.RevivalRound);
        }

        Vector4 bodyNumbers = new Vector4(reviverSlot, revivalRounds, 0f, 0f);
        if (bodyEntity != lastTargetEntity || bodyNumbers != lastStoreNumbers)
        {
            lastTargetEntity = bodyEntity;
            lastStoreNumbers = bodyNumbers;
            verbLabel.text = "[E] Bag up" + (reviverSlot > 0 ? " \u00B7 [" + reviverSlot + "] Revive" : "");
            detailLabel.style.display = DisplayStyle.Flex;
            detailLabel.text = reviverSlot == 0 ? "Dead body"
                : revivalRounds == 0 ? "Dead body \u00B7 no revival rounds"
                : "Dead body \u00B7 " + revivalRounds + (revivalRounds == 1 ? " revival round" : " revival rounds");
        }

        bool isBagging = entityManager.HasComponent<PlayerBagging>(playerEntity) && entityManager.IsComponentEnabled<PlayerBagging>(playerEntity);
        float bagFraction = isBagging
            ? Mathf.Clamp01(entityManager.GetComponentData<PlayerBagging>(playerEntity).timer / ConstGameData.Gathering.BAG_BODY_SECONDS)
            : 0f;
        ShowProgress(isBagging, bagFraction);
    }

    private static string CounterName(ShopCounter counter)
    {
        string shopName = counter.shopName.ToString();
        return shopName.Length == 0 ? "Shop" : char.ToUpperInvariant(shopName[0]) + shopName.Substring(1);
    }

    private void DescribeCounter(EntityManager entityManager, Entity playerEntity, Entity counterEntity)
    {
        ShopCounter counter = entityManager.GetComponentData<ShopCounter>(counterEntity);
        float timeOfDay01 = worldClockQuery.TryGetSingleton(out WorldClock worldClock) ? worldClock.timeOfDay01 : 0f;
        switch (counter.owner)
        {
            case ShopOwner.ToLet:
                verbLabel.text = "[E] Empty shop";
                detailLabel.text = "To take over for " + counter.priceToTakeOver + " Currency";
                break;
            case ShopOwner.Player:
                verbLabel.text = "[E] Your shop";
                detailLabel.text = ShopTalkLines.WhoServes(in counter, counter.server == playerEntity, timeOfDay01);
                break;
            default:
                verbLabel.text = CounterName(counter);
                detailLabel.text = ShopTalkLines.WhyNobodyServes(timeOfDay01, counter.opensAtHour, counter.closesAtHour);
                break;
        }
    }

    private void ShowGeneratorPrompt(EntityManager entityManager, Entity generatorEntity)
    {
        GeneratorFuel fuel = entityManager.GetComponentData<GeneratorFuel>(generatorEntity);
        Vector4 generatorNumbers = new Vector4(fuel.woodInHopper, fuel.isSwitchedOff ? 1f : 0f, 0f, 0f);
        if (generatorEntity != lastTargetEntity || generatorNumbers != lastStoreNumbers)
        {
            lastTargetEntity = generatorEntity;
            lastStoreNumbers = generatorNumbers;
            verbLabel.text = "[E] Load wood \u00B7 [Shift+E] Switch " + (fuel.isSwitchedOff ? "on" : "off");
            detailLabel.style.display = DisplayStyle.Flex;
            detailLabel.text = fuel.woodInHopper + "/" + ConstGameData.Power.WOOD_GENERATOR_HOPPER_CAP + " wood";
        }
        ShowProgress(false, 0f);
    }

    // At a store (OS-D37): both amounts, since what fits in the caravan is the choice being made. The bar is how full the caravan is.
    private void ShowStorePrompt(EntityManager entityManager, Entity playerEntity, Entity storeEntity, bool moving)
    {
        ResourceType storedType = entityManager.GetComponentData<CampStore>(storeEntity).resourceType;
        Entity caravanLedger = ResourceLedger.HolderOf(entityManager, playerEntity);
        DynamicBuffer<ResourceStack> storedRows = entityManager.GetBuffer<ResourceStack>(storeEntity, true);
        DynamicBuffer<ResourceStack> caravanRows = entityManager.GetBuffer<ResourceStack>(caravanLedger, true);
        DynamicBuffer<StorageCapacity> caravanCapacities = entityManager.GetBuffer<StorageCapacity>(caravanLedger, true);
        CargoSpace.TryGetSharedLimit(in caravanCapacities, out int cargoLimit);
        int usedSpace = CargoSpace.UsedSpace(in caravanRows);

        Vector4 storeNumbers = new Vector4(
            ResourceLedger.GetHeldHere(in storedRows, storedType), ResourceLedger.GetHeldHere(in caravanRows, storedType), usedSpace, cargoLimit);
        if (storeEntity != lastTargetEntity || storeNumbers != lastStoreNumbers)
        {
            lastTargetEntity = storeEntity;
            lastStoreNumbers = storeNumbers;
            string storedName = ResourceNodeFeedbackRules.ResourceUnitName(storedType);
            verbLabel.text = "[E] Load " + storedName + " · [Shift+E] Put away";
            detailLabel.style.display = DisplayStyle.Flex;
            detailLabel.text = (int)storeNumbers.x + " " + storedName + " here · " + (int)storeNumbers.y + " aboard · caravan "
                + usedSpace + (cargoLimit > 0 ? "/" + cargoLimit : "");
        }
        ShowProgress(moving && cargoLimit > 0, cargoLimit > 0 ? Mathf.Clamp01((float)usedSpace / cargoLimit) : 0f);
    }

    private void ShowProgress(bool visible, float fraction)
    {
        progressTrack.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
        progressFill.style.width = Length.Percent(fraction * 100f);
    }

    private bool PlaceBoxAbove(float3 position, float raisedByPixels)
    {
        Camera mainCamera = Camera.main;
        if (mainCamera == null)
            return false;
        Vector3 anchor = new Vector3(position.x, position.y + ConstGameData.Feedback.PROMPT_HEIGHT_METRES, position.z);
        if (mainCamera.WorldToViewportPoint(anchor).z <= 0f)
            return false;

        Vector2 panelPosition = RuntimePanelUtils.CameraTransformWorldToPanel(root.panel, anchor, mainCamera);
        box.style.display = DisplayStyle.Flex;
        float boxWidth = float.IsNaN(box.resolvedStyle.width) ? 0f : box.resolvedStyle.width;
        float boxHeight = float.IsNaN(box.resolvedStyle.height) ? 0f : box.resolvedStyle.height;
        box.style.left = panelPosition.x - boxWidth * 0.5f;
        box.style.top = panelPosition.y - boxHeight - raisedByPixels;
        return true;
    }

    private void TrackYield(EntityManager entityManager, bool harvesting, PlayerHarvest harvest)
    {
        if (!harvesting)
        {
            harvestedNode = Entity.Null;
            return;
        }

        Entity node = harvest.node;
        bool exists = node != Entity.Null && entityManager.Exists(node) && entityManager.HasComponent<ResourceNode>(node);
        if (node != harvestedNode)
        {
            harvestedNode = node;
            harvestedLastRemaining = exists ? entityManager.GetComponentData<ResourceNode>(node).remaining : 0;
            if (exists)
            {
                harvestedType = entityManager.GetComponentData<ResourceNode>(node).resourceType;
                CacheHarvestedPosition(entityManager, node);
            }
            return;
        }

        if (exists)
        {
            ResourceNode current = entityManager.GetComponentData<ResourceNode>(node);
            harvestedType = current.resourceType;
            CacheHarvestedPosition(entityManager, node);
            int dropped = harvestedLastRemaining - current.remaining;
            // A felled tree's wood went into its logs, not the ledger; the log pickup posts its own toast.
            if (dropped > 0 && !entityManager.HasComponent<TreeFelling>(node))
                SpawnPop(dropped, harvestedType, HarvestedAnchor());
            harvestedLastRemaining = current.remaining;
        }
        else if (harvestedLastRemaining == 1)
        {
            // Unkeyed nodes are destroyed when emptied, so the last yield is seen as the node vanishing.
            SpawnPop(1, harvestedType, HarvestedAnchor());
            harvestedLastRemaining = 0;
        }
    }

    private void CacheHarvestedPosition(EntityManager entityManager, Entity node)
    {
        if (EntityWorldPosition.TryGet(entityManager, node, out float3 position))
        {
            harvestedLastPosition = new Vector3(position.x, position.y, position.z);
        }
    }

    private Vector3 HarvestedAnchor()
    {
        return harvestedLastPosition + Vector3.up * ConstGameData.Feedback.PROMPT_HEIGHT_METRES;
    }

    private void SpawnPop(int amount, ResourceType resourceType, Vector3 anchor)
    {
        Pop pop = null;
        foreach (Pop candidate in pops)
        {
            if (!candidate.active)
            {
                pop = candidate;
                break;
            }
        }
        if (pop == null)
            return;

        pop.active = true;
        pop.age = 0f;
        pop.anchor = anchor;
        pop.label.text = "+" + amount + " " + ResourceNodeFeedbackRules.ResourceDisplayName(resourceType);
        pop.label.style.display = DisplayStyle.Flex;
    }

    private void UpdatePops(float deltaTime)
    {
        Camera mainCamera = Camera.main;
        foreach (Pop pop in pops)
        {
            if (!pop.active)
                continue;

            pop.age += deltaTime;
            float normalized = pop.age / ConstGameData.Feedback.YIELD_POP_SECONDS;
            if (normalized >= 1f || mainCamera == null)
            {
                pop.active = false;
                pop.label.style.display = DisplayStyle.None;
                continue;
            }

            if (mainCamera.WorldToViewportPoint(pop.anchor).z <= 0f)
            {
                pop.label.style.display = DisplayStyle.None;
                continue;
            }

            Vector2 panelPosition = RuntimePanelUtils.CameraTransformWorldToPanel(root.panel, pop.anchor, mainCamera);
            float labelWidth = float.IsNaN(pop.label.resolvedStyle.width) ? 0f : pop.label.resolvedStyle.width;
            pop.label.style.display = DisplayStyle.Flex;
            pop.label.style.left = panelPosition.x - labelWidth * 0.5f;
            pop.label.style.top = panelPosition.y - normalized * ConstGameData.Feedback.YIELD_POP_RISE_PIXELS;
            pop.label.style.opacity = 1f - normalized;
        }
    }

    private bool EnsurePanel()
    {
        if (root != null)
            return true;

        PanelSettings sharedPanelSettings = null;
        foreach (UIDocument candidateDocument in FindObjectsByType<UIDocument>(FindObjectsInactive.Include))
        {
            if (candidateDocument != promptDocument && candidateDocument.panelSettings != null)
            {
                sharedPanelSettings = candidateDocument.panelSettings;
                break;
            }
        }
        if (sharedPanelSettings == null)
            return false;

        if (promptDocument == null)
        {
            promptDocument = gameObject.AddComponent<UIDocument>();
            promptDocument.panelSettings = sharedPanelSettings;
            promptDocument.sortingOrder = SortingOrderBelowBuildHud;
        }

        VisualElement documentRoot = promptDocument.rootVisualElement;
        if (documentRoot == null)
            return false;

        box = new VisualElement();
        box.pickingMode = PickingMode.Ignore;
        box.style.position = Position.Absolute;
        box.style.display = DisplayStyle.None;
        box.style.backgroundColor = new Color(0.05f, 0.05f, 0.07f, 0.8f);
        box.style.paddingLeft = 8f;
        box.style.paddingRight = 8f;
        box.style.paddingTop = 4f;
        box.style.paddingBottom = 4f;
        box.style.borderTopLeftRadius = 6f;
        box.style.borderTopRightRadius = 6f;
        box.style.borderBottomLeftRadius = 6f;
        box.style.borderBottomRightRadius = 6f;
        box.style.alignItems = Align.Center;

        verbLabel = new Label();
        verbLabel.pickingMode = PickingMode.Ignore;
        verbLabel.style.fontSize = 16f;
        verbLabel.style.unityFontStyleAndWeight = FontStyle.Bold;
        verbLabel.style.color = Color.white;
        box.Add(verbLabel);

        detailLabel = new Label();
        detailLabel.pickingMode = PickingMode.Ignore;
        detailLabel.style.fontSize = 13f;
        detailLabel.style.color = new Color(1f, 1f, 1f, 0.75f);
        box.Add(detailLabel);

        progressTrack = new VisualElement();
        progressTrack.pickingMode = PickingMode.Ignore;
        progressTrack.style.alignSelf = Align.Stretch;
        progressTrack.style.height = ProgressBarHeight;
        progressTrack.style.marginTop = 4f;
        progressTrack.style.backgroundColor = new Color(1f, 1f, 1f, 0.15f);
        progressTrack.style.display = DisplayStyle.None;

        progressFill = new VisualElement();
        progressFill.pickingMode = PickingMode.Ignore;
        progressFill.style.height = ProgressBarHeight;
        progressFill.style.width = Length.Percent(0f);
        progressFill.style.backgroundColor = new Color(1f, 0.78f, 0.3f, 1f);
        progressTrack.Add(progressFill);
        box.Add(progressTrack);
        documentRoot.Add(box);

        for (int popIndex = 0; popIndex < PopPoolSize; popIndex++)
        {
            Label popLabel = new Label();
            popLabel.pickingMode = PickingMode.Ignore;
            popLabel.style.position = Position.Absolute;
            popLabel.style.display = DisplayStyle.None;
            popLabel.style.fontSize = 18f;
            popLabel.style.unityFontStyleAndWeight = FontStyle.Bold;
            popLabel.style.color = new Color(1f, 0.78f, 0.3f, 1f);
            popLabel.style.unityTextOutlineColor = new Color(0.05f, 0.05f, 0.07f, 1f);
            popLabel.style.unityTextOutlineWidth = 1f;
            documentRoot.Add(popLabel);
            pops.Add(new Pop { label = popLabel });
        }

        root = documentRoot;
        return true;
    }

    private void OnDestroy()
    {
        if (promptDocument != null)
            Destroy(promptDocument);
    }
}
