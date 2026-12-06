using System.Collections.Generic;
using UnityEngine;

[System.Serializable]
public struct GrassFarViewTileMesh
{
    public Vector2Int tileCoordinate;
    public Mesh mesh;
    public Bounds worldBounds;
}

// Per-tile meshes of the wheat cards still standing at full zoom-out, so wheat shows on tiles that are not loaded.
[CreateAssetMenu(menuName = "Stitch Punk/Terrain/Grass Far View Mesh Set")]
public class GrassFarViewMeshSet : ScriptableObject
{
    public List<GrassFarViewTileMesh> tiles = new List<GrassFarViewTileMesh>();
}
