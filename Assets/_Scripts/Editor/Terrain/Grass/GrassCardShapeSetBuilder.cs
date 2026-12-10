#if UNITY_EDITOR
using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEngine;

public static class GrassCardShapeSetBuilder
{
    public static bool Rebuild(GrassCardShapeSet shapeSet)
    {
        if (shapeSet == null)
        {
            Debug.LogError("GrassCardShapeSetBuilder: shape set is null.");
            return false;
        }

        if (string.IsNullOrEmpty(AssetDatabase.GetAssetPath(shapeSet)))
        {
            Debug.LogError("GrassCardShapeSetBuilder: '" + shapeSet.name + "' is not a saved asset.", shapeSet);
            return false;
        }

        List<Sprite> orderedSprites = new List<Sprite>();
        if (shapeSet.shapeSprites != null) orderedSprites.AddRange(shapeSet.shapeSprites);
        if (shapeSet.accentSprites != null) orderedSprites.AddRange(shapeSet.accentSprites);

        if (orderedSprites.Count == 0)
        {
            Debug.LogError("GrassCardShapeSetBuilder: '" + shapeSet.name + "' has no sprites.", shapeSet);
            return false;
        }

        for (int spriteIndex = 0; spriteIndex < orderedSprites.Count; spriteIndex++)
        {
            if (orderedSprites[spriteIndex] == null)
            {
                Debug.LogError("GrassCardShapeSetBuilder: null sprite at combined slice " + spriteIndex + " in '" + shapeSet.name + "'.", shapeSet);
                return false;
            }
        }

        // sprite.rect is the full sprite region; textureRect is the trimmed mesh bounds and differs per sprite.
        int sliceWidth = Mathf.RoundToInt(orderedSprites[0].rect.width);
        int sliceHeight = Mathf.RoundToInt(orderedSprites[0].rect.height);
        for (int spriteIndex = 1; spriteIndex < orderedSprites.Count; spriteIndex++)
        {
            int width = Mathf.RoundToInt(orderedSprites[spriteIndex].rect.width);
            int height = Mathf.RoundToInt(orderedSprites[spriteIndex].rect.height);
            if (width != sliceWidth || height != sliceHeight)
            {
                Debug.LogError("GrassCardShapeSetBuilder: sprite '" + orderedSprites[spriteIndex].name + "' is " + width + "x" + height
                    + " but slice 0 is " + sliceWidth + "x" + sliceHeight + ".", orderedSprites[spriteIndex]);
                return false;
            }
        }

        Texture2DArray array = new Texture2DArray(sliceWidth, sliceHeight, orderedSprites.Count, TextureFormat.RGBA32, true, false);
        array.wrapMode = TextureWrapMode.Clamp;
        array.filterMode = FilterMode.Point;
        array.name = shapeSet.name + "_Array";

        RenderTexture previousActive = RenderTexture.active;
        for (int sliceIndex = 0; sliceIndex < orderedSprites.Count; sliceIndex++)
        {
            Sprite sprite = orderedSprites[sliceIndex];
            Texture sourceTexture = sprite.texture;
            RenderTexture blitTarget = RenderTexture.GetTemporary(sourceTexture.width, sourceTexture.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            Graphics.Blit(sourceTexture, blitTarget);
            RenderTexture.active = blitTarget;

            Rect region = sprite.rect;
            Texture2D readback = new Texture2D(sliceWidth, sliceHeight, TextureFormat.RGBA32, false, false);
            readback.ReadPixels(new Rect(region.x, region.y, sliceWidth, sliceHeight), 0, 0);
            readback.Apply(false, false);
            array.SetPixels32(readback.GetPixels32(), sliceIndex);

            RenderTexture.active = previousActive;
            RenderTexture.ReleaseTemporary(blitTarget);
            Object.DestroyImmediate(readback);
        }
        RenderTexture.active = previousActive;

        array.Apply(true, false);

        if (shapeSet.builtArray != null && AssetDatabase.IsSubAsset(shapeSet.builtArray))
        {
            AssetDatabase.RemoveObjectFromAsset(shapeSet.builtArray);
            Object.DestroyImmediate(shapeSet.builtArray, true);
        }

        AssetDatabase.AddObjectToAsset(array, shapeSet);
        shapeSet.builtArray = array;
        EditorUtility.SetDirty(shapeSet);
        AssetDatabase.SaveAssetIfDirty(shapeSet);
        return true;
    }

    public static bool RebuildAtlas(GroundPlantSet plantSet)
    {
        if (plantSet == null)
        {
            Debug.LogError("GrassCardShapeSetBuilder: ground plant set is null.");
            return false;
        }

        if (string.IsNullOrEmpty(AssetDatabase.GetAssetPath(plantSet)))
        {
            Debug.LogError("GrassCardShapeSetBuilder: '" + plantSet.name + "' is not a saved asset.", plantSet);
            return false;
        }

        if (plantSet.covers == null || plantSet.covers.Length < 1 || plantSet.covers.Length > GroundPlantSet.MaxPlantCount)
        {
            Debug.LogError("GrassCardShapeSetBuilder: '" + plantSet.name + "' needs 1 to " + GroundPlantSet.MaxPlantCount + " covers.", plantSet);
            return false;
        }

        int plantCount = plantSet.covers.Length;
        List<Sprite>[] spritesPerPlant = new List<Sprite>[plantCount];
        Vector2Int[] largestSpriteSizePerPlant = new Vector2Int[plantCount];
        int[] shapeSliceCountPerPlant = new int[plantCount];
        int[] accentSliceCountPerPlant = new int[plantCount];
        int[] farViewSliceCountPerPlant = new int[plantCount];

        for (int plantIndex = 0; plantIndex < plantCount; plantIndex++)
        {
            GrassCoverSettings cover = plantSet.covers[plantIndex];
            if (cover == null || cover.shapeSet == null)
            {
                Debug.LogError("GrassCardShapeSetBuilder: cover " + plantIndex + " in '" + plantSet.name + "' is missing or has no shape set.", plantSet);
                return false;
            }

            GrassCardShapeSet shapeSet = cover.shapeSet;
            int shapeCount = shapeSet.shapeSprites != null ? shapeSet.shapeSprites.Length : 0;
            int accentCount = shapeSet.accentSprites != null ? shapeSet.accentSprites.Length : 0;
            if (shapeCount < 1)
            {
                Debug.LogError("GrassCardShapeSetBuilder: shape set '" + shapeSet.name + "' has no shape sprites.", plantSet);
                return false;
            }

            List<Sprite> plantSprites = new List<Sprite>();
            plantSprites.AddRange(shapeSet.shapeSprites);
            if (accentCount > 0) plantSprites.AddRange(shapeSet.accentSprites);
            if (shapeSet.FarViewSliceCount > 0) plantSprites.AddRange(shapeSet.farViewSprites);

            Vector2Int largestSpriteSize = Vector2Int.zero;
            for (int spriteIndex = 0; spriteIndex < plantSprites.Count; spriteIndex++)
            {
                Sprite sprite = plantSprites[spriteIndex];
                if (sprite == null)
                {
                    Debug.LogError("GrassCardShapeSetBuilder: null sprite at " + spriteIndex + " in '" + shapeSet.name + "'.", plantSet);
                    return false;
                }
                largestSpriteSize.x = Mathf.Max(largestSpriteSize.x, Mathf.RoundToInt(sprite.rect.width));
                largestSpriteSize.y = Mathf.Max(largestSpriteSize.y, Mathf.RoundToInt(sprite.rect.height));
            }

            spritesPerPlant[plantIndex] = plantSprites;
            largestSpriteSizePerPlant[plantIndex] = largestSpriteSize;
            shapeSliceCountPerPlant[plantIndex] = shapeCount;
            accentSliceCountPerPlant[plantIndex] = accentCount;
            farViewSliceCountPerPlant[plantIndex] = shapeSet.FarViewSliceCount;
        }

        GroundPlantSet.AtlasLayout layout = GroundPlantSet.ComputeLayout(largestSpriteSizePerPlant, shapeSliceCountPerPlant, accentSliceCountPerPlant, farViewSliceCountPerPlant);
        plantSet.rows = layout.rows;
        plantSet.sliceWidth = layout.sliceWidth;
        plantSet.sliceHeight = layout.sliceHeight;

        Texture2DArray atlas = new Texture2DArray(layout.sliceWidth, layout.sliceHeight, layout.totalSliceCount, TextureFormat.RGBA32, true, false);
        atlas.wrapMode = TextureWrapMode.Clamp;
        atlas.filterMode = FilterMode.Point;
        atlas.name = plantSet.name + "_Atlas";

        // Every slice side by side in one mask, so the distance-field bake sees each slice as one flipbook cell.
        bool buildDistanceAtlas = plantSet.AnyCoverWantsOutline();
        int allSlicesWidth = layout.sliceWidth * layout.totalSliceCount;
        byte[] alphaOfAllSlicesSideBySide = buildDistanceAtlas ? new byte[allSlicesWidth * layout.sliceHeight] : null;

        Color32 clear = new Color32(0, 0, 0, 0);
        Color32[] sliceBuffer = new Color32[layout.sliceWidth * layout.sliceHeight];
        RenderTexture previousActive = RenderTexture.active;
        int sliceIndex = 0;
        for (int plantIndex = 0; plantIndex < plantCount; plantIndex++)
        {
            List<Sprite> plantSprites = spritesPerPlant[plantIndex];
            for (int spriteIndex = 0; spriteIndex < plantSprites.Count; spriteIndex++)
            {
                Sprite sprite = plantSprites[spriteIndex];
                Rect region = sprite.rect;
                Vector2Int spriteSize = new Vector2Int(Mathf.RoundToInt(region.width), Mathf.RoundToInt(region.height));

                Texture sourceTexture = sprite.texture;
                RenderTexture blitTarget = RenderTexture.GetTemporary(sourceTexture.width, sourceTexture.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                Graphics.Blit(sourceTexture, blitTarget);
                RenderTexture.active = blitTarget;
                Texture2D readback = new Texture2D(spriteSize.x, spriteSize.y, TextureFormat.RGBA32, false, false);
                readback.ReadPixels(new Rect(region.x, region.y, spriteSize.x, spriteSize.y), 0, 0);
                readback.Apply(false, false);
                RenderTexture.active = previousActive;
                RenderTexture.ReleaseTemporary(blitTarget);

                for (int pixelIndex = 0; pixelIndex < sliceBuffer.Length; pixelIndex++) sliceBuffer[pixelIndex] = clear;
                Color32[] spritePixels = readback.GetPixels32();
                Vector2Int copyOrigin = GroundPlantSet.SpriteCopyOrigin(spriteSize, layout.sliceWidth);
                for (int row = 0; row < spriteSize.y; row++)
                {
                    int sourceStart = row * spriteSize.x;
                    int destinationStart = (copyOrigin.y + row) * layout.sliceWidth + copyOrigin.x;
                    System.Array.Copy(spritePixels, sourceStart, sliceBuffer, destinationStart, spriteSize.x);
                }
                Object.DestroyImmediate(readback);

                atlas.SetPixels32(sliceBuffer, sliceIndex);
                if (buildDistanceAtlas)
                {
                    for (int row = 0; row < layout.sliceHeight; row++)
                    {
                        int maskRowStart = row * allSlicesWidth + sliceIndex * layout.sliceWidth;
                        int sliceRowStart = row * layout.sliceWidth;
                        for (int column = 0; column < layout.sliceWidth; column++) alphaOfAllSlicesSideBySide[maskRowStart + column] = sliceBuffer[sliceRowStart + column].a;
                    }
                }
                sliceIndex++;
            }
        }
        RenderTexture.active = previousActive;

        atlas.Apply(true, false);

        if (plantSet.builtAtlas != null && AssetDatabase.IsSubAsset(plantSet.builtAtlas))
        {
            AssetDatabase.RemoveObjectFromAsset(plantSet.builtAtlas);
            Object.DestroyImmediate(plantSet.builtAtlas, true);
        }

        if (plantSet.builtDistanceAtlas != null && AssetDatabase.IsSubAsset(plantSet.builtDistanceAtlas))
        {
            AssetDatabase.RemoveObjectFromAsset(plantSet.builtDistanceAtlas);
            Object.DestroyImmediate(plantSet.builtDistanceAtlas, true);
        }
        plantSet.builtDistanceAtlas = null;

        AssetDatabase.AddObjectToAsset(atlas, plantSet);
        plantSet.builtAtlas = atlas;
        if (buildDistanceAtlas)
        {
            Texture2DArray distanceAtlas = BuildDistanceAtlas(alphaOfAllSlicesSideBySide, layout);
            distanceAtlas.name = plantSet.name + "_DistanceAtlas";
            AssetDatabase.AddObjectToAsset(distanceAtlas, plantSet);
            plantSet.builtDistanceAtlas = distanceAtlas;
        }
        EditorUtility.SetDirty(plantSet);
        AssetDatabase.SaveAssetIfDirty(plantSet);
        return true;
    }

    // Uncompressed on purpose: block compression moves distance-field edges.
    static Texture2DArray BuildDistanceAtlas(byte[] alphaOfAllSlicesSideBySide, GroundPlantSet.AtlasLayout layout)
    {
        int allSlicesWidth = layout.sliceWidth * layout.totalSliceCount;
        byte[] fieldOfAllSlicesSideBySide = DotsAnimationToolkit.Editor.SignedDistanceFieldMath.BuildDistanceFieldChannel(
            alphaOfAllSlicesSideBySide, allSlicesWidth, layout.sliceHeight, new Vector2Int(layout.totalSliceCount, 1), 1);

        Texture2DArray distanceAtlas = new Texture2DArray(layout.sliceWidth, layout.sliceHeight, layout.totalSliceCount, TextureFormat.R8, true, true);
        distanceAtlas.wrapMode = TextureWrapMode.Clamp;
        distanceAtlas.filterMode = FilterMode.Bilinear;

        byte[] sliceField = new byte[layout.sliceWidth * layout.sliceHeight];
        for (int sliceIndex = 0; sliceIndex < layout.totalSliceCount; sliceIndex++)
        {
            for (int row = 0; row < layout.sliceHeight; row++)
            {
                System.Array.Copy(fieldOfAllSlicesSideBySide, row * allSlicesWidth + sliceIndex * layout.sliceWidth, sliceField, row * layout.sliceWidth, layout.sliceWidth);
            }
            distanceAtlas.SetPixelData(sliceField, 0, sliceIndex);
        }
        distanceAtlas.Apply(true, false);
        return distanceAtlas;
    }

    [MenuItem("Stitch Punk/Terrain/Dev/Grass/Build Default Ground Plant Set")]
    public static string BuildDefaultGroundPlantSetAndReport()
    {
        const string DefaultSetPath = "Assets/ScriptableObjects/Terrain/GroundPlantSet_Default.asset";

        string[] guids = AssetDatabase.FindAssets("t:GrassCoverSettings");
        List<string> coverPaths = new List<string>();
        for (int guidIndex = 0; guidIndex < guids.Length; guidIndex++) coverPaths.Add(AssetDatabase.GUIDToAssetPath(guids[guidIndex]));
        coverPaths.Sort(System.StringComparer.Ordinal);

        List<GrassCoverSettings> growableCovers = new List<GrassCoverSettings>();
        for (int pathIndex = 0; pathIndex < coverPaths.Count && growableCovers.Count < GroundPlantSet.MaxPlantCount; pathIndex++)
        {
            GrassCoverSettings cover = AssetDatabase.LoadAssetAtPath<GrassCoverSettings>(coverPaths[pathIndex]);
            if (cover != null && cover.CanGrow) growableCovers.Add(cover);
        }

        if (growableCovers.Count == 0)
        {
            string refusal = "REFUSED: no GrassCoverSettings asset with CanGrow found.";
            Debug.LogError(refusal);
            return refusal;
        }

        GroundPlantSet plantSet = AssetDatabase.LoadAssetAtPath<GroundPlantSet>(DefaultSetPath);
        if (plantSet == null)
        {
            string folderPath = System.IO.Path.GetDirectoryName(DefaultSetPath).Replace('\\', '/');
            if (!AssetDatabase.IsValidFolder(folderPath))
            {
                System.IO.Directory.CreateDirectory(folderPath);
                AssetDatabase.Refresh();
            }
            plantSet = ScriptableObject.CreateInstance<GroundPlantSet>();
            AssetDatabase.CreateAsset(plantSet, DefaultSetPath);
        }

        plantSet.covers = growableCovers.ToArray();
        EditorUtility.SetDirty(plantSet);
        if (!RebuildAtlas(plantSet))
        {
            string failure = "REFUSED: atlas build failed for " + DefaultSetPath + "; see the console.";
            Debug.LogError(failure);
            return failure;
        }

        for (int coverIndex = 0; coverIndex < growableCovers.Count; coverIndex++)
        {
            growableCovers[coverIndex].plantSet = plantSet;
            EditorUtility.SetDirty(growableCovers[coverIndex]);
            AssetDatabase.SaveAssetIfDirty(growableCovers[coverIndex]);
        }

        StringBuilder report = new StringBuilder();
        report.AppendLine("Ground plant set: " + DefaultSetPath);
        report.AppendLine("Plants: " + growableCovers.Count);
        report.AppendLine("Slice size: " + plantSet.sliceWidth + "x" + plantSet.sliceHeight);
        report.AppendLine("Total slices: " + plantSet.builtAtlas.depth);
        report.AppendLine("Distance atlas: " + (plantSet.builtDistanceAtlas != null ? plantSet.builtDistanceAtlas.depth + " slices" : "none (no cover has an outline width)"));
        for (int coverIndex = 0; coverIndex < growableCovers.Count; coverIndex++)
        {
            GroundPlantSet.PlantRow row = plantSet.rows[coverIndex];
            report.AppendLine(growableCovers[coverIndex].name + ": sliceStart " + row.sliceStart + ", shapes " + row.shapeSliceCount
                + ", accents " + row.accentSliceCount + ", uvScale " + row.uvScale.x.ToString("0.###") + "x" + row.uvScale.y.ToString("0.###"));
        }
        string reportText = report.ToString();
        Debug.Log(reportText);
        return reportText;
    }

    [MenuItem("Stitch Punk/Terrain/Dev/Grass/Rebuild Selected Ground Plant Set")]
    private static void RebuildSelectedGroundPlantSet()
    {
        GroundPlantSet selectedSet = Selection.activeObject as GroundPlantSet;
        if (selectedSet != null) RebuildAtlas(selectedSet);
    }

    [MenuItem("Stitch Punk/Terrain/Dev/Grass/Rebuild Selected Ground Plant Set", true)]
    private static bool RebuildSelectedGroundPlantSetValidate()
    {
        return Selection.activeObject is GroundPlantSet;
    }

    [MenuItem("Assets/Stitch Punk/Terrain/Dev/Rebuild Grass Card Shape Set Array")]
    private static void RebuildSelected()
    {
        GrassCardShapeSet selectedSet = Selection.activeObject as GrassCardShapeSet;
        if (selectedSet != null) Rebuild(selectedSet);
    }

    [MenuItem("Assets/Stitch Punk/Terrain/Dev/Rebuild Grass Card Shape Set Array", true)]
    private static bool RebuildSelectedValidate()
    {
        return Selection.activeObject is GrassCardShapeSet;
    }
}
#endif
