using UnityEngine;

[CreateAssetMenu(menuName = "Stitch Punk/Terrain/Grass Card Shape Set", fileName = "GrassCardShapeSet")]
public class GrassCardShapeSet : ScriptableObject
{
    public Sprite[] shapeSprites;
    public Sprite[] accentSprites;
    public Texture2DArray builtArray;

    public int ShapeSliceCount => shapeSprites == null ? 0 : shapeSprites.Length;
    public int AccentSliceCount => accentSprites == null ? 0 : accentSprites.Length;
    public int TotalSliceCount => ShapeSliceCount + AccentSliceCount;
}
