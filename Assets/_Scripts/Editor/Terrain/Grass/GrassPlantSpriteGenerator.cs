#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEngine;

// Placeholder plant art made by code: near-white blades (the carpet tone tints them) and coloured flower heads. Deterministic.
public static class GrassPlantSpriteGenerator
{
    public const string PlantCardsFolder = "Assets/Textures/Terrain/PlantCards";
    public const string PlantAccentsFolder = "Assets/Textures/Terrain/PlantAccents";
    public const int VariantCount = 3;

    const int TallGrassWidth = 32;
    const int TallGrassHeight = 96;
    const int FlowerWidth = 24;
    const int FlowerHeight = 48;
    const int SamplesPerAxis = 4;
    const int CurveSampleCount = 24;
    const int TallGrassSeedBase = 7101;
    const int FlowerStemSeedBase = 8209;
    static readonly string[] AccentColourNames = { "Red", "White", "Blue" };
    static readonly Color BladeColour = new Color(0.94f, 0.97f, 0.92f, 1f);
    static readonly Color AccentStemColour = new Color(0.36f, 0.62f, 0.28f, 1f);
    static readonly Color[] AccentPetalColours =
    {
        new Color(0.85f, 0.14f, 0.12f, 1f),
        new Color(0.98f, 0.98f, 0.94f, 1f),
        new Color(0.26f, 0.42f, 0.9f, 1f),
    };
    static readonly Color[] AccentCentreColours =
    {
        new Color(0.12f, 0.08f, 0.08f, 1f),
        new Color(0.98f, 0.82f, 0.18f, 1f),
        new Color(0.92f, 0.92f, 0.98f, 1f),
    };

    public static string[] lastGeneratedAssetPaths = new string[0];

    [MenuItem("Stitch Punk/Terrain/Dev/Grass/Generate Tall Grass and Flower Sprites")]
    static void GenerateFromMenu()
    {
        GenerateTallGrassAndFlowerSpritesAndReport();
    }

    const string PlaceholderFolder = "Assets/Textures/Terrain/Grass/Placeholder";
    const string LegacyWheatFolder = "Assets/Textures/Terrain/Grass/Wheat";

    [MenuItem("Stitch Punk/Terrain/Dev/Grass/Move Existing Plant Sprites Into Slot Folders")]
    static void MoveExistingPlantSpritesFromMenu()
    {
        Debug.Log(MoveExistingPlantSpritesIntoSlotFoldersAndReport());
    }

    public static string MoveExistingPlantSpritesIntoSlotFoldersAndReport()
    {
        System.Text.StringBuilder report = new System.Text.StringBuilder();
        MoveOneSprite(PlaceholderFolder + "/grassleaf.png", PlantCardsFolder + "/grassleaf.png", report);
        MoveOneSprite(PlaceholderFolder + "/accentleaf.png", PlantAccentsFolder + "/accentleaf.png", report);
        if (AssetDatabase.IsValidFolder(LegacyWheatFolder))
        {
            string[] wheatGuids = AssetDatabase.FindAssets("t:Texture2D", new string[] { LegacyWheatFolder });
            for (int guidIndex = 0; guidIndex < wheatGuids.Length; guidIndex++)
            {
                string sourcePath = AssetDatabase.GUIDToAssetPath(wheatGuids[guidIndex]);
                if (!sourcePath.EndsWith(".png")) continue;
                MoveOneSprite(sourcePath, PlantCardsFolder + "/Wheat/" + Path.GetFileName(sourcePath), report);
            }
        }
        AssetDatabase.SaveAssets();
        return report.ToString();
    }

    static void MoveOneSprite(string sourcePath, string destinationPath, System.Text.StringBuilder report)
    {
        bool sourceExists = AssetDatabase.LoadAssetAtPath<Object>(sourcePath) != null;
        bool destinationExists = AssetDatabase.LoadAssetAtPath<Object>(destinationPath) != null;
        if (!sourceExists)
        {
            report.AppendLine((destinationExists ? "already there: " : "missing: ") + sourcePath);
            return;
        }
        GrassSandboxSceneBuilder.EnsureFolder(Path.GetDirectoryName(destinationPath).Replace('\\', '/'));
        string moveError = AssetDatabase.MoveAsset(sourcePath, destinationPath);
        report.AppendLine(string.IsNullOrEmpty(moveError)
            ? "moved: " + sourcePath + " -> " + destinationPath
            : "error: " + sourcePath + " : " + moveError);
    }

    public static void GenerateTallGrassAndFlowerSpritesAndReport()
    {
        GrassSandboxSceneBuilder.EnsureFolder(PlantCardsFolder);
        GrassSandboxSceneBuilder.EnsureFolder(PlantAccentsFolder);
        string[] assetPaths = new string[VariantCount * 3];
        for (int variantIndex = 0; variantIndex < VariantCount; variantIndex++)
        {
            string tallGrassPath = TallGrassPath(variantIndex);
            WritePng(tallGrassPath, BuildTallGrass(variantIndex), TallGrassWidth, TallGrassHeight);
            assetPaths[variantIndex] = tallGrassPath;

            string stemPath = FlowerStemPath(variantIndex);
            WritePng(stemPath, BuildFlowerStem(variantIndex), FlowerWidth, FlowerHeight);
            assetPaths[VariantCount + variantIndex] = stemPath;

            string headPath = FlowerAccentPath(variantIndex);
            WritePng(headPath, BuildFlowerAccent(variantIndex), FlowerWidth, FlowerHeight);
            assetPaths[VariantCount * 2 + variantIndex] = headPath;
        }
        AssetDatabase.SaveAssets();
        lastGeneratedAssetPaths = assetPaths;
        Debug.Log("[GrassPlantSprites] " + string.Join(", ", assetPaths));
    }

    public static Sprite[] LoadTallGrassShapeSprites()
    {
        return LoadSprites(TallGrassPath);
    }

    public static Sprite[] LoadFlowerShapeSprites()
    {
        return LoadSprites(FlowerStemPath);
    }

    public static Sprite[] LoadFlowerAccentSprites()
    {
        return LoadSprites(FlowerAccentPath);
    }

    static string TallGrassPath(int variantIndex)
    {
        return PlantCardsFolder + "/TallGrass_0" + variantIndex + ".png";
    }

    static string FlowerStemPath(int variantIndex)
    {
        return PlantCardsFolder + "/Flower_Stem_0" + variantIndex + ".png";
    }

    static string FlowerAccentPath(int variantIndex)
    {
        return PlantAccentsFolder + "/Flower_Head_" + AccentColourNames[variantIndex] + ".png";
    }

    delegate string VariantPathBuilder(int variantIndex);

    static Sprite[] LoadSprites(VariantPathBuilder pathBuilder)
    {
        Sprite[] sprites = new Sprite[VariantCount];
        for (int variantIndex = 0; variantIndex < VariantCount; variantIndex++)
        {
            sprites[variantIndex] = AssetDatabase.LoadAssetAtPath<Sprite>(pathBuilder(variantIndex));
        }
        return sprites;
    }

    static void WritePng(string assetPath, Color32[] pixels, int width, int height)
    {
        Texture2D texture = new Texture2D(width, height, TextureFormat.RGBA32, false, false);
        texture.SetPixels32(pixels);
        texture.Apply(false, false);
        File.WriteAllBytes(Path.GetFullPath(assetPath), texture.EncodeToPNG());
        Object.DestroyImmediate(texture);
        AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceSynchronousImport);
    }

    static Color32[] BuildTallGrass(int variantIndex)
    {
        Color32[] pixels = new Color32[TallGrassWidth * TallGrassHeight];
        System.Random random = new System.Random(TallGrassSeedBase + variantIndex * 131);
        int bladeCount = 3 + variantIndex;
        for (int bladeIndex = 0; bladeIndex < bladeCount; bladeIndex++)
        {
            float slot = bladeIndex - (bladeCount - 1) * 0.5f;
            float baseX = TallGrassWidth * 0.5f + slot * 5f + NextFloat(random, -1f, 1f);
            float tipHeight = TallGrassHeight * NextFloat(random, 0.62f, 0.97f);
            float tipX = baseX + slot * 3f + NextFloat(random, -6f, 6f);
            float bend = NextFloat(random, 3f, 8f) * (random.Next(2) == 0 ? -1f : 1f);
            PaintCurve(pixels, TallGrassWidth, TallGrassHeight, baseX, 0f, tipX, tipHeight, bend, 2.6f, 0.2f, BladeColour);
        }
        return pixels;
    }

    static Color32[] BuildFlowerStem(int variantIndex)
    {
        Color32[] pixels = new Color32[FlowerWidth * FlowerHeight];
        System.Random random = new System.Random(FlowerStemSeedBase + variantIndex * 173);
        float baseX = FlowerWidth * 0.5f;
        float tipX = baseX + NextFloat(random, -3f, 3f);
        PaintCurve(pixels, FlowerWidth, FlowerHeight, baseX, 0f, tipX, FlowerHeight * 0.92f, NextFloat(random, -2f, 2f), 1.1f, 0.7f, BladeColour);
        float leafSide = variantIndex % 2 == 0 ? 1f : -1f;
        float leafStartHeight = FlowerHeight * NextFloat(random, 0.2f, 0.4f);
        PaintCurve(pixels, FlowerWidth, FlowerHeight, baseX, leafStartHeight, baseX + leafSide * 8f, leafStartHeight + 12f, leafSide * 2f, 1.8f, 0.2f, BladeColour);
        return pixels;
    }

    static Color32[] BuildFlowerAccent(int variantIndex)
    {
        Color32[] pixels = new Color32[FlowerWidth * FlowerHeight];
        float baseX = FlowerWidth * 0.5f;
        float headCentreY = FlowerHeight - 9f;
        PaintCurve(pixels, FlowerWidth, FlowerHeight, baseX, 0f, baseX, headCentreY, 1.5f * (variantIndex - 1), 1.1f, 0.8f, AccentStemColour);
        float centreX = baseX;
        PaintHead(pixels, centreX, headCentreY, variantIndex);
        return pixels;
    }

    // Variant 0 poppy: round cup. 1 daisy: many thin petals. 2 cornflower: five-pointed star.
    static void PaintHead(Color32[] pixels, float centreX, float centreY, int variantIndex)
    {
        int petalCount = variantIndex == 0 ? 0 : (variantIndex == 1 ? 12 : 5);
        float outerRadius = variantIndex == 0 ? 6.5f : 8f;
        float centreRadius = variantIndex == 0 ? 0f : 2.6f;
        for (int row = 0; row < FlowerHeight; row++)
        {
            for (int column = 0; column < FlowerWidth; column++)
            {
                float petalCoverage = 0f;
                float centreCoverage = 0f;
                for (int sampleY = 0; sampleY < SamplesPerAxis; sampleY++)
                {
                    for (int sampleX = 0; sampleX < SamplesPerAxis; sampleX++)
                    {
                        float pointX = column + (sampleX + 0.5f) / SamplesPerAxis - centreX;
                        float pointY = row + (sampleY + 0.5f) / SamplesPerAxis - centreY;
                        float distance = Mathf.Sqrt(pointX * pointX + pointY * pointY);
                        float limit = outerRadius;
                        if (petalCount > 0)
                        {
                            float angle = Mathf.Atan2(pointY, pointX);
                            float lobe = 0.5f + 0.5f * Mathf.Cos(angle * petalCount);
                            limit = outerRadius * (0.55f + 0.45f * lobe);
                        }
                        else if (pointY < 0f)
                        {
                            limit = outerRadius * 0.8f;
                        }
                        if (distance <= limit) petalCoverage += 1f;
                        if (centreRadius > 0f && distance <= centreRadius) centreCoverage += 1f;
                    }
                }
                float sampleTotal = SamplesPerAxis * SamplesPerAxis;
                int pixelIndex = row * FlowerWidth + column;
                Blend(pixels, pixelIndex, AccentPetalColours[variantIndex], petalCoverage / sampleTotal);
                if (centreCoverage > 0f) Blend(pixels, pixelIndex, AccentCentreColours[variantIndex], centreCoverage / sampleTotal);
            }
        }
    }

    // Tapered quadratic curve from (baseX, baseY) to (tipX, tipY), bulging sideways by bend, width interpolated base to tip.
    static void PaintCurve(Color32[] pixels, int width, int height, float baseX, float baseY, float tipX, float tipY,
        float bend, float baseHalfWidth, float tipHalfWidth, Color colour)
    {
        float[] curveX = new float[CurveSampleCount];
        float[] curveY = new float[CurveSampleCount];
        float[] curveRadius = new float[CurveSampleCount];
        for (int sampleIndex = 0; sampleIndex < CurveSampleCount; sampleIndex++)
        {
            float along = sampleIndex / (float)(CurveSampleCount - 1);
            float bulge = 4f * along * (1f - along) * bend;
            curveX[sampleIndex] = Mathf.Lerp(baseX, tipX, along) + bulge;
            curveY[sampleIndex] = Mathf.Lerp(baseY, tipY, along);
            curveRadius[sampleIndex] = Mathf.Lerp(baseHalfWidth, tipHalfWidth, along);
        }

        float sampleTotal = SamplesPerAxis * SamplesPerAxis;
        for (int row = 0; row < height; row++)
        {
            for (int column = 0; column < width; column++)
            {
                float coverage = 0f;
                for (int sampleY = 0; sampleY < SamplesPerAxis; sampleY++)
                {
                    for (int sampleX = 0; sampleX < SamplesPerAxis; sampleX++)
                    {
                        float pointX = column + (sampleX + 0.5f) / SamplesPerAxis;
                        float pointY = row + (sampleY + 0.5f) / SamplesPerAxis;
                        for (int curveIndex = 0; curveIndex < CurveSampleCount; curveIndex++)
                        {
                            float deltaX = pointX - curveX[curveIndex];
                            float deltaY = pointY - curveY[curveIndex];
                            if (deltaX * deltaX + deltaY * deltaY <= curveRadius[curveIndex] * curveRadius[curveIndex])
                            {
                                coverage += 1f;
                                break;
                            }
                        }
                    }
                }
                if (coverage > 0f) Blend(pixels, row * width + column, colour, coverage / sampleTotal);
            }
        }
    }

    static void Blend(Color32[] pixels, int pixelIndex, Color colour, float coverage)
    {
        if (coverage <= 0f) return;
        Color32 existing = pixels[pixelIndex];
        float existingAlpha = existing.a / 255f;
        float outAlpha = coverage + existingAlpha * (1f - coverage);
        float existingWeight = outAlpha > 0f ? existingAlpha * (1f - coverage) / outAlpha : 0f;
        float newWeight = 1f - existingWeight;
        pixels[pixelIndex] = new Color32(
            (byte)Mathf.RoundToInt((existing.r * existingWeight + colour.r * 255f * newWeight)),
            (byte)Mathf.RoundToInt((existing.g * existingWeight + colour.g * 255f * newWeight)),
            (byte)Mathf.RoundToInt((existing.b * existingWeight + colour.b * 255f * newWeight)),
            (byte)Mathf.RoundToInt(outAlpha * 255f));
    }

    static float NextFloat(System.Random random, float minimum, float maximum)
    {
        return minimum + (float)random.NextDouble() * (maximum - minimum);
    }
}
#endif
