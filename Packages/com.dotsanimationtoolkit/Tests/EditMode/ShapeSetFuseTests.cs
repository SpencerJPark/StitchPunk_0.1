// Copyright (c) 2026 Spencer Park. All rights reserved.

using System.Collections.Generic;
using DotsAnimationToolkit.Authoring;
using DotsAnimationToolkit.Editor;
using NUnit.Framework;
using UnityEngine;

namespace DotsAnimationToolkit.Tests.EditMode
{
    public class ShapeSetFuseTests
    {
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

        private SheetAssemblyAsset MakeAssembly(params FlipbookAsset[] flipbooks)
        {
            SheetAssemblyAsset assembly = ScriptableObject.CreateInstance<SheetAssemblyAsset>();
            createdObjects.Add(assembly);
            assembly.SetFacingCount(1);
            for (int partIndex = 0; partIndex < flipbooks.Length; partIndex++)
            {
                assembly.AddPart(flipbooks[partIndex], "Part" + partIndex);
            }

            SheetAssemblyView view = assembly.CreateViewForFacing(0, null, false);
            for (int poseIndex = 0; poseIndex < view.poses.Count; poseIndex++)
            {
                view.poses[poseIndex].centre = new Vector2(poseIndex * 0.75f, poseIndex * 0.25f);
            }

            return assembly;
        }

        [Test]
        public void TrianglesFollowPartOrder()
        {
            Texture2DArray array = MakeArray("SharedArray");
            FlipbookAsset flipbook = MakeFlipbook(array);
            SheetAssemblyAsset assembly = MakeAssembly(flipbook, flipbook, flipbook);

            List<ShapeSetCorner> corners = new List<ShapeSetCorner>();
            bool fused = ShapeSetFuseBuilder.TryFuseAssemblyView(assembly, 0, null, corners, out Texture2DArray usedArray, out string refusal);

            Assert.IsTrue(fused, refusal);
            Assert.AreSame(array, usedArray);
            Assert.AreEqual(18, corners.Count);
            int previousPartId = 0;
            for (int cornerIndex = 0; cornerIndex < corners.Count; cornerIndex++)
            {
                Assert.AreEqual(cornerIndex / 6, corners[cornerIndex].partId);
                Assert.GreaterOrEqual(corners[cornerIndex].partId, previousPartId);
                previousPartId = corners[cornerIndex].partId;
            }
        }

        [Test]
        public void APieceOnAnotherArrayIsRefused()
        {
            Texture2DArray wallArray = MakeArray("WallArray");
            Texture2DArray roofArray = MakeArray("RoofArray");
            Texture2DArray thirdArray = MakeArray("ThirdArray");
            SheetAssemblyAsset mixedAssembly = MakeAssembly(MakeFlipbook(wallArray), MakeFlipbook(roofArray));

            List<ShapeSetCorner> corners = new List<ShapeSetCorner>();
            bool fused = ShapeSetFuseBuilder.TryFuseAssemblyView(mixedAssembly, 0, null, corners, out Texture2DArray usedArray, out string refusal);

            Assert.IsFalse(fused);
            Assert.IsEmpty(corners);
            Assert.IsNull(usedArray);
            StringAssert.Contains("Part1", refusal);

            SheetAssemblyAsset wallAssembly = MakeAssembly(MakeFlipbook(wallArray));
            bool fusedAgainstThird = ShapeSetFuseBuilder.TryFuseAssemblyView(wallAssembly, 0, thirdArray, corners, out usedArray, out refusal);

            Assert.IsFalse(fusedAgainstThird);
            Assert.IsEmpty(corners);
            StringAssert.Contains("ThirdArray", refusal);
        }

        [Test]
        public void TwoAssembliesWithDifferentPieceCountsFuseOnTheSameArray()
        {
            Texture2DArray array = MakeArray("SharedArray");
            FlipbookAsset flipbook = MakeFlipbook(array);
            SheetAssemblyAsset smallAssembly = MakeAssembly(flipbook, flipbook);
            SheetAssemblyAsset largeAssembly = MakeAssembly(flipbook, flipbook, flipbook);

            List<ShapeSetCorner> smallCorners = new List<ShapeSetCorner>();
            List<ShapeSetCorner> largeCorners = new List<ShapeSetCorner>();
            Assert.IsTrue(ShapeSetFuseBuilder.TryFuseAssemblyView(smallAssembly, 0, array, smallCorners, out Texture2DArray _, out string refusal), refusal);
            Assert.IsTrue(ShapeSetFuseBuilder.TryFuseAssemblyView(largeAssembly, 0, array, largeCorners, out Texture2DArray _, out refusal), refusal);

            Assert.AreEqual(12, smallCorners.Count);
            Assert.AreEqual(18, largeCorners.Count);
        }

        [Test]
        public void FusedCornersSitWhereThePiecesArePosed()
        {
            Texture2DArray array = MakeArray("SharedArray");
            FlipbookAsset flipbook = MakeFlipbook(array);
            SheetAssemblyAsset assembly = MakeAssembly(flipbook, flipbook);
            List<SheetAssemblyPosedPiece> pieces = new List<SheetAssemblyPosedPiece>();
            SheetAssemblyPieceBuilder.BuildPosedPieces(assembly, 0, pieces, new List<string>());

            List<ShapeSetCorner> corners = new List<ShapeSetCorner>();
            Assert.IsTrue(ShapeSetFuseBuilder.TryFusePieces(pieces, null, corners, out string refusal), refusal);

            int cornerIndex = 0;
            for (int pieceIndex = 0; pieceIndex < pieces.Count; pieceIndex++)
            {
                SheetAssemblyPosedPiece piece = pieces[pieceIndex];
                for (int triangleCorner = 0; triangleCorner < piece.triangles.Count; triangleCorner++)
                {
                    int pointIndex = piece.triangles[triangleCorner];
                    Assert.AreEqual(piece.AssemblyPosition(pointIndex), corners[cornerIndex].position);
                    Assert.AreEqual(piece.AssemblyNormal, corners[cornerIndex].normal);
                    cornerIndex++;
                }
            }

            Assert.AreEqual(corners.Count, cornerIndex);
        }

        [Test]
        public void MeasureBoundsContainsEveryCorner()
        {
            Texture2DArray array = MakeArray("SharedArray");
            FlipbookAsset flipbook = MakeFlipbook(array);
            SheetAssemblyAsset assembly = MakeAssembly(flipbook, flipbook);
            List<ShapeSetCorner> corners = new List<ShapeSetCorner>();
            Assert.IsTrue(ShapeSetFuseBuilder.TryFuseAssemblyView(assembly, 0, null, corners, out Texture2DArray _, out string refusal), refusal);

            Bounds bounds = ShapeSetFuseBuilder.MeasureBounds(corners);

            for (int cornerIndex = 0; cornerIndex < corners.Count; cornerIndex++)
            {
                Assert.IsTrue(bounds.Contains(corners[cornerIndex].position), "Corner " + cornerIndex + " is outside the bounds.");
            }

            Assert.AreEqual(default(Bounds), ShapeSetFuseBuilder.MeasureBounds(new List<ShapeSetCorner>()));
        }
    }
}
