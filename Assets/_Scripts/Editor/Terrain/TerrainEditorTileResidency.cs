#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

// Edit-mode twin of TerrainTileResidencyShaderSystem (which only runs in Play): one texel per tile, 255 = real ground is
// drawn, so PaintedGround's strategic stand-in fills every closed tile that has not streamed in yet instead of white.
// Same texture layout and globals as the game system; it never writes while Play owns them.
[InitializeOnLoad]
public static class TerrainEditorTileResidency
{
    static readonly int TileResidencyTextureId = Shader.PropertyToID("_TerrainTileResidency");
    static readonly int TileResidencyGridId = Shader.PropertyToID("_TerrainTileResidencyGrid");

    static Texture2D tileResidencyTexture;
    static byte[] tileResidencyTexels;
    static Vector2Int publishedMinimumTile;
    static Vector2Int publishedTileCount;

    public static bool IsPublished => tileResidencyTexture != null;

    static TerrainEditorTileResidency()
    {
        EditorApplication.playModeStateChanged += (PlayModeStateChange change) =>
        {
            if (change == PlayModeStateChange.ExitingEditMode) Clear();
        };
        AssemblyReloadEvents.beforeAssemblyReload += Clear;
    }

    public static void Publish(IReadOnlyCollection<Vector2Int> allTiles, ISet<Vector2Int> drawnTiles)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        if (allTiles.Count == 0)
        {
            Clear();
            return;
        }

        Vector2Int minimumTile = new Vector2Int(int.MaxValue, int.MaxValue);
        Vector2Int maximumTile = new Vector2Int(int.MinValue, int.MinValue);
        foreach (Vector2Int tileCoordinate in allTiles)
        {
            minimumTile = Vector2Int.Min(minimumTile, tileCoordinate);
            maximumTile = Vector2Int.Max(maximumTile, tileCoordinate);
        }
        Vector2Int tileCount = maximumTile - minimumTile + Vector2Int.one;

        bool residencyChanged = false;
        if (tileResidencyTexture == null || publishedMinimumTile != minimumTile || publishedTileCount != tileCount)
        {
            CreateResidencyTexture(minimumTile, tileCount);
            residencyChanged = true;
        }

        foreach (Vector2Int tileCoordinate in allTiles)
        {
            Vector2Int localTile = tileCoordinate - minimumTile;
            int texelIndex = localTile.y * tileCount.x + localTile.x;
            byte residency = drawnTiles.Contains(tileCoordinate) ? (byte)255 : (byte)0;
            if (tileResidencyTexels[texelIndex] == residency) continue;
            tileResidencyTexels[texelIndex] = residency;
            residencyChanged = true;
        }

        if (residencyChanged)
        {
            tileResidencyTexture.SetPixelData(tileResidencyTexels, 0);
            tileResidencyTexture.Apply(false, false);
        }

        // Re-set every publish: the Play world's TerrainTileResidencyShaderSystem.OnDestroy zeroes the grid when Play ends,
        // and that can land after edit mode has already published.
        Shader.SetGlobalTexture(TileResidencyTextureId, tileResidencyTexture);
        Shader.SetGlobalVector(TileResidencyGridId, new Vector4(minimumTile.x, minimumTile.y, tileCount.x, tileCount.y));
    }

    public static void Clear()
    {
        if (tileResidencyTexture == null) return;
        Shader.SetGlobalVector(TileResidencyGridId, Vector4.zero);
        Object.DestroyImmediate(tileResidencyTexture);
        tileResidencyTexture = null;
        tileResidencyTexels = null;
    }

    static void CreateResidencyTexture(Vector2Int minimumTile, Vector2Int tileCount)
    {
        if (tileResidencyTexture != null) Object.DestroyImmediate(tileResidencyTexture);
        tileResidencyTexture = new Texture2D(tileCount.x, tileCount.y, TextureFormat.R8, false, true)
        {
            name = "TerrainEditorTileResidency",
            filterMode = FilterMode.Point,
            wrapMode = TextureWrapMode.Clamp,
            hideFlags = HideFlags.DontSave,
        };
        // Grid cells with no tile have no real ground to stand in for, so they start (and stay) "drawn".
        tileResidencyTexels = new byte[tileCount.x * tileCount.y];
        System.Array.Fill(tileResidencyTexels, (byte)255);
        publishedMinimumTile = minimumTile;
        publishedTileCount = tileCount;
    }
}
#endif
