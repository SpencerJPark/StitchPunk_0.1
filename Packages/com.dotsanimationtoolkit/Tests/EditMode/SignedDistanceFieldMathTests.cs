// Copyright (c) 2026 Spencer Park. All rights reserved.
using DotsAnimationToolkit.Editor;
using NUnit.Framework;
using UnityEngine;

namespace DotsAnimationToolkit.Tests.EditMode
{
    public sealed class SignedDistanceFieldMathTests
    {
        [Test]
        public void DiscRim_EncodesHalf_AndCentreIsFullInside()
        {
            const int size = 64;
            const float radius = 20f;
            const float centre = 31f;
            byte[] mask = new byte[size * size];
            for (int rowIndex = 0; rowIndex < size; rowIndex++)
            {
                for (int columnIndex = 0; columnIndex < size; columnIndex++)
                {
                    float deltaX = columnIndex + 0.5f - centre;
                    float deltaY = rowIndex + 0.5f - centre;
                    float distanceFromCentre = Mathf.Sqrt(deltaX * deltaX + deltaY * deltaY);
                    mask[rowIndex * size + columnIndex] =
                        (byte)Mathf.RoundToInt(Mathf.Clamp01(radius - distanceFromCentre + 0.5f) * 255f);
                }
            }

            byte[] output = SignedDistanceFieldMath.BuildDistanceFieldChannel(mask, size, size, new Vector2Int(1, 1), 2);

            int outputWidth = size / 2;
            Assert.AreEqual(255, output[15 * outputWidth + 15], "texel nearest the disc centre");
            // Texel (25, 15) has its centre at source (51, 31), exactly on the rim.
            Assert.AreEqual(128, output[15 * outputWidth + 25], 2, "rim texel");
        }

        [Test]
        public void NeighbouringCells_DoNotBleedAcrossTheCellBorder()
        {
            const int width = 128;
            const int height = 64;
            byte[] mask = new byte[width * height];
            for (int rowIndex = 0; rowIndex < height; rowIndex++)
            {
                for (int columnIndex = 0; columnIndex < width / 2; columnIndex++)
                {
                    mask[rowIndex * width + columnIndex] = 255;
                }
            }

            byte[] output = SignedDistanceFieldMath.BuildDistanceFieldChannel(mask, width, height, new Vector2Int(2, 1), 2);

            int outputWidth = width / 2;
            for (int rowIndex = 0; rowIndex < height / 2; rowIndex++)
            {
                for (int columnIndex = 0; columnIndex < outputWidth; columnIndex++)
                {
                    byte expected = columnIndex < outputWidth / 2 ? (byte)255 : (byte)0;
                    Assert.AreEqual(expected, output[rowIndex * outputWidth + columnIndex], "texel " + columnIndex + "," + rowIndex);
                }
            }
        }

        [Test]
        public void UniformMasks_EncodeAsAllZeroOrAll255()
        {
            const int size = 64;
            byte[] empty = new byte[size * size];
            byte[] full = new byte[size * size];
            for (int pixelIndex = 0; pixelIndex < full.Length; pixelIndex++)
            {
                full[pixelIndex] = 255;
            }

            byte[] emptyOutput = SignedDistanceFieldMath.BuildDistanceFieldChannel(empty, size, size, new Vector2Int(1, 1), 2);
            byte[] fullOutput = SignedDistanceFieldMath.BuildDistanceFieldChannel(full, size, size, new Vector2Int(1, 1), 2);

            for (int pixelIndex = 0; pixelIndex < emptyOutput.Length; pixelIndex++)
            {
                Assert.AreEqual(0, emptyOutput[pixelIndex]);
                Assert.AreEqual(255, fullOutput[pixelIndex]);
            }
        }
    }
}
