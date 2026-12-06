#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

public static class TerrainArtTemplateWriter
{
    const int GlyphWidth = 5;
    const int GlyphHeight = 7;
    const int CheckerStripPixels = 4;
    const int DashLengthPixels = 4;
    const int MinimumLegendSidePixels = 128;
    const int ShortStripHeightPixels = 320;
    const int LabelInsetPixels = 8;
    const byte NeutralGrey = 128;

    static readonly Color32 GuideColour = new Color32(255, 0, 255, 255);
    static readonly Color32 SafeAreaColour = new Color32(0, 255, 255, 255);
    static readonly Color32 LegendBackgroundColour = new Color32(0, 0, 0, 255);
    static readonly Color32 BaselineColour = new Color32(255, 255, 0, 255);
    static readonly Color32 BlobColour = new Color32(160, 160, 160, 255);
    static readonly string[] ChannelLetters = { "R", "G", "B", "A" };
    static readonly Color32 LegendTextColour = new Color32(255, 255, 255, 255);

    // Seven rows of five characters per glyph, '#' = lit.
    static readonly Dictionary<char, string> Glyphs = new Dictionary<char, string>
    {
        { 'A', ".###.#...##...#######...##...##...#" },
        { 'B', "####.#...##...#####.#...##...#####." },
        { 'C', ".###.#...##....#....#....#...#.###." },
        { 'D', "####.#...##...##...##...##...#####." },
        { 'E', "######....#....####.#....#....#####" },
        { 'F', "######....#....####.#....#....#...." },
        { 'G', ".###.#...##....#.####...##...#.###." },
        { 'H', "#...##...##...#######...##...##...#" },
        { 'I', "#####..#....#....#....#....#..#####" },
        { 'J', "..#####...#....#....#....##..#.##.." },
        { 'K', "#...##..#.#.#..##...#.#..#..#.#...#" },
        { 'L', "#....#....#....#....#....#....#####" },
        { 'M', "#...###.###.#.##.#.##...##...##...#" },
        { 'N', "#...###..##.#.##..###...##...##...#" },
        { 'O', ".###.#...##...##...##...##...#.###." },
        { 'P', "####.#...##...#####.#....#....#...." },
        { 'Q', ".###.#...##...##...##.#.##..#..##.#" },
        { 'R', "####.#...##...#####.#.#..#..#.#...#" },
        { 'S', ".#####....#.....###.....#....#####." },
        { 'T', "#####..#....#....#....#....#....#.." },
        { 'U', "#...##...##...##...##...##...#.###." },
        { 'V', "#...##...##...##...##...#.#.#...#.." },
        { 'W', "#...##...##...##.#.##.#.###.###...#" },
        { 'X', "#...##...#.#.#...#...#.#.#...##...#" },
        { 'Y', "#...##...#.#.#...#....#....#....#.." },
        { 'Z', "#####....#...#...#...#...#....#####" },
        { '0', ".###.#...##..###.#.###..##...#.###." },
        { '1', "..#...##....#....#....#....#...###." },
        { '2', ".###.#...#....#...#...#...#...#####" },
        { '3', "####.....#....#.###.....#....#####." },
        { '4', "...#...##..#.#.#..#.#####...#....#." },
        { '5', "######....####.....#....##...#.###." },
        { '6', ".###.#....#....####.#...##...#.###." },
        { '7', "#####....#...#...#...#....#....#..." },
        { '8', ".###.#...##...#.###.#...##...#.###." },
        { '9', ".###.#...##...#.####....#....#.###." },
        { ':', ".......#....#.........#....#......." },
        { ' ', "..................................." },
        { '-', "...............#####..............." },
        { ',', "......................#....#...#..." },
        { '.', "..........................##...##.." },
    };

    [MenuItem("Stitch Punk/Terrain/Dev/Write All Art Templates")]
    public static void WriteAllTemplates()
    {
        foreach (TerrainArtSlotDefinition definition in TerrainArtSlots.All)
        {
            WriteTemplate(definition.id);
        }
    }

    public static string WriteTemplate(TerrainArtSlotId id)
    {
        TerrainArtSlotDefinition definition = TerrainArtSlots.Get(id);
        int width;
        int height;
        Color32[] topLeftPixels = BuildTemplatePixels(definition, out width, out height);

        // Texture2D rows run bottom-up, the template is built top-down.
        Color32[] bottomUpPixels = new Color32[topLeftPixels.Length];
        for (int row = 0; row < height; row++)
        {
            System.Array.Copy(topLeftPixels, row * width, bottomUpPixels, (height - 1 - row) * width, width);
        }

        Texture2D texture = new Texture2D(width, height, TextureFormat.RGBA32, false, true);
        texture.SetPixels32(bottomUpPixels);
        byte[] pngBytes = texture.EncodeToPNG();
        Object.DestroyImmediate(texture);

        string assetPath = TerrainArtSlots.TemplateFolder + "/Template_" + id + ".png";
        string projectRoot = Directory.GetParent(Application.dataPath).FullName;
        string absolutePath = Path.Combine(projectRoot, assetPath);
        Directory.CreateDirectory(Path.GetDirectoryName(absolutePath));
        File.WriteAllBytes(absolutePath, pngBytes);
        AssetDatabase.ImportAsset(assetPath);
        return assetPath;
    }

    public static Color32[] BuildTemplatePixels(TerrainArtSlotDefinition slot, out int width, out int height)
    {
        width = slot.width;
        height = slot.height;
        Color32[] pixels = new Color32[width * height];

        if (slot.id == TerrainArtSlotId.GradeLut)
        {
            FillIdentityLut(pixels, width, height);
            return pixels;
        }

        int shortSide = Mathf.Min(width, height);
        bool isCellSlot = Mathf.Max(1, slot.cellColumns) * Mathf.Max(1, slot.cellRows) > 1;
        bool isSingleCutOut = !isCellSlot && slot.isColour && slot.needsAlpha;
        LegendLayout layout = BuildLegendLayout(slot, width, height);

        FillBase(slot, pixels, width, height);
        if (!slot.isColour)
        {
            DrawDataChannelBands(slot, pixels, width, height, layout);
        }

        if (isCellSlot || (isSingleCutOut && shortSide >= MinimumLegendSidePixels))
        {
            DrawCellBlobs(slot, pixels, width, height);
        }
        else if (isSingleCutOut)
        {
            DrawBlade(pixels, width, height);
        }

        DrawGuides(slot, pixels, width, height);

        if (isCellSlot)
        {
            DrawCellNumbers(slot, pixels, width, height, layout);
        }

        DrawRowLabels(slot, pixels, width, height, layout, isCellSlot);
        DrawTilingLabels(slot, pixels, width, height, layout);

        if (isSingleCutOut && shortSide < MinimumLegendSidePixels)
        {
            for (int column = 0; column < width; column++)
            {
                SetPixel(pixels, width, height, column, height - 1, BaselineColour);
            }
        }

        if (isSingleCutOut && layout != null && (slot.id == TerrainArtSlotId.TreeCard || slot.id == TerrainArtSlotId.PropCard))
        {
            DrawBaseLabel(slot, pixels, width, height, layout);
        }

        DrawLegend(pixels, width, height, layout);
        return pixels;
    }

    sealed class LegendLayout
    {
        public int scale;
        public int left;
        public int top;
        public int boxWidth;
        public int boxHeight;
        public List<string> lines = new List<string>();
    }

    static LegendLayout BuildLegendLayout(TerrainArtSlotDefinition slot, int width, int height)
    {
        int shortSide = Mathf.Min(width, height);
        if (shortSide < MinimumLegendSidePixels)
        {
            return null;
        }

        LegendLayout layout = new LegendLayout();
        layout.lines.Add(slot.displayName.ToUpperInvariant() + " " + width + " X " + height);
        if (slot.channelMeanings != null)
        {
            for (int channel = 0; channel < slot.channelMeanings.Length && channel < 4; channel++)
            {
                if (!string.IsNullOrEmpty(slot.channelMeanings[channel]))
                {
                    layout.lines.Add(ChannelLetters[channel] + ": " + slot.channelMeanings[channel].ToUpperInvariant());
                }
            }
        }

        int scale = Mathf.Clamp(shortSide / 256, 1, 8);
        if (shortSide >= 256)
        {
            scale = Mathf.Max(scale, 2);
        }

        int longestLine = 0;
        foreach (string line in layout.lines)
        {
            longestLine = Mathf.Max(longestLine, line.Length);
        }

        int maximumBoxWidth = Mathf.FloorToInt(width * 0.45f);
        while (scale > 1 && LegendBoxWidth(longestLine, scale) > maximumBoxWidth)
        {
            scale--;
        }

        layout.left = CheckerStripPixels + 2;
        layout.top = CheckerStripPixels + 2;
        if (IsCellSlot(slot))
        {
            int cellSafeWidth = width / Mathf.Max(1, slot.cellColumns) - slot.safeAreaPixels * 2;
            int cellSafeHeight = height / Mathf.Max(1, slot.cellRows) - slot.safeAreaPixels * 2;
            scale = FitLegendScaleToBox(longestLine, layout.lines.Count, scale, cellSafeWidth, cellSafeHeight);
            layout.left = slot.safeAreaPixels;
            layout.top = slot.safeAreaPixels;
        }

        layout.scale = scale;
        layout.boxWidth = LegendBoxWidth(longestLine, scale);
        layout.boxHeight = layout.lines.Count * (GlyphHeight + 2) * scale + 4 * scale * 2;
        return layout;
    }

    static bool IsCellSlot(TerrainArtSlotDefinition slot)
    {
        return Mathf.Max(1, slot.cellColumns) * Mathf.Max(1, slot.cellRows) > 1;
    }

    static bool IsShortStrip(int height)
    {
        return height < ShortStripHeightPixels;
    }

    static int FitLegendScaleToBox(int longestLine, int lineCount, int scale, int maximumWidth, int maximumHeight)
    {
        while (scale > 1
            && (LegendBoxWidth(longestLine, scale) > maximumWidth
                || lineCount * (GlyphHeight + 2) * scale + 4 * scale * 2 > maximumHeight))
        {
            scale--;
        }

        return scale;
    }

    static int LegendBoxWidth(int longestLine, int scale)
    {
        return longestLine * (GlyphWidth + 1) * scale + 4 * scale * 2;
    }

    static int LabelPadding(int scale)
    {
        return 2 * scale;
    }

    static int LabelWidth(string text, int scale)
    {
        return text.Length * (GlyphWidth + 1) * scale + LabelPadding(scale) * 2;
    }

    static int LabelHeight(int scale)
    {
        return GlyphHeight * scale + LabelPadding(scale) * 2;
    }

    static int FitScale(string text, int scale, int maximumWidth)
    {
        while (scale > 1 && LabelWidth(text, scale) > maximumWidth)
        {
            scale--;
        }

        return scale;
    }

    // Black backing so the text reads on any fill.
    static void DrawLabel(Color32[] pixels, int width, int height, int left, int top, int scale, string text)
    {
        int labelWidth = LabelWidth(text, scale);
        int labelHeight = LabelHeight(scale);
        for (int row = top; row < top + labelHeight; row++)
        {
            for (int column = left; column < left + labelWidth; column++)
            {
                SetPixel(pixels, width, height, column, row, LegendBackgroundColour);
            }
        }

        DrawText(pixels, width, height, left + LabelPadding(scale), top + LabelPadding(scale), scale, text);
    }

    static bool OverlapsLegend(LegendLayout layout, int left, int top, int labelWidth, int labelHeight)
    {
        if (layout == null)
        {
            return false;
        }

        return left < layout.left + layout.boxWidth && left + labelWidth > layout.left
            && top < layout.top + layout.boxHeight && top + labelHeight > layout.top;
    }

    static void GetRowBand(TerrainArtSlotDefinition slot, int height, int bandIndex, out int bandTop, out int bandBottom)
    {
        float[] fractions = slot.rowTopFractions;
        if (fractions == null || fractions.Length == 0 || bandIndex >= fractions.Length)
        {
            bandTop = 0;
            bandBottom = height;
            return;
        }

        bandTop = Mathf.RoundToInt(fractions[bandIndex] * height);
        bandBottom = bandIndex + 1 < fractions.Length ? Mathf.RoundToInt(fractions[bandIndex + 1] * height) : height;
    }

    static void FillBase(TerrainArtSlotDefinition slot, Color32[] pixels, int width, int height)
    {
        Color32 baseColour;
        if (slot.isColour)
        {
            baseColour = new Color32(NeutralGrey, NeutralGrey, NeutralGrey, slot.needsAlpha ? (byte)0 : (byte)255);
        }
        else
        {
            baseColour = new Color32(
                IsChannelUsed(slot, 0) ? NeutralGrey : (byte)0,
                IsChannelUsed(slot, 1) ? NeutralGrey : (byte)0,
                IsChannelUsed(slot, 2) ? NeutralGrey : (byte)0,
                IsChannelUsed(slot, 3) ? NeutralGrey : (byte)255);
        }

        for (int index = 0; index < pixels.Length; index++)
        {
            pixels[index] = baseColour;
        }
    }

    static bool IsChannelUsed(TerrainArtSlotDefinition slot, int channel)
    {
        return slot.channelMeanings != null
            && channel < slot.channelMeanings.Length
            && !string.IsNullOrEmpty(slot.channelMeanings[channel]);
    }

    // The first slot of the free height stays empty for the legend, so each used channel gets 1/(used + 1) of it.
    static void DrawDataChannelBands(TerrainArtSlotDefinition slot, Color32[] pixels, int width, int height, LegendLayout layout)
    {
        List<int> usedChannels = new List<int>();
        for (int channel = 0; channel < 4; channel++)
        {
            if (IsChannelUsed(slot, channel))
            {
                usedChannels.Add(channel);
            }
        }

        if (usedChannels.Count == 0)
        {
            return;
        }

        int areaTop;
        int areaBottom;
        GetRowBand(slot, height, 0, out areaTop, out areaBottom);
        int bandHeight = (areaBottom - areaTop) / (usedChannels.Count + 1);
        bool alphaIsUsed = IsChannelUsed(slot, 3);

        for (int bandIndex = 0; bandIndex < usedChannels.Count; bandIndex++)
        {
            int channel = usedChannels[bandIndex];
            int bandTop = areaTop + (bandIndex + 1) * bandHeight;
            for (int row = bandTop; row < bandTop + bandHeight; row++)
            {
                for (int column = 0; column < width; column++)
                {
                    byte rampValue = (byte)Mathf.RoundToInt(255f * column / Mathf.Max(1, width - 1));
                    byte[] channelValues = new byte[4];
                    channelValues[3] = alphaIsUsed ? (byte)0 : (byte)255;
                    channelValues[channel] = rampValue;
                    SetPixel(pixels, width, height, column, row,
                        new Color32(channelValues[0], channelValues[1], channelValues[2], channelValues[3]));
                }
            }

            if (layout == null)
            {
                continue;
            }

            string text = ChannelLetters[channel] + ": " + slot.channelMeanings[channel].ToUpperInvariant() + "  0 LEFT TO 255 RIGHT";
            if (IsShortStrip(height))
            {
                string shortText = ChannelLetters[channel] + ": " + slot.channelMeanings[channel].ToUpperInvariant();
                int shortScale = layout.scale;
                while (shortScale > 1 && LabelHeight(shortScale) > bandHeight)
                {
                    shortScale--;
                }

                int shortTop = bandTop + (bandHeight - LabelHeight(shortScale)) / 2;
                DrawLabel(pixels, width, height, LabelInsetPixels, shortTop, shortScale, shortText);
                continue;
            }

            int labelTop = bandTop + LabelInsetPixels;
            if (OverlapsLegend(layout, LabelInsetPixels, labelTop, LabelWidth(text, layout.scale), LabelHeight(layout.scale)))
            {
                labelTop = layout.top + layout.boxHeight + LabelInsetPixels;
            }

            DrawLabel(pixels, width, height, LabelInsetPixels, labelTop, layout.scale, text);
        }
    }

    static void DrawCellBlobs(TerrainArtSlotDefinition slot, Color32[] pixels, int width, int height)
    {
        int cellColumns = Mathf.Max(1, slot.cellColumns);
        int cellRows = Mathf.Max(1, slot.cellRows);
        int cellWidth = width / cellColumns;
        int cellHeight = height / cellRows;
        // A blob has to sit well inside the safe area so the example reads as "paint here".
        int inset = slot.safeAreaPixels + Mathf.Max(2, Mathf.Min(cellWidth, cellHeight) / 8);

        for (int cellRow = 0; cellRow < cellRows; cellRow++)
        {
            for (int cellColumn = 0; cellColumn < cellColumns; cellColumn++)
            {
                float centreX = cellColumn * cellWidth + cellWidth * 0.5f;
                float centreY = cellRow * cellHeight + cellHeight * 0.5f;
                float radiusX = Mathf.Max(1f, cellWidth * 0.5f - inset);
                float radiusY = Mathf.Max(1f, cellHeight * 0.5f - inset);

                for (int row = cellRow * cellHeight; row < (cellRow + 1) * cellHeight; row++)
                {
                    for (int column = cellColumn * cellWidth; column < (cellColumn + 1) * cellWidth; column++)
                    {
                        float normalisedX = (column + 0.5f - centreX) / radiusX;
                        float normalisedY = (row + 0.5f - centreY) / radiusY;
                        if (normalisedX * normalisedX + normalisedY * normalisedY <= 1f)
                        {
                            pixels[row * width + column] = BlobColour;
                        }
                    }
                }
            }
        }
    }

    static void DrawBlade(Color32[] pixels, int width, int height)
    {
        int bladeHeight = Mathf.RoundToInt(height * 0.8f);
        int maximumHalfWidth = Mathf.Max(2, width / 10);
        int centreColumn = width / 2;
        for (int offset = 0; offset < bladeHeight; offset++)
        {
            float remaining = 1f - (float)offset / bladeHeight;
            int halfWidth = Mathf.RoundToInt(maximumHalfWidth * remaining);
            for (int column = centreColumn - halfWidth; column <= centreColumn + halfWidth; column++)
            {
                SetPixel(pixels, width, height, column, height - 1 - offset, BlobColour);
            }
        }
    }

    static void DrawCellNumbers(TerrainArtSlotDefinition slot, Color32[] pixels, int width, int height, LegendLayout layout)
    {
        int cellColumns = Mathf.Max(1, slot.cellColumns);
        int cellRows = Mathf.Max(1, slot.cellRows);
        int cellWidth = width / cellColumns;
        int cellHeight = height / cellRows;
        int scale = Mathf.Clamp(Mathf.Min(cellWidth, cellHeight) / 48, 1, 4);
        int cellNumber = 1;

        for (int cellRow = 0; cellRow < cellRows; cellRow++)
        {
            for (int cellColumn = 0; cellColumn < cellColumns; cellColumn++)
            {
                string text = cellNumber.ToString();
                cellNumber++;
                int left = cellColumn * cellWidth + slot.safeAreaPixels + 2;
                int top = cellRow * cellHeight + slot.safeAreaPixels + 2;
                if (cellNumber == 2 && OverlapsLegend(layout, left, top, LabelWidth(text, scale), LabelHeight(scale)))
                {
                    top = cellHeight - slot.safeAreaPixels - LabelHeight(scale) - 2;
                }
                else if (OverlapsLegend(layout, left, top, LabelWidth(text, scale), LabelHeight(scale)))
                {
                    left = layout.left + layout.boxWidth + 4;
                }

                DrawLabel(pixels, width, height, left, top, scale, text);
            }
        }
    }

    static void DrawRowLabels(TerrainArtSlotDefinition slot, Color32[] pixels, int width, int height, LegendLayout layout, bool placeAtBandBottom)
    {
        if (layout == null || slot.rowLabels == null)
        {
            return;
        }

        for (int bandIndex = 0; bandIndex < slot.rowLabels.Length; bandIndex++)
        {
            if (string.IsNullOrEmpty(slot.rowLabels[bandIndex]))
            {
                continue;
            }

            int bandTop;
            int bandBottom;
            GetRowBand(slot, height, bandIndex, out bandTop, out bandBottom);
            string text = slot.rowLabels[bandIndex].ToUpperInvariant();
            int labelWidth = LabelWidth(text, layout.scale);
            int labelHeight = LabelHeight(layout.scale);
            // Cell slots keep the band top for the cell numbers.
            int top = placeAtBandBottom ? bandBottom - labelHeight - LabelInsetPixels : bandTop + LabelInsetPixels;
            if (OverlapsLegend(layout, LabelInsetPixels, top, labelWidth, labelHeight))
            {
                top = layout.top + layout.boxHeight + LabelInsetPixels;
            }

            int labelLeft = LabelInsetPixels;
            if (IsShortStrip(height) && !slot.isColour)
            {
                // Channel band labels own the left side on short data strips.
                labelLeft = width - labelWidth - LabelInsetPixels;
            }
            else if (OverlapsLegend(layout, LabelInsetPixels, top, labelWidth, labelHeight))
            {
                top = layout.top + layout.boxHeight + LabelInsetPixels;
            }

            DrawLabel(pixels, width, height, labelLeft, top, layout.scale, text);
        }
    }

    static void DrawTilingLabels(TerrainArtSlotDefinition slot, Color32[] pixels, int width, int height, LegendLayout layout)
    {
        if (layout == null)
        {
            return;
        }

        int edgeInset = CheckerStripPixels + 2;
        if (IsShortStrip(height))
        {
            DrawShortStripTilingLabels(slot, pixels, width, height, layout, edgeInset);
            return;
        }

        if (slot.tilesHorizontally)
        {
            string text = "LEFT EDGE MUST MATCH RIGHT EDGE";
            int scale = FitScale(text, layout.scale, width - edgeInset * 2);
            int top = height / 2 - LabelHeight(scale) / 2;
            if (OverlapsLegend(layout, edgeInset, top, LabelWidth(text, scale), LabelHeight(scale)))
            {
                top = layout.top + layout.boxHeight + LabelInsetPixels;
            }

            DrawLabel(pixels, width, height, edgeInset, top, scale, text);
        }

        if (slot.tilesVertically)
        {
            string text = "TOP EDGE MUST MATCH BOTTOM EDGE";
            int scale = FitScale(text, layout.scale, width - edgeInset * 2);
            int labelWidth = LabelWidth(text, scale);
            int labelHeight = LabelHeight(scale);
            int left = (width - labelWidth) / 2;
            int top = edgeInset;
            if (OverlapsLegend(layout, left, top, labelWidth, labelHeight))
            {
                left = layout.left + layout.boxWidth + LabelInsetPixels;
                if (left + labelWidth > width)
                {
                    left = (width - labelWidth) / 2;
                    top = layout.top + layout.boxHeight + LabelInsetPixels;
                }
            }

            DrawLabel(pixels, width, height, left, top, scale, text);
        }
    }

    static void DrawShortStripTilingLabels(TerrainArtSlotDefinition slot, Color32[] pixels, int width, int height, LegendLayout layout, int edgeInset)
    {
        List<string> texts = new List<string>();
        if (slot.tilesVertically)
        {
            texts.Add("TOP EDGE MUST MATCH BOTTOM EDGE");
        }

        if (slot.tilesHorizontally)
        {
            texts.Add("LEFT EDGE MUST MATCH RIGHT EDGE");
        }

        int bottom = height - edgeInset;
        foreach (string text in texts)
        {
            int scale = FitScale(text, Mathf.Max(1, layout.scale / 2), width - edgeInset * 2);
            int top = bottom - LabelHeight(scale);
            DrawLabel(pixels, width, height, width - edgeInset - LabelWidth(text, scale), top, scale, text);
            bottom = top - 2;
        }
    }

    static void DrawBaseLabel(TerrainArtSlotDefinition slot, Color32[] pixels, int width, int height, LegendLayout layout)
    {
        string text = "BASE AT BOTTOM CENTRE";
        int scale = FitScale(text, Mathf.Max(1, layout.scale / 2), width - LabelInsetPixels * 2);
        int left = (width - LabelWidth(text, scale)) / 2;
        int top = height - slot.safeAreaPixels - LabelHeight(scale) - 4;
        DrawLabel(pixels, width, height, left, top, scale, text);
    }

    static void DrawLegend(Color32[] pixels, int width, int height, LegendLayout layout)
    {
        if (layout == null)
        {
            return;
        }

        int padding = 4 * layout.scale;
        int lineAdvance = (GlyphHeight + 2) * layout.scale;
        for (int row = layout.top; row < layout.top + layout.boxHeight; row++)
        {
            for (int column = layout.left; column < layout.left + layout.boxWidth; column++)
            {
                SetPixel(pixels, width, height, column, row, LegendBackgroundColour);
            }
        }

        for (int lineIndex = 0; lineIndex < layout.lines.Count; lineIndex++)
        {
            DrawText(pixels, width, height, layout.left + padding, layout.top + padding + lineIndex * lineAdvance, layout.scale, layout.lines[lineIndex]);
        }
    }

    static void FillIdentityLut(Color32[] pixels, int width, int height)
    {
        int cellCount = width / height;
        int cellSize = height;
        for (int row = 0; row < height; row++)
        {
            for (int column = 0; column < width; column++)
            {
                int cellIndex = column / cellSize;
                int cellColumn = column % cellSize;
                byte red = (byte)Mathf.RoundToInt(255f * cellColumn / (cellSize - 1));
                byte green = (byte)Mathf.RoundToInt(255f * row / (height - 1));
                byte blue = (byte)Mathf.RoundToInt(255f * cellIndex / Mathf.Max(1, cellCount - 1));
                pixels[row * width + column] = new Color32(red, green, blue, 255);
            }
        }
    }


    static void SetPixel(Color32[] pixels, int width, int height, int column, int row, Color32 colour)
    {
        if (column < 0 || row < 0 || column >= width || row >= height)
        {
            return;
        }

        pixels[row * width + column] = colour;
    }

    static void DrawGuides(TerrainArtSlotDefinition slot, Color32[] pixels, int width, int height)
    {
        int cellColumns = Mathf.Max(1, slot.cellColumns);
        int cellRows = Mathf.Max(1, slot.cellRows);
        int cellWidth = width / cellColumns;
        int cellHeight = height / cellRows;

        for (int cellColumn = 1; cellColumn < cellColumns; cellColumn++)
        {
            for (int row = 0; row < height; row++)
            {
                SetPixel(pixels, width, height, cellColumn * cellWidth, row, GuideColour);
            }
        }

        for (int cellRow = 1; cellRow < cellRows; cellRow++)
        {
            for (int column = 0; column < width; column++)
            {
                SetPixel(pixels, width, height, column, cellRow * cellHeight, GuideColour);
            }
        }

        if (slot.rowTopFractions != null)
        {
            foreach (float fraction in slot.rowTopFractions)
            {
                if (fraction <= 0f)
                {
                    continue;
                }

                int boundaryRow = Mathf.RoundToInt(fraction * height);
                for (int column = 0; column < width; column++)
                {
                    SetPixel(pixels, width, height, column, boundaryRow, GuideColour);
                }
            }
        }

        if (slot.safeAreaPixels > 0)
        {
            for (int cellRow = 0; cellRow < cellRows; cellRow++)
            {
                for (int cellColumn = 0; cellColumn < cellColumns; cellColumn++)
                {
                    DrawDashedRectangle(
                        pixels, width, height,
                        cellColumn * cellWidth + slot.safeAreaPixels,
                        cellRow * cellHeight + slot.safeAreaPixels,
                        (cellColumn + 1) * cellWidth - 1 - slot.safeAreaPixels,
                        (cellRow + 1) * cellHeight - 1 - slot.safeAreaPixels);
                }
            }
        }

        if (slot.tilesHorizontally)
        {
            DrawCheckerStrip(pixels, width, height, 0, 0, CheckerStripPixels, height);
            DrawCheckerStrip(pixels, width, height, width - CheckerStripPixels, 0, CheckerStripPixels, height);
        }

        if (slot.tilesVertically)
        {
            DrawCheckerStrip(pixels, width, height, 0, 0, width, CheckerStripPixels);
            DrawCheckerStrip(pixels, width, height, 0, height - CheckerStripPixels, width, CheckerStripPixels);
        }
    }

    static void DrawDashedRectangle(Color32[] pixels, int width, int height, int left, int top, int right, int bottom)
    {
        for (int column = left; column <= right; column++)
        {
            if (((column - left) / DashLengthPixels) % 2 != 0)
            {
                continue;
            }

            SetPixel(pixels, width, height, column, top, SafeAreaColour);
            SetPixel(pixels, width, height, column, bottom, SafeAreaColour);
        }

        for (int row = top; row <= bottom; row++)
        {
            if (((row - top) / DashLengthPixels) % 2 != 0)
            {
                continue;
            }

            SetPixel(pixels, width, height, left, row, SafeAreaColour);
            SetPixel(pixels, width, height, right, row, SafeAreaColour);
        }
    }

    // The pattern depends only on the position inside the strip, so opposite strips carry identical pixels.
    static void DrawCheckerStrip(Color32[] pixels, int width, int height, int left, int top, int stripWidth, int stripHeight)
    {
        for (int localRow = 0; localRow < stripHeight; localRow++)
        {
            for (int localColumn = 0; localColumn < stripWidth; localColumn++)
            {
                bool dark = ((localRow / 2) + (localColumn / 2)) % 2 == 0;
                Color32 colour = dark ? new Color32(0, 0, 0, 255) : new Color32(255, 255, 255, 255);
                SetPixel(pixels, width, height, left + localColumn, top + localRow, colour);
            }
        }
    }


    static void DrawText(Color32[] pixels, int width, int height, int left, int top, int scale, string text)
    {
        for (int characterIndex = 0; characterIndex < text.Length; characterIndex++)
        {
            string glyph;
            if (!Glyphs.TryGetValue(text[characterIndex], out glyph))
            {
                continue;
            }

            int glyphLeft = left + characterIndex * (GlyphWidth + 1) * scale;
            for (int glyphRow = 0; glyphRow < GlyphHeight; glyphRow++)
            {
                for (int glyphColumn = 0; glyphColumn < GlyphWidth; glyphColumn++)
                {
                    if (glyph[glyphRow * GlyphWidth + glyphColumn] != '#')
                    {
                        continue;
                    }

                    for (int scaleRow = 0; scaleRow < scale; scaleRow++)
                    {
                        for (int scaleColumn = 0; scaleColumn < scale; scaleColumn++)
                        {
                            SetPixel(pixels, width, height,
                                glyphLeft + glyphColumn * scale + scaleColumn,
                                top + glyphRow * scale + scaleRow,
                                LegendTextColour);
                        }
                    }
                }
            }
        }
    }
}
#endif
