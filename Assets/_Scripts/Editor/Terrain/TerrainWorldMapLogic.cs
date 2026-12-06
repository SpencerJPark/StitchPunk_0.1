#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using Unity.Mathematics;
using UnityEditor;
using UnityEngine;

public struct TerrainWorldMapCellChange
{
    public Vector2Int coordinate;
    public bool hadCellBefore;
    public TerrainWorldMapCell before;
    public bool hasCellAfter;
    public TerrainWorldMapCell after;
}

public static class TerrainWorldMapLogic
{
    const float ReliefWorldMetreFrequency = 0.03f;
    const float TileSizeMetres = 100f;

    public static List<TerrainWorldMapCellChange> BuildPaintChangeSet(TerrainWorldMap map, IReadOnlyList<Vector2Int> cells, TerrainBiome biome)
    {
        List<TerrainWorldMapCellChange> changes = new List<TerrainWorldMapCellChange>();
        HashSet<Vector2Int> alreadyChanged = new HashSet<Vector2Int>();
        for (int cellIndex = 0; cellIndex < cells.Count; cellIndex++)
        {
            Vector2Int coordinate = cells[cellIndex];
            if (!alreadyChanged.Add(coordinate))
            {
                continue;
            }
            TerrainWorldMapCell existing;
            bool hadCell = map.TryGetCell(coordinate, out existing);
            if (hadCell && existing.locked)
            {
                continue;
            }
            if (hadCell && existing.biome == biome)
            {
                continue;
            }
            if (!hadCell && biome == null)
            {
                continue;
            }
            TerrainWorldMapCell painted = hadCell ? existing : new TerrainWorldMapCell { coordinate = coordinate, seedOffset = 0, locked = false };
            painted.biome = biome;
            changes.Add(new TerrainWorldMapCellChange
            {
                coordinate = coordinate,
                hadCellBefore = hadCell,
                before = existing,
                hasCellAfter = true,
                after = painted,
            });
        }
        return changes;
    }

    public static void ApplyChangeSet(TerrainWorldMap map, IReadOnlyList<TerrainWorldMapCellChange> changes)
    {
        for (int changeIndex = 0; changeIndex < changes.Count; changeIndex++)
        {
            TerrainWorldMapCellChange change = changes[changeIndex];
            if (change.hasCellAfter)
            {
                map.SetCell(change.after);
            }
            else
            {
                map.RemoveCell(change.coordinate);
            }
        }
    }

    public static void RevertChangeSet(TerrainWorldMap map, IReadOnlyList<TerrainWorldMapCellChange> changes)
    {
        for (int changeIndex = changes.Count - 1; changeIndex >= 0; changeIndex--)
        {
            TerrainWorldMapCellChange change = changes[changeIndex];
            if (change.hadCellBefore)
            {
                map.SetCell(change.before);
            }
            else
            {
                map.RemoveCell(change.coordinate);
            }
        }
    }

    public static List<Vector2Int> CellsInRectangle(Vector2Int cornerA, Vector2Int cornerB)
    {
        int minX = Math.Min(cornerA.x, cornerB.x);
        int maxX = Math.Max(cornerA.x, cornerB.x);
        int minY = Math.Min(cornerA.y, cornerB.y);
        int maxY = Math.Max(cornerA.y, cornerB.y);
        List<Vector2Int> result = new List<Vector2Int>((maxX - minX + 1) * (maxY - minY + 1));
        for (int row = minY; row <= maxY; row++)
        {
            for (int column = minX; column <= maxX; column++)
            {
                result.Add(new Vector2Int(column, row));
            }
        }
        return result;
    }

    public static List<Vector2Int> PickRerollTargets(TerrainWorldMap map, IReadOnlyList<Vector2Int> selected, Func<Vector2Int, bool> isHandAuthored, List<Vector2Int> skippedLocked, List<Vector2Int> skippedHandAuthored)
    {
        List<Vector2Int> targets = new List<Vector2Int>();
        for (int cellIndex = 0; cellIndex < selected.Count; cellIndex++)
        {
            Vector2Int coordinate = selected[cellIndex];
            TerrainWorldMapCell existing;
            if (map != null && map.TryGetCell(coordinate, out existing) && existing.locked)
            {
                if (skippedLocked != null)
                {
                    skippedLocked.Add(coordinate);
                }
                continue;
            }
            if (isHandAuthored != null && isHandAuthored(coordinate))
            {
                if (skippedHandAuthored != null)
                {
                    skippedHandAuthored.Add(coordinate);
                }
                continue;
            }
            targets.Add(coordinate);
        }
        return targets;
    }

    public static Dictionary<Vector2Int, TerrainBiome> BuildBiomeOverrides(TerrainWorldMap map)
    {
        Dictionary<Vector2Int, TerrainBiome> overrides = new Dictionary<Vector2Int, TerrainBiome>();
        for (int cellIndex = 0; cellIndex < map.cells.Count; cellIndex++)
        {
            TerrainWorldMapCell cell = map.cells[cellIndex];
            if (cell.biome != null)
            {
                overrides[cell.coordinate] = cell.biome;
            }
        }
        return overrides;
    }

    public static int NextSeedOffset(int currentSeedOffset, Vector2Int coordinate)
    {
        int salt = 0;
        while (true)
        {
            int candidate = (int)math.hash(new int4(currentSeedOffset, coordinate.x, coordinate.y, salt));
            if (candidate != 0 && candidate != currentSeedOffset)
            {
                return candidate;
            }
            salt++;
        }
    }

    public static void AddSeededRelief(float[] heights, Vector2Int tileCoordinate, int seedOffset, int samplesPerSide, int bandSamples, float amplitudeMetres)
    {
        if (seedOffset == 0 || heights == null || samplesPerSide <= 0 || heights.Length != samplesPerSide * samplesPerSide)
        {
            return;
        }
        uint offsetHash = math.hash(new int3(seedOffset, tileCoordinate.x, tileCoordinate.y));
        float2 noiseOffset = new float2((offsetHash & 0xFFFFu) * 0.01f, ((offsetHash >> 16) & 0xFFFFu) * 0.01f);
        float2 tileMinCornerMetres = new float2(tileCoordinate.x * TileSizeMetres - 50f, tileCoordinate.y * TileSizeMetres - 50f);
        for (int sampleZ = 0; sampleZ < samplesPerSide; sampleZ++)
        {
            for (int sampleX = 0; sampleX < samplesPerSide; sampleX++)
            {
                int edgeDistance = math.min(math.min(sampleX, sampleZ), math.min(samplesPerSide - 1 - sampleX, samplesPerSide - 1 - sampleZ));
                float window;
                if (bandSamples <= 0)
                {
                    window = edgeDistance > 0 ? 1f : 0f;
                }
                else
                {
                    window = math.smoothstep(0f, 1f, math.saturate(edgeDistance / (float)bandSamples));
                }
                if (window <= 0f)
                {
                    continue;
                }
                float2 worldMetres = tileMinCornerMetres + new float2(sampleX, sampleZ);
                float relief = noise.snoise(worldMetres * ReliefWorldMetreFrequency + noiseOffset);
                heights[sampleZ * samplesPerSide + sampleX] += relief * amplitudeMetres * window;
            }
        }
    }

    public static void CopyNeighbourSeam(float[] heights, float[] neighbourHeights, int samplesPerSide, Vector2Int directionToNeighbour)
    {
        if (heights == null || neighbourHeights == null || samplesPerSide <= 0)
        {
            return;
        }
        int expectedLength = samplesPerSide * samplesPerSide;
        if (heights.Length != expectedLength || neighbourHeights.Length != expectedLength)
        {
            return;
        }
        int last = samplesPerSide - 1;
        for (int along = 0; along < samplesPerSide; along++)
        {
            if (directionToNeighbour == Vector2Int.right)
            {
                heights[along * samplesPerSide + last] = neighbourHeights[along * samplesPerSide];
            }
            else if (directionToNeighbour == Vector2Int.left)
            {
                heights[along * samplesPerSide] = neighbourHeights[along * samplesPerSide + last];
            }
            else if (directionToNeighbour == Vector2Int.up)
            {
                heights[last * samplesPerSide + along] = neighbourHeights[along];
            }
            else if (directionToNeighbour == Vector2Int.down)
            {
                heights[along] = neighbourHeights[last * samplesPerSide + along];
            }
        }
    }
}

public static class TerrainWorldMapAssets
{
    public static string MapPathOfTheOpenWorld { get { return TerrainTileAssets.TileFolderOfTheOpenWorld + "/WorldMap.asset"; } }

    public static TerrainWorldMap LoadOfTheOpenWorld()
    {
        return AssetDatabase.LoadAssetAtPath<TerrainWorldMap>(MapPathOfTheOpenWorld);
    }

    public static TerrainWorldMap LoadOrCreateOfTheOpenWorld()
    {
        TerrainWorldMap existing = LoadOfTheOpenWorld();
        if (existing != null)
        {
            return existing;
        }
        EnsureFolderExists(TerrainTileAssets.TileFolderOfTheOpenWorld);
        TerrainWorldMap created = ScriptableObject.CreateInstance<TerrainWorldMap>();
        AssetDatabase.CreateAsset(created, MapPathOfTheOpenWorld);
        AssetDatabase.SaveAssets();
        return created;
    }

    public static void RefreshBiomeOverrides()
    {
        TerrainWorldMap map = LoadOfTheOpenWorld();
        TerrainBiomeLookup.WorldMapBiomeOverrides = map == null || map.cells.Count == 0 ? null : TerrainWorldMapLogic.BuildBiomeOverrides(map);
    }

    [InitializeOnLoadMethod]
    static void HookBiomeOverrideRefresh()
    {
        EditorApplication.projectChanged -= RefreshBiomeOverridesSafely;
        EditorApplication.projectChanged += RefreshBiomeOverridesSafely;
        UnityEditor.SceneManagement.EditorSceneManager.sceneOpened -= RefreshBiomeOverridesOnSceneOpened;
        UnityEditor.SceneManagement.EditorSceneManager.sceneOpened += RefreshBiomeOverridesOnSceneOpened;
        EditorApplication.delayCall += RefreshBiomeOverridesSafely;
    }

    static void RefreshBiomeOverridesOnSceneOpened(UnityEngine.SceneManagement.Scene scene, UnityEditor.SceneManagement.OpenSceneMode mode)
    {
        RefreshBiomeOverridesSafely();
    }

    static void RefreshBiomeOverridesSafely()
    {
        try
        {
            RefreshBiomeOverrides();
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
        }
    }

    static void EnsureFolderExists(string folderPath)
    {
        if (AssetDatabase.IsValidFolder(folderPath))
        {
            return;
        }
        int lastSlash = folderPath.LastIndexOf('/');
        if (lastSlash <= 0)
        {
            return;
        }
        string parentFolder = folderPath.Substring(0, lastSlash);
        EnsureFolderExists(parentFolder);
        AssetDatabase.CreateFolder(parentFolder, folderPath.Substring(lastSlash + 1));
    }
}
#endif
