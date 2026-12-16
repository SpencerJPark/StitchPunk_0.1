// Copyright (c) 2026 Spencer Park. All rights reserved.

using System.Collections.Generic;
using DotsAnimationToolkit.Authoring;
using NUnit.Framework;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Rendering;
using UnityEngine;

namespace DotsAnimationToolkit.Tests.PlayMode
{
    public sealed class ShapeSetRendererBakingTests
    {
        private readonly List<Object> createdObjects = new List<Object>();
        private BakingTestWorld bakingWorld;

        [SetUp]
        public void SetUp()
        {
            bakingWorld = new BakingTestWorld("ShapeSetRendererBakingTests");
        }

        [TearDown]
        public void TearDown()
        {
            bakingWorld.Dispose();
            foreach (Object createdObject in createdObjects)
            {
                Object.DestroyImmediate(createdObject);
            }

            createdObjects.Clear();
        }

        private static ShapeSetShape MakeShape(string shapeName, string stableId)
        {
            return new ShapeSetShape { name = shapeName, stableId = stableId, partNames = new List<string> { "Body", "Door" } };
        }

        private ShapeSetAsset MakeBakedSet()
        {
            ShapeSetAsset shapeSet = ScriptableObject.CreateInstance<ShapeSetAsset>();
            shapeSet.name = "BakedSet";
            shapeSet.shapes.Add(MakeShape("Hut", "id-hut"));
            shapeSet.shapes.Add(MakeShape("Forge", "id-forge"));
            shapeSet.bakedShapeStableIds.Add("id-hut");
            shapeSet.bakedShapeStableIds.Add("id-forge");
            Mesh mesh = new Mesh
            {
                vertices = new Vector3[] { Vector3.zero, Vector3.right, Vector3.up },
                triangles = new int[] { 0, 1, 2 },
            };
            mesh.RecalculateBounds();
            shapeSet.templateMesh = mesh;
            shapeSet.shapeTable = new Texture2D(4, 4);
            shapeSet.material = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            createdObjects.Add(shapeSet);
            createdObjects.Add(mesh);
            createdObjects.Add(shapeSet.shapeTable);
            createdObjects.Add(shapeSet.material);
            return shapeSet;
        }

        private ShapeSetRendererAuthoring MakeRenderer(ShapeSetAsset shapeSet, string shapeName)
        {
            GameObject gameObject = new GameObject("Building");
            createdObjects.Add(gameObject);
            ShapeSetRendererAuthoring authoring = gameObject.AddComponent<ShapeSetRendererAuthoring>();
            authoring.shapeSet = shapeSet;
            authoring.shapeName = shapeName;
            return authoring;
        }

        [Test]
        public void TheShapeIsTheBakedRow_EvenAfterTheListIsReordered()
        {
            ShapeSetAsset shapeSet = MakeBakedSet();
            shapeSet.shapes.Reverse();
            ShapeSetRendererAuthoring authoring = MakeRenderer(shapeSet, "Forge");

            bakingWorld.Bake(authoring.gameObject);
            bakingWorld.AssertNoUnexpectedToolkitErrors();

            EntityManager entityManager = bakingWorld.EntityManager;
            Entity entity = bakingWorld.GetPrimaryEntity(authoring.gameObject);
            Assert.AreEqual(1f, entityManager.GetComponentData<ShapeIndexProperty>(entity).Value);
            Assert.IsTrue(entityManager.HasComponent<MaterialMeshInfo>(entity), "The object must be drawable.");
            Assert.IsFalse(entityManager.HasComponent<ShapePoseRow>(entity), "No moving parts, so no pose row.");

            ref ShapeSetLookupBlob lookup = ref entityManager.GetComponentData<ShapeSetLookup>(entity).Value.Value;
            Assert.IsTrue(ShapeSetLookupApi.TryFindShape(ref lookup, "Forge", out int forgeIndex));
            Assert.AreEqual(1, forgeIndex);
            Assert.IsTrue(ShapeSetLookupApi.TryFindPart(ref lookup, forgeIndex, "Door", out int doorPartId));
            Assert.AreEqual(1, doorPartId);
            Assert.IsFalse(ShapeSetLookupApi.TryFindShape(ref lookup, "Missing", out int missingIndex));
            Assert.AreEqual(-1, missingIndex);
        }

        [Test]
        public void OwnColours_BakeLinear_AndNeverClipTheBase()
        {
            ShapeSetRendererAuthoring authoring = MakeRenderer(MakeBakedSet(), "Forge");
            authoring.ownColours = true;
            authoring.baseColour = new Color(0.5f, 1f, 0f, 0.2f);
            authoring.secondColour = new Color(1f, 1f, 1f, 0.25f);

            bakingWorld.Bake(authoring.gameObject);
            bakingWorld.AssertNoUnexpectedToolkitErrors();

            EntityManager entityManager = bakingWorld.EntityManager;
            Entity entity = bakingWorld.GetPrimaryEntity(authoring.gameObject);
            float4 baseColour = entityManager.GetComponentData<ShapeBaseColourProperty>(entity).Value;
            Assert.AreEqual(Mathf.GammaToLinearSpace(0.5f), baseColour.x, 1e-4f);
            Assert.AreEqual(1f, baseColour.w, "A base alpha under the cutoff would make the whole object vanish.");
            Assert.AreEqual(0.25f, entityManager.GetComponentData<ShapeSecondColourProperty>(entity).Value.w, 1e-4f);
        }

        [Test]
        public void OneSetIsOneDraw_UntilAnObjectCarriesDifferentData()
        {
            ShapeSetAsset shapeSet = MakeBakedSet();
            GameObject hut = MakeRenderer(shapeSet, "Hut").gameObject;
            GameObject forge = MakeRenderer(shapeSet, "Forge").gameObject;
            bakingWorld.Bake(hut, forge);
            bakingWorld.AssertNoUnexpectedToolkitErrors();

            EntityManager entityManager = bakingWorld.EntityManager;
            List<ShapeSetDrawFamily> families = new List<ShapeSetDrawFamily>();
            using (EntityQuery shapeQuery = ShapeSetDrawApi.CreateQuery(entityManager))
            {
                // Another chunk, but nothing the GPU reads: still one draw.
                entityManager.AddComponentData(bakingWorld.GetPrimaryEntity(forge), new ActorPoseRow());
                ShapeSetDrawApi.CollectFamilies(entityManager, shapeQuery, families);
                Assert.AreEqual(1, families.Count);
                CollectionAssert.AreEqual(new int[] { 1, 1 }, families[0].instanceCountByShape);

                entityManager.AddComponentData(bakingWorld.GetPrimaryEntity(forge), new ShapeBaseColourProperty());
                ShapeSetDrawApi.CollectFamilies(entityManager, shapeQuery, families);
                Assert.AreEqual(2, families.Count);
            }
        }

        [Test]
        public void AMissingShapeName_IsAnError_AndDrawsNothing()
        {
            ShapeSetRendererAuthoring authoring = MakeRenderer(MakeBakedSet(), "Tower");

            bakingWorld.ExpectToolkitErrors(1);
            bakingWorld.Bake(authoring.gameObject);

            Entity entity = bakingWorld.GetPrimaryEntity(authoring.gameObject);
            Assert.IsFalse(
                entity != Entity.Null && bakingWorld.EntityManager.HasComponent<ShapeIndexProperty>(entity),
                "A name that is not there must never become shape 0.");
        }

        [TestCase(TargetKind.Quad)]
        [TestCase(TargetKind.FlipbookPlane)]
        public void AShapeSetOnARigPart_BakesBothSides(TargetKind partKind)
        {
            ActorBakeFixture actorFixture = new ActorBakeFixture();
            try
            {
                GameObject actorObject = actorFixture.CreateStandardActor(
                    "Actor", actorFixture.CreateRig("Rig"), actorFixture.CreateClipSet("Set", 0x99UL), false);
                GameObject head = ActorBakeFixture.FindPart(actorObject, "Head");
                RigTargetAuthoring rigTarget = head.GetComponent<RigTargetAuthoring>();
                rigTarget.useKindOverride = true;
                rigTarget.kindOverride = partKind;
                ShapeSetRendererAuthoring shapeRenderer = head.AddComponent<ShapeSetRendererAuthoring>();
                shapeRenderer.shapeSet = MakeBakedSet();
                shapeRenderer.shapeName = "Forge";

                bakingWorld.Bake(actorObject);
                bakingWorld.AssertNoUnexpectedToolkitErrors();

                EntityManager entityManager = bakingWorld.EntityManager;
                Entity headEntity = bakingWorld.GetPrimaryEntity(head);
                Assert.IsTrue(entityManager.HasComponent<TargetPose>(headEntity));
                Assert.IsTrue(entityManager.HasComponent<SpriteSliceProperty>(headEntity));
                Assert.AreEqual(1f, entityManager.GetComponentData<ShapeIndexProperty>(headEntity).Value);
            }
            finally
            {
                actorFixture.DestroyAll();
            }
        }

        [Test]
        public void AMovingPart_BakesItsRestPose_AndRoomToMove()
        {
            ShapeSetRendererAuthoring authoring = MakeRenderer(MakeBakedSet(), "Hut");
            authoring.transform.SetPositionAndRotation(new Vector3(5f, 0f, 0f), Quaternion.Euler(0f, 90f, 0f));
            GameObject hinge = new GameObject("Hinge");
            hinge.transform.SetParent(authoring.transform, false);
            hinge.transform.localPosition = new Vector3(2f, 1f, 0f);
            authoring.partBones.Add(new ShapeSetPartBoneEntry { partName = "Door", bone = hinge.transform });
            authoring.partReach = 2f;

            bakingWorld.Bake(authoring.gameObject);
            bakingWorld.AssertNoUnexpectedToolkitErrors();

            EntityManager entityManager = bakingWorld.EntityManager;
            Entity entity = bakingWorld.GetPrimaryEntity(authoring.gameObject);
            DynamicBuffer<ShapePartBone> partBones = entityManager.GetBuffer<ShapePartBone>(entity);
            Assert.AreEqual(1, partBones.Length);
            Assert.AreEqual(1, partBones[0].partId);
            Assert.AreEqual(bakingWorld.GetPrimaryEntity(hinge), partBones[0].bone);
            float3 hingeAtRest = math.transform(partBones[0].restBoneInverse, new float3(2f, 1f, 0f));
            Assert.Less(math.length(hingeAtRest), 1e-4f, "Rest is measured in the object's own space, not the world's.");
            Assert.AreEqual(2.5f, entityManager.GetComponentData<RenderBounds>(entity).Value.Extents.x, 1e-4f);
        }
    }
}
