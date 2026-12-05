using System;
using UnityEngine;

// The plants a world can grow (cap 16) and the one Texture2DArray holding every plant's shape and accent sprites.
[CreateAssetMenu(menuName = "Stitch Punk/Terrain/Ground Plant Set", fileName = "GroundPlantSet")]
public class GroundPlantSet : ScriptableObject
{
    public const int MaxPlantCount = 16;

    [Serializable]
    public struct PlantRow
    {
        public int sliceStart;
        public int shapeSliceCount;
        public int accentSliceCount;
        // Share of the slice the plant's largest sprite fills; sprites sit at the bottom centre of the slice, never rescaled.
        public Vector2 uvScale;
    }

    public struct AtlasLayout
    {
        public int sliceWidth;
        public int sliceHeight;
        public int totalSliceCount;
        public PlantRow[] rows;
    }

    public GrassCoverSettings[] covers;
    public PlantRow[] rows;
    public int sliceWidth;
    public int sliceHeight;
    public Texture2DArray builtAtlas;

    // Pure so it can be tested: one slice size for the whole set, plants laid out one after another.
    public static AtlasLayout ComputeLayout(Vector2Int[] largestSpriteSizePerPlant, int[] shapeSliceCountPerPlant, int[] accentSliceCountPerPlant)
    {
        int plantCount = largestSpriteSizePerPlant.Length;
        AtlasLayout layout = new AtlasLayout { rows = new PlantRow[plantCount] };
        for (int plantIndex = 0; plantIndex < plantCount; plantIndex++)
        {
            layout.sliceWidth = Mathf.Max(layout.sliceWidth, largestSpriteSizePerPlant[plantIndex].x);
            layout.sliceHeight = Mathf.Max(layout.sliceHeight, largestSpriteSizePerPlant[plantIndex].y);
        }

        int nextSliceStart = 0;
        for (int plantIndex = 0; plantIndex < plantCount; plantIndex++)
        {
            layout.rows[plantIndex] = new PlantRow
            {
                sliceStart = nextSliceStart,
                shapeSliceCount = shapeSliceCountPerPlant[plantIndex],
                accentSliceCount = accentSliceCountPerPlant[plantIndex],
                uvScale = new Vector2(
                    (float)largestSpriteSizePerPlant[plantIndex].x / layout.sliceWidth,
                    (float)largestSpriteSizePerPlant[plantIndex].y / layout.sliceHeight),
            };
            nextSliceStart += shapeSliceCountPerPlant[plantIndex] + accentSliceCountPerPlant[plantIndex];
        }
        layout.totalSliceCount = nextSliceStart;
        return layout;
    }

    // Bottom-left pixel where a sprite of the given size is copied into a slice: bottom centre.
    public static Vector2Int SpriteCopyOrigin(Vector2Int spriteSize, int atlasSliceWidth)
    {
        return new Vector2Int((atlasSliceWidth - spriteSize.x) / 2, 0);
    }

    public bool TryGetPlantId(GrassCoverSettings cover, out int plantId)
    {
        plantId = -1;
        if (builtAtlas == null || covers == null || rows == null || cover == null) return false;
        int plantCount = Mathf.Min(Mathf.Min(covers.Length, rows.Length), MaxPlantCount);
        for (int plantIndex = 0; plantIndex < plantCount; plantIndex++)
        {
            if (covers[plantIndex] != cover) continue;
            plantId = plantIndex;
            return true;
        }
        return false;
    }

    public bool TryGetRow(GrassCoverSettings cover, out PlantRow row)
    {
        row = default;
        if (!TryGetPlantId(cover, out int plantId)) return false;
        row = rows[plantId];
        return true;
    }
}
