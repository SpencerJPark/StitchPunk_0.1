// Copyright (c) 2026 Spencer Park. All rights reserved.
using System.Threading.Tasks;
using UnityEngine;

namespace DotsAnimationToolkit.Editor
{
    public static class SignedDistanceFieldMath
    {
        // The shader that sharpens the field must assume the same spread (the host game's SdfChannelSharpen node: bakedSpreadTexels).
        public const float SpreadInOutputTexels = 4f;
        public const int EdgeRecoverySupersample = 4;

        const float EffectivelyInfinite = 1e20f;
        const float CubicCoefficient = -0.75f;

        public static byte[] BuildDistanceFieldChannel(
            byte[] sourceMask,
            int sourceWidth,
            int sourceHeight,
            Vector2Int flipbookCellCount,
            int sourcePixelsPerOutputPixel)
        {
            int outputWidth = sourceWidth / sourcePixelsPerOutputPixel;
            int outputHeight = sourceHeight / sourcePixelsPerOutputPixel;
            byte[] output = new byte[outputWidth * outputHeight];

            int cellWidth = sourceWidth / flipbookCellCount.x;
            int cellHeight = sourceHeight / flipbookCellCount.y;
            int cellCountTotal = flipbookCellCount.x * flipbookCellCount.y;

            Parallel.For(0, cellCountTotal, (int cellIndex) =>
            {
                int cellColumn = cellIndex % flipbookCellCount.x;
                int cellRow = cellIndex / flipbookCellCount.x;
                BakeSingleCell(
                    sourceMask, sourceWidth,
                    cellColumn * cellWidth, cellRow * cellHeight, cellWidth, cellHeight,
                    sourcePixelsPerOutputPixel,
                    output, outputWidth);
            });

            return output;
        }

        static void BakeSingleCell(
            byte[] sourceMask, int sourceWidth,
            int cellOriginX, int cellOriginY, int cellWidth, int cellHeight,
            int sourcePixelsPerOutputPixel,
            byte[] output, int outputWidth)
        {
            int supersampledWidth = cellWidth * EdgeRecoverySupersample;
            int supersampledHeight = cellHeight * EdgeRecoverySupersample;
            int outputCellWidth = cellWidth / sourcePixelsPerOutputPixel;
            int outputCellHeight = cellHeight / sourcePixelsPerOutputPixel;
            int outputOriginX = cellOriginX / sourcePixelsPerOutputPixel;
            int outputOriginY = cellOriginY / sourcePixelsPerOutputPixel;

            bool[] inside = new bool[supersampledWidth * supersampledHeight];
            bool anyInside;
            bool anyOutside;
            UpsampleAndThreshold(
                sourceMask, sourceWidth, cellOriginX, cellOriginY, cellWidth, cellHeight,
                inside, out anyInside, out anyOutside);

            if (!anyInside || !anyOutside)
            {
                byte uniformValue = anyInside ? (byte)255 : (byte)0;
                for (int rowIndex = 0; rowIndex < outputCellHeight; rowIndex++)
                {
                    int rowStart = (outputOriginY + rowIndex) * outputWidth + outputOriginX;
                    for (int columnIndex = 0; columnIndex < outputCellWidth; columnIndex++)
                    {
                        output[rowStart + columnIndex] = uniformValue;
                    }
                }
                return;
            }

            float[] signedDistance = BuildSignedDistance(inside, supersampledWidth, supersampledHeight);

            int step = EdgeRecoverySupersample * sourcePixelsPerOutputPixel;
            int half = step / 2;
            for (int outputRow = 0; outputRow < outputCellHeight; outputRow++)
            {
                int lowRow = outputRow * step + half - 1;
                int highRow = lowRow + 1;
                int outputRowStart = (outputOriginY + outputRow) * outputWidth + outputOriginX;
                for (int outputColumn = 0; outputColumn < outputCellWidth; outputColumn++)
                {
                    int lowColumn = outputColumn * step + half - 1;
                    int highColumn = lowColumn + 1;
                    float centreDistanceInSupersampledPixels =
                        (signedDistance[lowRow * supersampledWidth + lowColumn]
                        + signedDistance[highRow * supersampledWidth + lowColumn]
                        + signedDistance[lowRow * supersampledWidth + highColumn]
                        + signedDistance[highRow * supersampledWidth + highColumn]) * 0.25f;
                    float distanceInOutputTexels = centreDistanceInSupersampledPixels / step;
                    float encoded = Mathf.Clamp01(0.5f + distanceInOutputTexels / (2f * SpreadInOutputTexels));
                    output[outputRowStart + outputColumn] = (byte)(encoded * 255f + 0.5f);
                }
            }
        }

        // Bicubic (a = -0.75, half-pixel centres, replicate border) at exactly 4x, matching cv2 INTER_CUBIC.
        static void UpsampleAndThreshold(
            byte[] sourceMask, int sourceWidth,
            int cellOriginX, int cellOriginY, int cellWidth, int cellHeight,
            bool[] inside, out bool anyInside, out bool anyOutside)
        {
            int supersampledWidth = cellWidth * EdgeRecoverySupersample;
            int supersampledHeight = cellHeight * EdgeRecoverySupersample;

            int[] phaseFirstTapOffset = new int[EdgeRecoverySupersample];
            float[][] phaseWeights = new float[EdgeRecoverySupersample][];
            for (int phase = 0; phase < EdgeRecoverySupersample; phase++)
            {
                float sourcePosition = (phase + 0.5f) / EdgeRecoverySupersample - 0.5f;
                int floorIndex = Mathf.FloorToInt(sourcePosition);
                phaseFirstTapOffset[phase] = floorIndex - 1;
                phaseWeights[phase] = BuildCubicWeights(sourcePosition - floorIndex);
            }

            float[] horizontallyUpsampled = new float[cellHeight * supersampledWidth];
            for (int rowIndex = 0; rowIndex < cellHeight; rowIndex++)
            {
                int sourceRowStart = (cellOriginY + rowIndex) * sourceWidth + cellOriginX;
                for (int destinationColumn = 0; destinationColumn < supersampledWidth; destinationColumn++)
                {
                    int phase = destinationColumn % EdgeRecoverySupersample;
                    int firstTap = destinationColumn / EdgeRecoverySupersample + phaseFirstTapOffset[phase];
                    float[] weights = phaseWeights[phase];
                    float accumulated = 0f;
                    for (int tapIndex = 0; tapIndex < 4; tapIndex++)
                    {
                        int clampedColumn = Mathf.Clamp(firstTap + tapIndex, 0, cellWidth - 1);
                        accumulated += weights[tapIndex] * sourceMask[sourceRowStart + clampedColumn];
                    }
                    horizontallyUpsampled[rowIndex * supersampledWidth + destinationColumn] = accumulated;
                }
            }

            anyInside = false;
            anyOutside = false;
            for (int destinationRow = 0; destinationRow < supersampledHeight; destinationRow++)
            {
                int phase = destinationRow % EdgeRecoverySupersample;
                int firstTap = destinationRow / EdgeRecoverySupersample + phaseFirstTapOffset[phase];
                float[] weights = phaseWeights[phase];
                for (int destinationColumn = 0; destinationColumn < supersampledWidth; destinationColumn++)
                {
                    float accumulated = 0f;
                    for (int tapIndex = 0; tapIndex < 4; tapIndex++)
                    {
                        int clampedRow = Mathf.Clamp(firstTap + tapIndex, 0, cellHeight - 1);
                        accumulated += weights[tapIndex] * horizontallyUpsampled[clampedRow * supersampledWidth + destinationColumn];
                    }
                    bool isInside = accumulated > 127.5f;
                    inside[destinationRow * supersampledWidth + destinationColumn] = isInside;
                    anyInside |= isInside;
                    anyOutside |= !isInside;
                }
            }
        }

        static float[] BuildCubicWeights(float fraction)
        {
            float coefficient = CubicCoefficient;
            float distanceBefore = fraction + 1f;
            float distanceAfter = 1f - fraction;
            float[] weights = new float[4];
            weights[0] = ((coefficient * distanceBefore - 5f * coefficient) * distanceBefore + 8f * coefficient) * distanceBefore - 4f * coefficient;
            weights[1] = ((coefficient + 2f) * fraction - (coefficient + 3f)) * fraction * fraction + 1f;
            weights[2] = ((coefficient + 2f) * distanceAfter - (coefficient + 3f)) * distanceAfter * distanceAfter + 1f;
            weights[3] = 1f - weights[0] - weights[1] - weights[2];
            return weights;
        }

        // Positive inside (distance to the nearest outside pixel centre minus half a pixel), negative outside.
        static float[] BuildSignedDistance(bool[] inside, int width, int height)
        {
            int pixelCount = width * height;
            float[] signedDistance = new float[pixelCount];
            float[] squaredDistance = new float[pixelCount];

            for (int pixelIndex = 0; pixelIndex < pixelCount; pixelIndex++)
            {
                squaredDistance[pixelIndex] = inside[pixelIndex] ? EffectivelyInfinite : 0f;
            }
            SquaredEuclideanTransform2D(squaredDistance, width, height);
            for (int pixelIndex = 0; pixelIndex < pixelCount; pixelIndex++)
            {
                if (inside[pixelIndex])
                {
                    signedDistance[pixelIndex] = Mathf.Sqrt(squaredDistance[pixelIndex]) - 0.5f;
                }
            }

            for (int pixelIndex = 0; pixelIndex < pixelCount; pixelIndex++)
            {
                squaredDistance[pixelIndex] = inside[pixelIndex] ? 0f : EffectivelyInfinite;
            }
            SquaredEuclideanTransform2D(squaredDistance, width, height);
            for (int pixelIndex = 0; pixelIndex < pixelCount; pixelIndex++)
            {
                if (!inside[pixelIndex])
                {
                    signedDistance[pixelIndex] = -(Mathf.Sqrt(squaredDistance[pixelIndex]) - 0.5f);
                }
            }
            return signedDistance;
        }

        static void SquaredEuclideanTransform2D(float[] grid, int width, int height)
        {
            int longestLine = Mathf.Max(width, height);
            float[] lineValues = new float[longestLine];
            float[] lineResult = new float[longestLine];
            int[] parabolaVertices = new int[longestLine];
            float[] parabolaBoundaries = new float[longestLine + 1];

            for (int columnIndex = 0; columnIndex < width; columnIndex++)
            {
                for (int rowIndex = 0; rowIndex < height; rowIndex++)
                {
                    lineValues[rowIndex] = grid[rowIndex * width + columnIndex];
                }
                SquaredEuclideanTransform1D(lineValues, height, lineResult, parabolaVertices, parabolaBoundaries);
                for (int rowIndex = 0; rowIndex < height; rowIndex++)
                {
                    grid[rowIndex * width + columnIndex] = lineResult[rowIndex];
                }
            }

            for (int rowIndex = 0; rowIndex < height; rowIndex++)
            {
                int rowStart = rowIndex * width;
                for (int columnIndex = 0; columnIndex < width; columnIndex++)
                {
                    lineValues[columnIndex] = grid[rowStart + columnIndex];
                }
                SquaredEuclideanTransform1D(lineValues, width, lineResult, parabolaVertices, parabolaBoundaries);
                for (int columnIndex = 0; columnIndex < width; columnIndex++)
                {
                    grid[rowStart + columnIndex] = lineResult[columnIndex];
                }
            }
        }

        // Felzenszwalb-Huttenlocher lower envelope of parabolas.
        static void SquaredEuclideanTransform1D(
            float[] values, int length, float[] result, int[] vertices, float[] boundaries)
        {
            int envelopeTop = 0;
            vertices[0] = 0;
            boundaries[0] = -EffectivelyInfinite;
            boundaries[1] = EffectivelyInfinite;

            for (int position = 1; position < length; position++)
            {
                float intersection;
                while (true)
                {
                    int vertex = vertices[envelopeTop];
                    intersection =
                        ((values[position] + (float)position * position) - (values[vertex] + (float)vertex * vertex))
                        / (2f * position - 2f * vertex);
                    if (intersection <= boundaries[envelopeTop] && envelopeTop > 0)
                    {
                        envelopeTop--;
                    }
                    else
                    {
                        break;
                    }
                }
                envelopeTop++;
                vertices[envelopeTop] = position;
                boundaries[envelopeTop] = intersection;
                boundaries[envelopeTop + 1] = EffectivelyInfinite;
            }

            int activeParabola = 0;
            for (int position = 0; position < length; position++)
            {
                while (boundaries[activeParabola + 1] < position)
                {
                    activeParabola++;
                }
                float offset = position - vertices[activeParabola];
                result[position] = offset * offset + values[vertices[activeParabola]];
            }
        }
    }
}
