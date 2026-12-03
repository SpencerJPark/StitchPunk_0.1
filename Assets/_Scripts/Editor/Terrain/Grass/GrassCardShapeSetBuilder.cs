#if UNITY_EDITOR
using System.Collections.Generic;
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

    [MenuItem("Assets/Stitch Punk/Rebuild Grass Card Shape Set Array")]
    private static void RebuildSelected()
    {
        GrassCardShapeSet selectedSet = Selection.activeObject as GrassCardShapeSet;
        if (selectedSet != null) Rebuild(selectedSet);
    }

    [MenuItem("Assets/Stitch Punk/Rebuild Grass Card Shape Set Array", true)]
    private static bool RebuildSelectedValidate()
    {
        return Selection.activeObject is GrassCardShapeSet;
    }
}
#endif
