using NUnit.Framework;
using Unity.Collections;
using Unity.Core;
using Unity.Entities;

namespace StitchPunk.Tests.PlayMode
{
    // Both systems must read the design entity; the root carries no palette, so a system reading the root would never match these asserts.
    public sealed class DesignEntityFlowTests
    {
        private World testWorld;
        private BlobAssetReference<PartLibraryBlob> partLibraryBlob;
        private BlobAssetReference<ColorPaletteLibraryBlob> colorLibraryBlob;

        [SetUp]
        public void SetUp()
        {
            testWorld = new World("DesignEntityFlowTests");
            testWorld.SetTime(new TimeData(1.0, 0.016f));

            BlobBuilder partBuilder = new BlobBuilder(Allocator.Temp);
            ref PartLibraryBlob partRoot = ref partBuilder.ConstructRoot<PartLibraryBlob>();
            partBuilder.Allocate(ref partRoot.parts, 0);
            partLibraryBlob = partBuilder.CreateBlobAssetReference<PartLibraryBlob>(Allocator.Persistent);
            partBuilder.Dispose();

            BlobBuilder colorBuilder = new BlobBuilder(Allocator.Temp);
            ref ColorPaletteLibraryBlob colorRoot = ref colorBuilder.ConstructRoot<ColorPaletteLibraryBlob>();
            colorBuilder.Allocate(ref colorRoot.palettes, 0);
            colorLibraryBlob = colorBuilder.CreateBlobAssetReference<ColorPaletteLibraryBlob>(Allocator.Persistent);
            colorBuilder.Dispose();

            EntityManager entityManager = testWorld.EntityManager;
            entityManager.CreateSingleton<GameSceneTag>();
            entityManager.CreateSingleton(new PartLibrary { library = partLibraryBlob });
            entityManager.CreateSingleton(new ColorPaletteLibrary { blob = colorLibraryBlob });
        }

        [TearDown]
        public void TearDown()
        {
            if (testWorld != null && testWorld.IsCreated) testWorld.Dispose();
            testWorld = null;
            if (partLibraryBlob.IsCreated) partLibraryBlob.Dispose();
            if (colorLibraryBlob.IsCreated) colorLibraryBlob.Dispose();
        }

        private Entity CreateDesignEntity()
        {
            EntityManager entityManager = testWorld.EntityManager;
            Entity designEntity = entityManager.CreateEntity(typeof(PersistedDesign), typeof(CharacterPalette));
            return designEntity;
        }

        private Entity CreateRoot(Entity designEntity)
        {
            EntityManager entityManager = testWorld.EntityManager;
            Entity root = entityManager.CreateEntity(typeof(UnitDesignRef));
            entityManager.AddBuffer<BodyPart>(root);
            entityManager.SetComponentData(root, new UnitDesignRef { designEntity = designEntity });
            return root;
        }

        [Test]
        public void RandomizeRollsThePaletteOntoTheDesignEntityAndDisablesRandomizeDesign()
        {
            EntityManager entityManager = testWorld.EntityManager;
            Entity designEntity = CreateDesignEntity();
            DynamicBuffer<RandomTagOption> randomTags = entityManager.AddBuffer<RandomTagOption>(designEntity);
            randomTags.Add(new RandomTagOption
            {
                group = new FixedString32Bytes("Skin"),
                tag = new FixedString32Bytes("Pale"),
            });

            Entity root = CreateRoot(designEntity);
            entityManager.AddComponent<NewlySpawned>(root);
            entityManager.AddComponent<RandomizeDesign>(root);

            SystemHandle randomizeSystem = testWorld.GetOrCreateSystem<DesignRandomizeSystem>();
            randomizeSystem.Update(testWorld.Unmanaged);
            entityManager.CompleteAllTrackedJobs();

            CharacterPalette palette = entityManager.GetComponentData<CharacterPalette>(designEntity);
            Assert.AreEqual(1, palette.groups.Length);
            Assert.AreEqual(new FixedString32Bytes("Skin"), palette.groups[0].group);
            Assert.AreEqual(new FixedString32Bytes("Pale"), palette.groups[0].tag);
            Assert.IsFalse(entityManager.IsComponentEnabled<RandomizeDesign>(root));
        }

        [Test]
        public void ChangeRequestAppliesThePayloadOnTheDesignEntityAndClearsTheRootFlag()
        {
            EntityManager entityManager = testWorld.EntityManager;
            Entity designEntity = CreateDesignEntity();
            ChangeDesignRequestPayload payload = default;
            payload.paletteChanges.Add(new PaletteEntry
            {
                group = new FixedString32Bytes("Skin"),
                tag = new FixedString32Bytes("Zombie"),
            });
            payload.alternateColorMode = AlternateColorMode.Enable;
            entityManager.AddComponentData(designEntity, payload);

            Entity root = CreateRoot(designEntity);
            entityManager.AddComponent<ChangeDesignRequest>(root);
            entityManager.SetComponentEnabled<ChangeDesignRequest>(root, true);

            SystemHandle changeSystem = testWorld.GetOrCreateSystem<DesignChangeSystem>();
            changeSystem.Update(testWorld.Unmanaged);
            entityManager.CompleteAllTrackedJobs();

            CharacterPalette palette = entityManager.GetComponentData<CharacterPalette>(designEntity);
            Assert.AreEqual(1, palette.groups.Length);
            Assert.AreEqual(new FixedString32Bytes("Skin"), palette.groups[0].group);
            Assert.AreEqual(new FixedString32Bytes("Zombie"), palette.groups[0].tag);
            Assert.AreEqual(1, palette.useAlternateColors);
            Assert.IsFalse(entityManager.IsComponentEnabled<ChangeDesignRequest>(root));
        }
    }
}
