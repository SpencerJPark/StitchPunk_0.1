#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEngine;

public static class TerrainBakeSetBaker
{
    private const int MinimumAtlasWidth = 256;
    private const int MaximumAtlasWidth = 4096;
    private const int MaximumSheetPixels = 8192;

    public static bool IsStale(TerrainBakeSet set)
    {
        if (set == null || set.bakedTexture == null)
        {
            return true;
        }
        return ComputeSourceHash(set) != set.bakedSourceHash;
    }

    public static string BakedAssetPath(TerrainBakeSet set)
    {
        return TerrainArtSlots.BakedFolder + "/" + set.name + ".png";
    }

    public static int SheetColumnsFor(int sliceCount, int sliceWidth)
    {
        int columnsThatFit = Mathf.Max(1, MaximumSheetPixels / Mathf.Max(1, sliceWidth));
        return Mathf.Max(1, Mathf.Min(sliceCount, columnsThatFit));
    }

    public static string ComputeSourceHash(TerrainBakeSet set)
    {
        using (MemoryStream stream = new MemoryStream())
        using (BinaryWriter writer = new BinaryWriter(stream, Encoding.UTF8))
        {
            writer.Write((int)set.kind);
            writer.Write(set.sliceWidth);
            writer.Write(set.sliceHeight);
            writer.Write(set.atlasGutterPixels);
            writer.Write(set.outputIsColour);
            writer.Write(set.pointFiltered);
            writer.Write(set.bakedIsCompressed);
            writer.Write(set.sources.Count);
            for (int sourceIndex = 0; sourceIndex < set.sources.Count; sourceIndex++)
            {
                TerrainBakeSource source = set.sources[sourceIndex];
                writer.Write(source.label ?? string.Empty);
                writer.Write(source.sourceChannel);
                writer.Write(source.defaultValue);
                byte[] fileBytes = ReadSourceFileBytes(source.image);
                if (fileBytes == null)
                {
                    writer.Write("empty");
                }
                else
                {
                    writer.Write(fileBytes.Length);
                    writer.Write(fileBytes);
                }
            }
            writer.Flush();
            using (MD5 md5 = MD5.Create())
            {
                byte[] digest = md5.ComputeHash(stream.ToArray());
                return BitConverter.ToString(digest).Replace("-", string.Empty);
            }
        }
    }

    public static bool Bake(TerrainBakeSet set, out string problem)
    {
        problem = null;
        if (set.sources.Count == 0)
        {
            problem = "This bake set has no sources.";
            return false;
        }
        if (set.kind == TerrainBakeSetKind.PackedChannels && set.sources.Count != 4)
        {
            problem = "Packed sets need exactly four channel entries.";
            return false;
        }
        if (set.kind != TerrainBakeSetKind.Atlas && (set.sliceWidth <= 0 || set.sliceHeight <= 0))
        {
            problem = "The output width and height must be larger than zero.";
            return false;
        }

        EnsureBakedFolderExists();

        bool succeeded;
        switch (set.kind)
        {
            case TerrainBakeSetKind.TextureArray:
                succeeded = BakeTextureArray(set, out problem);
                break;
            case TerrainBakeSetKind.PackedChannels:
                succeeded = BakePackedChannels(set, out problem);
                break;
            default:
                succeeded = BakeAtlas(set, out problem);
                break;
        }
        if (!succeeded)
        {
            return false;
        }

        set.bakedSourceHash = ComputeSourceHash(set);
        EditorUtility.SetDirty(set);
        return true;
    }

    public static Color32[] ResampleNearestOrBox(Color32[] source, int sourceWidth, int sourceHeight, int targetWidth, int targetHeight)
    {
        return ResampleNearestOrBox(source, sourceWidth, sourceHeight, targetWidth, targetHeight, false);
    }

    public static Color32[] ResampleNearestOrBox(Color32[] source, int sourceWidth, int sourceHeight, int targetWidth, int targetHeight, bool pointFiltered)
    {
        Color32[] result = new Color32[targetWidth * targetHeight];
        if (sourceWidth == targetWidth && sourceHeight == targetHeight)
        {
            Array.Copy(source, result, result.Length);
            return result;
        }

        bool shrinking = targetWidth <= sourceWidth && targetHeight <= sourceHeight;
        bool integerEnlargement = targetWidth % sourceWidth == 0 && targetHeight % sourceHeight == 0;

        for (int row = 0; row < targetHeight; row++)
        {
            for (int column = 0; column < targetWidth; column++)
            {
                Color32 pixel;
                if (shrinking)
                {
                    pixel = BoxAverage(source, sourceWidth, sourceHeight, targetWidth, targetHeight, column, row);
                }
                else if (pointFiltered || integerEnlargement)
                {
                    int sourceColumn = Mathf.Min(sourceWidth - 1, column * sourceWidth / targetWidth);
                    int sourceRow = Mathf.Min(sourceHeight - 1, row * sourceHeight / targetHeight);
                    pixel = source[sourceRow * sourceWidth + sourceColumn];
                }
                else
                {
                    pixel = Bilinear(source, sourceWidth, sourceHeight, targetWidth, targetHeight, column, row);
                }
                result[row * targetWidth + column] = pixel;
            }
        }
        return result;
    }

    public static Color32[] PackChannels(Color32[][] sourcePixelsPerChannel, int[] sourceChannelPerChannel, float[] defaultPerChannel, int width, int height)
    {
        int pixelCount = width * height;
        Color32[] result = new Color32[pixelCount];
        byte[] defaultBytes = new byte[4];
        for (int channel = 0; channel < 4; channel++)
        {
            defaultBytes[channel] = (byte)Mathf.RoundToInt(Mathf.Clamp01(defaultPerChannel[channel]) * 255f);
        }

        for (int pixelIndex = 0; pixelIndex < pixelCount; pixelIndex++)
        {
            byte[] packed = new byte[4];
            for (int channel = 0; channel < 4; channel++)
            {
                Color32[] channelSource = sourcePixelsPerChannel[channel];
                packed[channel] = channelSource == null
                    ? defaultBytes[channel]
                    : ReadChannel(channelSource[pixelIndex], sourceChannelPerChannel[channel]);
            }
            result[pixelIndex] = new Color32(packed[0], packed[1], packed[2], packed[3]);
        }
        return result;
    }

    public static Color32[] LayOutAtlas(List<Color32[]> pictures, List<Vector2Int> pictureSizes, int gutterPixels, out int atlasWidth, out int atlasHeight, List<Rect> cellUvRects)
    {
        cellUvRects.Clear();
        for (int pictureIndex = 0; pictureIndex < pictures.Count; pictureIndex++)
        {
            cellUvRects.Add(new Rect(0f, 0f, 0f, 0f));
        }

        List<int> order = new List<int>();
        for (int pictureIndex = 0; pictureIndex < pictures.Count; pictureIndex++)
        {
            if (pictures[pictureIndex] != null)
            {
                order.Add(pictureIndex);
            }
        }
        order.Sort((first, second) => pictureSizes[second].y.CompareTo(pictureSizes[first].y));

        Vector2Int[] cellOrigins = new Vector2Int[pictures.Count];
        atlasWidth = 0;
        atlasHeight = 0;
        int usedHeight = 0;
        bool placed = false;
        for (int candidateWidth = MinimumAtlasWidth; candidateWidth <= MaximumAtlasWidth; candidateWidth *= 2)
        {
            if (!TryShelfPack(order, pictureSizes, gutterPixels, candidateWidth, cellOrigins, out usedHeight))
            {
                continue;
            }
            atlasWidth = candidateWidth;
            placed = true;
            if (usedHeight <= candidateWidth)
            {
                break;
            }
        }
        if (!placed)
        {
            atlasWidth = 0;
            return new Color32[0];
        }

        atlasHeight = Mathf.Max(1, Mathf.NextPowerOfTwo(usedHeight));
        Color32[] atlas = new Color32[atlasWidth * atlasHeight];

        for (int orderIndex = 0; orderIndex < order.Count; orderIndex++)
        {
            int pictureIndex = order[orderIndex];
            Color32[] picture = pictures[pictureIndex];
            int pictureWidth = pictureSizes[pictureIndex].x;
            int pictureHeight = pictureSizes[pictureIndex].y;
            Vector2Int origin = cellOrigins[pictureIndex];

            // Gutter pixels repeat the nearest edge pixel so mip levels do not bleed transparent black.
            for (int row = -gutterPixels; row < pictureHeight + gutterPixels; row++)
            {
                int sourceRow = Mathf.Clamp(row, 0, pictureHeight - 1);
                for (int column = -gutterPixels; column < pictureWidth + gutterPixels; column++)
                {
                    int sourceColumn = Mathf.Clamp(column, 0, pictureWidth - 1);
                    int atlasIndex = (origin.y + gutterPixels + row) * atlasWidth + origin.x + gutterPixels + column;
                    atlas[atlasIndex] = picture[sourceRow * pictureWidth + sourceColumn];
                }
            }

            cellUvRects[pictureIndex] = new Rect(
                (origin.x + gutterPixels) / (float)atlasWidth,
                (origin.y + gutterPixels) / (float)atlasHeight,
                pictureWidth / (float)atlasWidth,
                pictureHeight / (float)atlasHeight);
        }
        return atlas;
    }

    private static bool TryShelfPack(List<int> order, List<Vector2Int> pictureSizes, int gutterPixels, int atlasWidth, Vector2Int[] cellOrigins, out int usedHeight)
    {
        int cursorX = 0;
        int shelfY = 0;
        int shelfHeight = 0;
        usedHeight = 0;
        for (int orderIndex = 0; orderIndex < order.Count; orderIndex++)
        {
            int pictureIndex = order[orderIndex];
            int cellWidth = pictureSizes[pictureIndex].x + gutterPixels * 2;
            int cellHeight = pictureSizes[pictureIndex].y + gutterPixels * 2;
            if (cellWidth > atlasWidth)
            {
                return false;
            }
            if (cursorX + cellWidth > atlasWidth)
            {
                shelfY += shelfHeight;
                cursorX = 0;
                shelfHeight = 0;
            }
            cellOrigins[pictureIndex] = new Vector2Int(cursorX, shelfY);
            cursorX += cellWidth;
            shelfHeight = Mathf.Max(shelfHeight, cellHeight);
            usedHeight = shelfY + shelfHeight;
        }
        return true;
    }

    private static bool BakeTextureArray(TerrainBakeSet set, out string problem)
    {
        problem = null;
        int width = set.sliceWidth;
        int height = set.sliceHeight;
        int sliceCount = set.sources.Count;

        Color32[][] slicePixels = new Color32[sliceCount][];
        for (int sliceIndex = 0; sliceIndex < sliceCount; sliceIndex++)
        {
            Color32[] decoded = DecodeSource(set.sources[sliceIndex].image, out int decodedWidth, out int decodedHeight);
            slicePixels[sliceIndex] = decoded == null
                ? new Color32[width * height]
                : ResampleNearestOrBox(decoded, decodedWidth, decodedHeight, width, height, set.pointFiltered);
        }

        int columns = SheetColumnsFor(sliceCount, width);
        int rows = (sliceCount + columns - 1) / columns;
        int sheetWidth = columns * width;
        int sheetHeight = rows * height;
        Color32[] sheet = new Color32[sheetWidth * sheetHeight];
        for (int sliceIndex = 0; sliceIndex < sliceCount; sliceIndex++)
        {
            int sliceColumn = sliceIndex % columns;
            int sliceRow = sliceIndex / columns;
            // Sheet row 0 is the TOP of the image, pixel row 0 of a Texture2D is the bottom. Director to confirm in the Editor that the importer reads slice 0 from the top-left cell.
            int originX = sliceColumn * width;
            int originY = (rows - 1 - sliceRow) * height;
            for (int row = 0; row < height; row++)
            {
                Array.Copy(slicePixels[sliceIndex], row * width, sheet, (originY + row) * sheetWidth + originX, width);
            }
        }

        if (!WritePng(set, sheet, sheetWidth, sheetHeight, out problem))
        {
            return false;
        }
        string assetPath = BakedAssetPath(set);
        TextureImporter importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
        if (importer == null)
        {
            problem = "The baked sheet has no texture importer.";
            return false;
        }
        TextureImporterSettings settings = new TextureImporterSettings();
        importer.ReadTextureSettings(settings);
        settings.textureShape = TextureImporterShape.Texture2DArray;
        settings.flipbookColumns = columns;
        settings.flipbookRows = rows;
        importer.SetTextureSettings(settings);
        importer.sRGBTexture = set.outputIsColour;
        // Normal quality on purpose: BC7 doubled the memory of a five-slice ground array over the BC1 singles it replaced, with no visible gain.
        importer.textureCompression = set.bakedIsCompressed ? TextureImporterCompression.Compressed : TextureImporterCompression.Uncompressed;
        // An empty slice is transparent in the sheet; without this one empty slot turns a whole opaque array into an alpha format twice the size.
        importer.alphaSource = TerrainArtSlots.Get(set.sourceSlot).needsAlpha ? TextureImporterAlphaSource.FromInput : TextureImporterAlphaSource.None;
        importer.filterMode = set.pointFiltered ? FilterMode.Point : FilterMode.Trilinear;
        importer.mipmapEnabled = true;
        importer.wrapMode = TextureWrapMode.Repeat;
        importer.anisoLevel = 4;
        importer.isReadable = false;
        importer.maxTextureSize = Mathf.Max(width, height);
        importer.SaveAndReimport();

        set.bakedTexture = AssetDatabase.LoadAssetAtPath<Texture2DArray>(assetPath);
        if (set.bakedTexture == null)
        {
            problem = "The importer did not produce a Texture2DArray from the baked sheet.";
            return false;
        }
        return true;
    }

    private static bool BakePackedChannels(TerrainBakeSet set, out string problem)
    {
        problem = null;
        int width = set.sliceWidth;
        int height = set.sliceHeight;
        Color32[][] channelPixels = new Color32[4][];
        int[] sourceChannels = new int[4];
        float[] defaults = new float[4];
        for (int channel = 0; channel < 4; channel++)
        {
            TerrainBakeSource source = set.sources[channel];
            sourceChannels[channel] = Mathf.Clamp(source.sourceChannel, 0, 3);
            defaults[channel] = source.defaultValue;
            Color32[] decoded = DecodeSource(source.image, out int decodedWidth, out int decodedHeight);
            channelPixels[channel] = decoded == null
                ? null
                : ResampleNearestOrBox(decoded, decodedWidth, decodedHeight, width, height, set.pointFiltered);
        }

        Color32[] packed = PackChannels(channelPixels, sourceChannels, defaults, width, height);
        return WritePng(set, packed, width, height, out problem);
    }

    private static bool BakeAtlas(TerrainBakeSet set, out string problem)
    {
        problem = null;
        List<Color32[]> pictures = new List<Color32[]>();
        List<Vector2Int> sizes = new List<Vector2Int>();
        bool anyPicture = false;
        for (int sourceIndex = 0; sourceIndex < set.sources.Count; sourceIndex++)
        {
            Color32[] decoded = DecodeSource(set.sources[sourceIndex].image, out int decodedWidth, out int decodedHeight);
            pictures.Add(decoded);
            sizes.Add(new Vector2Int(decodedWidth, decodedHeight));
            anyPicture |= decoded != null;
        }
        if (!anyPicture)
        {
            problem = "None of the sources has a picture to put in the atlas.";
            return false;
        }

        List<Rect> cellRects = new List<Rect>();
        Color32[] atlas = LayOutAtlas(pictures, sizes, Mathf.Max(0, set.atlasGutterPixels), out int atlasWidth, out int atlasHeight, cellRects);
        if (atlasWidth == 0)
        {
            problem = "The pictures do not fit in a 4096 wide atlas.";
            return false;
        }
        if (!WritePng(set, atlas, atlasWidth, atlasHeight, out problem))
        {
            return false;
        }
        set.atlasCellUvRects = cellRects;
        return true;
    }

    private static bool WritePng(TerrainBakeSet set, Color32[] pixels, int width, int height, out string problem)
    {
        problem = null;
        string assetPath = BakedAssetPath(set);
        string absolutePath = Path.GetFullPath(assetPath);
        bool firstCreation = !File.Exists(absolutePath);

        Texture2D temporary = new Texture2D(width, height, TextureFormat.RGBA32, false);
        temporary.SetPixels32(pixels);
        byte[] pngBytes = temporary.EncodeToPNG();
        UnityEngine.Object.DestroyImmediate(temporary);
        if (pngBytes == null)
        {
            problem = "The baked image could not be encoded as a PNG.";
            return false;
        }

        File.WriteAllBytes(absolutePath, pngBytes);
        AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);

        if (firstCreation && set.kind != TerrainBakeSetKind.TextureArray)
        {
            TextureImporter importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (importer != null)
            {
                importer.sRGBTexture = set.outputIsColour;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.mipmapEnabled = true;
                importer.alphaSource = TextureImporterAlphaSource.FromInput;
                importer.alphaIsTransparency = set.outputIsColour;
                importer.isReadable = false;
                importer.filterMode = set.pointFiltered ? FilterMode.Point : FilterMode.Trilinear;
                importer.SaveAndReimport();
            }
        }

        if (set.kind != TerrainBakeSetKind.TextureArray)
        {
            set.bakedTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
        }
        return true;
    }

    private static void EnsureBakedFolderExists()
    {
        string[] parts = TerrainArtSlots.BakedFolder.Split('/');
        string current = parts[0];
        for (int partIndex = 1; partIndex < parts.Length; partIndex++)
        {
            string next = current + "/" + parts[partIndex];
            if (!AssetDatabase.IsValidFolder(next))
            {
                AssetDatabase.CreateFolder(current, parts[partIndex]);
            }
            current = next;
        }
    }

    private static byte[] ReadSourceFileBytes(Texture2D image)
    {
        if (image == null)
        {
            return null;
        }
        string assetPath = AssetDatabase.GetAssetPath(image);
        if (string.IsNullOrEmpty(assetPath))
        {
            return null;
        }
        string absolutePath = Path.GetFullPath(assetPath);
        return File.Exists(absolutePath) ? File.ReadAllBytes(absolutePath) : null;
    }

    private static Color32[] DecodeSource(Texture2D image, out int width, out int height)
    {
        width = 0;
        height = 0;
        byte[] fileBytes = ReadSourceFileBytes(image);
        if (fileBytes == null)
        {
            return null;
        }
        Texture2D temporary = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        try
        {
            if (!temporary.LoadImage(fileBytes))
            {
                return null;
            }
            width = temporary.width;
            height = temporary.height;
            return temporary.GetPixels32();
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(temporary);
        }
    }

    private static byte ReadChannel(Color32 pixel, int channel)
    {
        switch (channel)
        {
            case 0: return pixel.r;
            case 1: return pixel.g;
            case 2: return pixel.b;
            default: return pixel.a;
        }
    }

    private static Color32 BoxAverage(Color32[] source, int sourceWidth, int sourceHeight, int targetWidth, int targetHeight, int column, int row)
    {
        int startColumn = column * sourceWidth / targetWidth;
        int endColumn = Mathf.Max(startColumn + 1, ((column + 1) * sourceWidth + targetWidth - 1) / targetWidth);
        int startRow = row * sourceHeight / targetHeight;
        int endRow = Mathf.Max(startRow + 1, ((row + 1) * sourceHeight + targetHeight - 1) / targetHeight);
        endColumn = Mathf.Min(endColumn, sourceWidth);
        endRow = Mathf.Min(endRow, sourceHeight);

        long sumRed = 0;
        long sumGreen = 0;
        long sumBlue = 0;
        long sumAlpha = 0;
        int count = 0;
        for (int sourceRow = startRow; sourceRow < endRow; sourceRow++)
        {
            for (int sourceColumn = startColumn; sourceColumn < endColumn; sourceColumn++)
            {
                Color32 pixel = source[sourceRow * sourceWidth + sourceColumn];
                sumRed += pixel.r;
                sumGreen += pixel.g;
                sumBlue += pixel.b;
                sumAlpha += pixel.a;
                count++;
            }
        }
        return new Color32((byte)(sumRed / count), (byte)(sumGreen / count), (byte)(sumBlue / count), (byte)(sumAlpha / count));
    }

    private static Color32 Bilinear(Color32[] source, int sourceWidth, int sourceHeight, int targetWidth, int targetHeight, int column, int row)
    {
        float sourceX = Mathf.Clamp((column + 0.5f) * sourceWidth / targetWidth - 0.5f, 0f, sourceWidth - 1);
        float sourceY = Mathf.Clamp((row + 0.5f) * sourceHeight / targetHeight - 0.5f, 0f, sourceHeight - 1);
        int columnLow = (int)sourceX;
        int rowLow = (int)sourceY;
        int columnHigh = Mathf.Min(columnLow + 1, sourceWidth - 1);
        int rowHigh = Mathf.Min(rowLow + 1, sourceHeight - 1);
        float blendX = sourceX - columnLow;
        float blendY = sourceY - rowLow;

        Color lowRow = Color.Lerp(source[rowLow * sourceWidth + columnLow], source[rowLow * sourceWidth + columnHigh], blendX);
        Color highRow = Color.Lerp(source[rowHigh * sourceWidth + columnLow], source[rowHigh * sourceWidth + columnHigh], blendX);
        return Color.Lerp(lowRow, highRow, blendY);
    }
}
#endif
