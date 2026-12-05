#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

public struct TerrainArtProblem
{
    public string message;
    public string fix;
}

public static class TerrainArtValidator
{
    public const float TilingEdgeTolerance = 12f;

    public static List<TerrainArtProblem> Validate(TerrainArtSlotDefinition slot, Color32[] pixels, int width, int height)
    {
        List<TerrainArtProblem> problems = new List<TerrainArtProblem>();
        string lowerName = slot.displayName.ToLowerInvariant();
        string article = StartsWithVowel(lowerName) ? "An " : "A ";

        AddSizeProblem(problems, slot, lowerName, article, width, height);

        if (pixels == null || pixels.Length != width * height || width < 4 || height < 4) return problems;

        if (slot.tilesHorizontally && !WrapSeamIsClean(pixels, width, height, true))
        {
            problems.Add(new TerrainArtProblem
            {
                message = "This " + lowerName + " does not tile: the left and right edges differ.",
                fix = "Make the left and right edges match so the picture repeats without a seam."
            });
        }
        if (slot.tilesVertically && !WrapSeamIsClean(pixels, width, height, false))
        {
            problems.Add(new TerrainArtProblem
            {
                message = "This " + lowerName + " does not tile: the top and bottom edges differ.",
                fix = "Make the top and bottom edges match so the picture repeats without a seam."
            });
        }
        if (slot.needsAlpha && !AnyPixelIsTransparent(pixels))
        {
            problems.Add(new TerrainArtProblem
            {
                message = "This " + lowerName + " has no transparency, but the slot needs a cut-out.",
                fix = "Save the PNG with a transparent background."
            });
        }
        return problems;
    }

    public static List<TerrainArtProblem> ValidateFile(TerrainArtSlotDefinition slot, string assetPath)
    {
        List<TerrainArtProblem> problems = new List<TerrainArtProblem>();
        string lowerName = slot.displayName.ToLowerInvariant();
        string extension = string.IsNullOrEmpty(assetPath) ? string.Empty : Path.GetExtension(assetPath).ToLowerInvariant();

        if (string.IsNullOrEmpty(assetPath) || !File.Exists(assetPath))
        {
            problems.Add(new TerrainArtProblem
            {
                message = "The file for this " + lowerName + " could not be found.",
                fix = "Check that the file exists, then drop it on the slot again."
            });
            return problems;
        }
        if (extension != ".png" && extension != ".jpg" && extension != ".jpeg")
        {
            problems.Add(new TerrainArtProblem
            {
                message = "This " + lowerName + " is not a PNG or JPG picture.",
                fix = "Save the picture as a PNG and drop it on the slot again."
            });
            return problems;
        }

        string expectedFolder = TerrainArtSlots.FolderPath(slot);
        string normalizedPath = assetPath.Replace('\\', '/');
        if (!normalizedPath.StartsWith(expectedFolder + "/", StringComparison.OrdinalIgnoreCase))
        {
            string actualFolder = Path.GetDirectoryName(normalizedPath);
            string actualFolderName = string.IsNullOrEmpty(actualFolder) ? "this folder" : Path.GetFileName(actualFolder);
            problems.Add(new TerrainArtProblem
            {
                message = "This file is in " + actualFolderName + "/. A " + lowerName + " goes in " + slot.folderName + "/.",
                fix = "Move the file to " + expectedFolder + "/."
            });
        }

        // A throwaway texture keeps the check independent of how the file was imported.
        Texture2D decoded = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        try
        {
            bool decodedOk = decoded.LoadImage(File.ReadAllBytes(assetPath));
            if (!decodedOk)
            {
                problems.Add(new TerrainArtProblem
                {
                    message = "This " + lowerName + " could not be read as a PNG or JPG picture.",
                    fix = "Re-save the picture as a PNG and drop it on the slot again."
                });
                return problems;
            }
            problems.AddRange(Validate(slot, decoded.GetPixels32(), decoded.width, decoded.height));
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(decoded);
        }
        return problems;
    }

    static void AddSizeProblem(List<TerrainArtProblem> problems, TerrainArtSlotDefinition slot, string lowerName, string article, int width, int height)
    {
        string actualSize = width + " x " + height;
        switch (slot.sizeRule)
        {
            case TerrainArtSizeRule.Exact:
                if (width == slot.width && height == slot.height) return;
                problems.Add(new TerrainArtProblem
                {
                    message = "This " + lowerName + " is " + actualSize + ". It must be " + slot.width + " x " + slot.height + ".",
                    fix = "Resize the canvas to " + slot.width + " x " + slot.height + ". Do not stretch the picture."
                });
                return;
            case TerrainArtSizeRule.AtMost:
                if (width <= slot.width && height <= slot.height) return;
                problems.Add(new TerrainArtProblem
                {
                    message = "This " + lowerName + " is " + actualSize + ". The most it can be is " + slot.width + " x " + slot.height + ".",
                    fix = "Shrink the picture. Smaller than the maximum is fine."
                });
                return;
            case TerrainArtSizeRule.WidthIsHeightSquared:
                if (width == height * height) return;
                problems.Add(new TerrainArtProblem
                {
                    message = "This " + lowerName + " is " + actualSize + ". Its width must be its height squared (" + slot.width + " x " + slot.height + ").",
                    fix = "Rebuild the strip as " + slot.height + " cells of " + slot.height + " x " + slot.height + "."
                });
                return;
        }
    }

    static bool StartsWithVowel(string text)
    {
        return text.Length > 0 && "aeiou".IndexOf(text[0]) >= 0;
    }

    static bool AnyPixelIsTransparent(Color32[] pixels)
    {
        for (int pixelIndex = 0; pixelIndex < pixels.Length; pixelIndex++)
        {
            if (pixels[pixelIndex].a < 255) return true;
        }
        return false;
    }

    // The seam (first vs last line) fails only when it is both above the tolerance and well above
    // the natural difference between neighbouring lines just inside each edge, so detailed art is not punished.
    static bool WrapSeamIsClean(Color32[] pixels, int width, int height, bool checkColumns)
    {
        int lineCount = checkColumns ? width : height;
        float seamDifference = MeanLineDifference(pixels, width, height, checkColumns, 0, lineCount - 1);
        float innerDifference = Mathf.Max(
            MeanLineDifference(pixels, width, height, checkColumns, 1, 2),
            MeanLineDifference(pixels, width, height, checkColumns, lineCount - 3, lineCount - 2));
        return !(seamDifference > TilingEdgeTolerance && seamDifference > 3f * innerDifference);
    }

    static float MeanLineDifference(Color32[] pixels, int width, int height, bool compareColumns, int firstLine, int secondLine)
    {
        int steps = compareColumns ? height : width;
        float total = 0f;
        for (int step = 0; step < steps; step++)
        {
            Color32 first = compareColumns ? pixels[step * width + firstLine] : pixels[firstLine * width + step];
            Color32 second = compareColumns ? pixels[step * width + secondLine] : pixels[secondLine * width + step];
            total += Mathf.Abs(first.r - second.r) + Mathf.Abs(first.g - second.g)
                + Mathf.Abs(first.b - second.b) + Mathf.Abs(first.a - second.a);
        }
        return total / (steps * 4f);
    }
}
#endif
