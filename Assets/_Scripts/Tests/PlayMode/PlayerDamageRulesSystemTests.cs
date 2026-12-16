using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;

namespace StitchPunk.Tests.PlayMode
{
    public sealed class PlayerDamageRulesSystemTests
    {
        private World testWorld;
        private Entity player;
        private DamageBus damageBus;

        [SetUp]
        public void SetUp()
        {
            testWorld = new World("PlayerDamageRulesSystemTests");
            EntityManager entityManager = testWorld.EntityManager;
            entityManager.CreateEntity(typeof(GameSceneTag));
            damageBus = new DamageBus
            {
                raw = new NativeQueue<DamageEvent>(Allocator.Persistent),
                resolved = new NativeQueue<DamageEvent>(Allocator.Persistent),
            };
            entityManager.AddComponentData(entityManager.CreateEntity(), damageBus);
            player = entityManager.CreateEntity(typeof(Player), typeof(PlayerCombatSettings));
            entityManager.SetComponentData(player, new PlayerCombatSettings { halfHeartsPerHit = 2 });
        }

        [TearDown]
        public void TearDown()
        {
            testWorld.Dispose();
            damageBus.raw.Dispose();
            damageBus.resolved.Dispose();
        }

        // Bandits and animals both hit with DamageSource.Claw: only the attack that names its own cost is cheaper.
        [TestCase(1, 1, TestName = "AnAttackWithItsOwnCostTakesThatManyHalfHearts")]
        [TestCase(0, 2, TestName = "AnyOtherHitTakesAWholeHeart")]
        public void HitOnThePlayer_CostsHearts(int halfHeartsFromPlayer, int expectedHalfHearts)
        {
            damageBus.resolved.Enqueue(new DamageEvent
            {
                targetEntity = player, damageSource = DamageSource.Claw, damageAmount = 8, halfHeartsFromPlayer = halfHeartsFromPlayer,
            });

            testWorld.GetOrCreateSystem<PlayerDamageRulesSystem>().Update(testWorld.Unmanaged);

            Assert.IsTrue(damageBus.resolved.TryDequeue(out DamageEvent resolvedEvent));
            Assert.AreEqual(expectedHalfHearts, resolvedEvent.damageAmount);
        }
    }
}
