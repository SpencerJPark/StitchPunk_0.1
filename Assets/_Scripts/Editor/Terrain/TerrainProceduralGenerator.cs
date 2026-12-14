#if UNITY_EDITOR
using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;

// Pure function of (profile, world position). Noise is sampled in world coordinates so neighbouring
// tiles agree exactly on their shared edge; never read a neighbour tile from here.
public static class TerrainProceduralGenerator
{
    public static bool UseParallelRows = true;

    [System.ThreadStatic] private static AnimationCurve threadHeightRemapClone;
    [System.ThreadStatic] private static AnimationCurve threadMountainProfileClone;

    private static float EvaluateHeightRemap(TerrainGenerationProfile profile, float normalised)
    {
        if (profile.heightRemap == null) return normalised;
        AnimationCurve curve = threadHeightRemapClone != null ? threadHeightRemapClone : profile.heightRemap;
        return curve.Evaluate(normalised);
    }

    private static float EvaluateMountainProfile(TerrainGenerationProfile profile, float closeness)
    {
        if (profile.mountainProfile == null) return closeness;
        AnimationCurve curve = threadMountainProfileClone != null ? threadMountainProfileClone : profile.mountainProfile;
        return curve.Evaluate(closeness);
    }

    private static AnimationCurve CloneCurve(AnimationCurve source)
    {
        if (source == null) return null;
        AnimationCurve clone = new AnimationCurve(source.keys);
        clone.preWrapMode = source.preWrapMode;
        clone.postWrapMode = source.postWrapMode;
        return clone;
    }

    // AnimationCurve.Evaluate keeps an internal cache and is not thread-safe, so each partition evaluates its own clones.
    private static void ForEachRow(TerrainGenerationProfile profile, int firstRow, int rowEndExclusive, System.Action<int> rowBody)
    {
        if (!UseParallelRows)
        {
            for (int rowIndex = firstRow; rowIndex < rowEndExclusive; rowIndex++) rowBody(rowIndex);
            return;
        }

        int partitionCount = Mathf.Clamp(System.Environment.ProcessorCount, 1, 16);
        AnimationCurve[] heightRemapClones = new AnimationCurve[partitionCount];
        AnimationCurve[] mountainProfileClones = new AnimationCurve[partitionCount];
        for (int partitionIndex = 0; partitionIndex < partitionCount; partitionIndex++)
        {
            heightRemapClones[partitionIndex] = CloneCurve(profile.heightRemap);
            mountainProfileClones[partitionIndex] = CloneCurve(profile.mountainProfile);
        }

        System.Threading.Tasks.Parallel.For(0, partitionCount, (int partitionIndex) =>
        {
            threadHeightRemapClone = heightRemapClones[partitionIndex];
            threadMountainProfileClone = mountainProfileClones[partitionIndex];
            try
            {
                for (int rowIndex = firstRow + partitionIndex; rowIndex < rowEndExclusive; rowIndex += partitionCount) rowBody(rowIndex);
            }
            finally
            {
                threadHeightRemapClone = null;
                threadMountainProfileClone = null;
            }
        });
    }

    private const int SamplesPerSide = TerrainTileData.HeightSamplesPerSide;
    private const float TileSizeMetres = TerrainTileData.TileSizeMetres;

    public static float AnalyticHeightAt(TerrainGenerationProfile profile, float worldX, float worldZ)
    {
        float2 seedOffset = CreateSeedOffset(profile.seed);
        float2 worldPosition = new float2(worldX, worldZ);


        float noiseSum = 0f;
        float maxAmplitude = 0f;
        for (int layerIndex = 0; layerIndex < profile.heightLayers.Count; layerIndex++)
        {
            TerrainHeightLayer layer = profile.heightLayers[layerIndex];
            float frequency = layer.frequencyPerMetre;
            float amplitude = layer.amplitudeMetres;
            for (int octave = 0; octave < layer.octaves; octave++)
            {
                float octaveNoise = noise.snoise(worldPosition * frequency + seedOffset);
                noiseSum += octaveNoise * amplitude;
                maxAmplitude += Mathf.Abs(amplitude);
                frequency *= layer.lacunarity;
                amplitude *= layer.gain;
            }
        }

        float noiseHeight = 0f;
        if (maxAmplitude > 0f)
        {
            float normalised = Mathf.Clamp01(noiseSum / (2f * maxAmplitude) + 0.5f);
            float remapped = EvaluateHeightRemap(profile, normalised);
            noiseHeight = (remapped - 0.5f) * 2f * maxAmplitude;
        }

        float height = profile.baseHeightMetres + noiseHeight + profile.landLiftMetres;

        if (profile.mountainRadiusMetres > 0f)
        {
            float distanceToCentre = Vector2.Distance(new Vector2(worldX, worldZ), profile.mountainCentreWorld);
            if (distanceToCentre < profile.mountainRadiusMetres)
            {
                float closeness = 1f - distanceToCentre / profile.mountainRadiusMetres;
                float profileValue = EvaluateMountainProfile(profile, closeness);
                height += profile.mountainHeightMetres * profileValue;
            }
        }

        if (profile.mountains != null)
        {
            Vector2 worldPoint = new Vector2(worldX, worldZ);
            float tallestContribution = 0f;
            for (int mountainIndex = 0; mountainIndex < profile.mountains.Count; mountainIndex++)
            {
                TerrainMountainFeature mountain = profile.mountains[mountainIndex];
                if (mountain.radiusMetres <= 0f) continue;

                float distanceToFeature = DistanceToSegment(worldPoint, mountain.startWorld, mountain.endWorld);
                if (distanceToFeature >= mountain.radiusMetres) continue;

                float closeness = 1f - distanceToFeature / mountain.radiusMetres;
                float profileValue = EvaluateMountainProfile(profile, closeness);
                tallestContribution = Mathf.Max(tallestContribution, mountain.heightMetres * profileValue);
            }
            height += tallestContribution;
        }

        height = Mathf.Max(height, profile.flattenBelowMetres);

        // After the mountains and the sea floor clamp, so a flat area wins over both inside its radius.
        if (profile.flatAreas != null)
        {
            Vector2 worldPoint = new Vector2(worldX, worldZ);
            for (int areaIndex = 0; areaIndex < profile.flatAreas.Count; areaIndex++)
            {
                TerrainFlatArea flatArea = profile.flatAreas[areaIndex];
                float distanceToCentre = Vector2.Distance(worldPoint, flatArea.centreWorld);
                float weight;
                if (flatArea.blendEndRadiusMetres <= flatArea.flatRadiusMetres)
                    weight = distanceToCentre <= flatArea.flatRadiusMetres ? 0f : 1f;
                else
                    weight = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(flatArea.flatRadiusMetres, flatArea.blendEndRadiusMetres, distanceToCentre));
                height = Mathf.Lerp(flatArea.heightMetres, height, weight);
            }
        }

        // After the flat areas so the coast wins over a flat area near the edge; before the valleys so a river still cuts its bed down to the sea.
        height = ApplyCoastFalloff(profile, worldX, worldZ, height);
        height = ApplyHorizonRidge(profile, worldX, worldZ, height);

        // After the flat areas: a valley's bed was measured on the finished ground, and a flat area's blend applied over it would tilt the bed uphill.
        if (profile.riverValleys != null)
        {
            for (int valleyIndex = 0; valleyIndex < profile.riverValleys.Count; valleyIndex++)
                height = LowerIntoRiverValley(profile.riverValleys[valleyIndex], worldX, worldZ, height);
        }

        return height;
    }

    // Not clamped: negative means the point is outside the land on that edge.
    public static float DistanceInFromEdge(TerrainGenerationProfile profile, TerrainWorldEdgeSide edge, float worldX, float worldZ)
    {
        switch (edge)
        {
            case TerrainWorldEdgeSide.South: return worldZ - profile.landMinWorld.y;
            case TerrainWorldEdgeSide.North: return profile.landMaxWorld.y - worldZ;
            case TerrainWorldEdgeSide.West: return worldX - profile.landMinWorld.x;
            default: return profile.landMaxWorld.x - worldX;
        }
    }

    public static float ApplyCoastFalloff(TerrainGenerationProfile profile, float worldX, float worldZ, float height)
    {
        TerrainCoastFalloff coast = profile.coastFalloff;
        if (!coast.enabled || coast.falloffWidthMetres <= 0f) return height;
        if (!coast.seaOnSouthEdge && !coast.seaOnEastEdge && !coast.seaOnWestEdge && !coast.seaOnNorthEdge) return height;

        float distanceFromSea = float.MaxValue;
        if (coast.seaOnSouthEdge) distanceFromSea = Mathf.Min(distanceFromSea, DistanceInFromEdge(profile, TerrainWorldEdgeSide.South, worldX, worldZ));
        if (coast.seaOnEastEdge) distanceFromSea = Mathf.Min(distanceFromSea, DistanceInFromEdge(profile, TerrainWorldEdgeSide.East, worldX, worldZ));
        if (coast.seaOnWestEdge) distanceFromSea = Mathf.Min(distanceFromSea, DistanceInFromEdge(profile, TerrainWorldEdgeSide.West, worldX, worldZ));
        if (coast.seaOnNorthEdge) distanceFromSea = Mathf.Min(distanceFromSea, DistanceInFromEdge(profile, TerrainWorldEdgeSide.North, worldX, worldZ));
        distanceFromSea = Mathf.Max(distanceFromSea, 0f);

        float weight = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(distanceFromSea / coast.falloffWidthMetres));
        float seaFloor = coast.seaLevelMetres - coast.seaFloorDepthMetres;
        // Min so a valley already under the sea floor is never raised.
        float lowered = Mathf.Min(height, Mathf.Lerp(seaFloor, height, weight));

        float offsetFromSeaLevel = lowered - coast.seaLevelMetres;
        if (coast.beachHalfHeightMetres > 0f && Mathf.Abs(offsetFromSeaLevel) < coast.beachHalfHeightMetres)
        {
            float ratio = Mathf.Abs(offsetFromSeaLevel) / coast.beachHalfHeightMetres;
            lowered = coast.seaLevelMetres + offsetFromSeaLevel * (0.35f + 0.65f * ratio * ratio);
        }
        return lowered;
    }

    public static float ApplyHorizonRidge(TerrainGenerationProfile profile, float worldX, float worldZ, float height)
    {
        TerrainHorizonRidge ridge = profile.horizonRidge;
        if (!ridge.enabled || ridge.depthTiles <= 0 || ridge.heightMetres <= 0f || ridge.wallWidthMetres <= 0f) return height;

        float depthMetres = ridge.depthTiles * TileSizeMetres;
        float inward = DistanceInFromEdge(profile, ridge.edge, worldX, worldZ);
        float rise = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((depthMetres - inward) / ridge.wallWidthMetres));

        bool edgeRunsAlongX = ridge.edge == TerrainWorldEdgeSide.North || ridge.edge == TerrainWorldEdgeSide.South;
        float alongEdge = edgeRunsAlongX ? worldX : worldZ;
        // Kept within 0.85..1 so the face stays steeper than the 45 degree nav wall limit.
        float crestVariation = 0.85f + 0.15f * (0.5f + 0.5f * noise.snoise(new float2(alongEdge * 0.008f, 17.3f) + CreateSeedOffset(profile.seed)));
        return height + ridge.heightMetres * crestVariation * rise;
    }

    private const float RiverValleyDipFillBlendMetres = 6f;

    private static float LowerIntoRiverValley(TerrainRiverValley valley, float worldX, float worldZ, float height)
    {
        List<Vector3> bedPoints = valley.bedPointsWorld;
        if (bedPoints == null || bedPoints.Count < 2 || valley.valleyHalfWidthMetres <= 0f) return height;
        if (worldX < valley.boundsMinWorld.x || worldX > valley.boundsMaxWorld.x || worldZ < valley.boundsMinWorld.y || worldZ > valley.boundsMaxWorld.y) return height;

        float nearestDistanceSquared = valley.valleyHalfWidthMetres * valley.valleyHalfWidthMetres;
        float bedHeight = 0f;
        bool insideValley = false;
        for (int pointIndex = 0; pointIndex + 1 < bedPoints.Count; pointIndex++)
        {
            Vector3 segmentStart = bedPoints[pointIndex];
            Vector3 segmentEnd = bedPoints[pointIndex + 1];
            float segmentX = segmentEnd.x - segmentStart.x;
            float segmentZ = segmentEnd.z - segmentStart.z;
            float lengthSquared = segmentX * segmentX + segmentZ * segmentZ;
            float along = lengthSquared > 1e-6f ? Mathf.Clamp01(((worldX - segmentStart.x) * segmentX + (worldZ - segmentStart.z) * segmentZ) / lengthSquared) : 0f;
            float offsetX = worldX - (segmentStart.x + segmentX * along);
            float offsetZ = worldZ - (segmentStart.z + segmentZ * along);
            float distanceSquared = offsetX * offsetX + offsetZ * offsetZ;
            if (distanceSquared >= nearestDistanceSquared) continue;
            nearestDistanceSquared = distanceSquared;
            bedHeight = Mathf.Lerp(segmentStart.y, segmentEnd.y, along);
            insideValley = true;
        }
        if (!insideValley) return height;

        float distance = Mathf.Sqrt(nearestDistanceSquared);
        float weight = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(valley.floorHalfWidthMetres, valley.valleyHalfWidthMetres, distance));
        float lowered = Mathf.Lerp(bedHeight, height, weight);
        if (height >= lowered) return lowered;
        // A dip under the bed is filled on the floor itself (and just beside it), or the water would pool there and run dry downstream.
        float fillWeight = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(valley.floorHalfWidthMetres, valley.floorHalfWidthMetres + RiverValleyDipFillBlendMetres, distance));
        return Mathf.Lerp(bedHeight, height, fillWeight);
    }

    private static float DistanceToSegment(Vector2 point, Vector2 segmentStart, Vector2 segmentEnd)
    {
        Vector2 segment = segmentEnd - segmentStart;
        float lengthSquared = segment.sqrMagnitude;
        if (lengthSquared <= 0f) return Vector2.Distance(point, segmentStart);

        float along = Mathf.Clamp01(Vector2.Dot(point - segmentStart, segment) / lengthSquared);
        return Vector2.Distance(point, segmentStart + segment * along);
    }

    public static void GenerateHeights(TerrainGenerationProfile profile, Vector2Int tileCoordinate, float[] outHeights)
    {
        GenerateHeights(profile, tileCoordinate, 0, outHeights);
    }

    public static void GenerateHeights(TerrainGenerationProfile profile, Vector2Int tileCoordinate, int rollIndex, float[] outHeights)
    {
        float minCornerX = tileCoordinate.x * TileSizeMetres - TileSizeMetres * 0.5f;
        float minCornerZ = tileCoordinate.y * TileSizeMetres - TileSizeMetres * 0.5f;
        for (int sampleZ = 0; sampleZ < SamplesPerSide; sampleZ++)
        {
            for (int sampleX = 0; sampleX < SamplesPerSide; sampleX++)
            {
                outHeights[sampleZ * SamplesPerSide + sampleX] =
                    AnalyticHeightAt(profile, minCornerX + sampleX, minCornerZ + sampleZ);
            }
        }
    }

    public static void GenerateBaseMask(TerrainGenerationProfile profile, Vector2Int tileCoordinate, int resolution, Color32[] outMask)
    {
        GenerateBaseMask(profile, tileCoordinate, 0, resolution, outMask);
    }

    public static void GenerateBaseMask(TerrainGenerationProfile profile, Vector2Int tileCoordinate, int rollIndex, int resolution, Color32[] outMask)
    {
        float2 seedOffset = CreateSeedOffset(profile.seed);
        float minCornerX = tileCoordinate.x * TileSizeMetres - TileSizeMetres * 0.5f;
        float minCornerZ = tileCoordinate.y * TileSizeMetres - TileSizeMetres * 0.5f;
        float texelSizeMetres = TileSizeMetres / resolution;

        // Rules per biome are worked out once here; inside the rows a biome is only ever compared by reference (worker threads).
        List<TerrainBiome> biomes = profile.biomes;
        bool hasBiomes = biomes != null && biomes.Count > 0;
        List<TerrainBiomeRule>[] groundRulesPerBiome = null;
        if (hasBiomes)
        {
            groundRulesPerBiome = new List<TerrainBiomeRule>[biomes.Count];
            for (int biomeIndex = 0; biomeIndex < biomes.Count; biomeIndex++)
                groundRulesPerBiome[biomeIndex] = TerrainBiomeGroundRules.RulesOf(biomes[biomeIndex]);
        }
        int profileSeed = profile.seed;

        ForEachRow(profile, 0, resolution, (int texelZ) =>
        {
            for (int texelX = 0; texelX < resolution; texelX++)
            {
                float worldX = minCornerX + (texelX + 0.5f) * texelSizeMetres;
                float worldZ = minCornerZ + (texelZ + 0.5f) * texelSizeMetres;

                List<TerrainBiomeRule> groundRules = profile.biomeRules;
                if (hasBiomes)
                {
                    TerrainBiome biomeHere = TerrainBiomeLookup.BiomeAt(biomes, profileSeed, new Vector2(worldX, worldZ)).biome;
                    for (int biomeIndex = 0; biomeIndex < biomes.Count; biomeIndex++)
                    {
                        if (!ReferenceEquals(biomes[biomeIndex], biomeHere)) continue;
                        groundRules = groundRulesPerBiome[biomeIndex];
                        break;
                    }
                }
                outMask[texelZ * resolution + texelX] = TerrainSplatCodec.ColourOfLayer(BiomeLayerAt(profile, groundRules, worldX, worldZ, seedOffset));
            }
        });

        TerrainBaseMaskEdgeCleanup.RemoveSpeckleAndInsertBuffersOnTwoMetreEdgeCells(profile.edgeCleanupTable, TileSizeMetres, resolution, outMask);
    }

    private static TerrainSplatLayer BiomeLayerAt(TerrainGenerationProfile profile, List<TerrainBiomeRule> groundRules, float worldX, float worldZ, float2 seedOffset)
    {
        float height = AnalyticHeightAt(profile, worldX, worldZ);
        float slopeAlongX = (AnalyticHeightAt(profile, worldX + 1f, worldZ) - AnalyticHeightAt(profile, worldX - 1f, worldZ)) * 0.5f;
        float slopeAlongZ = (AnalyticHeightAt(profile, worldX, worldZ + 1f) - AnalyticHeightAt(profile, worldX, worldZ - 1f)) * 0.5f;
        float slopeDegrees = Mathf.Atan(Mathf.Sqrt(slopeAlongX * slopeAlongX + slopeAlongZ * slopeAlongZ)) * Mathf.Rad2Deg;

        // Warp + per-rule rotation affect the rule noise only; height and slope stay at the true position.
        float2 warpedPosition = new float2(worldX, worldZ);
        if (profile.biomeNoiseWarpMetres > 0f)
        {
            float2 warpSamplePosition = warpedPosition * profile.biomeNoiseWarpFrequency + seedOffset;
            float2 warpOffsetMetres = new float2(
                noise.snoise(warpSamplePosition + new float2(37.1f, 11.7f)),
                noise.snoise(warpSamplePosition + new float2(-19.3f, 53.9f))) * profile.biomeNoiseWarpMetres;
            warpedPosition += warpOffsetMetres;
        }

        TerrainSplatLayer chosenLayer = TerrainSplatLayer.Dirt;
        for (int ruleIndex = 0; ruleIndex < groundRules.Count; ruleIndex++)
        {
            TerrainBiomeRule rule = groundRules[ruleIndex];
            if (height < rule.heightRange.x || height > rule.heightRange.y) continue;
            if (slopeDegrees < rule.slopeRangeDegrees.x || slopeDegrees > rule.slopeRangeDegrees.y) continue;

            if (rule.fieldWidthMetres > 0f)
            {
                // Fields read the true position: the warp would bend their straight edges.
                float fieldValue01 = TerrainFieldPattern.FieldValue01(new float2(worldX, worldZ), rule.fieldWidthMetres, seedOffset);
                if (fieldValue01 * rule.weight >= rule.noiseThreshold)
                    chosenLayer = rule.layer;
                continue;
            }

            if (rule.useStackNoise)
            {
                // True world position, no warp: the planner's raised bands sample the same noise and must match this paint.
                float stackNoise01 = TerrainBiomeBands.Noise01(rule.stackNoise, profile.seed, worldX, worldZ);
                if (stackNoise01 * rule.weight >= rule.noiseThreshold)
                    chosenLayer = rule.layer;
                continue;
            }

            float2 ruleSamplePosition = warpedPosition;
            if (profile.biomeNoiseRotationDegrees != 0f)
            {
                float rotationRadians = math.radians((ruleIndex + 1) * profile.biomeNoiseRotationDegrees);
                float rotationSine = math.sin(rotationRadians);
                float rotationCosine = math.cos(rotationRadians);
                ruleSamplePosition = new float2(
                    warpedPosition.x * rotationCosine - warpedPosition.y * rotationSine,
                    warpedPosition.x * rotationSine + warpedPosition.y * rotationCosine);
            }

            float2 ruleNoisePosition = ruleSamplePosition * rule.noiseFrequency + seedOffset + new float2(ruleIndex * 17.3f, 0f);
            float ruleSnoise = noise.snoise(ruleNoisePosition);
            float ruleNoise01 = ruleSnoise * 0.5f + 0.5f;
            if (ruleNoise01 * rule.weight >= rule.noiseThreshold)
                chosenLayer = rule.layer;
        }
        return chosenLayer;
    }

    internal static float2 CreateSeedOffset(int seed)
    {
        return new float2((seed * 12.9898f) % 1000f, (seed * 78.233f) % 1000f);
    }
}
#endif
