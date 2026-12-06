#if UNITY_EDITOR
using Unity.Mathematics;

public struct FieldParcelSample
{
    public int2 siteCell;
    public uint parcelId;
    public int directionIndex;
    public float directionRadians;
    public int toneIndex;
    public int stripIndex;
    public float stripValue01;
    public float distanceToBoundaryMetres;
}

// Farmland as a patchwork of irregular parcels (Tasks/References/Farm.png): jittered sites, each parcel turned its own way and ploughed
// into strips along that way, every strip one crop. A pure function of world XZ, seed and strip width, so tiles agree across seams
// and worker threads may call it per texel.
public static class TerrainFieldPattern
{
    public const int StripsPerParcel = 7;
    public const int DirectionSteps = 32;
    public const int ToneCount = 4;

    // Stepping a 0..1 value by this each strip lands the next strip in a different crop's slice almost every time.
    private const float CropStepPerStrip = 0.61803399f;
    private const float SiteJitterFraction = 0.8f;
    private const float WarpAmplitudeFractionOfParcel = 0.08f;
    private const float WarpWavelengthFractionOfParcel = 1.6f;

    private const uint SaltDirection = 11u;
    private const uint SaltStripStart = 23u;
    private const uint SaltTone = 37u;
    private const uint SaltEdgeKind = 53u;

    public static float ParcelSizeMetres(float stripWidthMetres)
    {
        return stripWidthMetres * StripsPerParcel;
    }

    public static int SeedHashOf(float2 seedOffset)
    {
        return (int)math.hash(seedOffset);
    }

    // Parcel boundaries are the Voronoi edges of the sites seen through this displacement, so they wander instead of running ruler-straight.
    public static float2 WarpOffsetMetres(float2 worldPositionXZ, float parcelSizeMetres, float2 seedOffset)
    {
        float2 samplePoint = worldPositionXZ / (parcelSizeMetres * WarpWavelengthFractionOfParcel) + seedOffset;
        float2 unitOffset = new float2(
            noise.snoise(samplePoint + new float2(7.3f, 1.9f)),
            noise.snoise(samplePoint + new float2(-4.1f, 8.7f)));
        return unitOffset * (parcelSizeMetres * WarpAmplitudeFractionOfParcel);
    }

    public static float2 SiteOf(int2 cell, float parcelSizeMetres, int seedHash)
    {
        uint hash = math.hash(new int3(cell, seedHash));
        float2 jitter01 = new float2(hash & 0xFFFFu, (hash >> 16) & 0xFFFFu) / 65535f;
        return ((float2)cell + 0.5f + (jitter01 - 0.5f) * SiteJitterFraction) * parcelSizeMetres;
    }

    public static uint ParcelHash(int2 cell, int seedHash, uint salt)
    {
        return math.hash(new int4(cell, seedHash, (int)salt));
    }

    public static void NearestTwoSites(float2 warpedPosition, float parcelSizeMetres, int seedHash,
        out int2 nearestCell, out float2 nearestSite, out int2 secondCell, out float2 secondSite)
    {
        int2 ownCell = (int2)math.floor(warpedPosition / parcelSizeMetres);
        nearestCell = ownCell;
        secondCell = ownCell;
        nearestSite = float2.zero;
        secondSite = float2.zero;
        float nearestDistanceSquared = float.MaxValue;
        float secondDistanceSquared = float.MaxValue;
        for (int offsetZ = -1; offsetZ <= 1; offsetZ++)
        {
            for (int offsetX = -1; offsetX <= 1; offsetX++)
            {
                int2 candidateCell = ownCell + new int2(offsetX, offsetZ);
                float2 candidateSite = SiteOf(candidateCell, parcelSizeMetres, seedHash);
                float distanceSquared = math.lengthsq(warpedPosition - candidateSite);
                if (distanceSquared < nearestDistanceSquared)
                {
                    secondDistanceSquared = nearestDistanceSquared;
                    secondCell = nearestCell;
                    secondSite = nearestSite;
                    nearestDistanceSquared = distanceSquared;
                    nearestCell = candidateCell;
                    nearestSite = candidateSite;
                }
                else if (distanceSquared < secondDistanceSquared)
                {
                    secondDistanceSquared = distanceSquared;
                    secondCell = candidateCell;
                    secondSite = candidateSite;
                }
            }
        }
    }

    public static FieldParcelSample Sample(float2 worldPositionXZ, float stripWidthMetres, float2 seedOffset)
    {
        float parcelSizeMetres = ParcelSizeMetres(stripWidthMetres);
        int seedHash = SeedHashOf(seedOffset);
        float2 warpedPosition = worldPositionXZ + WarpOffsetMetres(worldPositionXZ, parcelSizeMetres, seedOffset);
        NearestTwoSites(warpedPosition, parcelSizeMetres, seedHash, out int2 nearestCell, out float2 nearestSite, out int2 secondCell, out float2 secondSite);

        FieldParcelSample sample = default;
        sample.siteCell = nearestCell;
        sample.parcelId = ParcelHash(nearestCell, seedHash, 0u);
        sample.directionIndex = (int)(ParcelHash(nearestCell, seedHash, SaltDirection) % (uint)DirectionSteps);
        sample.directionRadians = sample.directionIndex * (math.PI / DirectionSteps);
        sample.toneIndex = (int)(ParcelHash(nearestCell, seedHash, SaltTone) % (uint)ToneCount);

        float2 rowDirection = new float2(math.cos(sample.directionRadians), math.sin(sample.directionRadians));
        float2 acrossDirection = new float2(-rowDirection.y, rowDirection.x);
        float acrossMetres = math.dot(warpedPosition - nearestSite, acrossDirection);
        sample.stripIndex = (int)math.floor(acrossMetres / stripWidthMetres);
        float stripStart01 = (ParcelHash(nearestCell, seedHash, SaltStripStart) & 0xFFFFu) / 65535f;
        sample.stripValue01 = math.frac(stripStart01 + sample.stripIndex * CropStepPerStrip);

        float siteSeparationMetres = math.max(math.distance(nearestSite, secondSite), 0.0001f);
        sample.distanceToBoundaryMetres = (math.lengthsq(warpedPosition - secondSite) - math.lengthsq(warpedPosition - nearestSite)) / (2f * siteSeparationMetres);
        return sample;
    }

    // One value in 0..1 per strip, the same over the whole strip; neighbouring strips in a parcel differ by CropStepPerStrip.
    public static float FieldValue01(float2 worldPositionXZ, float stripWidthMetres, float2 seedOffset)
    {
        return Sample(worldPositionXZ, stripWidthMetres, seedOffset).stripValue01;
    }

    // Order-independent: both parcels sharing an edge get the same answer. 0 = stone wall, 1 = hedge (hook, nothing drawn yet), 2 = bare edge.
    public static int EdgeKindBetween(int2 firstCell, int2 secondCell, int seedHash)
    {
        int2 lowerCell = firstCell.y < secondCell.y || (firstCell.y == secondCell.y && firstCell.x <= secondCell.x) ? firstCell : secondCell;
        int2 upperCell = math.all(lowerCell == firstCell) ? secondCell : firstCell;
        uint hash = math.hash(new int4(lowerCell, upperCell)) ^ ParcelHash(lowerCell, seedHash, SaltEdgeKind);
        return (int)(hash % 3u);
    }

    // The world point whose warped position is the given warped point; one fixed-point step is enough for a gentle warp.
    public static float2 UnwarpedPoint(float2 warpedPosition, float parcelSizeMetres, float2 seedOffset)
    {
        float2 guess = warpedPosition - WarpOffsetMetres(warpedPosition, parcelSizeMetres, seedOffset);
        return warpedPosition - WarpOffsetMetres(guess, parcelSizeMetres, seedOffset);
    }
}
#endif
