using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;

namespace StitchPunk.Tests.PlayMode
{
    public sealed class DesignEntitySaveTests
    {
        private World liveWorld;
        private EntityManager entityManager;

        [SetUp]
        public void SetUp()
        {
            liveWorld = new World("DesignEntitySaveTests");
            entityManager = liveWorld.EntityManager;
        }

        [TearDown]
        public void TearDown()
        {
            if (liveWorld != null && liveWorld.IsCreated)
                liveWorld.Dispose();
            liveWorld = null;
        }

        private Entity CreateRootWithDesignEntity(out Entity designEntity)
        {
            Entity root = entityManager.CreateEntity(typeof(UnitDesignRef), typeof(LinkedEntityGroup));
            designEntity = entityManager.CreateEntity(typeof(PersistedDesign), typeof(CharacterPalette));
            entityManager.SetComponentData(root, new UnitDesignRef { designEntity = designEntity });
            DynamicBuffer<LinkedEntityGroup> group = entityManager.GetBuffer<LinkedEntityGroup>(root);
            group.Add(new LinkedEntityGroup { Value = root });
            group.Add(new LinkedEntityGroup { Value = designEntity });
            return root;
        }

        [Test]
        public void DesignDataRoundTripsThroughTheRootRecordOntoAFreshPair()
        {
            Entity root = CreateRootWithDesignEntity(out Entity designEntity);
            PersistedDesign design = default;
            design.slots.Add(new DesignSlot { target = 3, shapeIndex = 2 });
            entityManager.SetComponentData(designEntity, design);
            CharacterPalette palette = default;
            palette.useAlternateColors = 1;
            entityManager.SetComponentData(designEntity, palette);

            EntityRecord record = SaveSerialization.WriteEntity(entityManager, root, "Minion");

            Entity freshRoot = CreateRootWithDesignEntity(out Entity freshDesignEntity);
            SaveSerialization.ApplyEntity(entityManager, freshRoot, record);

            PersistedDesign restoredDesign = entityManager.GetComponentData<PersistedDesign>(freshDesignEntity);
            Assert.AreEqual(1, restoredDesign.slots.Length);
            Assert.AreEqual(3, restoredDesign.slots[0].target);
            Assert.AreEqual(2, restoredDesign.slots[0].shapeIndex);
            Assert.AreEqual(1, entityManager.GetComponentData<CharacterPalette>(freshDesignEntity).useAlternateColors);
            Assert.IsFalse(entityManager.HasComponent<PersistedDesign>(freshRoot));
        }

        [Test]
        public void MomentRestoreRemapsUnitDesignRefToTheRestoredDesignEntity()
        {
            Entity root = entityManager.CreateEntity(typeof(MomentPersist), typeof(UnitDesignRef), typeof(LinkedEntityGroup));
            Entity designEntity = entityManager.CreateEntity(typeof(PersistedDesign));
            PersistedDesign design = default;
            design.slots.Add(new DesignSlot { target = 5, shapeIndex = 7 });
            entityManager.SetComponentData(designEntity, design);
            entityManager.SetComponentData(root, new UnitDesignRef { designEntity = designEntity });
            DynamicBuffer<LinkedEntityGroup> group = entityManager.GetBuffer<LinkedEntityGroup>(root);
            group.Add(new LinkedEntityGroup { Value = root });
            group.Add(new LinkedEntityGroup { Value = designEntity });

            byte[] snapshotBytes = MomentSnapshot.Capture(entityManager, out string layoutHash, out int referencedObjectCount);
            World stagingWorld = MomentSnapshot.DeserializeIntoStagingWorld(snapshotBytes);
            Assert.IsNotNull(stagingWorld);
            MomentSnapshot.Commit(entityManager, stagingWorld, 5.0);

            EntityQuery rootQuery = entityManager.CreateEntityQuery(ComponentType.ReadOnly<MomentPersist>());
            Entity restoredRoot = rootQuery.GetSingletonEntity();
            rootQuery.Dispose();

            Entity restoredDesignEntity = entityManager.GetComponentData<UnitDesignRef>(restoredRoot).designEntity;
            Assert.IsTrue(entityManager.Exists(restoredDesignEntity));
            Assert.IsTrue(entityManager.HasComponent<PersistedDesign>(restoredDesignEntity));
            PersistedDesign restoredDesign = entityManager.GetComponentData<PersistedDesign>(restoredDesignEntity);
            Assert.AreEqual(5, restoredDesign.slots[0].target);
            Assert.AreEqual(7, restoredDesign.slots[0].shapeIndex);

            DynamicBuffer<LinkedEntityGroup> restoredGroup = entityManager.GetBuffer<LinkedEntityGroup>(restoredRoot);
            Assert.AreEqual(restoredDesignEntity, restoredGroup[1].Value);
        }
    }
}
