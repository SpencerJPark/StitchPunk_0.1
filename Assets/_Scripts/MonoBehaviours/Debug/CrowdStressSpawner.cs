#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;
using UnityEngine;
using UnityEngine.InputSystem;

// Answers "how many characters can this handle" from a development build: the [ key clones a batch of citizens around the player,
// and the frame times measured at each crowd size go to persistentDataPath/perf/crowd_<date>.tsv.
// The clones copy one baked citizen, so they share its home and tend to walk to the same place and bunch up.
public class CrowdStressSpawner : MonoBehaviour
{
    private const Key SpawnKey = Key.LeftBracket;
    public const int UnitsPerBatch = 250;
    private const int UnitsPerGridRow = 25;
    private const float MetresBetweenUnits = 1.5f;
    private const float MetresInFrontOfPlayer = 6f;
    // Spawning itself and the first seconds of pathfinding are not the steady cost of a crowd.
    private const float SecondsToSettleAfterASpawn = 6f;
    private const float SixtyFpsBudgetWithToleranceMs = 18.2f;

    private const int SpreadCellsPerSide = 45;
    private const int SpreadCellCount = SpreadCellsPerSide * SpreadCellsPerSide;
    private const int SpreadCellStride = 977;
    private const float SpreadMetresBetweenUnits = 2.7f;
    private static readonly bool UseSpreadLayout = CommandLineAsksForSpreadLayout();

    private class CrowdSizeSamples
    {
        public int clonedUnits;
        public readonly List<float> frameMilliseconds = new List<float>();
    }

    private static CrowdStressSpawner installedInstance;

    public static CrowdStressSpawner Installed => installedInstance;

    private readonly List<CrowdSizeSamples> samplesByCrowdSize = new List<CrowdSizeSamples>();
    private readonly List<float> sortedScratch = new List<float>();
    private CrowdSizeSamples currentSamples;
    private string outputPath;
    private float recordingResumesAtRealtime;
    private float smoothedFrameMilliseconds;
    private string lastSpawnMessage = "";

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        if (installedInstance != null)
            return;

        GameObject host = new GameObject("CrowdStressSpawner");
        DontDestroyOnLoad(host);
        installedInstance = host.AddComponent<CrowdStressSpawner>();
    }

    private void Awake()
    {
        string folder = Path.Combine(Application.persistentDataPath, PlayerBuildFrameTimeRecorder.OutputFolderName);
        outputPath = Path.Combine(folder, "crowd_" + DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss", CultureInfo.InvariantCulture) + ".tsv");
    }

    private void OnDestroy()
    {
        if (installedInstance == this)
            installedInstance = null;
        WriteTable();
    }

    private void OnApplicationQuit()
    {
        WriteTable();
    }

    private void Update()
    {
        if (Keyboard.current != null && Keyboard.current[SpawnKey].wasPressedThisFrame)
            SpawnOneBatchAroundThePlayer();

        if (currentSamples == null)
            return;

        float frameMilliseconds = Time.unscaledDeltaTime * 1000f;
        smoothedFrameMilliseconds = smoothedFrameMilliseconds <= 0f ? frameMilliseconds : Mathf.Lerp(smoothedFrameMilliseconds, frameMilliseconds, 0.05f);
        if (Time.realtimeSinceStartup >= recordingResumesAtRealtime)
            currentSamples.frameMilliseconds.Add(frameMilliseconds);
    }

    private void OnGUI()
    {
        if (currentSamples == null)
            return;

        string label = "Crowd test: " + currentSamples.clonedUnits + " cloned units | " + smoothedFrameMilliseconds.ToString("F1", CultureInfo.InvariantCulture) + " ms | [ adds " + UnitsPerBatch + lastSpawnMessage;
        GUI.Label(new Rect(20f, Screen.height - 90f, 900f, 24f), label);
    }

    public void SpawnOneBatchAroundThePlayer()
    {
        World world = World.DefaultGameObjectInjectionWorld;
        if (world == null || !world.IsCreated)
            return;

        EntityManager entityManager = world.EntityManager;
        using EntityQuery playerQuery = entityManager.CreateEntityQuery(ComponentType.ReadOnly<Player>(), ComponentType.ReadOnly<LocalTransform>());
        // Guards are excluded: copies of a bandit-camp guard all pile onto one post, and every ground ray then wades through
        // dozens of unit capsules. That made the 1,000-unit benchmark read ~2 ms slow in December 2026 (ledger entry 31).
        using EntityQuery citizenQuery = entityManager.CreateEntityQuery(new EntityQueryDesc
        {
            All = new[] { ComponentType.ReadOnly<Unit>(), ComponentType.ReadOnly<Citizen>(), ComponentType.ReadOnly<LocalTransform>() },
            None = new[] { ComponentType.ReadOnly<Player>(), ComponentType.ReadOnly<GuardPost>() },
        });
        using EntityQuery heightFieldQuery = entityManager.CreateEntityQuery(ComponentType.ReadOnly<TerrainTileHeightField>());

        if (playerQuery.IsEmpty || citizenQuery.IsEmpty)
        {
            lastSpawnMessage = " | no citizen in the scene to copy";
            return;
        }

        using NativeArray<LocalTransform> playerTransforms = playerQuery.ToComponentDataArray<LocalTransform>(Allocator.Temp);
        using NativeArray<Entity> citizens = citizenQuery.ToEntityArray(Allocator.Temp);
        using NativeArray<TerrainTileHeightField> loadedTileHeightFields = heightFieldQuery.ToComponentDataArray<TerrainTileHeightField>(Allocator.Temp);
        Entity citizenToCopy = FirstLivingUnit(entityManager, citizens);
        float3 playerPosition = playerTransforms[0].Position;
        int unitsAlreadyCloned = currentSamples == null ? 0 : currentSamples.clonedUnits;

        for (int batchIndex = 0; batchIndex < UnitsPerBatch; batchIndex++)
        {
            int gridIndex = unitsAlreadyCloned + batchIndex;
            float3 position = UseSpreadLayout
                ? playerPosition + SpreadOffsetForCloneNumber(gridIndex)
                : playerPosition + new float3(
                    (gridIndex % UnitsPerGridRow - UnitsPerGridRow * 0.5f) * MetresBetweenUnits,
                    0f,
                    MetresInFrontOfPlayer + (gridIndex / UnitsPerGridRow) * MetresBetweenUnits);
            if (TerrainHeightSampler.TrySampleGroundHeight(in loadedTileHeightFields, position, out float groundHeight))
                position.y = groundHeight + 0.05f;

            Entity clone = entityManager.Instantiate(citizenToCopy);
            LocalTransform cloneTransform = entityManager.GetComponentData<LocalTransform>(clone);
            cloneTransform.Position = position;
            entityManager.SetComponentData(clone, cloneTransform);
        }

        currentSamples = new CrowdSizeSamples { clonedUnits = unitsAlreadyCloned + UnitsPerBatch };
        samplesByCrowdSize.Add(currentSamples);
        recordingResumesAtRealtime = Time.realtimeSinceStartup + SecondsToSettleAfterASpawn;
        lastSpawnMessage = "";
        WriteTable();
    }

    // A stride coprime with the cell count visits every cell once while scattering early clones across the whole square.
    private static float3 SpreadOffsetForCloneNumber(int cloneNumber)
    {
        int cellIndex = (int)((long)cloneNumber * SpreadCellStride % SpreadCellCount);
        float halfSideInCells = (SpreadCellsPerSide - 1) * 0.5f;
        return new float3(
            (cellIndex % SpreadCellsPerSide - halfSideInCells) * SpreadMetresBetweenUnits,
            0f,
            (cellIndex / SpreadCellsPerSide - halfSideInCells) * SpreadMetresBetweenUnits);
    }

    private static bool CommandLineAsksForSpreadLayout()
    {
        string[] arguments = Environment.GetCommandLineArgs();
        for (int argumentIndex = 0; argumentIndex < arguments.Length - 1; argumentIndex++)
        {
            if (arguments[argumentIndex] == "-benchmark-crowd" && arguments[argumentIndex + 1] == "spread")
                return true;
        }
        return false;
    }

    private static Entity FirstLivingUnit(EntityManager entityManager, NativeArray<Entity> units)
    {
        for (int unitIndex = 0; unitIndex < units.Length; unitIndex++)
        {
            Entity unit = units[unitIndex];
            if (entityManager.HasComponent<Dead>(unit) && entityManager.IsComponentEnabled<Dead>(unit))
                continue;
            return unit;
        }
        return units[0];
    }

    private void WriteTable()
    {
        if (samplesByCrowdSize.Count == 0)
            return;

        StringBuilder table = new StringBuilder();
        table.Append("# ").Append(Application.isEditor ? "editor" : "development build");
        table.Append(" | ").Append(Screen.width).Append('x').Append(Screen.height);
        table.Append(" | quality ").Append(QualitySettings.names[QualitySettings.GetQualityLevel()]);
        table.Append(" | job workers ").Append(Unity.Jobs.LowLevel.Unsafe.JobsUtility.JobWorkerCount);
        table.Append(" | ").Append(SystemInfo.processorType);
        if (UseSpreadLayout)
            table.Append(" | layout spread");
        table.Append('\n');
        table.Append("cloned_units\tframes\tmedian_ms\tp95_ms\tworst_ms\tpercent_missing_60\n");
        for (int sizeIndex = 0; sizeIndex < samplesByCrowdSize.Count; sizeIndex++)
            AppendCrowdSizeRow(table, samplesByCrowdSize[sizeIndex]);

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(outputPath));
            File.WriteAllText(outputPath, table.ToString());
        }
        catch (IOException exception)
        {
            Debug.LogWarning("[CrowdStressSpawner] Could not write " + outputPath + ": " + exception.Message);
        }
    }

    private void AppendCrowdSizeRow(StringBuilder table, CrowdSizeSamples samples)
    {
        int frameCount = samples.frameMilliseconds.Count;
        table.Append(samples.clonedUnits).Append('\t').Append(frameCount).Append('\t');
        if (frameCount == 0)
        {
            table.Append("-\t-\t-\t-\n");
            return;
        }

        sortedScratch.Clear();
        sortedScratch.AddRange(samples.frameMilliseconds);
        sortedScratch.Sort();
        int framesMissingSixty = 0;
        for (int frameIndex = 0; frameIndex < frameCount; frameIndex++)
        {
            if (sortedScratch[frameIndex] > SixtyFpsBudgetWithToleranceMs)
                framesMissingSixty++;
        }

        table.Append(Fixed(sortedScratch[frameCount / 2], 2)).Append('\t');
        table.Append(Fixed(sortedScratch[Mathf.Min(frameCount - 1, (int)(frameCount * 0.95f))], 2)).Append('\t');
        table.Append(Fixed(sortedScratch[frameCount - 1], 2)).Append('\t');
        table.Append(Fixed(100f * framesMissingSixty / frameCount, 1)).Append('\n');
    }

    private static string Fixed(float value, int decimals)
    {
        return value.ToString("F" + decimals, CultureInfo.InvariantCulture);
    }
}
#endif
