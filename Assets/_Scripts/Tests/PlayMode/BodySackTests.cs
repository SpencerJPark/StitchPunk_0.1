using NUnit.Framework;
using Unity.Core;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace StitchPunk.Tests.PlayMode
{
    public sealed class BodySackTests
    {
        private const float SECONDS_PER_UPDATE = 0.5f;
        private const float TAILGATE_LOCAL_Z = -2f;

        private World testWorld;
        private EntityManager entityManager;
        private Entity player;

        [SetUp]
        public void SetUp()
        {
            testWorld = new World("BodySackTests");
            entityManager = testWorld.EntityManager;
            testWorld.SetTime(new TimeData(10.0, SECONDS_PER_UPDATE));
            DrainToasts();
            player = CreatePlayer();
            Entity sackPrefab = CreateSack(float3.zero);
            entityManager.AddComponent<Prefab>(sackPrefab);
            entityManager.AddComponentData(entityManager.CreateEntity(), new BodySackPrefab { prefab = sackPrefab });
        }

        [TearDown]
        public void TearDown()
        {
            DrainToasts();
            if (testWorld != null && testWorld.IsCreated) testWorld.Dispose();
            testWorld = null;
        }

        [Test]
        public void HoldingInteractOverABody_LeavesASackWhereItLay()
        {
            Entity body = CreateBody(FactionType.Citizens, new float3(1f, 0f, 2f));
            SetTarget(body);
            SetInput<InteractHeldPlayerInput>(true);
            SetInput<OnInteractPlayerInput>(true);

            RunBagging();
            Assert.IsFalse(entityManager.IsComponentEnabled<Despawn>(body), "one tick is not long enough");
            Assert.IsFalse(entityManager.IsComponentEnabled<OnInteractPlayerInput>(player), "nothing else may read the press");
            RunBagging();
            RunBagging();

            Assert.IsTrue(entityManager.IsComponentEnabled<Despawn>(body));
            Entity sack = FindSack();
            Assert.AreEqual(new float3(1f, 0f, 2f), entityManager.GetComponentData<LocalTransform>(sack).Position);
            Assert.AreEqual(1, entityManager.GetComponentData<ResourceNode>(sack).remaining);
        }

        [Test]
        public void LettingGoEarly_LeavesTheBody()
        {
            Entity body = CreateBody(FactionType.Citizens, float3.zero);
            SetTarget(body);
            SetInput<InteractHeldPlayerInput>(true);
            SetInput<OnInteractPlayerInput>(true);
            RunBagging();
            SetInput<InteractHeldPlayerInput>(false);
            for (int updateIndex = 0; updateIndex < 5; updateIndex++) RunBagging();

            Assert.IsFalse(entityManager.IsComponentEnabled<Despawn>(body));
            Assert.AreEqual(Entity.Null, FindSack());
        }

        [TestCase(FactionType.Player, true, false)]  // the player's own fallen zombie
        [TestCase(FactionType.Citizens, false, false)]  // alive
        [TestCase(FactionType.Citizens, true, true)]    // already getting up
        public void NotEveryoneCanBeBagged(FactionType faction, bool isDead, bool isBeingRevived)
        {
            Entity body = CreateBody(faction, float3.zero);
            entityManager.SetComponentEnabled<Dead>(body, isDead);
            entityManager.SetComponentEnabled<ReviveRequest>(body, isBeingRevived);

            Assert.IsFalse(BodySackRules.CanBeBagged(entityManager, body));
        }

        [Test]
        public void DeadAnimal_IsLeftForGathering()
        {
            Entity carcass = CreateBody(FactionType.Animals, float3.zero);
            entityManager.AddComponent<Animal>(carcass);
            SetTarget(carcass);
            SetInput<OnInteractPlayerInput>(true);
            RunBagging();

            Assert.IsTrue(entityManager.IsComponentEnabled<OnInteractPlayerInput>(player));
        }

        [Test]
        public void PickedUpSack_FollowsThePlayerAndIsOutOfReach()
        {
            Entity sack = PickUpNewSack();

            Assert.IsTrue(entityManager.IsComponentEnabled<PlayerBodyCarry>(player));
            Assert.AreEqual(player, entityManager.GetComponentData<Parent>(sack).Value);
            Assert.AreEqual(player, entityManager.GetComponentData<BodySack>(sack).carrier);
            Assert.AreEqual(0, entityManager.GetComponentData<ResourceNode>(sack).remaining);
            Assert.IsFalse(entityManager.IsComponentEnabled<PlayerInteractable>(sack));
            Assert.AreEqual(1f, entityManager.GetComponentData<SurfaceSpeedFactor>(player).factor, "without it carrying slows nobody");
        }

        [Test]
        public void Drop_PutsTheSackBackWithinReach()
        {
            Entity sack = PickUpNewSack();
            SetInput<OnDropPlayerInput>(true);
            RunCarrying();

            Assert.IsFalse(entityManager.IsComponentEnabled<PlayerBodyCarry>(player));
            Assert.IsFalse(entityManager.HasComponent<Parent>(sack));
            Assert.AreEqual(Entity.Null, entityManager.GetComponentData<BodySack>(sack).carrier);
            Assert.AreEqual(1, entityManager.GetComponentData<ResourceNode>(sack).remaining);
            Assert.IsTrue(entityManager.IsComponentEnabled<PlayerInteractable>(sack));
        }

        [Test]
        public void AttackPresses_AreOnlyTakenWhileCarrying()
        {
            SetInput<OnAttackPlayerInput>(true);
            SetInput<OnFirePressedPlayerInput>(true);
            RunAttackBlock();
            Assert.IsTrue(entityManager.IsComponentEnabled<OnAttackPlayerInput>(player));
            Assert.IsTrue(entityManager.IsComponentEnabled<OnFirePressedPlayerInput>(player));

            PickUpNewSack();
            SetInput<OnParryPlayerInput>(true);
            RunAttackBlock();
            Assert.IsFalse(entityManager.IsComponentEnabled<OnAttackPlayerInput>(player));
            Assert.IsFalse(entityManager.IsComponentEnabled<OnFirePressedPlayerInput>(player));
            Assert.IsFalse(entityManager.IsComponentEnabled<OnParryPlayerInput>(player));
        }

        [Test]
        public void InteractAtTheBackOfTheCaravan_LoadsTheBody()
        {
            Entity caravan = CreateCaravan(30);
            Entity sack = PickUpNewSack();
            PlacePlayer(new float3(0f, 0f, TAILGATE_LOCAL_Z - 1f));
            SetInput<OnInteractPlayerInput>(true);
            RunCarrying();

            DynamicBuffer<ResourceChangeRequest> requests = entityManager.GetBuffer<ResourceChangeRequest>(caravan);
            Assert.AreEqual(1, requests.Length);
            Assert.AreEqual(ResourceType.Corpse, requests[0].resourceType);
            Assert.AreEqual(1, requests[0].value);
            Assert.IsFalse(entityManager.Exists(sack));
            Assert.IsFalse(entityManager.IsComponentEnabled<PlayerBodyCarry>(player));
        }

        [TestCase(2f, -1f, 30)]   // beside it, level with the cab
        [TestCase(0f, -9f, 30)]   // behind it, too far off
        [TestCase(0f, -3f, 2)]    // at the doors, but a body takes more space than is left
        public void InteractAnywhereElseOrWithNoRoom_KeepsTheBodyAndTakesThePress(float playerX, float playerZ, int caravanSpace)
        {
            Entity caravan = CreateCaravan(caravanSpace);
            Entity sack = PickUpNewSack();
            PlacePlayer(new float3(playerX, 0f, playerZ));
            SetInput<OnInteractPlayerInput>(true);
            RunCarrying();

            Assert.AreEqual(0, entityManager.GetBuffer<ResourceChangeRequest>(caravan).Length);
            Assert.IsTrue(entityManager.Exists(sack));
            Assert.IsTrue(entityManager.IsComponentEnabled<PlayerBodyCarry>(player));
            Assert.IsFalse(entityManager.IsComponentEnabled<OnInteractPlayerInput>(player), "no driving off with a body in hand");
        }

        [TestCase(0.9f, FactionType.Citizens, true)]
        [TestCase(0.9f, FactionType.Player, false)]   // nothing to do with one, so the caravan stays usable
        [TestCase(2.5f, FactionType.Citizens, false)]
        public void BodyAtThePlayersFeet_IsTargetedBeforeTheCaravanTheyLeanOn(float bodyDistance, FactionType faction, bool bodyIsTargeted)
        {
            Entity caravan = entityManager.CreateEntity(typeof(PlayerInteractable), typeof(LocalTransform));
            entityManager.SetComponentData(caravan, LocalTransform.FromPosition(new float3(0f, 0f, 3f)));
            entityManager.AddComponentData(caravan, new PlayerInteractableReach { localSegmentStart = float3.zero, localSegmentEnd = new float3(0f, 0f, 4f), radius = 2.8f });
            Entity body = CreateBody(faction, new float3(bodyDistance, 0f, 0f));
            entityManager.AddComponent<PlayerInteractable>(body);

            testWorld.GetOrCreateSystem<PlayerTargetingSystem>().Update(testWorld.Unmanaged);
            entityManager.CompleteAllTrackedJobs();

            Assert.AreEqual(bodyIsTargeted ? body : caravan, entityManager.GetComponentData<Target>(player).entity);
        }

        [Test]
        public void SackThatVanished_FreesThePlayersHands()
        {
            Entity sack = PickUpNewSack();
            entityManager.DestroyEntity(sack);
            RunCarrying();

            Assert.IsFalse(entityManager.IsComponentEnabled<PlayerBodyCarry>(player));
        }

        private static void DrainToasts()
        {
            while (CommandFeedback.TryDequeue(out string _)) { }
        }

        private Entity PickUpNewSack()
        {
            Entity sack = CreateSack(float3.zero);
            SetTarget(sack);
            SetInput<OnInteractPlayerInput>(true);
            RunBagging();
            SetInput<OnInteractPlayerInput>(false);
            return sack;
        }

        private void RunBagging() => testWorld.GetOrCreateSystem<PlayerBagBodySystem>().Update(testWorld.Unmanaged);

        private void RunCarrying() => testWorld.GetOrCreateSystem<PlayerBodyCarrySystem>().Update(testWorld.Unmanaged);

        private void RunAttackBlock() => testWorld.GetOrCreateSystem<PlayerCarryBlocksAttackSystem>().Update(testWorld.Unmanaged);

        private void SetInput<TInput>(bool isPressed) where TInput : unmanaged, IComponentData, IEnableableComponent
        {
            entityManager.SetComponentEnabled<TInput>(player, isPressed);
        }

        private void SetTarget(Entity target)
        {
            entityManager.SetComponentData(player, new Target { entity = target });
            entityManager.SetComponentEnabled<Target>(player, true);
        }

        private void PlacePlayer(float3 position)
        {
            entityManager.SetComponentData(player, LocalTransform.FromPosition(position));
        }

        private Entity FindSack()
        {
            using EntityQuery sackQuery = entityManager.CreateEntityQuery(ComponentType.ReadOnly<BodySack>());
            return sackQuery.IsEmpty ? Entity.Null : sackQuery.GetSingletonEntity();
        }

        private Entity CreatePlayer()
        {
            Entity playerEntity = entityManager.CreateEntity(typeof(Player), typeof(Target), typeof(LocalTransform));
            entityManager.SetComponentData(playerEntity, LocalTransform.Identity);
            entityManager.SetComponentEnabled<Target>(playerEntity, false);
            AddInput<OnInteractPlayerInput>(playerEntity);
            AddInput<InteractHeldPlayerInput>(playerEntity);
            AddInput<OnDropPlayerInput>(playerEntity);
            AddInput<OnAttackPlayerInput>(playerEntity);
            AddInput<OnFirePressedPlayerInput>(playerEntity);
            AddInput<OnParryPlayerInput>(playerEntity);
            return playerEntity;
        }

        private void AddInput<TInput>(Entity playerEntity) where TInput : unmanaged, IComponentData, IEnableableComponent
        {
            entityManager.AddComponent<TInput>(playerEntity);
            entityManager.SetComponentEnabled<TInput>(playerEntity, false);
        }

        private Entity CreateBody(FactionType faction, float3 position)
        {
            Entity body = entityManager.CreateEntity(
                typeof(UnitData), typeof(Faction), typeof(Dead), typeof(Despawn), typeof(ReviveRequest), typeof(LocalTransform));
            entityManager.SetComponentData(body, LocalTransform.FromPosition(position));
            entityManager.SetComponentData(body, new Faction { factionType = faction });
            entityManager.SetComponentEnabled<Despawn>(body, false);
            entityManager.SetComponentEnabled<ReviveRequest>(body, false);
            return body;
        }

        private Entity CreateSack(float3 position)
        {
            Entity sack = entityManager.CreateEntity(
                typeof(BodySack), typeof(ResourceNode), typeof(PlayerInteractable), typeof(LocalTransform));
            entityManager.SetComponentData(sack, LocalTransform.FromPosition(position));
            entityManager.SetComponentData(sack, new ResourceNode { resourceType = ResourceType.Corpse, remaining = 1 });
            return sack;
        }

        private Entity CreateCaravan(int totalSpace)
        {
            Entity caravan = entityManager.CreateEntity(
                typeof(Caravan), typeof(LocalTransform), typeof(ResourceStack), typeof(ResourceChangeRequest), typeof(StorageCapacity));
            entityManager.SetComponentData(caravan, LocalTransform.Identity);
            entityManager.SetComponentData(caravan, new Caravan { tailgateEdgeLocalOffset = new float3(0f, 0.5f, TAILGATE_LOCAL_Z) });
            entityManager.GetBuffer<StorageCapacity>(caravan).Add(new StorageCapacity { resourceType = CargoSpace.SHARED_LIMIT_ROW, cap = totalSpace });
            entityManager.AddComponentData(player, new ResourceLedgerLink { ledgerHolder = caravan });
            return caravan;
        }
    }
}
