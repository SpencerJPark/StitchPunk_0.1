using System.Collections.Generic;
using Unity.Mathematics;

public static class TerrainCellArrangement
{
    public const float SnapToleranceMetres = 1e-5f;

    private const float MinimumPieceAreaSquareMetres = 1e-8f;
    private const float EarMinimumCross = 1e-9f;
    private const float ParallelDenominatorLimit = 1e-12f;

    private struct VertexAlongSegment
    {
        public float fraction;
        public int vertexIndex;
    }

    private struct NeighborEntry
    {
        public int vertexIndex;
        public float angle;
    }

    public static bool ClipSegmentToRect(float2 start, float2 end, float2 rectMin, float2 rectMax, out float2 clippedStart, out float2 clippedEnd)
    {
        float2 direction = end - start;
        float entryFraction = 0f;
        float exitFraction = 1f;
        clippedStart = start;
        clippedEnd = end;
        if (!ClipAgainstSlab(-direction.x, start.x - rectMin.x, ref entryFraction, ref exitFraction)) return false;
        if (!ClipAgainstSlab(direction.x, rectMax.x - start.x, ref entryFraction, ref exitFraction)) return false;
        if (!ClipAgainstSlab(-direction.y, start.y - rectMin.y, ref entryFraction, ref exitFraction)) return false;
        if (!ClipAgainstSlab(direction.y, rectMax.y - start.y, ref entryFraction, ref exitFraction)) return false;
        clippedStart = start + entryFraction * direction;
        clippedEnd = start + exitFraction * direction;
        return true;
    }

    private static bool ClipAgainstSlab(float directionTerm, float distanceInside, ref float entryFraction, ref float exitFraction)
    {
        if (directionTerm == 0f) return distanceInside >= 0f;
        float fraction = distanceInside / directionTerm;
        if (directionTerm < 0f)
        {
            if (fraction > exitFraction) return false;
            entryFraction = math.max(entryFraction, fraction);
        }
        else
        {
            if (fraction < entryFraction) return false;
            exitFraction = math.min(exitFraction, fraction);
        }
        return true;
    }

    public static float SignedArea(IReadOnlyList<float2> polygon)
    {
        float doubledArea = 0f;
        int count = polygon.Count;
        for (int index = 0; index < count; index++)
        {
            float2 current = polygon[index];
            float2 next = polygon[(index + 1) % count];
            doubledArea += current.x * next.y - next.x * current.y;
        }
        return doubledArea * 0.5f;
    }

    public static List<List<float2>> SplitCell(float2 cellMin, float2 cellMax, IReadOnlyList<float4> segments, int maxSubdivisionDepth = 3)
    {
        List<List<float2>> pieces = new List<List<float2>>();
        SplitCellRecursive(cellMin, cellMax, segments, 0, maxSubdivisionDepth, pieces);
        return pieces;
    }

    private static void SplitCellRecursive(float2 cellMin, float2 cellMax, IReadOnlyList<float4> segments, int depth, int maxDepth, List<List<float2>> output)
    {
        if (segments == null || segments.Count == 0)
        {
            output.Add(new List<float2>(4)
            {
                cellMin,
                new float2(cellMax.x, cellMin.y),
                cellMax,
                new float2(cellMin.x, cellMax.y)
            });
            return;
        }

        List<float2> vertices = new List<float2>(16);
        List<int2> edges = new List<int2>(16);
        BuildPlanarGraph(cellMin, cellMax, segments, vertices, edges);

        bool[] edgeAlive = new bool[edges.Count];
        for (int edgeIndex = 0; edgeIndex < edgeAlive.Length; edgeIndex++)
            edgeAlive[edgeIndex] = true;
        PruneDanglingEdges(vertices.Count, edges, edgeAlive);

        List<int> floatingEdgeIndices = new List<int>();
        FindFloatingEdges(vertices.Count, edges, edgeAlive, floatingEdgeIndices);
        if (floatingEdgeIndices.Count > 0)
        {
            if (depth < maxDepth)
            {
                SubdivideAndRecurse(cellMin, cellMax, segments, depth, maxDepth, output);
                return;
            }
            foreach (int floatingEdgeIndex in floatingEdgeIndices)
                edgeAlive[floatingEdgeIndex] = false;
        }

        List<List<int>> faces = ExtractFaces(vertices, edges, edgeAlive);

        // A face that visits a vertex twice has a slit or pinch; smaller cells separate it.
        if (depth < maxDepth)
        {
            foreach (List<int> face in faces)
            {
                if (HasRepeatedVertex(face))
                {
                    SubdivideAndRecurse(cellMin, cellMax, segments, depth, maxDepth, output);
                    return;
                }
            }
        }

        foreach (List<int> face in faces)
        {
            List<float2> polygon = new List<float2>(face.Count);
            foreach (int vertexIndex in face)
                polygon.Add(vertices[vertexIndex]);
            output.Add(polygon);
        }
    }

    private static void SubdivideAndRecurse(float2 cellMin, float2 cellMax, IReadOnlyList<float4> segments, int depth, int maxDepth, List<List<float2>> output)
    {
        float2 center = (cellMin + cellMax) * 0.5f;
        for (int row = 0; row < 2; row++)
        {
            for (int column = 0; column < 2; column++)
            {
                float2 subCellMin = new float2(column == 0 ? cellMin.x : center.x, row == 0 ? cellMin.y : center.y);
                float2 subCellMax = new float2(column == 0 ? center.x : cellMax.x, row == 0 ? center.y : cellMax.y);
                List<float4> clippedSegments = new List<float4>(segments.Count);
                for (int segmentIndex = 0; segmentIndex < segments.Count; segmentIndex++)
                {
                    float4 segment = segments[segmentIndex];
                    if (!ClipSegmentToRect(segment.xy, segment.zw, subCellMin, subCellMax, out float2 clippedStart, out float2 clippedEnd))
                        continue;
                    if (math.lengthsq(clippedEnd - clippedStart) < SnapToleranceMetres * SnapToleranceMetres)
                        continue;
                    clippedSegments.Add(new float4(clippedStart, clippedEnd));
                }
                SplitCellRecursive(subCellMin, subCellMax, clippedSegments, depth + 1, maxDepth, output);
            }
        }
    }

    private static void BuildPlanarGraph(float2 cellMin, float2 cellMax, IReadOnlyList<float4> segments, List<float2> vertices, List<int2> edges)
    {
        float2 cornerBottomLeft = cellMin;
        float2 cornerBottomRight = new float2(cellMax.x, cellMin.y);
        float2 cornerTopRight = cellMax;
        float2 cornerTopLeft = new float2(cellMin.x, cellMax.y);
        AddOrFindVertex(vertices, cornerBottomLeft);
        AddOrFindVertex(vertices, cornerBottomRight);
        AddOrFindVertex(vertices, cornerTopRight);
        AddOrFindVertex(vertices, cornerTopLeft);

        List<float4> allSegments = new List<float4>(segments.Count + 4);
        for (int segmentIndex = 0; segmentIndex < segments.Count; segmentIndex++)
        {
            float4 segment = segments[segmentIndex];
            if (math.lengthsq(segment.zw - segment.xy) < SnapToleranceMetres * SnapToleranceMetres)
                continue;
            allSegments.Add(segment);
        }
        allSegments.Add(new float4(cornerBottomLeft, cornerBottomRight));
        allSegments.Add(new float4(cornerBottomRight, cornerTopRight));
        allSegments.Add(new float4(cornerTopRight, cornerTopLeft));
        allSegments.Add(new float4(cornerTopLeft, cornerBottomLeft));

        for (int segmentIndex = 0; segmentIndex < allSegments.Count; segmentIndex++)
        {
            AddOrFindVertex(vertices, allSegments[segmentIndex].xy);
            AddOrFindVertex(vertices, allSegments[segmentIndex].zw);
        }

        for (int firstIndex = 0; firstIndex < allSegments.Count; firstIndex++)
        {
            for (int secondIndex = firstIndex + 1; secondIndex < allSegments.Count; secondIndex++)
            {
                if (TryFindIntersection(allSegments[firstIndex], allSegments[secondIndex], out float2 intersection))
                    AddOrFindVertex(vertices, intersection);
            }
        }

        HashSet<long> knownEdgeKeys = new HashSet<long>();
        List<VertexAlongSegment> verticesAlongSegment = new List<VertexAlongSegment>(8);
        for (int segmentIndex = 0; segmentIndex < allSegments.Count; segmentIndex++)
        {
            float2 segmentStart = allSegments[segmentIndex].xy;
            float2 segmentDirection = allSegments[segmentIndex].zw - segmentStart;
            float segmentLengthSquared = math.lengthsq(segmentDirection);
            verticesAlongSegment.Clear();
            for (int vertexIndex = 0; vertexIndex < vertices.Count; vertexIndex++)
            {
                float fraction = math.clamp(math.dot(vertices[vertexIndex] - segmentStart, segmentDirection) / segmentLengthSquared, 0f, 1f);
                float2 closestPoint = segmentStart + fraction * segmentDirection;
                if (math.lengthsq(vertices[vertexIndex] - closestPoint) > SnapToleranceMetres * SnapToleranceMetres)
                    continue;
                InsertSortedByFraction(verticesAlongSegment, new VertexAlongSegment { fraction = fraction, vertexIndex = vertexIndex });
            }
            for (int entryIndex = 0; entryIndex + 1 < verticesAlongSegment.Count; entryIndex++)
            {
                int lowerVertex = verticesAlongSegment[entryIndex].vertexIndex;
                int upperVertex = verticesAlongSegment[entryIndex + 1].vertexIndex;
                if (lowerVertex == upperVertex) continue;
                int smallerVertex = math.min(lowerVertex, upperVertex);
                int largerVertex = math.max(lowerVertex, upperVertex);
                long edgeKey = ((long)smallerVertex << 32) | (uint)largerVertex;
                if (knownEdgeKeys.Add(edgeKey))
                    edges.Add(new int2(smallerVertex, largerVertex));
            }
        }
    }

    private static void InsertSortedByFraction(List<VertexAlongSegment> entries, VertexAlongSegment entry)
    {
        entries.Add(entry);
        int position = entries.Count - 1;
        while (position > 0 && entries[position - 1].fraction > entry.fraction)
        {
            entries[position] = entries[position - 1];
            position--;
        }
        entries[position] = entry;
    }

    private static int AddOrFindVertex(List<float2> vertices, float2 point)
    {
        float toleranceSquared = SnapToleranceMetres * SnapToleranceMetres;
        for (int vertexIndex = 0; vertexIndex < vertices.Count; vertexIndex++)
        {
            if (math.lengthsq(vertices[vertexIndex] - point) <= toleranceSquared)
                return vertexIndex;
        }
        vertices.Add(point);
        return vertices.Count - 1;
    }

    private static float Cross2D(float2 first, float2 second)
    {
        return first.x * second.y - first.y * second.x;
    }

    private static bool TryFindIntersection(float4 first, float4 second, out float2 point)
    {
        point = default;
        float2 firstStart = first.xy;
        float2 firstDirection = first.zw - first.xy;
        float2 secondDirection = second.zw - second.xy;
        float denominator = Cross2D(firstDirection, secondDirection);
        if (math.abs(denominator) < ParallelDenominatorLimit) return false;
        float2 offset = second.xy - firstStart;
        float firstFraction = Cross2D(offset, secondDirection) / denominator;
        float secondFraction = Cross2D(offset, firstDirection) / denominator;
        if (firstFraction < -SnapToleranceMetres || firstFraction > 1f + SnapToleranceMetres) return false;
        if (secondFraction < -SnapToleranceMetres || secondFraction > 1f + SnapToleranceMetres) return false;
        point = firstStart + firstFraction * firstDirection;
        return true;
    }

    private static void PruneDanglingEdges(int vertexCount, List<int2> edges, bool[] edgeAlive)
    {
        int[] degrees = new int[vertexCount];
        for (int edgeIndex = 0; edgeIndex < edges.Count; edgeIndex++)
        {
            degrees[edges[edgeIndex].x]++;
            degrees[edges[edgeIndex].y]++;
        }
        bool removedAny = true;
        while (removedAny)
        {
            removedAny = false;
            for (int edgeIndex = 0; edgeIndex < edges.Count; edgeIndex++)
            {
                if (!edgeAlive[edgeIndex]) continue;
                if (degrees[edges[edgeIndex].x] > 1 && degrees[edges[edgeIndex].y] > 1) continue;
                edgeAlive[edgeIndex] = false;
                degrees[edges[edgeIndex].x]--;
                degrees[edges[edgeIndex].y]--;
                removedAny = true;
            }
        }
    }

    // Vertex 0 is a cell corner, and the four corners are always joined by the boundary edges.
    private static void FindFloatingEdges(int vertexCount, List<int2> edges, bool[] edgeAlive, List<int> floatingEdgeIndices)
    {
        int[] parents = new int[vertexCount];
        for (int vertexIndex = 0; vertexIndex < vertexCount; vertexIndex++)
            parents[vertexIndex] = vertexIndex;
        for (int edgeIndex = 0; edgeIndex < edges.Count; edgeIndex++)
        {
            if (!edgeAlive[edgeIndex]) continue;
            int rootFirst = FindRoot(parents, edges[edgeIndex].x);
            int rootSecond = FindRoot(parents, edges[edgeIndex].y);
            if (rootFirst != rootSecond) parents[rootFirst] = rootSecond;
        }
        int boundaryRoot = FindRoot(parents, 0);
        for (int edgeIndex = 0; edgeIndex < edges.Count; edgeIndex++)
        {
            if (!edgeAlive[edgeIndex]) continue;
            if (FindRoot(parents, edges[edgeIndex].x) != boundaryRoot)
                floatingEdgeIndices.Add(edgeIndex);
        }
    }

    private static int FindRoot(int[] parents, int vertexIndex)
    {
        while (parents[vertexIndex] != vertexIndex)
        {
            parents[vertexIndex] = parents[parents[vertexIndex]];
            vertexIndex = parents[vertexIndex];
        }
        return vertexIndex;
    }

    private static List<List<int>> ExtractFaces(List<float2> vertices, List<int2> edges, bool[] edgeAlive)
    {
        int vertexCount = vertices.Count;
        List<NeighborEntry>[] neighborsByVertex = new List<NeighborEntry>[vertexCount];
        for (int vertexIndex = 0; vertexIndex < vertexCount; vertexIndex++)
            neighborsByVertex[vertexIndex] = new List<NeighborEntry>(4);
        for (int edgeIndex = 0; edgeIndex < edges.Count; edgeIndex++)
        {
            if (!edgeAlive[edgeIndex]) continue;
            int2 edge = edges[edgeIndex];
            InsertSortedByAngle(neighborsByVertex[edge.x], vertices[edge.x], edge.y, vertices[edge.y]);
            InsertSortedByAngle(neighborsByVertex[edge.y], vertices[edge.y], edge.x, vertices[edge.x]);
        }

        int[] halfEdgeOffsets = new int[vertexCount + 1];
        for (int vertexIndex = 0; vertexIndex < vertexCount; vertexIndex++)
            halfEdgeOffsets[vertexIndex + 1] = halfEdgeOffsets[vertexIndex] + neighborsByVertex[vertexIndex].Count;
        int halfEdgeCount = halfEdgeOffsets[vertexCount];
        bool[] visited = new bool[halfEdgeCount];

        List<List<int>> faces = new List<List<int>>();
        List<float2> facePolygon = new List<float2>();
        for (int startVertex = 0; startVertex < vertexCount; startVertex++)
        {
            for (int startNeighbor = 0; startNeighbor < neighborsByVertex[startVertex].Count; startNeighbor++)
            {
                if (visited[halfEdgeOffsets[startVertex] + startNeighbor]) continue;

                List<int> faceVertices = new List<int>();
                int currentVertex = startVertex;
                int currentNeighbor = startNeighbor;
                int stepsLeft = halfEdgeCount + 1;
                while (stepsLeft-- > 0)
                {
                    visited[halfEdgeOffsets[currentVertex] + currentNeighbor] = true;
                    faceVertices.Add(currentVertex);
                    int targetVertex = neighborsByVertex[currentVertex][currentNeighbor].vertexIndex;
                    List<NeighborEntry> targetNeighbors = neighborsByVertex[targetVertex];
                    int twinPosition = 0;
                    while (targetNeighbors[twinPosition].vertexIndex != currentVertex)
                        twinPosition++;
                    // Next edge is the first one clockwise from the twin, which keeps the face on the left.
                    currentNeighbor = (twinPosition - 1 + targetNeighbors.Count) % targetNeighbors.Count;
                    currentVertex = targetVertex;
                    if (currentVertex == startVertex && currentNeighbor == startNeighbor) break;
                }

                facePolygon.Clear();
                foreach (int faceVertex in faceVertices)
                    facePolygon.Add(vertices[faceVertex]);
                if (SignedArea(facePolygon) >= MinimumPieceAreaSquareMetres)
                    faces.Add(faceVertices);
            }
        }
        return faces;
    }

    private static void InsertSortedByAngle(List<NeighborEntry> neighbors, float2 origin, int neighborIndex, float2 neighborPoint)
    {
        float2 direction = neighborPoint - origin;
        NeighborEntry entry = new NeighborEntry { vertexIndex = neighborIndex, angle = math.atan2(direction.y, direction.x) };
        neighbors.Add(entry);
        int position = neighbors.Count - 1;
        while (position > 0 && neighbors[position - 1].angle > entry.angle)
        {
            neighbors[position] = neighbors[position - 1];
            position--;
        }
        neighbors[position] = entry;
    }

    private static bool HasRepeatedVertex(List<int> face)
    {
        for (int firstPosition = 0; firstPosition < face.Count; firstPosition++)
        {
            for (int secondPosition = firstPosition + 1; secondPosition < face.Count; secondPosition++)
            {
                if (face[firstPosition] == face[secondPosition]) return true;
            }
        }
        return false;
    }

    public static List<int> TriangulateSimplePolygon(IReadOnlyList<float2> polygon)
    {
        int count = polygon.Count;
        List<int> triangles = new List<int>(math.max(0, (count - 2) * 3));
        if (count < 3) return triangles;

        List<int> remaining = new List<int>(count);
        for (int index = 0; index < count; index++)
            remaining.Add(index);

        while (remaining.Count > 3)
        {
            int earPosition = FindEarPosition(polygon, remaining);
            int remainingCount = remaining.Count;
            triangles.Add(remaining[(earPosition + remainingCount - 1) % remainingCount]);
            triangles.Add(remaining[earPosition]);
            triangles.Add(remaining[(earPosition + 1) % remainingCount]);
            remaining.RemoveAt(earPosition);
        }
        triangles.Add(remaining[0]);
        triangles.Add(remaining[1]);
        triangles.Add(remaining[2]);
        return triangles;
    }

    // Falls back to the most convex vertex so a degenerate input still terminates.
    private static int FindEarPosition(IReadOnlyList<float2> polygon, List<int> remaining)
    {
        int remainingCount = remaining.Count;
        int bestPosition = 0;
        float bestCross = float.NegativeInfinity;
        for (int position = 0; position < remainingCount; position++)
        {
            int previousIndex = remaining[(position + remainingCount - 1) % remainingCount];
            int currentIndex = remaining[position];
            int nextIndex = remaining[(position + 1) % remainingCount];
            float2 previousPoint = polygon[previousIndex];
            float2 currentPoint = polygon[currentIndex];
            float2 nextPoint = polygon[nextIndex];
            float cross = Cross2D(currentPoint - previousPoint, nextPoint - currentPoint);
            if (cross > bestCross)
            {
                bestCross = cross;
                bestPosition = position;
            }
            if (cross <= EarMinimumCross) continue;
            if (!TriangleContainsAnyOtherVertex(polygon, remaining, previousIndex, currentIndex, nextIndex))
                return position;
        }
        return bestPosition;
    }

    private static bool TriangleContainsAnyOtherVertex(IReadOnlyList<float2> polygon, List<int> remaining, int previousIndex, int currentIndex, int nextIndex)
    {
        float2 previousPoint = polygon[previousIndex];
        float2 currentPoint = polygon[currentIndex];
        float2 nextPoint = polygon[nextIndex];
        for (int position = 0; position < remaining.Count; position++)
        {
            int candidateIndex = remaining[position];
            if (candidateIndex == previousIndex || candidateIndex == currentIndex || candidateIndex == nextIndex) continue;
            float2 candidate = polygon[candidateIndex];
            if (Cross2D(currentPoint - previousPoint, candidate - previousPoint) < -SnapToleranceMetres) continue;
            if (Cross2D(nextPoint - currentPoint, candidate - currentPoint) < -SnapToleranceMetres) continue;
            if (Cross2D(previousPoint - nextPoint, candidate - nextPoint) < -SnapToleranceMetres) continue;
            return true;
        }
        return false;
    }
}
