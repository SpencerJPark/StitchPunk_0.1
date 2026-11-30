#if UNITY_EDITOR
using System;
using System.IO;
using System.IO.Compression;
using UnityEditor;
using UnityEngine;

// Samples the authored rock relief map (RockRelief_HeightLow.png) for cliff-wall displacement.
// Decoded by hand because Texture2D.LoadImage would quantise the 16-bit PNG to 8 bits.
public static class TerrainRockReliefMap
{
    public const float AmplitudeAtFullHeightMetres = 1.10f;
    public const float MapLengthMetres = 16f;

    const string RelativeMapPath = "/PaintedGround/Textures/Cliffs/RockRelief_HeightLow.png";
    const float BlurSigmaPixels = 90f;
    const int BlurKernelRadiusPixels = 270;
    const double StampCheckIntervalSeconds = 1.0;

    static float[] heightValues;
    static float[] blurredHeightValues;
    static float[] blurKernelWeights;
    static int mapWidth;
    static int mapHeight;
    static float meanBottomRowValue;
    static bool loadAttempted;
    static bool isLoaded;
    static bool missingWarningLogged;
    static string mapFilePath;
    static DateTime cachedWriteStampUtc;
    static double lastStampCheckSeconds;

    public static bool IsLoaded
    {
        get
        {
            EnsureLoaded();
            return isLoaded;
        }
    }

    public static float UScaleForWallHeight(float wallHeightMetres)
    {
        return Mathf.Clamp(wallHeightMetres / 4f, 0.75f, 1f);
    }

    public static float ZoneDepthMetres(float wallHeightMetres)
    {
        return Mathf.Min(2.0f, 0.3f * wallHeightMetres);
    }

    public static float AmplitudeMetres(float wallHeightMetres)
    {
        return AmplitudeAtFullHeightMetres * Mathf.Clamp(wallHeightMetres / 5f, 0.04f, 1f);
    }

    public static float MeanBottomRowProtrusionMetres(float wallHeightMetres)
    {
        EnsureLoaded();
        return AmplitudeMetres(wallHeightMetres) * meanBottomRowValue;
    }

    public static float SampleProtrusionMetres(float distanceAlongWallMetres, float heightAboveFootMetres, float wallHeightMetres)
    {
        return AmplitudeMetres(wallHeightMetres) * SampleReliefValue01(distanceAlongWallMetres, heightAboveFootMetres, wallHeightMetres)
            * RimFadeFactor(heightAboveFootMetres, wallHeightMetres);
    }

    public static float LeanOutwardMetres(float heightAboveFootMetres, float wallHeightMetres)
    {
        return (wallHeightMetres - heightAboveFootMetres) * Mathf.Tan(TerrainSurfaceTileMeshBuilder.TallWallLeanDegrees * Mathf.Deg2Rad);
    }

    // Mirrors the relief clamp in TerrainSurfaceTileMeshBuilder.ApplyWallRelief (minus the T-junction taper) so tuft cards can sit on the real surface.
    public static float CappedOutwardReliefMetres(float alongMetres, float heightAboveFootMetres, float wallHeightMetres)
    {
        float reliefMetres = SampleProtrusionMetres(alongMetres, heightAboveFootMetres, wallHeightMetres) * TerrainSurfaceTileMeshBuilder.LookTuningReliefScale;
        float capFraction = Mathf.Lerp(0.18f, 100f, SmoothStep(1.5f, 3f, wallHeightMetres));
        float capMetres = Mathf.Max(0f, capFraction * wallHeightMetres - LeanOutwardMetres(heightAboveFootMetres, wallHeightMetres));
        return Mathf.Min(reliefMetres, capMetres);
    }

    public static float RimFadeDepthMetres(float wallHeightMetres)
    {
        return ZoneDepthMetres(wallHeightMetres);
    }

    // Zero exactly on the top row so the wall's first row coincides with the top's edge; a quarter-sine ease over the whole top zone keeps the worst fold near 9 degrees.
    public static float RimFadeFactor(float heightAboveFootMetres, float wallHeightMetres)
    {
        float metresBelowRim = wallHeightMetres - heightAboveFootMetres;
        float fadeDepthMetres = RimFadeDepthMetres(wallHeightMetres);
        if (fadeDepthMetres <= 1e-4f) return 0f;
        float fadeFraction = Mathf.Clamp01(metresBelowRim / fadeDepthMetres);
        return Mathf.Sin(fadeFraction * Mathf.PI * 0.5f);
    }

    // Mirrors the mapping documented in the header of Tools/terrain_edge_mock/rock_relief_map.py.
    public static float SampleReliefValue01(float distanceAlongWallMetres, float heightAboveFootMetres, float wallHeightMetres)
    {
        EnsureLoaded();
        if (!isLoaded)
        {
            return 0f;
        }

        float zoneDepthMetres = ZoneDepthMetres(wallHeightMetres);
        float uScale = UScaleForWallHeight(wallHeightMetres);
        float scaledDistance = (distanceAlongWallMetres / uScale) / MapLengthMetres;
        float alongU = scaledDistance - Mathf.Floor(scaledDistance);
        float pixelX = alongU * mapWidth;

        float zoneRows = mapHeight * 0.25f;
        float faceSpanMetres = wallHeightMetres - 2f * zoneDepthMetres;
        float row;
        if (zoneDepthMetres <= 1e-4f || faceSpanMetres <= 1e-4f)
        {
            row = zoneRows * 2f;
        }
        else if (heightAboveFootMetres >= wallHeightMetres - zoneDepthMetres)
        {
            float metresBelowRim = wallHeightMetres - heightAboveFootMetres;
            row = Mathf.Clamp(zoneRows * metresBelowRim / zoneDepthMetres, 0f, zoneRows);
        }
        else if (heightAboveFootMetres <= zoneDepthMetres)
        {
            row = Mathf.Clamp(zoneRows * 3f + zoneRows * (zoneDepthMetres - heightAboveFootMetres) / zoneDepthMetres, zoneRows * 3f, zoneRows * 4f);
        }
        else
        {
            row = zoneRows + zoneRows * 2f * ((wallHeightMetres - zoneDepthMetres) - heightAboveFootMetres) / faceSpanMetres;
        }
        row = Mathf.Clamp(row, 0f, mapHeight - 1f);

        float blendToSharp = SmoothStep(0.8f, 3.0f, wallHeightMetres);
        float value = SampleBilinear(heightValues, pixelX, row);
        if (blendToSharp < 1f)
        {
            float blurredValue = SampleBilinear(blurredHeightValues, pixelX, row);
            value = Mathf.Lerp(blurredValue, value, blendToSharp);
        }
        return Mathf.Clamp01(value);
    }

    static float SmoothStep(float edgeLow, float edgeHigh, float value)
    {
        float normalised = Mathf.Clamp01((value - edgeLow) / (edgeHigh - edgeLow));
        return normalised * normalised * (3f - 2f * normalised);
    }

    static float SampleBilinear(float[] values, float pixelX, float row)
    {
        int floorX = Mathf.FloorToInt(pixelX);
        float fractionX = pixelX - floorX;
        int columnLow = ((floorX % mapWidth) + mapWidth) % mapWidth;
        int columnHigh = (columnLow + 1) % mapWidth;

        int rowLow = (int)row;
        float fractionRow = row - rowLow;
        int rowHigh = Mathf.Min(rowLow + 1, mapHeight - 1);

        int rowLowOffset = rowLow * mapWidth;
        int rowHighOffset = rowHigh * mapWidth;
        float upper = Mathf.Lerp(values[rowLowOffset + columnLow], values[rowLowOffset + columnHigh], fractionX);
        float lower = Mathf.Lerp(values[rowHighOffset + columnLow], values[rowHighOffset + columnHigh], fractionX);
        return Mathf.Lerp(upper, lower, fractionRow);
    }

    static void EnsureLoaded()
    {
        if (!loadAttempted)
        {
            LoadMap();
            return;
        }

        double nowSeconds = EditorApplication.timeSinceStartup;
        if (nowSeconds - lastStampCheckSeconds <= StampCheckIntervalSeconds)
        {
            return;
        }
        lastStampCheckSeconds = nowSeconds;
        if (File.GetLastWriteTimeUtc(mapFilePath) != cachedWriteStampUtc)
        {
            LoadMap();
        }
    }

    static void LoadMap()
    {
        loadAttempted = true;
        isLoaded = false;
        lastStampCheckSeconds = EditorApplication.timeSinceStartup;
        if (mapFilePath == null)
        {
            mapFilePath = Application.dataPath + RelativeMapPath;
        }
        cachedWriteStampUtc = File.GetLastWriteTimeUtc(mapFilePath);

        try
        {
            if (!File.Exists(mapFilePath))
            {
                LogMissingOnce("file not found at " + mapFilePath);
                return;
            }

            byte[] fileBytes = File.ReadAllBytes(mapFilePath);
            if (!TryDecodeSixteenBitGrayscale(fileBytes))
            {
                DecodeWithTextureFallback(fileBytes);
            }
            BuildBlurredValuesAndBottomRowMean();
            isLoaded = true;
        }
        catch (Exception exception)
        {
            isLoaded = false;
            LogMissingOnce("decode failed: " + exception.Message);
        }
    }

    static void LogMissingOnce(string reason)
    {
        if (missingWarningLogged)
        {
            return;
        }
        missingWarningLogged = true;
        Debug.LogWarning("TerrainRockReliefMap: relief samples will be 0, " + reason);
    }

    static int ReadBigEndianInt(byte[] bytes, int offset)
    {
        return (bytes[offset] << 24) | (bytes[offset + 1] << 16) | (bytes[offset + 2] << 8) | bytes[offset + 3];
    }

    static bool TryDecodeSixteenBitGrayscale(byte[] fileBytes)
    {
        byte[] signature = { 137, 80, 78, 71, 13, 10, 26, 10 };
        if (fileBytes.Length < 8)
        {
            return false;
        }
        for (int signatureIndex = 0; signatureIndex < 8; signatureIndex++)
        {
            if (fileBytes[signatureIndex] != signature[signatureIndex])
            {
                return false;
            }
        }

        int width = 0;
        int height = 0;
        int bitDepth = 0;
        int colourType = -1;
        int interlaceMethod = 0;
        MemoryStream compressedStream = new MemoryStream();
        int offset = 8;
        while (offset + 8 <= fileBytes.Length)
        {
            int chunkLength = ReadBigEndianInt(fileBytes, offset);
            string chunkType = System.Text.Encoding.ASCII.GetString(fileBytes, offset + 4, 4);
            int dataOffset = offset + 8;
            if (chunkType == "IHDR")
            {
                width = ReadBigEndianInt(fileBytes, dataOffset);
                height = ReadBigEndianInt(fileBytes, dataOffset + 4);
                bitDepth = fileBytes[dataOffset + 8];
                colourType = fileBytes[dataOffset + 9];
                interlaceMethod = fileBytes[dataOffset + 12];
            }
            else if (chunkType == "IDAT")
            {
                compressedStream.Write(fileBytes, dataOffset, chunkLength);
            }
            else if (chunkType == "IEND")
            {
                break;
            }
            offset = dataOffset + chunkLength + 4;
        }

        if (bitDepth != 16 || colourType != 0 || interlaceMethod != 0 || width <= 0 || height <= 0)
        {
            return false;
        }

        compressedStream.Position = 2; // skip the 2-byte zlib header
        int bytesPerPixel = 2;
        int strideBytes = width * bytesPerPixel;
        byte[] unfiltered = new byte[height * strideBytes];
        byte[] inflated = new byte[height * (strideBytes + 1)];
        using (DeflateStream inflateStream = new DeflateStream(compressedStream, CompressionMode.Decompress))
        {
            int totalRead = 0;
            while (totalRead < inflated.Length)
            {
                int readCount = inflateStream.Read(inflated, totalRead, inflated.Length - totalRead);
                if (readCount <= 0)
                {
                    throw new InvalidDataException("PNG image data ended early");
                }
                totalRead += readCount;
            }
        }

        for (int rowIndex = 0; rowIndex < height; rowIndex++)
        {
            int sourceRowStart = rowIndex * (strideBytes + 1);
            int filterType = inflated[sourceRowStart];
            int destinationRowStart = rowIndex * strideBytes;
            int previousRowStart = destinationRowStart - strideBytes;
            for (int byteIndex = 0; byteIndex < strideBytes; byteIndex++)
            {
                int raw = inflated[sourceRowStart + 1 + byteIndex];
                int left = byteIndex >= bytesPerPixel ? unfiltered[destinationRowStart + byteIndex - bytesPerPixel] : 0;
                int up = rowIndex > 0 ? unfiltered[previousRowStart + byteIndex] : 0;
                int upLeft = (rowIndex > 0 && byteIndex >= bytesPerPixel) ? unfiltered[previousRowStart + byteIndex - bytesPerPixel] : 0;
                int predictor;
                switch (filterType)
                {
                    case 0: predictor = 0; break;
                    case 1: predictor = left; break;
                    case 2: predictor = up; break;
                    case 3: predictor = (left + up) / 2; break;
                    case 4: predictor = PaethPredictor(left, up, upLeft); break;
                    default: throw new InvalidDataException("Unknown PNG filter type " + filterType);
                }
                unfiltered[destinationRowStart + byteIndex] = (byte)((raw + predictor) & 0xFF);
            }
        }

        float[] decodedValues = new float[width * height];
        for (int pixelIndex = 0; pixelIndex < decodedValues.Length; pixelIndex++)
        {
            int packed = (unfiltered[pixelIndex * 2] << 8) | unfiltered[pixelIndex * 2 + 1];
            decodedValues[pixelIndex] = packed / 65535f;
        }
        mapWidth = width;
        mapHeight = height;
        heightValues = decodedValues;
        return true;
    }

    static int PaethPredictor(int left, int up, int upLeft)
    {
        int estimate = left + up - upLeft;
        int distanceLeft = Mathf.Abs(estimate - left);
        int distanceUp = Mathf.Abs(estimate - up);
        int distanceUpLeft = Mathf.Abs(estimate - upLeft);
        if (distanceLeft <= distanceUp && distanceLeft <= distanceUpLeft)
        {
            return left;
        }
        return distanceUp <= distanceUpLeft ? up : upLeft;
    }

    static void DecodeWithTextureFallback(byte[] fileBytes)
    {
        Texture2D temporaryTexture = new Texture2D(2, 2, TextureFormat.RGBA32, false, true);
        try
        {
            if (!temporaryTexture.LoadImage(fileBytes))
            {
                throw new InvalidDataException("Texture2D.LoadImage rejected the relief map");
            }
            Color32[] pixels = temporaryTexture.GetPixels32();
            float[] decodedValues = new float[pixels.Length];
            // GetPixels32 is bottom-up; flip so row 0 is the top row of the file.
            int width = temporaryTexture.width;
            int height = temporaryTexture.height;
            for (int rowIndex = 0; rowIndex < height; rowIndex++)
            {
                int sourceRowStart = (height - 1 - rowIndex) * width;
                for (int columnIndex = 0; columnIndex < width; columnIndex++)
                {
                    decodedValues[rowIndex * width + columnIndex] = pixels[sourceRowStart + columnIndex].r / 255f;
                }
            }
            mapWidth = width;
            mapHeight = height;
            heightValues = decodedValues;
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(temporaryTexture);
        }
    }

    static void BuildBlurredValuesAndBottomRowMean()
    {
        if (blurKernelWeights == null)
        {
            blurKernelWeights = new float[BlurKernelRadiusPixels + 1];
            float weightSum = 0f;
            for (int offset = 0; offset <= BlurKernelRadiusPixels; offset++)
            {
                float weight = Mathf.Exp(-0.5f * offset * offset / (BlurSigmaPixels * BlurSigmaPixels));
                blurKernelWeights[offset] = weight;
                weightSum += offset == 0 ? weight : 2f * weight;
            }
            for (int offset = 0; offset <= BlurKernelRadiusPixels; offset++)
            {
                blurKernelWeights[offset] /= weightSum;
            }
        }

        float[] blurredValues = new float[heightValues.Length];
        int paddedLength = mapWidth + 2 * BlurKernelRadiusPixels;
        float[] paddedRow = new float[paddedLength];
        for (int rowIndex = 0; rowIndex < mapHeight; rowIndex++)
        {
            int rowStart = rowIndex * mapWidth;
            for (int paddedIndex = 0; paddedIndex < paddedLength; paddedIndex++)
            {
                int sourceColumn = (((paddedIndex - BlurKernelRadiusPixels) % mapWidth) + mapWidth) % mapWidth;
                paddedRow[paddedIndex] = heightValues[rowStart + sourceColumn];
            }
            for (int columnIndex = 0; columnIndex < mapWidth; columnIndex++)
            {
                int centre = columnIndex + BlurKernelRadiusPixels;
                float sum = blurKernelWeights[0] * paddedRow[centre];
                for (int offset = 1; offset <= BlurKernelRadiusPixels; offset++)
                {
                    sum += blurKernelWeights[offset] * (paddedRow[centre - offset] + paddedRow[centre + offset]);
                }
                blurredValues[rowStart + columnIndex] = sum;
            }
        }
        blurredHeightValues = blurredValues;

        float bottomRowSum = 0f;
        int bottomRowStart = (mapHeight - 1) * mapWidth;
        for (int columnIndex = 0; columnIndex < mapWidth; columnIndex++)
        {
            bottomRowSum += heightValues[bottomRowStart + columnIndex];
        }
        meanBottomRowValue = bottomRowSum / mapWidth;
    }
}
#endif
