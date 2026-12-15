#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Scatters a tile biome by biome, each biome only on the ground it owns.
public static class TerrainBiomeScatter
{
    private const string ScatterChildName = "Scatter";
    private const int SeedPerBiome = 7919;
    private const int SeedPerPass = 104729;
    private const float ClusterNoiseScalePerMetre = 0.04f;
    private const float ClusterThresholdAtZeroStrength = 0.2f;
    private const float ClusterThresholdAtFullStrength = 0.7f;

    public static int Generate(TerrainTile tile, TerrainGenerationProfile profile, int seed)
    {
        if (tile == null || profile == null || profile.biomes == null || profile.biomes.Count == 0)
        {
            return 0;
        }

        Transform scatterParent = GetOrCreateScatterParent(tile);
        TerrainScatterGenerator.ClearUnlocked(scatterParent);
        TerrainTileSampler tileSampler = new TerrainTileSampler(tile);
        Rect rect = tileSampler.WorldRect;
        int tileSeed = TerrainDecalScatterer.SeedFor(seed, tile.tileCoordinate);

        int created = 0;
        for (int biomeIndex = 0; biomeIndex < profile.biomes.Count; biomeIndex++)
        {
            TerrainBiome biome = profile.biomes[biomeIndex];
            if (biome == null)
            {
                continue;
            }

            int biomeSeed = tileSeed + biomeIndex * SeedPerBiome;
            if (biome.scatterSet != null && biome.scatterSetDensityScale > 0f)
            {
                TerrainScatterSet scaledSet = ScaledCopy(biome.scatterSet, biome.scatterSetDensityScale);
                created += ScatterPass(scatterParent, scaledSet, tileSampler, profile, biome, false, rect, biomeSeed);
                Object.DestroyImmediate(scaledSet);
            }

            if (biome.spawnables == null || biome.spawnables.Count == 0)
            {
                continue;
            }

            TerrainScatterSet spawnableSet = BuildSetFromSpawnables(biome.spawnables, false);
            created += ScatterPass(scatterParent, spawnableSet, tileSampler, profile, biome, false, rect, biomeSeed + SeedPerPass);
            Object.DestroyImmediate(spawnableSet);

            TerrainScatterSet special1Set = BuildSetFromSpawnables(biome.spawnables, true);
            if (special1Set.rules.Count > 0)
            {
                created += ScatterPass(scatterParent, special1Set, tileSampler, profile, biome, true, rect, biomeSeed + 2 * SeedPerPass);
            }
            Object.DestroyImmediate(special1Set);
        }

        EditorSceneManager.MarkSceneDirty(tile.gameObject.scene);
        return created;
    }

    public static TerrainScatterSet ScatterSetFromSpawnables(IReadOnlyList<TerrainBiomeSpawnable> spawnables)
    {
        return BuildSetFromSpawnables(spawnables, false);
    }

    public static TerrainScatterSet ScaledCopy(TerrainScatterSet set, float densityScale)
    {
        TerrainScatterSet copy = ScriptableObject.CreateInstance<TerrainScatterSet>();
        if (set == null || set.rules == null)
        {
            return copy;
        }
        for (int ruleIndex = 0; ruleIndex < set.rules.Count; ruleIndex++)
        {
            TerrainScatterRuleData rule = set.rules[ruleIndex];
            rule.densityPer100SquareMetres *= densityScale;
            copy.rules.Add(rule);
        }
        return copy;
    }

    private static int ScatterPass(
        Transform scatterParent,
        TerrainScatterSet set,
        TerrainTileSampler tileSampler,
        TerrainGenerationProfile profile,
        TerrainBiome biome,
        bool reportSpecial1AsGrass,
        Rect rect,
        int passSeed)
    {
        TerrainBiomeRestrictedSampler restricted = new TerrainBiomeRestrictedSampler(tileSampler, profile.biomes, profile.seed, biome, reportSpecial1AsGrass);
        return TerrainScatterGenerator.GenerateWithSampler(scatterParent, set, WithSeaFilter(restricted, profile), rect, passSeed);
    }

    // Only the big world turns the coast on; its sea level is the one TerrainWorldAuthoring later bakes into TerrainWorldBounds.
    public static float? SeaLevelMetresOf(TerrainGenerationProfile profile)
    {
        if (profile == null || !profile.coastFalloff.enabled)
        {
            return null;
        }
        return profile.coastFalloff.seaLevelMetres;
    }

    public static ITerrainScatterSampler WithSeaFilter(ITerrainScatterSampler inner, TerrainGenerationProfile profile)
    {
        float? seaLevelMetres = SeaLevelMetresOf(profile);
        return seaLevelMetres.HasValue ? new TerrainAboveSeaLevelSampler(inner, seaLevelMetres.Value) : inner;
    }

    // special1Only = the Special1 pass: only spawnables listing Special1, standing on grass-as-Special1 only.
    // The normal pass skips Special1 entirely, so a spawnable listing Special1 and Forest is split across both passes.
    private static TerrainScatterSet BuildSetFromSpawnables(IReadOnlyList<TerrainBiomeSpawnable> spawnables, bool special1Only)
    {
        TerrainScatterSet set = ScriptableObject.CreateInstance<TerrainScatterSet>();
        if (spawnables == null)
        {
            return set;
        }
        for (int spawnableIndex = 0; spawnableIndex < spawnables.Count; spawnableIndex++)
        {
            TerrainBiomeSpawnable spawnable = spawnables[spawnableIndex];
            if (spawnable.prefab == null)
            {
                continue;
            }
            bool listsSpecial1 = ListsLayer(spawnable.allowedLayers, TerrainSplatLayer.Special1);
            if (special1Only && !listsSpecial1)
            {
                continue;
            }

            TerrainScatterRuleData rule = TerrainScatterSet.CreateRule(spawnable.prefab.name);
            rule.prefabs.Add(new TerrainScatterPrefab { prefab = spawnable.prefab, weight = 1f });
            rule.densityPer100SquareMetres = spawnable.densityPerHectare / 100f;
            rule.minSpacingMetres = spawnable.minSpacingMetres;

            bool anyLayerListed = spawnable.allowedLayers != null && spawnable.allowedLayers.Length > 0;
            if (special1Only)
            {
                rule.onDirt = 0f;
                rule.onGrass = 1f;
                rule.onForest = 0f;
                rule.onStone = 0f;
            }
            else if (!anyLayerListed)
            {
                rule.onDirt = 1f;
                rule.onGrass = 1f;
                rule.onForest = 1f;
                rule.onStone = 1f;
            }
            else
            {
                rule.onDirt = ListsLayer(spawnable.allowedLayers, TerrainSplatLayer.Dirt) ? 1f : 0f;
                rule.onGrass = ListsLayer(spawnable.allowedLayers, TerrainSplatLayer.Grass) ? 1f : 0f;
                rule.onForest = ListsLayer(spawnable.allowedLayers, TerrainSplatLayer.Forest) ? 1f : 0f;
                rule.onStone = ListsLayer(spawnable.allowedLayers, TerrainSplatLayer.Stone) ? 1f : 0f;
            }

            // The planner fixes the placement count and retries rejected candidates, so pockets keep the average density
            // without compensation; strength 1 rejects ~70% of noise (threshold 0.7) on a ~25 m pocket scale.
            if (spawnable.clusterStrength01 > 0f)
            {
                rule.clusterNoiseScale = ClusterNoiseScalePerMetre;
                rule.clusterThreshold = Mathf.Lerp(ClusterThresholdAtZeroStrength, ClusterThresholdAtFullStrength, Mathf.Clamp01(spawnable.clusterStrength01));
            }
            set.rules.Add(rule);
        }
        return set;
    }

    private static bool ListsLayer(TerrainSplatLayer[] layers, TerrainSplatLayer layer)
    {
        if (layers == null)
        {
            return false;
        }
        for (int layerIndex = 0; layerIndex < layers.Length; layerIndex++)
        {
            if (layers[layerIndex] == layer)
            {
                return true;
            }
        }
        return false;
    }

    private static Transform GetOrCreateScatterParent(TerrainTile tile)
    {
        Transform existing = tile.transform.Find(ScatterChildName);
        if (existing != null)
        {
            return existing;
        }
        GameObject created = new GameObject(ScatterChildName);
        created.transform.SetParent(tile.transform, false);
        Undo.RegisterCreatedObjectUndo(created, "Create scatter parent");
        return created.transform;
    }
}

// Blocks every point another biome owns; the lookup uses the profile seed so it agrees with the painted ground.
public sealed class TerrainBiomeRestrictedSampler : ITerrainScatterSampler
{
    private readonly ITerrainScatterSampler inner;
    private readonly IReadOnlyList<TerrainBiome> biomes;
    private readonly int profileSeed;
    private readonly TerrainBiome biome;
    private readonly bool reportSpecial1AsGrass;

    public TerrainBiomeRestrictedSampler(ITerrainScatterSampler inner, IReadOnlyList<TerrainBiome> biomes, int profileSeed, TerrainBiome biome, bool reportSpecial1AsGrass)
    {
        this.inner = inner;
        this.biomes = biomes;
        this.profileSeed = profileSeed;
        this.biome = biome;
        this.reportSpecial1AsGrass = reportSpecial1AsGrass;
    }

    public float HeightAt(float worldX, float worldZ)
    {
        return inner.HeightAt(worldX, worldZ);
    }

    public Vector3 NormalAt(float worldX, float worldZ)
    {
        return inner.NormalAt(worldX, worldZ);
    }

    public bool TryGetBiome(float worldX, float worldZ, out float dirt, out float grass, out float forest, out float stone)
    {
        TerrainBiome owner = TerrainBiomeLookup.BiomeAt(biomes, profileSeed, new Vector2(worldX, worldZ)).biome;
        if (!ReferenceEquals(owner, biome))
        {
            dirt = 0f;
            grass = 0f;
            forest = 0f;
            stone = 0f;
            return false;
        }

        TerrainTileSampler tileSampler = inner as TerrainTileSampler;
        if (reportSpecial1AsGrass && tileSampler != null)
        {
            bool inside = tileSampler.TryGetBiome(worldX, worldZ, out dirt, out grass, out forest, out stone, out float special1);
            dirt = 0f;
            grass = special1;
            forest = 0f;
            stone = 0f;
            return inside;
        }
        return inner.TryGetBiome(worldX, worldZ, out dirt, out grass, out forest, out stone);
    }
}

// Blocks every point whose ground lies under the sea sheet, so nothing is planted in the shallow sea (Q-TREE).
public sealed class TerrainAboveSeaLevelSampler : ITerrainScatterSampler
{
    private readonly ITerrainScatterSampler inner;
    private readonly float seaLevelMetres;

    public TerrainAboveSeaLevelSampler(ITerrainScatterSampler inner, float seaLevelMetres)
    {
        this.inner = inner;
        this.seaLevelMetres = seaLevelMetres;
    }

    public float HeightAt(float worldX, float worldZ)
    {
        return inner.HeightAt(worldX, worldZ);
    }

    public Vector3 NormalAt(float worldX, float worldZ)
    {
        return inner.NormalAt(worldX, worldZ);
    }

    public bool TryGetBiome(float worldX, float worldZ, out float dirt, out float grass, out float forest, out float stone)
    {
        if (TerrainNavCellRules.IsUnderSea(inner.HeightAt(worldX, worldZ) + TerrainTileData.GroundTopHeightMetres, seaLevelMetres))
        {
            dirt = 0f;
            grass = 0f;
            forest = 0f;
            stone = 0f;
            return false;
        }
        return inner.TryGetBiome(worldX, worldZ, out dirt, out grass, out forest, out stone);
    }
}
#endif
