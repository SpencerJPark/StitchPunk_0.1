using UnityEngine;

public enum TerrainRailPlatformSide
{
    Left,
    Right,
    Both
}

[ExecuteAlways]
public class TerrainRailStation : MonoBehaviour
{
    public string displayName = "Station";
    public TerrainRail rail;
    public float platformLengthMetres = 30f;
    public TerrainRailPlatformSide platformSide = TerrainRailPlatformSide.Right;
    public GameObject platformPrefab;
}
