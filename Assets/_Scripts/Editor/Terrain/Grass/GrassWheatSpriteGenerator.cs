#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

// Pure-code wheat silhouettes: flat vector shapes rasterised analytically with supersampling, white on transparent.
public static class GrassWheatSpriteGenerator
{
    const int SpriteWidth = 64;
    const int SpriteHeight = 192;
    const int SamplesPerAxis = 8;
    const int ContactSheetScale = 4;
    const int LeafFreeRowCount = 40;
    const int EarEllipseCount = 7;
    const int StalkSegmentCount = 16;
    const int LeafSegmentCount = 10;
    const float HorizontalClampMargin = 2f;
    static readonly string[] VariantLetters = { "A", "B", "C", "D" };
    static readonly int[] VariantSeeds = { 1301, 2417, 3529, 4643 };
    static readonly float[][] VariantHeightFractions =
    {
        new float[] { 0.96f, 0.82f, 0.70f },
        new float[] { 0.88f, 0.96f, 0.74f, 0.80f },
        new float[] { 0.80f, 0.96f, 0.86f, 0.72f, 0.90f },
        new float[] { 0.96f, 0.78f, 0.90f, 0.70f },
    };
    // Far view: three fat stalks with fat ears and nothing thin, so the shape survives being drawn about ten pixels tall.
    static readonly string[] FarViewVariantLetters = { "A", "B", "C" };
    static readonly int[] FarViewVariantSeeds = { 5701, 6833, 7919 };
    static readonly float[][] FarViewVariantHeightFractions =
    {
        new float[] { 0.84f, 0.96f, 0.88f },
        new float[] { 0.96f, 0.86f, 0.90f },
        new float[] { 0.88f, 0.92f, 0.96f },
    };
    static readonly int[][] FarViewVariantDroopSides =
    {
        new int[] { -1, 1, 1 },
        new int[] { -1, -1, 1 },
        new int[] { -1, 1, 1 },
    };
    const float FarViewStalkSpacing = 13f;
    const float FarViewStalkBaseRadius = 5.5f;
    const float FarViewStalkTopRadius = 4.5f;

    static readonly int[][] VariantDroopSides =
    {
        new int[] { 1, -1, 1 },
        new int[] { -1, 1, -1, 1 },
        new int[] { 1, -1, 1, -1, -1 },
        new int[] { -1, -1, 1, 1 },
    };

    // Capsule: pointA/pointB with radii. Ellipse: pointA = centre, pointB = unit axis, radiusA = semi-axis along, radiusB = semi-axis across.
    struct VectorShape
    {
        public bool isEllipse;
        public Vector2 pointA;
        public Vector2 pointB;
        public float radiusA;
        public float radiusB;
        public float minX;
        public float maxX;
        public float minY;
        public float maxY;
    }

    [MenuItem("Stitch Punk/Terrain/Dev/Grass/Generate Wheat Sprites")]
    static void GenerateFromMenu()
    {
        string[] paths = GenerateInto("Assets/Textures/Terrain/PlantCards/Wheat");
        Debug.Log("[GrassWheatSprites] " + string.Join(", ", paths));
    }

    public static string[] GenerateInto(string folder)
    {
        GrassSandboxSceneBuilder.EnsureFolder(folder);
        string[] assetPaths = new string[VariantLetters.Length];
        Color32[][] variantPixels = new Color32[VariantLetters.Length][];
        for (int variantIndex = 0; variantIndex < VariantLetters.Length; variantIndex++)
        {
            List<VectorShape> shapes = BuildVariantShapes(variantIndex);
            Color32[] pixels = Rasterise(shapes);
            variantPixels[variantIndex] = pixels;

            string assetPath = folder + "/Wheat_Stalks_" + VariantLetters[variantIndex] + ".png";
            Texture2D texture = new Texture2D(SpriteWidth, SpriteHeight, TextureFormat.RGBA32, false, false);
            texture.SetPixels32(pixels);
            texture.Apply(false, false);
            File.WriteAllBytes(Path.GetFullPath(assetPath), texture.EncodeToPNG());
            Object.DestroyImmediate(texture);
            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceSynchronousImport);
            ImportAsFullRectSprite(assetPath);
            assetPaths[variantIndex] = assetPath;
        }
        WriteContactSheet(variantPixels, "wheat_sprites.png");
        return assetPaths;
    }

    public static string[] GenerateFarViewInto(string folder)
    {
        GrassSandboxSceneBuilder.EnsureFolder(folder);
        string[] assetPaths = new string[FarViewVariantLetters.Length];
        Color32[][] variantPixels = new Color32[FarViewVariantLetters.Length][];
        for (int variantIndex = 0; variantIndex < FarViewVariantLetters.Length; variantIndex++)
        {
            Color32[] pixels = Rasterise(BuildFarViewVariantShapes(variantIndex));
            variantPixels[variantIndex] = pixels;

            string assetPath = folder + "/Wheat_FarView_" + FarViewVariantLetters[variantIndex] + ".png";
            Texture2D texture = new Texture2D(SpriteWidth, SpriteHeight, TextureFormat.RGBA32, false, false);
            texture.SetPixels32(pixels);
            texture.Apply(false, false);
            File.WriteAllBytes(Path.GetFullPath(assetPath), texture.EncodeToPNG());
            Object.DestroyImmediate(texture);
            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceSynchronousImport);
            ImportAsFullRectSprite(assetPath);
            assetPaths[variantIndex] = assetPath;
        }
        WriteContactSheet(variantPixels, "wheat_far_view_sprites.png");
        return assetPaths;
    }

    static List<VectorShape> BuildFarViewVariantShapes(int variantIndex)
    {
        List<VectorShape> shapes = new List<VectorShape>();
        System.Random random = new System.Random(FarViewVariantSeeds[variantIndex]);
        float[] heightFractions = FarViewVariantHeightFractions[variantIndex];
        int[] droopSides = FarViewVariantDroopSides[variantIndex];
        int stalkCount = heightFractions.Length;
        float centreX = SpriteWidth * 0.5f;

        for (int stalkIndex = 0; stalkIndex < stalkCount; stalkIndex++)
        {
            float slot = stalkIndex - (stalkCount - 1) * 0.5f;
            int droopSide = droopSides[stalkIndex];
            float tiltRadians = NextFloat(random, 6f, 12f) * Mathf.Deg2Rad;
            float earLength = NextFloat(random, 46f, 54f);
            float earHalfWidth = NextFloat(random, 9f, 10.5f);

            Vector2 earTipOffset = ComputeEarPoint(earLength, tiltRadians, droopSide, 1f);
            float stalkTopY = heightFractions[stalkIndex] * SpriteHeight - earTipOffset.y - earLength / EarEllipseCount;
            Vector2 stalkBase = new Vector2(centreX + slot * FarViewStalkSpacing * 0.6f, -1f);
            Vector2 stalkTop = new Vector2(centreX + slot * FarViewStalkSpacing + NextFloat(random, -1.5f, 1.5f), stalkTopY);

            shapes.Add(MakeCapsule(stalkBase, stalkTop, FarViewStalkBaseRadius, FarViewStalkTopRadius));
            AddEarBody(shapes, stalkTop, earLength, earHalfWidth, tiltRadians, droopSide);
        }
        return shapes;
    }

    // FullRect keeps the sprite rect equal to the whole texture, so every variant has the same size regardless of its transparent margins.
    static void ImportAsFullRectSprite(string assetPath)
    {
        TextureImporter importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
        if (importer == null) return;
        TextureImporterSettings settings = new TextureImporterSettings();
        importer.ReadTextureSettings(settings);
        bool alreadyConfigured = importer.textureType == TextureImporterType.Sprite
            && importer.spriteImportMode == SpriteImportMode.Single
            && settings.spriteMeshType == SpriteMeshType.FullRect
            && settings.spriteAlignment == (int)SpriteAlignment.BottomCenter
            && importer.filterMode == FilterMode.Bilinear
            && !importer.mipmapEnabled
            && importer.textureCompression == TextureImporterCompression.Uncompressed
            && importer.alphaIsTransparency;
        if (alreadyConfigured) return;

        importer.textureType = TextureImporterType.Sprite;
        importer.spriteImportMode = SpriteImportMode.Single;
        importer.filterMode = FilterMode.Bilinear;
        importer.mipmapEnabled = false;
        importer.alphaIsTransparency = true;
        importer.isReadable = true;
        importer.textureCompression = TextureImporterCompression.Uncompressed;
        importer.ReadTextureSettings(settings);
        settings.spriteMeshType = SpriteMeshType.FullRect;
        settings.spriteAlignment = (int)SpriteAlignment.BottomCenter;
        importer.SetTextureSettings(settings);
        importer.SaveAndReimport();
    }

    static List<VectorShape> BuildVariantShapes(int variantIndex)
    {
        List<VectorShape> shapes = new List<VectorShape>();
        System.Random random = new System.Random(VariantSeeds[variantIndex]);
        float[] heightFractions = VariantHeightFractions[variantIndex];
        int[] droopSides = VariantDroopSides[variantIndex];
        int stalkCount = heightFractions.Length;
        float centreX = SpriteWidth * 0.5f;

        for (int stalkIndex = 0; stalkIndex < stalkCount; stalkIndex++)
        {
            float slot = stalkIndex - (stalkCount - 1) * 0.5f;
            int droopSide = droopSides[stalkIndex];
            float tiltRadians = NextFloat(random, 10f, 25f) * Mathf.Deg2Rad;
            float earLength = NextFloat(random, 30f, 38f);
            float earHalfWidth = NextFloat(random, 5f, 6f);
            float awnLength = NextFloat(random, 8f, 12f);
            float stalkAmplitude = NextFloat(random, 0.8f, 2f) * (random.Next(2) == 0 ? -1f : 1f);

            Vector2 earTipOffset = ComputeEarPoint(earLength, tiltRadians, droopSide, 1f);
            float tipAngle = EarAngle(tiltRadians, 1f);
            float targetTipY = heightFractions[stalkIndex] * SpriteHeight;
            float stalkTopY = targetTipY - earTipOffset.y - awnLength * Mathf.Cos(tipAngle);
            float stalkTopX = centreX + slot * 7f + NextFloat(random, -1.5f, 1.5f);
            float stalkBaseX = centreX + slot * 1.2f;
            Vector2 stalkBase = new Vector2(stalkBaseX, -1f);
            Vector2 stalkTop = new Vector2(stalkTopX, stalkTopY);

            AddStalk(shapes, stalkBase, stalkTop, stalkAmplitude);
            AddLeaves(shapes, random, stalkBase, stalkTop, stalkAmplitude);
            AddEar(shapes, random, stalkTop, earLength, earHalfWidth, tiltRadians, droopSide, awnLength);
        }
        return shapes;
    }

    static Vector2 StalkPoint(Vector2 stalkBase, Vector2 stalkTop, float stalkAmplitude, float progress)
    {
        float baseX = Mathf.Lerp(stalkBase.x, stalkTop.x, progress);
        float sCurveX = stalkAmplitude * Mathf.Sin(progress * 2f * Mathf.PI) * (1f - progress * 0.3f);
        float pointY = Mathf.Lerp(stalkBase.y, stalkTop.y, progress);
        return new Vector2(ClampHorizontal(baseX + sCurveX), pointY);
    }

    static void AddStalk(List<VectorShape> shapes, Vector2 stalkBase, Vector2 stalkTop, float stalkAmplitude)
    {
        float baseRadius = 2.6f;
        float topRadius = 1.5f;
        for (int segmentIndex = 0; segmentIndex < StalkSegmentCount; segmentIndex++)
        {
            float startProgress = segmentIndex / (float)StalkSegmentCount;
            float endProgress = (segmentIndex + 1) / (float)StalkSegmentCount;
            shapes.Add(MakeCapsule(
                StalkPoint(stalkBase, stalkTop, stalkAmplitude, startProgress),
                StalkPoint(stalkBase, stalkTop, stalkAmplitude, endProgress),
                Mathf.Lerp(baseRadius, topRadius, startProgress),
                Mathf.Lerp(baseRadius, topRadius, endProgress)));
        }
    }

    static void AddLeaves(List<VectorShape> shapes, System.Random random, Vector2 stalkBase, Vector2 stalkTop, float stalkAmplitude)
    {
        int leafCount = random.Next(1, 3);
        float firstDirection = random.Next(2) == 0 ? -1f : 1f;
        float highestAttachY = Mathf.Max(LeafFreeRowCount + 6f, stalkTop.y * 0.6f);
        for (int leafIndex = 0; leafIndex < leafCount; leafIndex++)
        {
            float direction = leafIndex == 0 ? firstDirection : -firstDirection;
            float scale = NextFloat(random, 0.8f, 1.2f);
            float attachY = NextFloat(random, LeafFreeRowCount + 2f, highestAttachY);
            float attachProgress = Mathf.Clamp01((attachY - stalkBase.y) / (stalkTop.y - stalkBase.y));
            Vector2 attachPoint = StalkPoint(stalkBase, stalkTop, stalkAmplitude, attachProgress);
            Vector2 controlPoint = attachPoint + new Vector2(direction * 6f, 34f * scale);
            Vector2 endPoint = attachPoint + new Vector2(direction * 28f * scale, 42f * scale);
            Vector2 previousPoint = attachPoint;
            float previousRadius = LeafRadius(0f);
            for (int segmentIndex = 1; segmentIndex <= LeafSegmentCount; segmentIndex++)
            {
                float progress = segmentIndex / (float)LeafSegmentCount;
                Vector2 nextPoint = QuadraticBezier(attachPoint, controlPoint, endPoint, progress);
                nextPoint.x = ClampHorizontal(nextPoint.x);
                float nextRadius = LeafRadius(progress);
                shapes.Add(MakeCapsule(previousPoint, nextPoint, previousRadius, nextRadius));
                previousPoint = nextPoint;
                previousRadius = nextRadius;
            }
        }
    }

    static float LeafRadius(float progress)
    {
        return 0.2f + 2.8f * Mathf.Pow(1f - progress, 0.8f);
    }

    static Vector2 QuadraticBezier(Vector2 start, Vector2 control, Vector2 end, float progress)
    {
        float inverse = 1f - progress;
        return inverse * inverse * start + 2f * inverse * progress * control + progress * progress * end;
    }

    static float EarAngle(float tiltRadians, float progress)
    {
        return tiltRadians * (0.5f + progress);
    }

    // Integrates the bending ear centre line; the signed side makes it nod left or right.
    static Vector2 ComputeEarPoint(float earLength, float tiltRadians, int droopSide, float progress)
    {
        const int IntegrationSteps = 24;
        Vector2 point = Vector2.zero;
        float stepLength = earLength * progress / IntegrationSteps;
        for (int stepIndex = 0; stepIndex < IntegrationSteps; stepIndex++)
        {
            float stepProgress = (stepIndex + 0.5f) / IntegrationSteps * progress;
            float angle = EarAngle(tiltRadians, stepProgress);
            point += new Vector2(droopSide * Mathf.Sin(angle), Mathf.Cos(angle)) * stepLength;
        }
        return point;
    }

    static void AddEar(List<VectorShape> shapes, System.Random random, Vector2 earStart, float earLength, float earHalfWidth,
        float tiltRadians, int droopSide, float awnLength)
    {
        AddEarBody(shapes, earStart, earLength, earHalfWidth, tiltRadians, droopSide);

        Vector2 earTip = earStart + ComputeEarPoint(earLength, tiltRadians, droopSide, 1f);
        float tipAngle = droopSide * EarAngle(tiltRadians, 1f);
        int awnCount = random.Next(3, 5);
        for (int awnIndex = 0; awnIndex < awnCount; awnIndex++)
        {
            float fanFraction = awnCount == 1 ? 0.5f : awnIndex / (float)(awnCount - 1);
            float fanDegrees = Mathf.Lerp(-28f, 28f, fanFraction) + NextFloat(random, -4f, 4f);
            float awnAngle = tipAngle + fanDegrees * Mathf.Deg2Rad;
            Vector2 awnDirection = new Vector2(Mathf.Sin(awnAngle), Mathf.Cos(awnAngle));
            Vector2 tipAxis = new Vector2(Mathf.Sin(tipAngle), Mathf.Cos(tipAngle));
            Vector2 awnStart = earTip - tipAxis * ((awnIndex % 2) * 2f);
            float thisAwnLength = awnLength * NextFloat(random, 0.9f, 1.1f);
            shapes.Add(MakeCapsule(awnStart, awnStart + awnDirection * thisAwnLength, 1f, 0.7f));
        }
    }

    static void AddEarBody(List<VectorShape> shapes, Vector2 earStart, float earLength, float earHalfWidth, float tiltRadians, int droopSide)
    {
        float alongSemiAxis = earLength / EarEllipseCount * 0.8f;
        for (int ellipseIndex = 0; ellipseIndex < EarEllipseCount; ellipseIndex++)
        {
            float progress = (ellipseIndex + 0.5f) / EarEllipseCount;
            Vector2 centre = earStart + ComputeEarPoint(earLength, tiltRadians, droopSide, progress);
            float angle = EarAngle(tiltRadians, progress);
            Vector2 axis = new Vector2(droopSide * Mathf.Sin(angle), Mathf.Cos(angle));
            float profile = Mathf.Clamp(Mathf.Sin(Mathf.PI * Mathf.Pow(progress, 0.75f)), 0.25f, 1f);
            shapes.Add(MakeEllipse(centre, axis, alongSemiAxis, earHalfWidth * profile));
        }
    }

    static VectorShape MakeCapsule(Vector2 pointA, Vector2 pointB, float radiusA, float radiusB)
    {
        float reach = Mathf.Max(radiusA, radiusB) + 1f;
        VectorShape shape = new VectorShape();
        shape.isEllipse = false;
        shape.pointA = pointA;
        shape.pointB = pointB;
        shape.radiusA = radiusA;
        shape.radiusB = radiusB;
        shape.minX = Mathf.Min(pointA.x, pointB.x) - reach;
        shape.maxX = Mathf.Max(pointA.x, pointB.x) + reach;
        shape.minY = Mathf.Min(pointA.y, pointB.y) - reach;
        shape.maxY = Mathf.Max(pointA.y, pointB.y) + reach;
        return shape;
    }

    static VectorShape MakeEllipse(Vector2 centre, Vector2 axis, float alongSemiAxis, float acrossSemiAxis)
    {
        float reach = Mathf.Max(alongSemiAxis, acrossSemiAxis) + 1f;
        VectorShape shape = new VectorShape();
        shape.isEllipse = true;
        shape.pointA = centre;
        shape.pointB = axis.normalized;
        shape.radiusA = alongSemiAxis;
        shape.radiusB = acrossSemiAxis;
        shape.minX = centre.x - reach;
        shape.maxX = centre.x + reach;
        shape.minY = centre.y - reach;
        shape.maxY = centre.y + reach;
        return shape;
    }

    static bool ShapeContains(in VectorShape shape, Vector2 point)
    {
        if (shape.isEllipse)
        {
            Vector2 offset = point - shape.pointA;
            float along = Vector2.Dot(offset, shape.pointB) / shape.radiusA;
            float across = (offset.x * -shape.pointB.y + offset.y * shape.pointB.x) / shape.radiusB;
            return along * along + across * across <= 1f;
        }
        Vector2 segment = shape.pointB - shape.pointA;
        float segmentLengthSquared = segment.sqrMagnitude;
        float progress = segmentLengthSquared > 1e-6f ? Mathf.Clamp01(Vector2.Dot(point - shape.pointA, segment) / segmentLengthSquared) : 0f;
        Vector2 closest = shape.pointA + segment * progress;
        float radius = Mathf.Lerp(shape.radiusA, shape.radiusB, progress);
        return (point - closest).sqrMagnitude <= radius * radius;
    }

    static Color32[] Rasterise(List<VectorShape> shapes)
    {
        Color32[] pixels = new Color32[SpriteWidth * SpriteHeight];
        int totalSamples = SamplesPerAxis * SamplesPerAxis;
        for (int row = 0; row < SpriteHeight; row++)
        {
            for (int column = 0; column < SpriteWidth; column++)
            {
                List<int> candidateShapeIndices = new List<int>();
                for (int shapeIndex = 0; shapeIndex < shapes.Count; shapeIndex++)
                {
                    VectorShape shape = shapes[shapeIndex];
                    if (shape.maxX < column || shape.minX > column + 1 || shape.maxY < row || shape.minY > row + 1) continue;
                    candidateShapeIndices.Add(shapeIndex);
                }
                int hitCount = 0;
                if (candidateShapeIndices.Count > 0)
                {
                    for (int sampleRow = 0; sampleRow < SamplesPerAxis; sampleRow++)
                    {
                        for (int sampleColumn = 0; sampleColumn < SamplesPerAxis; sampleColumn++)
                        {
                            Vector2 samplePoint = new Vector2(column + (sampleColumn + 0.5f) / SamplesPerAxis, row + (sampleRow + 0.5f) / SamplesPerAxis);
                            for (int candidateIndex = 0; candidateIndex < candidateShapeIndices.Count; candidateIndex++)
                            {
                                VectorShape candidate = shapes[candidateShapeIndices[candidateIndex]];
                                if (!ShapeContains(candidate, samplePoint)) continue;
                                hitCount++;
                                break;
                            }
                        }
                    }
                }
                byte alpha = (byte)Mathf.RoundToInt(255f * hitCount / totalSamples);
                pixels[row * SpriteWidth + column] = new Color32(255, 255, 255, alpha);
            }
        }
        return pixels;
    }

    static void WriteContactSheet(Color32[][] variantPixels, string fileName)
    {
        int sheetWidth = SpriteWidth * ContactSheetScale * variantPixels.Length;
        int sheetHeight = SpriteHeight * ContactSheetScale;
        Color32 background = new Color32(0x5d, 0x8a, 0x3a, 255);
        Color32[] sheetPixels = new Color32[sheetWidth * sheetHeight];
        for (int sheetRow = 0; sheetRow < sheetHeight; sheetRow++)
        {
            int spriteRow = sheetRow / ContactSheetScale;
            for (int sheetColumn = 0; sheetColumn < sheetWidth; sheetColumn++)
            {
                int scaledColumn = sheetColumn / ContactSheetScale;
                int variantIndex = scaledColumn / SpriteWidth;
                int spriteColumn = scaledColumn % SpriteWidth;
                Color32 source = variantPixels[variantIndex][spriteRow * SpriteWidth + spriteColumn];
                float alpha = source.a / 255f;
                sheetPixels[sheetRow * sheetWidth + sheetColumn] = new Color32(
                    (byte)Mathf.RoundToInt(Mathf.Lerp(background.r, 255f, alpha)),
                    (byte)Mathf.RoundToInt(Mathf.Lerp(background.g, 255f, alpha)),
                    (byte)Mathf.RoundToInt(Mathf.Lerp(background.b, 255f, alpha)),
                    255);
            }
        }
        Texture2D sheetTexture = new Texture2D(sheetWidth, sheetHeight, TextureFormat.RGBA32, false, false);
        sheetTexture.SetPixels32(sheetPixels);
        sheetTexture.Apply(false, false);
        string logFolder = Path.Combine(Application.dataPath, "..", "Logs", "GrassWeather");
        Directory.CreateDirectory(logFolder);
        File.WriteAllBytes(Path.Combine(logFolder, fileName), sheetTexture.EncodeToPNG());
        Object.DestroyImmediate(sheetTexture);
    }

    static float ClampHorizontal(float horizontalPosition)
    {
        return Mathf.Clamp(horizontalPosition, HorizontalClampMargin, SpriteWidth - HorizontalClampMargin);
    }

    static float NextFloat(System.Random random, float minimum, float maximum)
    {
        return minimum + (float)random.NextDouble() * (maximum - minimum);
    }
}
#endif
