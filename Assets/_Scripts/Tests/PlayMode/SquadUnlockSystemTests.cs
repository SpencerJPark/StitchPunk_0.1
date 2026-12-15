using NUnit.Framework;
using Unity.Entities;

namespace StitchPunk.Tests.PlayMode
{
    public sealed class SquadUnlockSystemTests
    {
        private World testWorld;

        [SetUp]
        public void SetUp()
        {
            testWorld = new World("SquadUnlockSystemTests");
        }

        [TearDown]
        public void TearDown()
        {
            if (testWorld != null && testWorld.IsCreated) testWorld.Dispose();
            testWorld = null;
        }

        [Test]
        public void OneRequest_RaisesUnlockedCountFromOneToTwo_AndIsConsumed()
        {
            Entity player = CreatePlayer(1);
            Entity request = testWorld.EntityManager.CreateEntity(typeof(SquadUnlockRequest));

            RunSystem();

            Assert.AreEqual(2, testWorld.EntityManager.GetComponentData<PlayerMinionGroupsData>(player).unlockedGroupCount);
            Assert.IsFalse(testWorld.EntityManager.Exists(request));
        }

        [Test]
        public void Request_AtFourSquads_StaysAtFour_AndIsConsumed()
        {
            Entity player = CreatePlayer(4);
            Entity request = testWorld.EntityManager.CreateEntity(typeof(SquadUnlockRequest));

            RunSystem();

            Assert.AreEqual(4, testWorld.EntityManager.GetComponentData<PlayerMinionGroupsData>(player).unlockedGroupCount);
            Assert.IsFalse(testWorld.EntityManager.Exists(request));
        }

        [Test]
        public void TwoRequestsInOneUpdate_RaiseUnlockedCountFromOneToThree()
        {
            Entity player = CreatePlayer(1);
            testWorld.EntityManager.CreateEntity(typeof(SquadUnlockRequest));
            testWorld.EntityManager.CreateEntity(typeof(SquadUnlockRequest));

            RunSystem();

            Assert.AreEqual(3, testWorld.EntityManager.GetComponentData<PlayerMinionGroupsData>(player).unlockedGroupCount);
        }

        private Entity CreatePlayer(int unlockedGroupCount)
        {
            EntityManager entityManager = testWorld.EntityManager;
            Entity player = entityManager.CreateEntity(typeof(Player), typeof(PlayerMinionGroupsData));
            entityManager.SetComponentData(player, new PlayerMinionGroupsData { unlockedGroupCount = unlockedGroupCount });
            return player;
        }

        private void RunSystem()
        {
            SystemHandle unlockHandle = testWorld.GetOrCreateSystem<SquadUnlockSystem>();
            unlockHandle.Update(testWorld.Unmanaged);
            testWorld.EntityManager.CompleteAllTrackedJobs();
        }
    }
}
