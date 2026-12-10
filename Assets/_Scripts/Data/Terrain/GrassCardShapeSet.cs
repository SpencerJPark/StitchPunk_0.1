using UnityEngine;

[CreateAssetMenu(menuName = "Stitch Punk/Terrain/Grass Card Shape Set", fileName = "GrassCardShapeSet")]
public class GrassCardShapeSet : ScriptableObject
{
    public Sprite[] shapeSprites;
    public Sprite[] accentSprites;
    // Chunkier stand-ins drawn at full zoom-out, where thin shapes break up into single pixels. Empty = the plant keeps its shape sprites.
    public Sprite[] farViewSprites;
    public Texture2DArray builtArray;

    public int ShapeSliceCount => shapeSprites == null ? 0 : shapeSprites.Length;
    public int AccentSliceCount => accentSprites == null ? 0 : accentSprites.Length;
    public int FarViewSliceCount => farViewSprites == null ? 0 : farViewSprites.Length;
    public int TotalSliceCount => ShapeSliceCount + AccentSliceCount;
}
