using System.Collections.Generic;
using Unity.Mathematics;

public struct GrassRingEntry
{
    public int2 chunk;
    public float distanceSquared;
}

// Pure maths for which grass chunks surround the camera; holds no Unity objects.
public static class GrassChunkRing
{
    public static int RadiusInChunks(int chunkRadius, float fadeOutDistanceMetres)
    {
        int fadeRadius = (int)math.ceil(fadeOutDistanceMetres / GrassCardPlacement.ChunkSizeMetres);
        return math.max(0, math.min(chunkRadius, fadeRadius));
    }

    public static float DistanceSquaredToChunkBox(int2 chunk, float2 cameraXZ)
    {
        float2 boxMin = (float2)chunk * GrassCardPlacement.ChunkSizeMetres;
        float2 boxMax = boxMin + GrassCardPlacement.ChunkSizeMetres;
        float2 nearest = math.clamp(cameraXZ, boxMin, boxMax);
        return math.lengthsq(cameraXZ - nearest);
    }

    // Fills result with every chunk within the radius square whose box lies inside the fade-out distance, nearest first.
    public static void CollectNearestFirst(float2 cameraXZ, int chunkRadius, float fadeOutDistanceMetres, List<GrassRingEntry> result)
    {
        result.Clear();
        int radius = RadiusInChunks(chunkRadius, fadeOutDistanceMetres);
        int2 cameraChunk = GrassCardPlacement.ChunkCoordinateOf(cameraXZ);
        float fadeOutSquared = fadeOutDistanceMetres * fadeOutDistanceMetres;
        for (int offsetZ = -radius; offsetZ <= radius; offsetZ++)
        {
            for (int offsetX = -radius; offsetX <= radius; offsetX++)
            {
                int2 chunk = cameraChunk + new int2(offsetX, offsetZ);
                float distanceSquared = DistanceSquaredToChunkBox(chunk, cameraXZ);
                if (distanceSquared > fadeOutSquared) continue;
                result.Add(new GrassRingEntry { chunk = chunk, distanceSquared = distanceSquared });
            }
        }
        result.Sort(CompareByDistance);
    }

    // Chunks covering the view's ground footprint (padded one chunk), kept when the camera-to-card distance
    // (as the shader measures it: 3D, from the camera) is inside the fade-out. Nearest the focus first, truncated to maxChunks.
    public static void CollectFootprintNearestFocusFirst(float2 footprintMinXZ, float2 footprintMaxXZ, float2 focusXZ, float2 cameraXZ, float cameraHeightAboveGround, float fadeOutDistanceMetres, int maxChunks, List<GrassRingEntry> result)
    {
        result.Clear();
        int2 minChunk = GrassCardPlacement.ChunkCoordinateOf(footprintMinXZ) - 1;
        int2 maxChunk = GrassCardPlacement.ChunkCoordinateOf(footprintMaxXZ) + 1;
        float fadeOutSquared = fadeOutDistanceMetres * fadeOutDistanceMetres;
        float heightSquared = cameraHeightAboveGround * cameraHeightAboveGround;
        for (int chunkZ = minChunk.y; chunkZ <= maxChunk.y; chunkZ++)
        {
            for (int chunkX = minChunk.x; chunkX <= maxChunk.x; chunkX++)
            {
                int2 chunk = new int2(chunkX, chunkZ);
                if (DistanceSquaredToChunkBox(chunk, cameraXZ) + heightSquared > fadeOutSquared) continue;
                result.Add(new GrassRingEntry { chunk = chunk, distanceSquared = DistanceSquaredToChunkBox(chunk, focusXZ) });
            }
        }
        result.Sort(CompareByDistance);
        if (result.Count > maxChunks) result.RemoveRange(maxChunks, result.Count - maxChunks);
    }

    static int CompareByDistance(GrassRingEntry first, GrassRingEntry second)
    {
        return first.distanceSquared.CompareTo(second.distanceSquared);
    }
}
