// Copyright (c) 2026 Spencer Park. All rights reserved.

using System.Collections.Generic;
using DotsAnimationToolkit.Authoring;
using DotsAnimationToolkit.Editor;
using NUnit.Framework;
using UnityEngine;

namespace DotsAnimationToolkit.Tests.EditMode
{
    public class ShapeSetBakeTests
    {
        private const float PositionTolerance = 1e-4f;

        private readonly List<Object> createdObjects = new List<Object>();

        [TearDown]
        public void DestroyCreatedObjects()
        {
            foreach (Object createdObject in createdObjects)
            {
                Object.DestroyImmediate(createdObject);
            }

            createdObjects.Clear();
        }

        private Texture2DArray MakeArray(string arrayName)
        {
            Texture2DArray array = new Texture2DArray(4, 4, 2, TextureFormat.RGBA32, false);
            array.name = arrayName;
            createdObjects.Add(array);
            return array;
        }

        private FlipbookAsset MakeFlipbook(Texture2DArray array)
        {
            FlipbookAsset flipbook = ScriptableObject.CreateInstance<FlipbookAsset>();
            flipbook.texture = array;
            createdObjects.Add(flipbook);
            return flipbook;
        }

        private SheetAssemblyAsset MakeAssembly(Texture2DArray array, int partCount)
        {
            FlipbookAsset flipbook = MakeFlipbook(array);
            SheetAssemblyAsset assembly = ScriptableObject.CreateInstance<SheetAssemblyAsset>();
            createdObjects.Add(assembly);
            assembly.SetFacingCount(1);
            for (int partIndex = 0; partIndex < partCount; partIndex++)
            {
                assembly.AddPart(flipbook, "Part" + partIndex);
            }

            SheetAssemblyView view = assembly.CreateViewForFacing(0, null, false);
            for (int poseIndex = 0; poseIndex < view.poses.Count; poseIndex++)
            {
                view.poses[poseIndex].centre = new Vector2(poseIndex * 0.75f, poseIndex * 0.25f);
            }

            return assembly;
        }

        private ShapeSetAsset MakeSet()
        {
            ShapeSetAsset set = ScriptableObject.CreateInstance<ShapeSetAsset>();
            set.name = "BakeTestSet";
            createdObjects.Add(set);
            return set;
        }

        private static int AddShape(ShapeSetAsset set, SheetAssemblyAsset assembly, string shapeName)
        {
            bool added = ShapeSetEditing.TryAddOrUpdateAssemblyShape(set, assembly, 0, shapeName, out int shapeIndex,
                out string refusal);
            Assert.IsTrue(added, refusal);
            return shapeIndex;
        }

        private static ShapeSetCorner MakeCorner(Vector3 position, Vector2 uv, int sliceIndex)
        {
            return new ShapeSetCorner
            {
                position = position,
                uv = uv,
                sliceIndex = sliceIndex,
                normal = new Vector3(0f, 0f, -1f),
            };
        }

        private static void AssertVectorsClose(Vector3 expected, Vector3 actual)
        {
            Assert.Less(Vector3.Distance(expected, actual), PositionTolerance, expected + " vs " + actual);
        }

        [Test]
        public void TwoAssembliesWithDifferentPieceCountsShareOneBudget()
        {
            Texture2DArray array = MakeArray("SharedArray");
            SheetAssemblyAsset assemblyA = MakeAssembly(array, 2);
            SheetAssemblyAsset assemblyB = MakeAssembly(array, 3);
            SheetAssemblyView viewB = assemblyB.ViewForFacing(0);
            viewB.poses[2].yawDegrees = 30f;
            viewB.poses[2].forward = 0.5f;

            ShapeSetAsset set = MakeSet();
            AddShape(set, assemblyA, "ShapeA");
            AddShape(set, assemblyB, "ShapeB");

            Assert.AreSame(array, set.array);
            Assert.AreEqual(6, set.TriangleBudget);

            bool built = ShapeSetBakeBuilder.TryBuildBakeOutputs(set, out Mesh templateMesh, out Texture2D shapeTable,
                out ShapeSetTableLayout layout, out Bounds unionBounds, out string problem);
            Assert.IsTrue(built, problem);
            createdObjects.Add(templateMesh);
            createdObjects.Add(shapeTable);

            Assert.AreEqual(18, templateMesh.vertexCount);
            List<Vector2> cornerIndexUvs = new List<Vector2>();
            templateMesh.GetUVs(1, cornerIndexUvs);
            Assert.AreEqual(18, cornerIndexUvs.Count);
            for (int vertexIndex = 0; vertexIndex < cornerIndexUvs.Count; vertexIndex++)
            {
                Assert.AreEqual((float)vertexIndex, cornerIndexUvs[vertexIndex].x, 1e-6f);
            }

            Assert.AreEqual(54, layout.elementsPerShape);

            Color[] tablePixels = shapeTable.GetPixels();
            List<ShapeSetCorner> shapeACorners = set.shapes[0].corners;
            Assert.AreEqual(12, shapeACorners.Count);
            for (int cornerIndex = 0; cornerIndex < 12; cornerIndex++)
            {
                ShapeSetCorner readBack = ShapeSetTableMath.ReadCorner(tablePixels, layout, 0, cornerIndex);
                AssertVectorsClose(shapeACorners[cornerIndex].position, readBack.position);
                Assert.AreEqual(shapeACorners[cornerIndex].sliceIndex, readBack.sliceIndex);
                Assert.AreEqual(shapeACorners[cornerIndex].partId, readBack.partId);
            }

            ShapeSetCorner paddingCorner = ShapeSetTableMath.ReadCorner(tablePixels, layout, 0, 12);
            for (int cornerIndex = 13; cornerIndex < 18; cornerIndex++)
            {
                AssertVectorsClose(paddingCorner.position, ShapeSetTableMath.ReadCorner(tablePixels, layout, 0, cornerIndex).position);
            }
        }

        [Test]
        public void MergingASet_KeepsShapeNamesAndIds_AndRefusesANameClash()
        {
            Texture2DArray array = MakeArray("Shared");
            ShapeSetAsset target = MakeSet();
            AddShape(target, MakeAssembly(array, 1), "Rock");
            ShapeSetAsset absorbed = MakeSet();
            AddShape(absorbed, MakeAssembly(array, 5), "Cart");
            string cartStableId = absorbed.shapes[0].stableId;
            int cartTriangleCount = absorbed.shapes[0].TriangleCount;

            ShapeSetMergeForecast forecast = ShapeSetMergeEditing.Forecast(target, absorbed);
            Assert.IsTrue(ShapeSetMergeEditing.TryMergeShapes(target, absorbed, out string refusal), refusal);

            Assert.AreEqual(forecast.triangleBudgetAfter, target.TriangleBudget);
            Assert.AreEqual(forecast.vertexCountAfter, target.shapes.Count * target.TriangleBudget * 3);
            Assert.AreEqual(cartTriangleCount, target.FindShapeByStableId(cartStableId).TriangleCount);
            Assert.AreEqual(1, target.FindShapeIndex("Cart"));

            Assert.IsFalse(ShapeSetMergeEditing.TryMergeShapes(target, absorbed, out refusal));
            Assert.AreEqual(2, target.shapes.Count);
        }

        [Test]
        public void UnionBoundsContainEveryShape()
        {
            Texture2DArray array = MakeArray("SharedArray");
            SheetAssemblyAsset assemblyA = MakeAssembly(array, 2);
            SheetAssemblyAsset assemblyB = MakeAssembly(array, 3);
            assemblyB.ViewForFacing(0).poses[1].centre = new Vector2(-4f, 3f);

            ShapeSetAsset set = MakeSet();
            AddShape(set, assemblyA, "ShapeA");
            AddShape(set, assemblyB, "ShapeB");

            bool built = ShapeSetBakeBuilder.TryBuildBakeOutputs(set, out Mesh templateMesh, out Texture2D shapeTable,
                out ShapeSetTableLayout layout, out Bounds unionBounds, out string problem);
            Assert.IsTrue(built, problem);
            createdObjects.Add(templateMesh);
            createdObjects.Add(shapeTable);

            foreach (ShapeSetShape shape in set.shapes)
            {
                Bounds shapeBounds = ShapeSetFuseBuilder.MeasureBounds(shape.corners);
                Bounds paddedUnion = unionBounds;
                paddedUnion.Expand(PositionTolerance);
                Assert.IsTrue(paddedUnion.Contains(shapeBounds.min), shape.name + " min");
                Assert.IsTrue(paddedUnion.Contains(shapeBounds.max), shape.name + " max");
            }

            AssertVectorsClose(unionBounds.center, templateMesh.bounds.center);
            AssertVectorsClose(unionBounds.size, templateMesh.bounds.size);
        }

        [Test]
        public void ReFusingAViewUpdatesItsShapeInPlace()
        {
            Texture2DArray array = MakeArray("SharedArray");
            SheetAssemblyAsset assembly = MakeAssembly(array, 2);
            ShapeSetAsset set = MakeSet();
            int firstIndex = AddShape(set, assembly, "Original");
            string stableId = set.shapes[firstIndex].stableId;
            Vector3 firstCornerBefore = set.shapes[firstIndex].corners[0].position;

            assembly.ViewForFacing(0).poses[0].centre = new Vector2(5f, 2f);
            int secondIndex = AddShape(set, assembly, "Renamed");

            Assert.AreEqual(1, set.shapes.Count);
            Assert.AreEqual(firstIndex, secondIndex);
            Assert.AreEqual(stableId, set.shapes[secondIndex].stableId);
            Assert.AreEqual("Original", set.shapes[secondIndex].name);
            Assert.Greater(Vector3.Distance(firstCornerBefore, set.shapes[secondIndex].corners[0].position), 1f);
        }

        [Test]
        public void APieceOnAnotherArrayIsRefusedAndTheSetIsUntouched()
        {
            SheetAssemblyAsset assemblyOnFirstArray = MakeAssembly(MakeArray("ArrayOne"), 2);
            SheetAssemblyAsset assemblyOnSecondArray = MakeAssembly(MakeArray("ArrayTwo"), 2);
            ShapeSetAsset set = MakeSet();
            AddShape(set, assemblyOnFirstArray, "OnFirst");

            bool added = ShapeSetEditing.TryAddOrUpdateAssemblyShape(set, assemblyOnSecondArray, 0, "OnSecond",
                out int shapeIndex, out string refusal);

            Assert.IsFalse(added);
            Assert.AreEqual(-1, shapeIndex);
            Assert.IsNotEmpty(refusal);
            Assert.AreEqual(1, set.shapes.Count);
        }

        [Test]
        public void AnOwnerBudgetUnderTheLargestShapeRefusesTheBake()
        {
            Texture2DArray array = MakeArray("SharedArray");
            ShapeSetAsset set = MakeSet();
            AddShape(set, MakeAssembly(array, 3), "SixTriangles");

            ShapeSetEditing.SetTriangleBudget(set, true, 3);
            bool builtUnderBudget = ShapeSetBakeBuilder.TryBuildBakeOutputs(set, out Mesh refusedMesh,
                out Texture2D refusedTable, out ShapeSetTableLayout refusedLayout, out Bounds refusedBounds,
                out string problem);
            Assert.IsFalse(builtUnderBudget);
            StringAssert.Contains("SixTriangles", problem);

            ShapeSetEditing.SetTriangleBudget(set, true, 10);
            bool builtWithRoom = ShapeSetBakeBuilder.TryBuildBakeOutputs(set, out Mesh templateMesh, out Texture2D shapeTable,
                out ShapeSetTableLayout layout, out Bounds unionBounds, out problem);
            Assert.IsTrue(builtWithRoom, problem);
            createdObjects.Add(templateMesh);
            createdObjects.Add(shapeTable);
            Assert.AreEqual(30, templateMesh.vertexCount);
        }

        [Test]
        public void RebakingASavedSetWithABiggerShape_GrowsTheMeshOnTheGraphicsCard()
        {
            const string SetPath = "Assets" + "/ShapeSetBakeTestsTemporary.asset";
            ShapeSetAsset set = ScriptableObject.CreateInstance<ShapeSetAsset>();
            UnityEditor.AssetDatabase.CreateAsset(set, SetPath);
            try
            {
                Texture2DArray array = MakeArray("SharedArray");
                AddShape(set, MakeAssembly(array, 1), "Small");
                Assert.IsTrue(ShapeSetBakeBuilder.TryBake(set, out string firstProblem), firstProblem);
                int smallCount = VertexBufferCount(set.templateMesh);

                AddShape(set, MakeAssembly(array, 5), "Big");
                Assert.IsTrue(ShapeSetBakeBuilder.TryBake(set, out string secondProblem), secondProblem);

                Assert.Greater(set.templateMesh.vertexCount, smallCount);
                Assert.AreEqual(set.templateMesh.vertexCount, VertexBufferCount(set.templateMesh));
            }
            finally
            {
                foreach (Object bakedAsset in new Object[] { set.templateMesh, set.shapeTable, set.material, set })
                {
                    UnityEditor.AssetDatabase.DeleteAsset(UnityEditor.AssetDatabase.GetAssetPath(bakedAsset));
                }
            }
        }

        private static int VertexBufferCount(Mesh mesh)
        {
            using (GraphicsBuffer vertexBuffer = mesh.GetVertexBuffer(0))
            {
                return vertexBuffer.count;
            }
        }

        [Test]
        public void TryBakeMarksTheSetFreshAndAnEditMakesItStale()
        {
            Texture2DArray array = MakeArray("SharedArray");
            SheetAssemblyAsset assembly = MakeAssembly(array, 2);
            ShapeSetAsset set = MakeSet();
            AddShape(set, assembly, "Shape");

            bool baked = ShapeSetBakeBuilder.TryBake(set, out string problem);
            Assert.IsTrue(baked, problem);
            createdObjects.Add(set.templateMesh);
            createdObjects.Add(set.shapeTable);

            Assert.IsFalse(ShapeSetBakeBuilder.IsBakeStale(set));
            Assert.Greater(set.tableWidth, 0);

            assembly.ViewForFacing(0).poses[1].centre = new Vector2(9f, 9f);
            AddShape(set, assembly, "Shape");

            Assert.IsTrue(ShapeSetBakeBuilder.IsBakeStale(set));
        }

        [Test]
        public void BlendSwitchesTheTextureAtHalfway()
        {
            List<ShapeSetCorner> shapeA = new List<ShapeSetCorner>
            {
                MakeCorner(new Vector3(0f, 0f, 0f), new Vector2(0f, 0f), 0),
                MakeCorner(new Vector3(1f, 0f, 0f), new Vector2(1f, 0f), 0),
                MakeCorner(new Vector3(0f, 1f, 0f), new Vector2(0f, 1f), 0),
            };
            List<ShapeSetCorner> shapeB = new List<ShapeSetCorner>
            {
                MakeCorner(new Vector3(4f, 0f, 0f), new Vector2(0.5f, 0.5f), 1),
                MakeCorner(new Vector3(5f, 0f, 0f), new Vector2(0.75f, 0.5f), 1),
                MakeCorner(new Vector3(4f, 1f, 0f), new Vector2(0.5f, 0.75f), 1),
            };
            List<ShapeSetCorner> blended = new List<ShapeSetCorner>();

            ShapeSetPreviewElement.BlendCorners(shapeA, shapeB, 0.25f, blended);
            Assert.AreEqual(3, blended.Count);
            for (int cornerIndex = 0; cornerIndex < 3; cornerIndex++)
            {
                AssertVectorsClose(Vector3.Lerp(shapeA[cornerIndex].position, shapeB[cornerIndex].position, 0.25f),
                    blended[cornerIndex].position);
                Assert.AreEqual(shapeA[cornerIndex].uv, blended[cornerIndex].uv);
                Assert.AreEqual(0, blended[cornerIndex].sliceIndex);
            }

            ShapeSetPreviewElement.BlendCorners(shapeA, shapeB, 0.5f, blended);
            for (int cornerIndex = 0; cornerIndex < 3; cornerIndex++)
            {
                Assert.AreEqual(shapeB[cornerIndex].uv, blended[cornerIndex].uv);
                Assert.AreEqual(1, blended[cornerIndex].sliceIndex);
            }

            List<ShapeSetCorner> twoTriangleShapeB = new List<ShapeSetCorner>(shapeB);
            twoTriangleShapeB.AddRange(shapeB);
            ShapeSetPreviewElement.BlendCorners(shapeA, twoTriangleShapeB, 0.25f, blended);
            Assert.AreEqual(6, blended.Count);
        }

        [Test]
        public void ABake_PutsTheSetsTexturesOnItsMaterial()
        {
            Texture2DArray array = MakeArray("SharedArray");
            ShapeSetAsset set = MakeSet();
            AddShape(set, MakeAssembly(array, 2), "ShapeA");
            set.material = new Material(UnityEditor.AssetDatabase.LoadAssetAtPath<Shader>(ShapeSetMaterialBuilder.UnlitShaderPath));
            createdObjects.Add(set.material);

            Assert.IsTrue(ShapeSetBakeBuilder.TryBake(set, out string error), error);
            createdObjects.Add(set.templateMesh);
            createdObjects.Add(set.shapeTable);

            Assert.AreSame(array, set.material.GetTexture("_MainTexArray"));
            Assert.AreSame(set.shapeTable, set.material.GetTexture("_ShapeTable"));
            Assert.AreEqual(set.TableTexelParams, set.material.GetVector("_ShapeTableParams"));
        }

        [Test]
        public void FusedPartsKeepTheirNames_AndAClashingPartOrderIsRefused()
        {
            Texture2DArray array = MakeArray("SharedArray");
            SheetAssemblyAsset assemblyA = MakeAssembly(array, 2);
            SheetAssemblyAsset assemblyB = MakeAssembly(array, 2);
            ShapeSetAsset set = MakeSet();
            AddShape(set, assemblyA, "ShapeA");
            AddShape(set, assemblyB, "ShapeB");
            Assert.IsTrue(ShapeSetBakeBuilder.TryBake(set, out string error), error);
            createdObjects.Add(set.templateMesh);
            createdObjects.Add(set.shapeTable);

            string secondPartName = assemblyA.parts[1].name;
            Assert.IsTrue(ShapeSetValidation.TryResolvePart(set, 0, secondPartName, out int partId, out string problem), problem);
            Assert.AreEqual(1, partId);

            set.shapes[1].partNames.Reverse();
            Assert.IsFalse(ShapeSetValidation.TryResolvePart(set, 0, secondPartName, out partId, out problem));
            StringAssert.Contains("ShapeB", problem);
        }
    }
}
