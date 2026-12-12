#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

// One small throwaway world per biome test; every build deletes and rewrites the _BiomeTest paths, never any other target.
public static class TerrainBiomeTestWorld
{
    public const string ScenePath = "Assets/Scenes/Sandbox/_BiomeTest.unity";
    public const string TileFolder = "Assets/Terrain/_BiomeTest";
    public const string SubScenePath = "Assets/Scenes/SubScenes/_BiomeTest_Sub.unity";
    public const string SubSceneName = "_BiomeTest_Sub";
    public const int TilesPerSide = 3;

    const string SessionKeyPrefix = "TerrainBiomeTestWorld.";
    const string BuiltBiomePathKey = SessionKeyPrefix + "BuiltBiomePath";
    const string BuiltBiomeHashKey = SessionKeyPrefix + "BuiltBiomeHash";
    const string LastSeedKey = SessionKeyPrefix + "LastSeed";
    const string RequiredPathMarker = "_BiomeTest";
    const int DefaultSeed = 1;
    const int SeedModulus = 10000000;

    public static readonly TerrainTestWorldBuilder.TerrainWorldBuildTarget Target = new TerrainTestWorldBuilder.TerrainWorldBuildTarget
    {
        scenePath = ScenePath,
        tileFolder = TileFolder,
        subSceneName = SubSceneName,
        subScenePath = SubScenePath,
        progressTitle = "Build Biome Test"
    };

    public static int LastSeed
    {
        get { return SessionState.GetInt(LastSeedKey, DefaultSeed); }
    }

    public static int RerollSeed()
    {
        long previousSeed = LastSeed;
        int nextSeed = (int)((previousSeed * 1664525L + 1013904223L) % SeedModulus);
        if (nextSeed == (int)previousSeed) nextSeed = (nextSeed + 1) % SeedModulus;
        SessionState.SetInt(LastSeedKey, nextSeed);
        return nextSeed;
    }

    public static bool CanBuildNow(out string refusalMessage)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling)
        {
            refusalMessage = "Leave Play mode first.";
            return false;
        }
        for (int sceneIndex = 0; sceneIndex < SceneManager.sceneCount; sceneIndex++)
        {
            if (SceneManager.GetSceneAt(sceneIndex).isDirty)
            {
                refusalMessage = "Save your scene first.";
                return false;
            }
        }
        refusalMessage = "";
        return true;
    }

    public static string Build(TerrainBiome biome, int seed)
    {
        string refusalMessage;
        if (!CanBuildNow(out refusalMessage)) return refusalMessage;
        if (biome == null) return "No biome selected.";
        if (!IsUnderBiomeTestPath(Target.scenePath) || !IsUnderBiomeTestPath(Target.tileFolder) || !IsUnderBiomeTestPath(Target.subScenePath))
            return "Refused: the biome test target is not under a _BiomeTest path.";

        SessionState.SetInt(LastSeedKey, seed);
        string report;
        try
        {
            report = TerrainRandomWorldBuilder.BuildWorldOfBiomes(Target, TilesPerSide, seed, new List<TerrainBiome> { biome });
        }
        finally
        {
            EditorUtility.ClearProgressBar();
        }
        Debug.Log("[Terrain] Biome test: " + report);

        SessionState.SetString(BuiltBiomePathKey, AssetDatabase.GetAssetPath(biome));
        SessionState.SetInt(BuiltBiomeHashKey, ComputeBiomeStateHash(biome));
        FrameBuiltArea();
        return "";
    }

    public static bool HasBuiltTest(TerrainBiome biome)
    {
        if (biome == null) return false;
        return SessionState.GetString(BuiltBiomePathKey, "") == AssetDatabase.GetAssetPath(biome);
    }

    public static bool IsOutOfDate(TerrainBiome biome)
    {
        if (!HasBuiltTest(biome)) return true;
        return SessionState.GetInt(BuiltBiomeHashKey, 0) != ComputeBiomeStateHash(biome);
    }

    static bool IsUnderBiomeTestPath(string path)
    {
        return !string.IsNullOrEmpty(path) && path.Contains(RequiredPathMarker);
    }

    static int ComputeBiomeStateHash(TerrainBiome biome)
    {
        string paletteAssetPath = biome.palette != null ? AssetDatabase.GetAssetPath(biome.palette) : "";
        return (EditorJsonUtility.ToJson(biome) + "|" + paletteAssetPath).GetHashCode();
    }

    static void FrameBuiltArea()
    {
        SceneView sceneView = SceneView.lastActiveSceneView;
        if (sceneView == null) return;
        float size = TilesPerSide * TerrainTileData.TileSizeMetres;
        sceneView.Frame(new Bounds(Vector3.zero, new Vector3(size, 20f, size)), false);
    }
}
#endif
