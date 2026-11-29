using System.Collections.Generic;
using Unity.Mathematics;

public struct TerrainSurfaceWallEdge
{
    public float2 start;
    public float2 end;
    public float2 lowerNormal;
    public float footHeightMetres;
    public float rimHeightMetres;
    // A leaned face (MC-L1) puts its foot this far out from the outline along lowerNormal; foot cards stand there.
    public float footOutwardMetres;
}

public struct TerrainEdgeTuftCard
{
    public float3 bottomLeft;
    public float3 bottomRight;
    public float3 topRight;
    public float3 topLeft;
    public int variantIndex;
    public bool isFoot;
    public float2 layerSamplePointWorld;
}

public struct TerrainEdgeTuftSettings
{
    public float rimHangMinMetres;
    public float rimHangMaxMetres;
    public float rimRootAboveRimMetres;
    public float footRiseMinMetres;
    public float footRiseMaxMetres;
    public float footRootBelowFootMetres;
    public float cardWidthMinMetres;
    public float cardWidthMaxMetres;
    public float cardSpacingMetres;
    public float outwardOffsetMetres;
    public float clumpNoiseLargeMetres;
    public float clumpNoiseSmallMetres;
    public float coverageMin;
    public float coverageMax;
    public float minimumWallJumpMetres;
    public float footLeanFractionMin;
    public float footLeanFractionMax;

    public static TerrainEdgeTuftSettings Default
    {
        get
        {
            TerrainEdgeTuftSettings settings = new TerrainEdgeTuftSettings();
            settings.rimHangMinMetres = 0.15f;
            settings.rimHangMaxMetres = 0.5f;
            settings.rimRootAboveRimMetres = 0.12f;
            settings.footRiseMinMetres = 0.2f;
            settings.footRiseMaxMetres = 0.6f;
            settings.footRootBelowFootMetres = 0.05f;
            settings.cardWidthMinMetres = 0.45f;
            settings.cardWidthMaxMetres = 1.0f;
            settings.cardSpacingMetres = 0.35f;
            settings.outwardOffsetMetres = 0.04f;
            settings.clumpNoiseLargeMetres = 3.5f;
            settings.clumpNoiseSmallMetres = 1.5f;
            settings.coverageMin = 0.3f;
            settings.coverageMax = 0.95f;
            settings.minimumWallJumpMetres = 0.25f;
            settings.footLeanFractionMin = 0.25f;
            settings.footLeanFractionMax = 0.6f;
            return settings;
        }
    }
}

public static class TerrainEdgeTuftPlacement
{
    private const int VariantCount = 4;
    private const float StepJitterFraction = 0.4f;
    private const float LayerSampleDistanceMetres = 0.6f;
    private const float MaxRiseFractionOfWall = 0.6f;
    private const float MinClampedWidthFraction = 0.4f;
    private const uint FootNoiseSalt = 0x9E3779B9u;
    // Summed value noise hugs 0.5; stretching it makes the keep test produce real gaps instead of an even comb.
    private const float ContrastStretch = 2.5f;
    private const float CoverageNoiseMetres = 20f;
    // The stretched noise is flat-topped, so a plain coverage threshold under-keeps; the bias lifts kept fraction back toward coverage.
    private const float CoverageKeepBias = 0.08f;

    public static void PlaceCards(IReadOnlyList<TerrainSurfaceWallEdge> edges, uint seed, in TerrainEdgeTuftSettings settings, List<TerrainEdgeTuftCard> cardsOut)
    {
        for (int edgeIndex = 0; edgeIndex < edges.Count; edgeIndex++)
        {
            TerrainSurfaceWallEdge edge = edges[edgeIndex];
            if (edge.rimHeightMetres - edge.footHeightMetres < settings.minimumWallJumpMetres) continue;
            float2 delta = edge.end - edge.start;
            float length = math.length(delta);
            if (length < 1e-4f) continue;
            float2 tangent = delta / length;

            float2 midpoint = (edge.start + edge.end) * 0.5f;
            PlaceCardsForSide(edge, tangent, length, midpoint, false, seed, settings, cardsOut);
            PlaceCardsForSide(edge, tangent, length, midpoint, true, seed ^ FootNoiseSalt, settings, cardsOut);
        }
    }

    private static void PlaceCardsForSide(TerrainSurfaceWallEdge edge, float2 tangent, float length, float2 midpoint, bool isFoot, uint sideSeed, in TerrainEdgeTuftSettings settings, List<TerrainEdgeTuftCard> cardsOut)
    {
        float coverage = math.lerp(settings.coverageMin, settings.coverageMax, ValueNoise(midpoint / CoverageNoiseMetres, sideSeed + 77u));
        float wallHeight = edge.rimHeightMetres - edge.footHeightMetres;
        float along = 0f;
        while (along < length)
        {
            float2 stepSeedPoint = edge.start + tangent * along;
            uint stepHash = HashPoint(stepSeedPoint, sideSeed);
            float jitter = (Random01(stepHash, 0u) * 2f - 1f) * StepJitterFraction * settings.cardSpacingMetres;
            float stepAlong = math.clamp(along + jitter, 0f, length);
            float2 stepPoint = edge.start + tangent * stepAlong;
            along += settings.cardSpacingMetres;

            // Card art and size come from the world position of the step, so pieces split at tile seams agree.
            uint pointHash = HashPoint(stepPoint, sideSeed);
            if (ClumpNoise(stepPoint, sideSeed, settings) > coverage + CoverageKeepBias) continue;

            // Neighbouring cards share a clump scale, so size reads as clumps rather than an even comb.
            float clumpScale = math.lerp(0.55f, 1.5f, ValueNoise(stepPoint / settings.clumpNoiseLargeMetres, sideSeed + 401u));
            float width = math.lerp(settings.cardWidthMinMetres, settings.cardWidthMaxMetres, Random01(pointHash, 1u)) * clumpScale;
            float leftAlong = math.max(stepAlong - width * 0.5f, 0f);
            float rightAlong = math.min(stepAlong + width * 0.5f, length);
            if (rightAlong - leftAlong < width * MinClampedWidthFraction) continue;
            float2 outward = edge.lowerNormal * settings.outwardOffsetMetres;
            float2 leftXZ = edge.start + tangent * leftAlong + outward;
            float2 rightXZ = edge.start + tangent * rightAlong + outward;
            float2 bottomLeftXZ = leftXZ;
            float2 bottomRightXZ = rightXZ;

            float bottomY;
            float topY;
            float2 layerSamplePoint;
            if (isFoot)
            {
                float rise = math.lerp(settings.footRiseMinMetres, settings.footRiseMaxMetres, Random01(pointHash, 2u)) * clumpScale;
                rise = math.min(rise, wallHeight * MaxRiseFractionOfWall);
                float2 leanedFootOffset = edge.lowerNormal * edge.footOutwardMetres;
                leftXZ += leanedFootOffset;
                rightXZ += leanedFootOffset;
                bottomY = edge.footHeightMetres - settings.footRootBelowFootMetres;
                topY = edge.footHeightMetres + rise;
                float2 leanOffset = edge.lowerNormal * (rise * math.lerp(settings.footLeanFractionMin, settings.footLeanFractionMax, Random01(pointHash, 3u)));
                bottomLeftXZ = leftXZ + leanOffset;
                bottomRightXZ = rightXZ + leanOffset;
                layerSamplePoint = stepPoint + edge.lowerNormal * LayerSampleDistanceMetres;
            }
            else
            {
                float hang = math.lerp(settings.rimHangMinMetres, settings.rimHangMaxMetres, Random01(pointHash, 2u)) * clumpScale;
                topY = edge.rimHeightMetres + settings.rimRootAboveRimMetres;
                bottomY = edge.rimHeightMetres - hang;
                layerSamplePoint = stepPoint - edge.lowerNormal * LayerSampleDistanceMetres;
            }

            TerrainEdgeTuftCard card = new TerrainEdgeTuftCard();
            card.bottomLeft = new float3(bottomLeftXZ.x, bottomY, bottomLeftXZ.y);
            card.bottomRight = new float3(bottomRightXZ.x, bottomY, bottomRightXZ.y);
            card.topRight = new float3(rightXZ.x, topY, rightXZ.y);
            card.topLeft = new float3(leftXZ.x, topY, leftXZ.y);
            card.variantIndex = (int)(Hash(pointHash ^ 0x51ED270Bu) % VariantCount);
            card.isFoot = isFoot;
            card.layerSamplePointWorld = layerSamplePoint;
            cardsOut.Add(card);
        }
    }

    private static float ClumpNoise(float2 world, uint seed, in TerrainEdgeTuftSettings settings)
    {
        float large = ValueNoise(world / settings.clumpNoiseLargeMetres, seed);
        float small = ValueNoise(world / settings.clumpNoiseSmallMetres, seed + 1013u);
        float mixed = large * 0.65f + small * 0.35f;
        return math.saturate((mixed - 0.5f) * ContrastStretch + 0.5f);
    }

    private static float ValueNoise(float2 lattice, uint seed)
    {
        float2 floored = math.floor(lattice);
        float2 fraction = lattice - floored;
        float2 smooth = fraction * fraction * (3f - 2f * fraction);
        int cellX = (int)floored.x;
        int cellZ = (int)floored.y;
        float bottom = math.lerp(LatticeValue(cellX, cellZ, seed), LatticeValue(cellX + 1, cellZ, seed), smooth.x);
        float top = math.lerp(LatticeValue(cellX, cellZ + 1, seed), LatticeValue(cellX + 1, cellZ + 1, seed), smooth.x);
        return math.lerp(bottom, top, smooth.y);
    }

    private static float LatticeValue(int cellX, int cellZ, uint seed)
    {
        return Random01(Hash((uint)cellX * 73856093u ^ (uint)cellZ * 19349663u ^ seed), 0u);
    }

    private static uint HashPoint(float2 world, uint seed)
    {
        int quantisedX = (int)math.round(world.x * 100f);
        int quantisedZ = (int)math.round(world.y * 100f);
        return Hash((uint)quantisedX * 73856093u ^ (uint)quantisedZ * 19349663u ^ seed);
    }

    private static float Random01(uint hash, uint channel)
    {
        return (Hash(hash + channel * 0x27D4EB2Fu) & 0xFFFFFFu) / (float)0x1000000;
    }

    private static uint Hash(uint input)
    {
        uint state = input * 747796405u + 2891336453u;
        uint word = ((state >> (int)((state >> 28) + 4u)) ^ state) * 277803737u;
        return (word >> 22) ^ word;
    }
}
