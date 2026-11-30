#if UNITY_EDITOR
using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;

// Two strips that follow every wall line. The foot skirt is a mound rising against the wall base and thinning onto the lower
// ground; the rim lip lies on the plateau top. Both carry the wall's own rock colour outward and end in a drawn edge, so the wall
// neither stops at a crease nor needs a grid to draw its transition. uv0 = (metres along the wall, 0 at the wall to 1 at the
// drawn edge), uv1 = (0 foot skirt / 1 rim lip, visible wall height).
public static class TerrainCliffTransitionStripBuilder
{
    public const float SampleSpacingMetres = 0.4f;
    public const float SurfaceLiftMetres = 0.035f;
    public const float AtlasMetresAlongPerRepeat = 8f;

    const int FootRowCount = 6;
    const int LipRowCount = 3;
    const float ChainJoinKeyScale = 500f;
    const float ChainHeightToleranceMetres = 0.35f;
    const float MinimumChainLengthMetres = 0.6f;
    const float OpenEndTaperMetres = 1.4f;
    const float TileBorderToleranceMetres = 1e-3f;
    // A step under half a metre gets no strip: squeezed that thin, the drawn edge collapses into a line.
    const float MinimumVisibleWallHeightMetres = 0.5f;
    const float FullStripWallHeightMetres = 1.0f;

    struct OrientedEdge
    {
        public float2 start;
        public float2 end;
        public float2 lowerNormal;
        public float footHeightMetres;
        public float rimHeightMetres;
        public float footOutwardMetres;
    }

    struct ChainSample
    {
        public float2 position;
        public float2 outward;
        public float footHeightMetres;
        public float rimHeightMetres;
        public float footOutwardMetres;
        public float alongMetres;
        public float endTaper;
    }

    public static Mesh Build(TerrainTileData data, TerrainSurfaceField field, float verticalOffsetMetres, List<TerrainSurfaceWallEdge> wallEdges, float2 tileRootWorld, float2 tileMin, float2 tileMax)
    {
        if (wallEdges == null || wallEdges.Count == 0)
            return null;

        List<OrientedEdge> orientedEdges = OrientEdgesWithLowerSideOnTheLeft(wallEdges);
        List<List<int>> chains = ChainEdges(orientedEdges, out List<bool> chainIsClosedLoop);

        List<Vector3> positions = new List<Vector3>();
        List<Vector3> normals = new List<Vector3>();
        List<Vector2> alongAndAcross = new List<Vector2>();
        List<Vector2> kindAndWallHeight = new List<Vector2>();
        List<int> indices = new List<int>();

        for (int chainIndex = 0; chainIndex < chains.Count; chainIndex++)
        {
            List<ChainSample> samples = ResampleChain(orientedEdges, chains[chainIndex], chainIsClosedLoop[chainIndex], tileMin, tileMax);
            if (samples == null)
                continue;
            EmitFootSkirt(samples, data, field, verticalOffsetMetres, tileRootWorld, positions, normals, alongAndAcross, kindAndWallHeight, indices);
            EmitRimLip(samples, data, field, verticalOffsetMetres, tileRootWorld, positions, normals, alongAndAcross, kindAndWallHeight, indices);
        }

        if (indices.Count == 0)
            return null;

        Mesh mesh = new Mesh();
        mesh.indexFormat = positions.Count > 65535 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
        mesh.SetVertices(positions);
        mesh.SetNormals(normals);
        mesh.SetUVs(0, alongAndAcross);
        mesh.SetUVs(1, kindAndWallHeight);
        mesh.SetTriangles(indices, 0);
        mesh.RecalculateBounds();
        return mesh;
    }

    static List<OrientedEdge> OrientEdgesWithLowerSideOnTheLeft(List<TerrainSurfaceWallEdge> wallEdges)
    {
        List<OrientedEdge> orientedEdges = new List<OrientedEdge>(wallEdges.Count);
        foreach (TerrainSurfaceWallEdge wallEdge in wallEdges)
        {
            float2 direction = math.normalizesafe(wallEdge.end - wallEdge.start);
            float2 left = new float2(-direction.y, direction.x);
            bool lowerSideIsLeft = math.dot(left, wallEdge.lowerNormal) >= 0f;
            OrientedEdge orientedEdge = new OrientedEdge();
            orientedEdge.start = lowerSideIsLeft ? wallEdge.start : wallEdge.end;
            orientedEdge.end = lowerSideIsLeft ? wallEdge.end : wallEdge.start;
            orientedEdge.lowerNormal = wallEdge.lowerNormal;
            orientedEdge.footHeightMetres = wallEdge.footHeightMetres;
            orientedEdge.rimHeightMetres = wallEdge.rimHeightMetres;
            orientedEdge.footOutwardMetres = wallEdge.footOutwardMetres;
            orientedEdges.Add(orientedEdge);
        }
        return orientedEdges;
    }

    static long JoinKey(float2 point)
    {
        long keyX = (long)math.round(point.x * ChainJoinKeyScale);
        long keyZ = (long)math.round(point.y * ChainJoinKeyScale);
        return (keyX << 32) ^ (keyZ & 0xFFFFFFFFL);
    }

    // Stacked walls share an outline point but not a height, so a join also needs both heights to agree.
    static bool EdgesBelongToOneWall(OrientedEdge first, OrientedEdge second)
    {
        return math.abs(first.rimHeightMetres - second.rimHeightMetres) <= ChainHeightToleranceMetres
            && math.abs(first.footHeightMetres - second.footHeightMetres) <= ChainHeightToleranceMetres;
    }

    static List<List<int>> ChainEdges(List<OrientedEdge> orientedEdges, out List<bool> chainIsClosedLoop)
    {
        Dictionary<long, List<int>> edgeIndicesByStart = new Dictionary<long, List<int>>();
        for (int edgeIndex = 0; edgeIndex < orientedEdges.Count; edgeIndex++)
        {
            long startKey = JoinKey(orientedEdges[edgeIndex].start);
            List<int> edgesAtStart;
            if (!edgeIndicesByStart.TryGetValue(startKey, out edgesAtStart))
            {
                edgesAtStart = new List<int>(2);
                edgeIndicesByStart[startKey] = edgesAtStart;
            }
            edgesAtStart.Add(edgeIndex);
        }

        int[] successorOfEdge = new int[orientedEdges.Count];
        bool[] edgeHasPredecessor = new bool[orientedEdges.Count];
        for (int edgeIndex = 0; edgeIndex < orientedEdges.Count; edgeIndex++)
        {
            successorOfEdge[edgeIndex] = -1;
            List<int> candidates;
            if (!edgeIndicesByStart.TryGetValue(JoinKey(orientedEdges[edgeIndex].end), out candidates))
                continue;
            foreach (int candidateIndex in candidates)
            {
                if (candidateIndex == edgeIndex || edgeHasPredecessor[candidateIndex])
                    continue;
                if (!EdgesBelongToOneWall(orientedEdges[edgeIndex], orientedEdges[candidateIndex]))
                    continue;
                successorOfEdge[edgeIndex] = candidateIndex;
                edgeHasPredecessor[candidateIndex] = true;
                break;
            }
        }

        List<List<int>> chains = new List<List<int>>();
        chainIsClosedLoop = new List<bool>();
        bool[] edgeVisited = new bool[orientedEdges.Count];
        // Open chains first (they start at an edge nothing leads into), then whatever is left is loops.
        for (int pass = 0; pass < 2; pass++)
        {
            for (int firstEdgeIndex = 0; firstEdgeIndex < orientedEdges.Count; firstEdgeIndex++)
            {
                if (edgeVisited[firstEdgeIndex])
                    continue;
                if (pass == 0 && edgeHasPredecessor[firstEdgeIndex])
                    continue;
                List<int> chain = new List<int>();
                int currentEdgeIndex = firstEdgeIndex;
                while (currentEdgeIndex >= 0 && !edgeVisited[currentEdgeIndex])
                {
                    edgeVisited[currentEdgeIndex] = true;
                    chain.Add(currentEdgeIndex);
                    currentEdgeIndex = successorOfEdge[currentEdgeIndex];
                }
                chains.Add(chain);
                chainIsClosedLoop.Add(pass == 1 && currentEdgeIndex == firstEdgeIndex);
            }
        }
        return chains;
    }

    static bool LiesOnTileBorder(float2 point, float2 tileMin, float2 tileMax)
    {
        return math.abs(point.x - tileMin.x) < TileBorderToleranceMetres || math.abs(point.x - tileMax.x) < TileBorderToleranceMetres
            || math.abs(point.y - tileMin.y) < TileBorderToleranceMetres || math.abs(point.y - tileMax.y) < TileBorderToleranceMetres;
    }

    static List<ChainSample> ResampleChain(List<OrientedEdge> orientedEdges, List<int> chain, bool isClosedLoop, float2 tileMin, float2 tileMax)
    {
        float totalLengthMetres = 0f;
        foreach (int edgeIndex in chain)
            totalLengthMetres += math.distance(orientedEdges[edgeIndex].start, orientedEdges[edgeIndex].end);
        if (totalLengthMetres < MinimumChainLengthMetres)
            return null;

        int intervalCount = math.max(2, (int)math.ceil(totalLengthMetres / SampleSpacingMetres));
        float spacingMetres = totalLengthMetres / intervalCount;
        // A loop's texture must close on itself, so its along coordinate is stretched to a whole number of atlas repeats.
        float alongScale = 1f;
        if (isClosedLoop && totalLengthMetres > AtlasMetresAlongPerRepeat * 0.5f)
            alongScale = math.max(1f, math.round(totalLengthMetres / AtlasMetresAlongPerRepeat)) * AtlasMetresAlongPerRepeat / totalLengthMetres;
        // World-anchored start so neighbouring chains do not all begin on the same art.
        float2 chainStart = orientedEdges[chain[0]].start;
        float alongStartMetres = isClosedLoop ? 0f : math.frac(math.abs(chainStart.x * 0.37f + chainStart.y * 0.61f)) * AtlasMetresAlongPerRepeat;

        bool startTapers = !isClosedLoop && !LiesOnTileBorder(chainStart, tileMin, tileMax);
        bool endTapers = !isClosedLoop && !LiesOnTileBorder(orientedEdges[chain[chain.Count - 1]].end, tileMin, tileMax);

        List<ChainSample> samples = new List<ChainSample>(intervalCount + 1);
        int chainCursor = 0;
        float lengthBeforeCursorEdge = 0f;
        for (int sampleIndex = 0; sampleIndex <= intervalCount; sampleIndex++)
        {
            float distanceAlongChain = math.min(sampleIndex * spacingMetres, totalLengthMetres);
            OrientedEdge cursorEdge = orientedEdges[chain[chainCursor]];
            float cursorEdgeLength = math.distance(cursorEdge.start, cursorEdge.end);
            while (chainCursor < chain.Count - 1 && distanceAlongChain > lengthBeforeCursorEdge + cursorEdgeLength)
            {
                lengthBeforeCursorEdge += cursorEdgeLength;
                chainCursor++;
                cursorEdge = orientedEdges[chain[chainCursor]];
                cursorEdgeLength = math.distance(cursorEdge.start, cursorEdge.end);
            }
            float fractionOnEdge = cursorEdgeLength > 1e-6f ? math.saturate((distanceAlongChain - lengthBeforeCursorEdge) / cursorEdgeLength) : 0f;

            ChainSample sample = new ChainSample();
            sample.position = math.lerp(cursorEdge.start, cursorEdge.end, fractionOnEdge);
            sample.outward = cursorEdge.lowerNormal;
            sample.footHeightMetres = cursorEdge.footHeightMetres;
            sample.rimHeightMetres = cursorEdge.rimHeightMetres;
            sample.footOutwardMetres = cursorEdge.footOutwardMetres;
            sample.alongMetres = alongStartMetres + distanceAlongChain * alongScale;
            float taper = 1f;
            if (startTapers)
                taper = math.min(taper, math.smoothstep(0f, OpenEndTaperMetres, distanceAlongChain));
            if (endTapers)
                taper = math.min(taper, math.smoothstep(0f, OpenEndTaperMetres, totalLengthMetres - distanceAlongChain));
            sample.endTaper = taper;
            samples.Add(sample);
        }

        SmoothAlongChain(samples, isClosedLoop);
        return samples;
    }

    // The wall pieces are straight per ground cell, so raw normals and heights step at every cell; two box passes turn corners into fans instead of folds.
    static void SmoothAlongChain(List<ChainSample> samples, bool isClosedLoop)
    {
        int sampleCount = samples.Count;
        // A closed loop repeats its first sample as its last; smoothing treats them as one.
        int uniqueCount = isClosedLoop ? sampleCount - 1 : sampleCount;
        for (int pass = 0; pass < 2; pass++)
        {
            float2[] smoothedOutward = new float2[sampleCount];
            float[] smoothedFoot = new float[sampleCount];
            float[] smoothedRim = new float[sampleCount];
            float[] smoothedFootOutward = new float[sampleCount];
            for (int sampleIndex = 0; sampleIndex < sampleCount; sampleIndex++)
            {
                float2 outwardSum = float2.zero;
                float footSum = 0f;
                float rimSum = 0f;
                float footOutwardSum = 0f;
                int tapCount = 0;
                for (int tapOffset = -1; tapOffset <= 1; tapOffset++)
                {
                    int tapIndex = sampleIndex + tapOffset;
                    if (isClosedLoop)
                        tapIndex = ((tapIndex % uniqueCount) + uniqueCount) % uniqueCount;
                    else if (tapIndex < 0 || tapIndex >= sampleCount)
                        continue;
                    outwardSum += samples[tapIndex].outward;
                    footSum += samples[tapIndex].footHeightMetres;
                    rimSum += samples[tapIndex].rimHeightMetres;
                    footOutwardSum += samples[tapIndex].footOutwardMetres;
                    tapCount++;
                }
                smoothedOutward[sampleIndex] = math.normalizesafe(outwardSum, samples[sampleIndex].outward);
                smoothedFoot[sampleIndex] = footSum / tapCount;
                smoothedRim[sampleIndex] = rimSum / tapCount;
                smoothedFootOutward[sampleIndex] = footOutwardSum / tapCount;
            }
            for (int sampleIndex = 0; sampleIndex < sampleCount; sampleIndex++)
            {
                ChainSample sample = samples[sampleIndex];
                sample.outward = smoothedOutward[sampleIndex];
                sample.footHeightMetres = smoothedFoot[sampleIndex];
                sample.rimHeightMetres = smoothedRim[sampleIndex];
                sample.footOutwardMetres = smoothedFootOutward[sampleIndex];
                samples[sampleIndex] = sample;
            }
        }
    }

    static float Hash01(float2 latticePoint)
    {
        return math.frac(math.sin(math.dot(latticePoint, new float2(127.1f, 311.7f))) * 43758.5453f);
    }

    // World-anchored so a strip keeps its widths across a tile seam.
    static float WorldValueNoise01(float2 worldXZ, float cellMetres, float seed)
    {
        float2 scaled = worldXZ / cellMetres + seed;
        float2 cell = math.floor(scaled);
        float2 local = scaled - cell;
        float2 eased = local * local * (3f - 2f * local);
        float lowerRow = math.lerp(Hash01(cell), Hash01(cell + new float2(1f, 0f)), eased.x);
        float upperRow = math.lerp(Hash01(cell + new float2(0f, 1f)), Hash01(cell + new float2(1f, 1f)), eased.x);
        return math.lerp(lowerRow, upperRow, eased.y);
    }

    static float SurfaceHeightAt(TerrainTileData data, TerrainSurfaceField field, float verticalOffsetMetres, float2 worldXZ)
    {
        return data.SampleBilinear(worldXZ.x, worldXZ.y) + verticalOffsetMetres + field.OffsetAt(worldXZ);
    }

    public static float FootSkirtRiseMetres(float visibleWallHeightMetres)
    {
        return math.clamp(0.2f * visibleWallHeightMetres, 0.2f, 0.8f);
    }

    public static float FootSkirtReachMetres(float visibleWallHeightMetres)
    {
        return math.clamp(0.4f * visibleWallHeightMetres, 0.6f, 1.7f);
    }

    public static float RimLipWidthMetres(float visibleWallHeightMetres)
    {
        return math.clamp(0.33f * visibleWallHeightMetres, 0.55f, 1.4f);
    }

    static void EmitFootSkirt(List<ChainSample> samples, TerrainTileData data, TerrainSurfaceField field, float verticalOffsetMetres, float2 tileRootWorld,
        List<Vector3> positions, List<Vector3> normals, List<Vector2> alongAndAcross, List<Vector2> kindAndWallHeight, List<int> indices)
    {
        int firstVertex = positions.Count;
        for (int sampleIndex = 0; sampleIndex < samples.Count; sampleIndex++)
        {
            ChainSample sample = samples[sampleIndex];
            float visibleWallHeightMetres = math.max(0f, sample.rimHeightMetres - sample.footHeightMetres);
            float heightScale = math.smoothstep(MinimumVisibleWallHeightMetres, FullStripWallHeightMetres, visibleWallHeightMetres) * sample.endTaper;
            float meanToeReachMetres = TerrainSurfaceTileMeshBuilder.SharedFormationOutwardMetres(visibleWallHeightMetres + 2f * TerrainSurfaceTileMeshBuilder.WallOverlapMetres);
            float riseMetres = FootSkirtRiseMetres(visibleWallHeightMetres) * math.lerp(0.55f, 1.3f, WorldValueNoise01(sample.position, 1.7f, 11.3f)) * heightScale;
            float reachMetres = FootSkirtReachMetres(visibleWallHeightMetres) * math.lerp(0.6f, 1.3f, WorldValueNoise01(sample.position, 2.3f, 47.9f)) * heightScale;
            float innerRadialMetres = sample.footOutwardMetres + 0.3f * meanToeReachMetres;
            float outerRadialMetres = sample.footOutwardMetres + meanToeReachMetres + reachMetres;
            for (int row = 0; row < FootRowCount; row++)
            {
                float across = row / (float)(FootRowCount - 1);
                float2 worldXZ = sample.position + sample.outward * math.lerp(innerRadialMetres, outerRadialMetres, across);
                // Never climbs a neighbouring raised surface; it tucks into it instead.
                float groundHeightMetres = math.min(SurfaceHeightAt(data, field, verticalOffsetMetres, worldXZ), sample.footHeightMetres + 0.25f);
                float heightMetres = groundHeightMetres + SurfaceLiftMetres + riseMetres * math.pow(1f - across, 2.2f);
                positions.Add(new Vector3(worldXZ.x - tileRootWorld.x, heightMetres, worldXZ.y - tileRootWorld.y));
                normals.Add(Vector3.up);
                alongAndAcross.Add(new Vector2(sample.alongMetres, across));
                kindAndWallHeight.Add(new Vector2(0f, visibleWallHeightMetres));
            }
        }
        AddGridTrianglesFacingUp(positions, indices, firstVertex, samples.Count, FootRowCount);
        RecalculateGridNormals(positions, normals, firstVertex, samples.Count, FootRowCount);
    }

    static void EmitRimLip(List<ChainSample> samples, TerrainTileData data, TerrainSurfaceField field, float verticalOffsetMetres, float2 tileRootWorld,
        List<Vector3> positions, List<Vector3> normals, List<Vector2> alongAndAcross, List<Vector2> kindAndWallHeight, List<int> indices)
    {
        int firstVertex = positions.Count;
        for (int sampleIndex = 0; sampleIndex < samples.Count; sampleIndex++)
        {
            ChainSample sample = samples[sampleIndex];
            float visibleWallHeightMetres = math.max(0f, sample.rimHeightMetres - sample.footHeightMetres);
            float heightScale = math.smoothstep(MinimumVisibleWallHeightMetres, FullStripWallHeightMetres, visibleWallHeightMetres) * sample.endTaper;
            float lipWidthMetres = RimLipWidthMetres(visibleWallHeightMetres) * math.lerp(0.7f, 1.35f, WorldValueNoise01(sample.position, 3.1f, 83.1f)) * heightScale;
            for (int row = 0; row < LipRowCount; row++)
            {
                float across = row / (float)(LipRowCount - 1);
                // Starts a little past the rim so it covers the wall's tucked top row.
                float2 worldXZ = sample.position + sample.outward * (0.06f * heightScale - across * lipWidthMetres);
                float topHeightMetres = row == 0 ? sample.rimHeightMetres : SurfaceHeightAt(data, field, verticalOffsetMetres, worldXZ);
                // A top narrower than the lip would drop the strip down the far wall.
                topHeightMetres = math.max(topHeightMetres, sample.rimHeightMetres - 0.3f);
                positions.Add(new Vector3(worldXZ.x - tileRootWorld.x, topHeightMetres + SurfaceLiftMetres, worldXZ.y - tileRootWorld.y));
                normals.Add(Vector3.up);
                alongAndAcross.Add(new Vector2(sample.alongMetres, across));
                kindAndWallHeight.Add(new Vector2(1f, visibleWallHeightMetres));
            }
        }
        AddGridTrianglesFacingUp(positions, indices, firstVertex, samples.Count, LipRowCount);
    }

    static void AddGridTrianglesFacingUp(List<Vector3> positions, List<int> indices, int firstVertex, int sampleCount, int rowCount)
    {
        for (int sampleIndex = 0; sampleIndex < sampleCount - 1; sampleIndex++)
        {
            for (int row = 0; row < rowCount - 1; row++)
            {
                int corner = firstVertex + sampleIndex * rowCount + row;
                int nextAlong = corner + rowCount;
                int nextAcross = corner + 1;
                int diagonal = nextAlong + 1;
                Vector3 faceNormal = Vector3.Cross(positions[nextAcross] - positions[corner], positions[nextAlong] - positions[corner]);
                bool facesUp = faceNormal.y >= 0f;
                indices.Add(corner);
                indices.Add(facesUp ? nextAcross : nextAlong);
                indices.Add(facesUp ? nextAlong : nextAcross);
                indices.Add(nextAcross);
                indices.Add(facesUp ? diagonal : nextAlong);
                indices.Add(facesUp ? nextAlong : diagonal);
            }
        }
    }

    static void RecalculateGridNormals(List<Vector3> positions, List<Vector3> normals, int firstVertex, int sampleCount, int rowCount)
    {
        for (int sampleIndex = 0; sampleIndex < sampleCount; sampleIndex++)
        {
            for (int row = 0; row < rowCount; row++)
            {
                int previousSample = math.max(sampleIndex - 1, 0);
                int nextSample = math.min(sampleIndex + 1, sampleCount - 1);
                int previousRow = math.max(row - 1, 0);
                int nextRow = math.min(row + 1, rowCount - 1);
                Vector3 alongTangent = positions[firstVertex + nextSample * rowCount + row] - positions[firstVertex + previousSample * rowCount + row];
                Vector3 acrossTangent = positions[firstVertex + sampleIndex * rowCount + nextRow] - positions[firstVertex + sampleIndex * rowCount + previousRow];
                Vector3 normal = Vector3.Cross(acrossTangent, alongTangent);
                if (normal.sqrMagnitude < 1e-10f)
                    continue;
                normal.Normalize();
                if (normal.y < 0f)
                    normal = -normal;
                normals[firstVertex + sampleIndex * rowCount + row] = normal;
            }
        }
    }
}
#endif
