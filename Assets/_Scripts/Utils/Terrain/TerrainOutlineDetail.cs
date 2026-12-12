using System.Collections.Generic;
using Unity.Mathematics;

// MC-D4 / MC-D4b: plateau-local outline detail; never reads world position, so moving a plateau never reshapes it.
public static class TerrainOutlineDetail
{
    public const float MinimumOutlineCornerDegrees = 35f;
    private const float MinPointSpacingMetres = 0.2f;
    private const float DefaultNotchSideSkewDegrees = 15f;
    private const float RaggedBiteSkewThresholdDegrees = 30f;
    private const float RaggedFloorOffsetFractionOfDepth = 0.35f;
    private const float MinNotchWidthMetres = 0.4f;
    private const uint SlabSeedSalt = 0x5BD1E995u;
    private const uint CoarseCrumbleSalt = 0x1B873593u;
    private const uint FineCrumbleSalt = 0xCC9E2D51u;
    private const float CoarseSplitMinSegmentMetres = 2f;
    private const float CoarseSubRunMinMetres = 2f;
    private const float CoarseSubRunMaxMetres = 6f;
    private const float CoarsePushMinMetres = 0.05f;
    private const float CoarsePushMaxMetres = 0.22f;
    private const float CoarsePushCapFractionOfRun = 0.3f;
    private const float FineSplitMinSegmentMetres = 0.6f;
    private const float FineSplitChance = 0.6f;
    private const float FineSubRunMinMetres = 0.3f;
    private const float FineSubRunMaxMetres = 0.9f;
    private const float FinePushMinMetres = 0.03f;
    private const float FinePushMaxMetres = 0.15f;
    private const float FineBiteChancePerBreak = 0.2f;
    private const float FineBiteWidthMinMetres = 0.3f;
    private const float FineBiteWidthMaxMetres = 0.6f;
    private const float FineBiteDepthMinMetres = 0.15f;
    private const float FineBiteDepthMaxMetres = 0.35f;
    private const uint ArcChunkSalt = 0x85EBCA6Bu;
    private const float ArcChunkGapMinMetres = 3.5f;
    private const float ArcChunkGapMaxMetres = 30f;
    private const float ArcChunkWidthMinMetres = 0.8f;
    private const float ArcChunkWidthMaxMetres = 5f;
    private const float ArcChunkDepthMinMetres = 0.25f;
    private const float ArcChunkDepthMaxMetres = 1.4f;
    // Round 15: a deep bite with near-vertical sides drew the Edges1 right-rim "merlon" (two side walls facing sideways at the camera).
    // 0.4 deep with 0.6-0.9 x depth sides still read as a battlement gap; sides about 45 degrees or gentler (round 15 decision).
    private const float ArcChunkDepthCapFractionOfWidth = 0.3f;
    private const float ArcChunkBiteChance = 0.4f;
    // A jut that is nearly as deep as wide, with a vertical side and flat top, reads as a square merlon; 0.45-0.7 x depth
    // sides still drew vertical side walls at the Edges1 camera (round 15), so a jut side is about 45 degrees or gentler.
    private const float ArcChunkJutDepthCapFractionOfWidth = 0.35f;
    private const float ArcChunkJutSteepSkewMinFractionOfDepth = 0.9f;
    private const float ArcChunkJutSteepSkewMaxFractionOfDepth = 1.4f;
    private const float ArcChunkJutBendMinFraction = 0.25f;
    private const float ArcChunkJutBendMaxFraction = 0.45f;
    private const float ArcChunkSteepSkewMinFractionOfDepth = 1.0f;
    private const float ArcChunkSteepSkewMaxFractionOfDepth = 1.5f;
    private const float ArcChunkLongSkewMinFractionOfDepth = 0.9f;
    private const float ArcChunkLongSkewMaxFractionOfDepth = 2.5f;
    private const float ArcChunkSkewSumMaxFractionOfWidth = 0.8f;
    private const float ArcChunkBreakMinFraction = 0.3f;
    private const float ArcChunkBreakMaxFraction = 0.7f;
    private const float ArcChunkBreakOffsetFractionOfDepth = 0.35f;
    private const float ArcChunkFarDepthMinFraction = 0.55f;
    private const float ArcChunkBiteBendMinFractionOfDepth = 0.3f;
    private const float ArcChunkBiteBendMaxFractionOfDepth = 0.6f;
    private const float ArcChunkMaxCornerTurnDegrees = 60f;

    private class NotchFeature
    {
        public int kind;
        public float centerFraction;
        public float widthMetres;
        public float depthMetres;
        public float skewStartMetres;
        public float skewEndMetres;
        public bool raggedBite;
        public float floorOffsetMetres;
        public bool floorOffsetOnEnd;
        public bool enabled;
    }

    private class EdgeDetail
    {
        public float2 start;
        public float2 end;
        public float2 direction;
        public float2 outwardNormal;
        public float lengthMetres;
        public List<float> boundaryDistances = new List<float>();
        public List<float> boundaryJitters = new List<float>();
        public List<bool> boundaryJitterEnabled = new List<bool>();
        public List<NotchFeature> notches = new List<NotchFeature>();
    }

    // The cheap first stage of BuildDetailedOutline (~0.1 ms against ~20 ms for the whole outline). Catmull-Rom overshoots long
    // straight edges by metres, but the detail stages after it stay within centimetres of this polygon.
    public static List<float2> BuildSmoothedControlPolygon(IReadOnlyList<float2> controlPointsLocal, in TerrainOutlineDetailSettings settings)
    {
        List<float2> control = NormaliseToCounterClockwise(controlPointsLocal);
        if (control.Count < 3)
        {
            return control;
        }

        return SmoothControlPolygonWithCatmullRom(control, settings.curveSmoothing01);
    }

    public static List<float2> BuildDetailedOutline(IReadOnlyList<float2> controlPointsLocal, in TerrainOutlineDetailSettings settings, uint seed)
    {
        List<float2> control = BuildSmoothedControlPolygon(controlPointsLocal, settings);
        if (control.Count < 3)
        {
            return control;
        }

        // The whole pipeline runs relative to the first control point so float rounding does not depend on world position.
        float2 pipelineOrigin = control[0];
        for (int pointIndex = 0; pointIndex < control.Count; pointIndex++)
        {
            control[pointIndex] -= pipelineOrigin;
        }
        List<float2> relativeResult = BuildDetailedOutlineRelativeToOrigin(control, settings, seed);
        for (int pointIndex = 0; pointIndex < relativeResult.Count; pointIndex++)
        {
            relativeResult[pointIndex] += pipelineOrigin;
        }
        return relativeResult;
    }

    private const float CurveSampleChordMetres = 0.5f;

    // Closed centripetal Catmull-Rom through the control points (they stay on the curve), blended toward the straight polyline.
    private static List<float2> SmoothControlPolygonWithCatmullRom(List<float2> control, float curveSmoothing01)
    {
        float blend = math.saturate(curveSmoothing01);
        if (blend <= 0f)
        {
            return control;
        }
        List<float2> distinctPoints = new List<float2>(control.Count);
        foreach (float2 point in control)
        {
            if (distinctPoints.Count == 0 || math.distance(distinctPoints[distinctPoints.Count - 1], point) > 1e-4f)
            {
                distinctPoints.Add(point);
            }
        }
        while (distinctPoints.Count > 1 && math.distance(distinctPoints[0], distinctPoints[distinctPoints.Count - 1]) <= 1e-4f)
        {
            distinctPoints.RemoveAt(distinctPoints.Count - 1);
        }
        int pointCount = distinctPoints.Count;
        if (pointCount < 4)
        {
            return control;
        }

        List<float2> smoothed = new List<float2>();
        for (int segmentIndex = 0; segmentIndex < pointCount; segmentIndex++)
        {
            float2 pointBefore = distinctPoints[(segmentIndex + pointCount - 1) % pointCount];
            float2 segmentStart = distinctPoints[segmentIndex];
            float2 segmentEnd = distinctPoints[(segmentIndex + 1) % pointCount];
            float2 pointAfter = distinctPoints[(segmentIndex + 2) % pointCount];

            float knotStart = math.sqrt(math.distance(pointBefore, segmentStart));
            float knotSegmentStart = knotStart;
            float knotSegmentEnd = knotSegmentStart + math.sqrt(math.distance(segmentStart, segmentEnd));
            float knotAfter = knotSegmentEnd + math.sqrt(math.distance(segmentEnd, pointAfter));
            float knotBefore = 0f;
            knotSegmentStart = math.max(knotSegmentStart, 1e-4f);
            knotSegmentEnd = math.max(knotSegmentEnd, knotSegmentStart + 1e-4f);
            knotAfter = math.max(knotAfter, knotSegmentEnd + 1e-4f);

            int sampleCount = math.max(1, (int)math.ceil(math.distance(segmentStart, segmentEnd) / CurveSampleChordMetres));
            for (int sampleIndex = 0; sampleIndex < sampleCount; sampleIndex++)
            {
                float fraction = sampleIndex / (float)sampleCount;
                float knotTime = math.lerp(knotSegmentStart, knotSegmentEnd, fraction);
                float2 firstA = ((knotSegmentStart - knotTime) * pointBefore + (knotTime - knotBefore) * segmentStart) / (knotSegmentStart - knotBefore);
                float2 firstB = ((knotSegmentEnd - knotTime) * segmentStart + (knotTime - knotSegmentStart) * segmentEnd) / (knotSegmentEnd - knotSegmentStart);
                float2 firstC = ((knotAfter - knotTime) * segmentEnd + (knotTime - knotSegmentEnd) * pointAfter) / (knotAfter - knotSegmentEnd);
                float2 secondA = ((knotSegmentEnd - knotTime) * firstA + (knotTime - knotBefore) * firstB) / (knotSegmentEnd - knotBefore);
                float2 secondB = ((knotAfter - knotTime) * firstB + (knotTime - knotSegmentStart) * firstC) / (knotAfter - knotSegmentStart);
                float2 curvePoint = ((knotSegmentEnd - knotTime) * secondA + (knotTime - knotSegmentStart) * secondB) / (knotSegmentEnd - knotSegmentStart);
                float2 polylinePoint = math.lerp(segmentStart, segmentEnd, fraction);
                smoothed.Add(math.lerp(polylinePoint, curvePoint, blend));
            }
        }
        return smoothed;
    }

    private static List<float2> BuildDetailedOutlineRelativeToOrigin(List<float2> control, in TerrainOutlineDetailSettings settings, uint seed)
    {
        List<EdgeDetail> edges = new List<EdgeDetail>(control.Count);
        for (int edgeIndex = 0; edgeIndex < control.Count; edgeIndex++)
        {
            edges.Add(BuildEdgeDetail(control[edgeIndex], control[(edgeIndex + 1) % control.Count], settings, seed, edgeIndex));
        }

        List<float2> outline = new List<float2>();
        List<bool> isControl = new List<bool>();
        Assemble(edges, outline, isControl);
        bool guardEnabled = !SelfIntersects(outline);

        // Features are accepted greedily in edge order; a feature that would cross the outline is switched back off.
        foreach (EdgeDetail edge in edges)
        {
            for (int boundaryIndex = 1; boundaryIndex < edge.boundaryJitters.Count - 1; boundaryIndex++)
            {
                if (edge.boundaryJitters[boundaryIndex] == 0f)
                {
                    continue;
                }
                edge.boundaryJitterEnabled[boundaryIndex] = true;
                if (guardEnabled && AssembleSelfIntersects(edges))
                {
                    edge.boundaryJitterEnabled[boundaryIndex] = false;
                }
            }
            foreach (NotchFeature notch in edge.notches)
            {
                if (notch.kind == 0)
                {
                    continue;
                }
                notch.enabled = true;
                if (guardEnabled && AssembleSelfIntersects(edges))
                {
                    notch.enabled = false;
                }
            }
        }

        Assemble(edges, outline, isControl);

        int chaikinPassCount = (int)math.round(math.saturate(settings.roundness01) * 3f);
        for (int passIndex = 0; passIndex < chaikinPassCount; passIndex++)
        {
            outline = ChaikinPass(outline);
        }
        if (chaikinPassCount > 0)
        {
            isControl = new List<bool>(new bool[outline.Count]);
            RemoveCloseNeighbours(outline, isControl);
        }

        List<float2> preCrumbleOutline = new List<float2>(outline);
        if (settings.crumbleStrength01 > 0f)
        {
            outline = CrumbleOutline(outline, seed, settings.crumbleStrength01);
        }
        if (settings.arcChunkStrength01 > 0f)
        {
            outline = AddArcLengthChunks(outline, seed, settings.arcChunkStrength01);
        }
        // A wall cannot fit a hairpin wedge; the rim tore open (round 12).
        RemoveSpikes(outline);
        if (SelfIntersects(outline))
        {
            outline = preCrumbleOutline;
            RemoveSpikes(outline);
        }
        isControl = new List<bool>(new bool[outline.Count]);
        RemoveCloseNeighbours(outline, isControl);
        // Dropping a close neighbour can leave a new sharp corner, so the spike pass runs last as well.
        RemoveSpikes(outline);
        return outline;
    }

    private struct ArcChunk
    {
        public float startArc;
        public float endArc;
        public float nearSkew;
        public float farSkew;
        public float nearDepth;
        public float farDepth;
        public float outwardSign;
        public float breakFraction;
        public float breakDepthOffset;
        public float gapEndArc;
        public bool gapAfterIsStraight;
    }

    private const float StraightGapChance = 0.7f;
    private const float StraightGapMaxDeviationMetres = 0.35f;

    // Removes the points inside a gap so it becomes one clean straight run; null when that would cut a bend.
    private static List<float2> StraightenGap(List<float2> outline, float gapStartArc, float gapEndArc)
    {
        int count = outline.Count;
        float[] cumulative = ComputeCumulativeArc(outline);
        if (gapEndArc >= cumulative[count] - 0.05f || gapEndArc - gapStartArc < 0.2f)
        {
            return null;
        }
        int startSegment = FindSegmentIndex(cumulative, count, gapStartArc);
        int endSegment = FindSegmentIndex(cumulative, count, gapEndArc);
        float2 startDirection = SegmentDirection(outline, startSegment);
        float2 endDirection = SegmentDirection(outline, endSegment);
        float2 startPoint = outline[startSegment] + startDirection * (gapStartArc - cumulative[startSegment]);
        float2 endPoint = outline[endSegment] + endDirection * (gapEndArc - cumulative[endSegment]);
        float2 runDirection = math.normalizesafe(endPoint - startPoint);
        float2 runNormal = new float2(runDirection.y, -runDirection.x);
        List<float2> result = new List<float2>(count + 2);
        bool startPointAdded = false;
        bool endPointAdded = false;
        for (int vertexIndex = 0; vertexIndex < count; vertexIndex++)
        {
            float vertexArc = cumulative[vertexIndex];
            if (vertexArc <= gapStartArc + 1e-4f)
            {
                result.Add(outline[vertexIndex]);
                continue;
            }
            if (!startPointAdded)
            {
                startPointAdded = true;
                if (result.Count == 0 || cumulative[vertexIndex - 1] < gapStartArc - 1e-4f)
                {
                    result.Add(startPoint);
                }
            }
            if (vertexArc < gapEndArc - 1e-4f)
            {
                if (math.abs(math.dot(outline[vertexIndex] - startPoint, runNormal)) > StraightGapMaxDeviationMetres)
                {
                    return null;
                }
                continue;
            }
            if (!endPointAdded)
            {
                endPointAdded = true;
                if (vertexArc > gapEndArc + 1e-4f)
                {
                    result.Add(endPoint);
                }
            }
            result.Add(outline[vertexIndex]);
        }
        return result;
    }

    // x = start arc, y = end arc. Heavy-tailed gaps give long quiet runs broken by a few large chunks, never a tooth row.
    // Public only so the EditMode tests assembly can reach it; there is no InternalsVisibleTo.
    public static List<float2> LayArcChunkSpans(float totalArcMetres, uint seed)
    {
        List<float2> spans = new List<float2>();
        Unity.Mathematics.Random spanRng = new Unity.Mathematics.Random(math.max(1u, math.hash(new uint2(seed ^ ArcChunkSalt ^ 0x27D4EB2Fu, 1u))));
        float arc = ArcChunkGapMinMetres + (ArcChunkGapMaxMetres - ArcChunkGapMinMetres) * math.pow(spanRng.NextFloat(), 4f);
        while (true)
        {
            float widthSample = spanRng.NextFloat();
            float width = ArcChunkWidthMinMetres + (ArcChunkWidthMaxMetres - ArcChunkWidthMinMetres) * widthSample * widthSample;
            float gapSample = spanRng.NextFloat();
            float gap = ArcChunkGapMinMetres + (ArcChunkGapMaxMetres - ArcChunkGapMinMetres) * gapSample * gapSample * gapSample * gapSample;
            if (arc + width >= totalArcMetres - 0.1f)
            {
                break;
            }
            spans.Add(new float2(arc, arc + width));
            arc += width + gap;
        }
        return spans;
    }

    public struct ArcChunkShapeSample
    {
        public float width;
        public float depth;
        public float steepSideLength;
        public float longSideLength;
        public bool isJut;
    }

    public static ArcChunkShapeSample SampleArcChunkShape(float width, uint seed)
    {
        Unity.Mathematics.Random rng = new Unity.Mathematics.Random(math.max(1u, math.hash(new uint2(seed ^ ArcChunkSalt, 0u))));
        ArcChunk chunk = RollArcChunk(ref rng, 0f, width, 1f);
        return new ArcChunkShapeSample
        {
            width = width,
            depth = chunk.nearDepth,
            steepSideLength = math.min(chunk.nearSkew, chunk.farSkew),
            longSideLength = math.max(chunk.nearSkew, chunk.farSkew),
            isJut = chunk.outwardSign > 0f,
        };
    }

    private static ArcChunk RollArcChunk(ref Unity.Mathematics.Random rng, float startArc, float endArc, float depthStrength01)
    {
        float width = endArc - startArc;
        bool isJut = rng.NextFloat() >= ArcChunkBiteChance;
        float depthCapFraction = isJut ? ArcChunkJutDepthCapFractionOfWidth : ArcChunkDepthCapFractionOfWidth;
        float depth = math.min(rng.NextFloat(ArcChunkDepthMinMetres, ArcChunkDepthMaxMetres), width * depthCapFraction) * depthStrength01;
        bool nearSideIsSteep = rng.NextFloat() < 0.5f;
        float steepMinFraction = isJut ? ArcChunkJutSteepSkewMinFractionOfDepth : ArcChunkSteepSkewMinFractionOfDepth;
        float steepMaxFraction = isJut ? ArcChunkJutSteepSkewMaxFractionOfDepth : ArcChunkSteepSkewMaxFractionOfDepth;
        float steepSkew = depth * rng.NextFloat(steepMinFraction, steepMaxFraction);
        float longSkew = depth * rng.NextFloat(ArcChunkLongSkewMinFractionOfDepth, ArcChunkLongSkewMaxFractionOfDepth);
        float skewSumLimit = width * ArcChunkSkewSumMaxFractionOfWidth;
        if (isJut)
        {
            // Trim the long side instead of rescaling both, so the jut's steep side keeps its minimum slant; the steep side takes at
            // most half the budget (0.4 x width >= 1.14 x depth at the 0.35 depth cap), so the trimmed long side never ends steeper.
            steepSkew = math.min(steepSkew, skewSumLimit * 0.5f);
            longSkew = math.max(math.min(longSkew, skewSumLimit - steepSkew), steepSkew);
        }
        float farDepthMinFraction = isJut ? 1f - ArcChunkJutBendMaxFraction : ArcChunkFarDepthMinFraction;
        float farDepthMaxFraction = isJut ? 1f - ArcChunkJutBendMinFraction : 1f;
        ArcChunk chunk = new ArcChunk
        {
            startArc = startArc,
            endArc = endArc,
            nearSkew = nearSideIsSteep ? steepSkew : longSkew,
            farSkew = nearSideIsSteep ? longSkew : steepSkew,
            nearDepth = depth,
            farDepth = depth * rng.NextFloat(farDepthMinFraction, farDepthMaxFraction),
            outwardSign = isJut ? 1f : -1f,
            breakFraction = rng.NextFloat(ArcChunkBreakMinFraction, ArcChunkBreakMaxFraction),
            breakDepthOffset = depth * rng.NextFloat(-ArcChunkBreakOffsetFractionOfDepth, ArcChunkBreakOffsetFractionOfDepth),
        };
        // Round 16: a bite whose break offset rolled near zero read as a wide flat-floored trough (Edges1 right rim); bites always bend.
        // Remapped from the existing roll (no extra draws), so every later chunk keeps its shape.
        if (!isJut && depth > 1e-5f)
        {
            float rolledFraction = chunk.breakDepthOffset / (depth * ArcChunkBreakOffsetFractionOfDepth);
            float bendSign = rolledFraction < 0f ? -1f : 1f;
            chunk.breakDepthOffset = depth * bendSign * math.lerp(ArcChunkBiteBendMinFractionOfDepth, ArcChunkBiteBendMaxFractionOfDepth, math.abs(rolledFraction));
        }
        // Keep a floor: slanted sides must not eat the whole chunk width.
        float skewSum = chunk.nearSkew + chunk.farSkew;
        if (skewSum >= skewSumLimit)
        {
            float skewScale = skewSumLimit / skewSum;
            chunk.nearSkew *= skewScale;
            chunk.farSkew *= skewScale;
        }
        return chunk;
    }

    // Plan-outline character must not depend on how densely the control polygon was traced, so chunks are laid by arc length.
    private static List<float2> AddArcLengthChunks(List<float2> outline, uint seed, float depthStrength01)
    {
        if (outline.Count < 3)
        {
            return outline;
        }
        // Work relative to the first point so float rounding does not depend on where the outline sits in the world.
        float2 origin = outline[0];
        List<float2> relativeOutline = new List<float2>(outline.Count);
        for (int pointIndex = 0; pointIndex < outline.Count; pointIndex++)
        {
            relativeOutline.Add(outline[pointIndex] - origin);
        }
        outline = relativeOutline;
        float totalArc = ComputeCumulativeArc(outline)[outline.Count];
        Unity.Mathematics.Random rng = new Unity.Mathematics.Random(math.max(1u, math.hash(new uint2(seed ^ ArcChunkSalt, 0u))));
        List<ArcChunk> chunks = new List<ArcChunk>();
        List<float2> spans = LayArcChunkSpans(totalArc, seed);
        for (int spanIndex = 0; spanIndex < spans.Count; spanIndex++)
        {
            ArcChunk chunk = RollArcChunk(ref rng, spans[spanIndex].x, spans[spanIndex].y, depthStrength01);
            bool gapIsStraight = rng.NextFloat() < StraightGapChance;
            chunk.gapEndArc = spanIndex + 1 < spans.Count ? spans[spanIndex + 1].x : totalArc - 0.1f;
            chunk.gapAfterIsStraight = gapIsStraight && chunk.gapEndArc > chunk.endArc + 0.5f;
            chunks.Add(chunk);
        }

        // Last chunk first: earlier arc positions stay valid while later ones are rewritten.
        for (int chunkIndex = chunks.Count - 1; chunkIndex >= 0; chunkIndex--)
        {
            if (chunks[chunkIndex].gapAfterIsStraight)
            {
                List<float2> straightened = StraightenGap(outline, chunks[chunkIndex].endArc, chunks[chunkIndex].gapEndArc);
                if (straightened != null && !SelfIntersects(straightened))
                {
                    outline = straightened;
                }
            }
            List<float2> chunked = BuildChunkedOutline(outline, chunks[chunkIndex]);
            if (chunked != null && !SelfIntersects(chunked))
            {
                outline = chunked;
            }
        }
        List<float2> absoluteOutline = new List<float2>(outline.Count);
        for (int pointIndex = 0; pointIndex < outline.Count; pointIndex++)
        {
            absoluteOutline.Add(outline[pointIndex] + origin);
        }
        return absoluteOutline;
    }

    private static float[] ComputeCumulativeArc(List<float2> polygon)
    {
        float[] cumulative = new float[polygon.Count + 1];
        for (int pointIndex = 0; pointIndex < polygon.Count; pointIndex++)
        {
            cumulative[pointIndex + 1] = cumulative[pointIndex] + math.distance(polygon[pointIndex], polygon[(pointIndex + 1) % polygon.Count]);
        }
        return cumulative;
    }

    private static int FindSegmentIndex(float[] cumulative, int segmentCount, float arc)
    {
        int segmentIndex = 0;
        while (segmentIndex < segmentCount - 1 && cumulative[segmentIndex + 1] <= arc)
        {
            segmentIndex++;
        }
        return segmentIndex;
    }

    private static float2 SegmentDirection(List<float2> polygon, int segmentIndex)
    {
        return math.normalizesafe(polygon[(segmentIndex + 1) % polygon.Count] - polygon[segmentIndex]);
    }

    private static float2 OutwardNormalOf(float2 direction)
    {
        return new float2(direction.y, -direction.x);
    }

    private static float TurnDegreesBetween(float2 firstDirection, float2 secondDirection)
    {
        return math.degrees(math.acos(math.clamp(math.dot(firstDirection, secondDirection), -1f, 1f)));
    }

    private static float ChunkDepthAtArc(ArcChunk chunk, float arc)
    {
        float nearEnd = chunk.startArc + chunk.nearSkew;
        float farStart = chunk.endArc - chunk.farSkew;
        if (arc <= nearEnd)
        {
            return chunk.nearSkew > 1e-5f ? chunk.nearDepth * (arc - chunk.startArc) / chunk.nearSkew : chunk.nearDepth;
        }
        if (arc >= farStart)
        {
            return chunk.farSkew > 1e-5f ? chunk.farDepth * (chunk.endArc - arc) / chunk.farSkew : chunk.farDepth;
        }
        float floorLength = math.max(farStart - nearEnd, 1e-5f);
        float breakArc = nearEnd + chunk.breakFraction * floorLength;
        float breakDepth = math.lerp(chunk.nearDepth, chunk.farDepth, chunk.breakFraction) + chunk.breakDepthOffset;
        if (arc <= breakArc)
        {
            return math.lerp(chunk.nearDepth, breakDepth, (arc - nearEnd) / math.max(breakArc - nearEnd, 1e-5f));
        }
        return math.lerp(breakDepth, chunk.farDepth, (arc - breakArc) / math.max(farStart - breakArc, 1e-5f));
    }

    // Returns null when the span crosses a sharp corner, so a chunk never folds over it.
    private static List<float2> BuildChunkedOutline(List<float2> outline, ArcChunk chunk)
    {
        int count = outline.Count;
        float[] cumulative = ComputeCumulativeArc(outline);
        if (chunk.endArc >= cumulative[count] - 0.05f)
        {
            return null;
        }
        int startSegment = FindSegmentIndex(cumulative, count, chunk.startArc);
        int endSegment = FindSegmentIndex(cumulative, count, chunk.endArc);
        if (TurnDegreesBetween(SegmentDirection(outline, startSegment), SegmentDirection(outline, endSegment)) > ArcChunkMaxCornerTurnDegrees)
        {
            return null;
        }
        for (int vertexIndex = startSegment + 1; vertexIndex <= endSegment; vertexIndex++)
        {
            if (TurnDegreesBetween(SegmentDirection(outline, vertexIndex - 1), SegmentDirection(outline, vertexIndex)) > ArcChunkMaxCornerTurnDegrees)
            {
                return null;
            }
        }

        List<float> entryArcs = new List<float>();
        List<float2> entryPoints = new List<float2>();
        float[] sampleArcs = new float[]
        {
            chunk.startArc,
            chunk.startArc + chunk.nearSkew,
            chunk.endArc - chunk.farSkew,
            chunk.endArc,
            chunk.startArc + chunk.nearSkew + chunk.breakFraction * (chunk.endArc - chunk.farSkew - chunk.startArc - chunk.nearSkew),
        };
        for (int sampleIndex = 0; sampleIndex < sampleArcs.Length; sampleIndex++)
        {
            float sampleArc = sampleArcs[sampleIndex];
            int segmentIndex = FindSegmentIndex(cumulative, count, sampleArc);
            float2 direction = SegmentDirection(outline, segmentIndex);
            float2 onOutline = outline[segmentIndex] + direction * (sampleArc - cumulative[segmentIndex]);
            InsertEntrySorted(entryArcs, entryPoints, sampleArc, onOutline + OutwardNormalOf(direction) * chunk.outwardSign * ChunkDepthAtArc(chunk, sampleArc));
        }
        for (int vertexIndex = startSegment + 1; vertexIndex <= endSegment; vertexIndex++)
        {
            float vertexArc = cumulative[vertexIndex];
            if (vertexArc <= chunk.startArc + 1e-4f || vertexArc >= chunk.endArc - 1e-4f)
            {
                continue;
            }
            // Between the skew points the floor is two straight segments around the break sample, so interior vertices are dropped.
            if (vertexArc > chunk.startArc + chunk.nearSkew && vertexArc < chunk.endArc - chunk.farSkew)
            {
                continue;
            }
            float2 averagedNormal = math.normalizesafe(OutwardNormalOf(SegmentDirection(outline, vertexIndex - 1)) + OutwardNormalOf(SegmentDirection(outline, vertexIndex)));
            InsertEntrySorted(entryArcs, entryPoints, vertexArc, outline[vertexIndex] + averagedNormal * chunk.outwardSign * ChunkDepthAtArc(chunk, vertexArc));
        }

        List<float2> result = new List<float2>(count + entryPoints.Count);
        bool startVertexCoincides = chunk.startArc - cumulative[startSegment] < 1e-4f;
        int keepUntilIndex = startVertexCoincides ? startSegment - 1 : startSegment;
        for (int pointIndex = 0; pointIndex <= keepUntilIndex; pointIndex++)
        {
            result.Add(outline[pointIndex]);
        }
        result.AddRange(entryPoints);
        for (int pointIndex = endSegment + 1; pointIndex < count; pointIndex++)
        {
            result.Add(outline[pointIndex]);
        }
        return result;
    }

    private static void InsertEntrySorted(List<float> entryArcs, List<float2> entryPoints, float arc, float2 point)
    {
        int insertIndex = entryArcs.Count;
        while (insertIndex > 0 && entryArcs[insertIndex - 1] > arc)
        {
            insertIndex--;
        }
        entryArcs.Insert(insertIndex, arc);
        entryPoints.Insert(insertIndex, point);
    }

    private static void RemoveSpikes(List<float2> outline)
    {
        bool removedAny = true;
        while (removedAny && outline.Count > 3)
        {
            removedAny = false;
            for (int vertexIndex = 0; vertexIndex < outline.Count && outline.Count > 3; vertexIndex++)
            {
                float2 toPrevious = outline[(vertexIndex + outline.Count - 1) % outline.Count] - outline[vertexIndex];
                float2 toNext = outline[(vertexIndex + 1) % outline.Count] - outline[vertexIndex];
                float cornerDegrees = 0f;
                float productOfLengths = math.length(toPrevious) * math.length(toNext);
                if (productOfLengths > 1e-9f)
                {
                    cornerDegrees = math.degrees(math.acos(math.clamp(math.dot(toPrevious, toNext) / productOfLengths, -1f, 1f)));
                }
                if (cornerDegrees < MinimumOutlineCornerDegrees)
                {
                    outline.RemoveAt(vertexIndex);
                    vertexIndex--;
                    removedAny = true;
                }
            }
        }
    }

    // MC-D4b: rocky at every scale. Runs stay straight; breaks push sideways so corners are hard, never a wiggle.
    private static List<float2> CrumbleOutline(List<float2> outline, uint seed, float strength01)
    {
        if (outline.Count < 3)
        {
            return outline;
        }
        List<float2> coarse = CrumbleLevel(outline, seed, CoarseCrumbleSalt, false, strength01);
        if (SelfIntersects(coarse))
        {
            coarse = outline;
        }
        List<float2> fine = CrumbleLevel(coarse, seed, FineCrumbleSalt, true, strength01);
        if (SelfIntersects(fine))
        {
            fine = coarse;
        }
        return fine;
    }

    private static List<float2> CrumbleLevel(List<float2> polygon, uint seed, uint salt, bool isFineLevel, float strength01)
    {
        List<float2> crumbled = new List<float2>(polygon.Count * 3);
        for (int segmentIndex = 0; segmentIndex < polygon.Count; segmentIndex++)
        {
            Unity.Mathematics.Random rng = new Unity.Mathematics.Random(math.max(1u, math.hash(new uint2(seed ^ salt, (uint)segmentIndex))));
            float2 segmentStart = polygon[segmentIndex];
            float2 segmentEnd = polygon[(segmentIndex + 1) % polygon.Count];
            if (isFineLevel)
            {
                AppendFineCrumbledSegment(crumbled, segmentStart, segmentEnd, ref rng, strength01);
            }
            else
            {
                AppendCoarseCrumbledSegment(crumbled, segmentStart, segmentEnd, ref rng, strength01);
            }
        }
        return crumbled;
    }

    private static void AppendCoarseCrumbledSegment(List<float2> output, float2 segmentStart, float2 segmentEnd, ref Unity.Mathematics.Random rng, float strength01)
    {
        output.Add(segmentStart);
        float2 delta = segmentEnd - segmentStart;
        float length = math.length(delta);
        if (length <= CoarseSplitMinSegmentMetres)
        {
            return;
        }
        float2 direction = delta / length;
        float2 outwardNormal = new float2(direction.y, -direction.x);

        List<float> breakDistances = new List<float>();
        float cursor = rng.NextFloat(CoarseSubRunMinMetres, CoarseSubRunMaxMetres);
        while (length - cursor >= CoarseSubRunMinMetres)
        {
            breakDistances.Add(cursor);
            cursor += rng.NextFloat(CoarseSubRunMinMetres, CoarseSubRunMaxMetres);
        }
        for (int breakIndex = 0; breakIndex < breakDistances.Count; breakIndex++)
        {
            float previousDistance = breakIndex == 0 ? 0f : breakDistances[breakIndex - 1];
            float nextDistance = breakIndex == breakDistances.Count - 1 ? length : breakDistances[breakIndex + 1];
            float shorterNeighbourRun = math.min(breakDistances[breakIndex] - previousDistance, nextDistance - breakDistances[breakIndex]);
            float pushMetres = math.min(rng.NextFloat(CoarsePushMinMetres, CoarsePushMaxMetres), shorterNeighbourRun * CoarsePushCapFractionOfRun) * strength01;
            float signedPush = rng.NextBool() ? pushMetres : -pushMetres;
            output.Add(segmentStart + direction * breakDistances[breakIndex] + outwardNormal * signedPush);
        }
    }

    private static void AppendFineCrumbledSegment(List<float2> output, float2 segmentStart, float2 segmentEnd, ref Unity.Mathematics.Random rng, float strength01)
    {
        output.Add(segmentStart);
        float2 delta = segmentEnd - segmentStart;
        float length = math.length(delta);
        // Leaving some coarse runs whole keeps long straight faces next to the fine chatter.
        if (length <= FineSplitMinSegmentMetres || rng.NextFloat() >= FineSplitChance)
        {
            return;
        }
        float2 direction = delta / length;
        float2 outwardNormal = new float2(direction.y, -direction.x);

        float cursor = rng.NextFloat(FineSubRunMinMetres, FineSubRunMaxMetres);
        // Pushes wander from the previous one: independent signs drew a regular sawtooth on a leaned wall (round 11).
        float previousPush = 0f;
        while (length - cursor >= FineSubRunMinMetres)
        {
            if (rng.NextFloat() < FineBiteChancePerBreak * strength01)
            {
                float biteWidth = rng.NextFloat(FineBiteWidthMinMetres, FineBiteWidthMaxMetres);
                if (cursor + biteWidth <= length - FineSubRunMinMetres)
                {
                    float biteDepth = rng.NextFloat(FineBiteDepthMinMetres, FineBiteDepthMaxMetres) * strength01;
                    float signedDepth = rng.NextBool() ? biteDepth : -biteDepth;
                    output.Add(segmentStart + direction * cursor + outwardNormal * signedDepth);
                    // The far side steps back at a different depth, so a bite reads as a broken chunk, not a rectangular notch.
                    output.Add(segmentStart + direction * (cursor + biteWidth) + outwardNormal * (signedDepth * rng.NextFloat(0.35f, 1f)));
                    cursor += biteWidth + rng.NextFloat(FineSubRunMinMetres, FineSubRunMaxMetres);
                    continue;
                }
            }
            float pushMetres = rng.NextFloat(FinePushMinMetres, FinePushMaxMetres) * strength01;
            float signedPush = math.clamp(previousPush * 0.6f + (rng.NextBool() ? pushMetres : -pushMetres) * 0.7f, -FinePushMaxMetres, FinePushMaxMetres);
            previousPush = signedPush;
            output.Add(segmentStart + direction * cursor + outwardNormal * signedPush);
            cursor += rng.NextFloat(FineSubRunMinMetres, FineSubRunMaxMetres);
        }
    }

    public static List<List<float2>> BuildBreakawaySlabs(IReadOnlyList<float2> detailedOutlineLocal, IReadOnlyList<float2> controlPointsLocal, in TerrainOutlineDetailSettings settings, uint seed)
    {
        List<List<float2>> slabs = new List<List<float2>>();
        List<float2> control = NormaliseToCounterClockwise(controlPointsLocal);
        if (control.Count < 3 || detailedOutlineLocal.Count < 3 || settings.breakawaySlabChancePerEdge <= 0f)
        {
            return slabs;
        }

        for (int edgeIndex = 0; edgeIndex < control.Count; edgeIndex++)
        {
            Unity.Mathematics.Random rng = new Unity.Mathematics.Random(math.max(1u, math.hash(new uint2(seed ^ SlabSeedSalt, (uint)edgeIndex))));
            if (rng.NextFloat() >= settings.breakawaySlabChancePerEdge)
            {
                continue;
            }

            float2 edgeStart = control[edgeIndex];
            float2 edgeEnd = control[(edgeIndex + 1) % control.Count];
            float2 edgeVector = edgeEnd - edgeStart;
            float2 outwardNormal = math.normalizesafe(new float2(edgeVector.y, -edgeVector.x));
            float2 anchor = edgeStart + edgeVector * rng.NextFloat(0.2f, 0.8f);
            float gapMetres = rng.NextFloat(0.3f, 1.2f);
            int slabPointCount = rng.NextInt(3, 7);
            float baseRadius = rng.NextFloat(0.4f, 1.25f);
            float startAngle = rng.NextFloat(0f, 2f * math.PI);
            float angleStep = 2f * math.PI / slabPointCount;

            float[] radii = new float[slabPointCount];
            float[] angles = new float[slabPointCount];
            float largestRadius = 0f;
            for (int pointIndex = 0; pointIndex < slabPointCount; pointIndex++)
            {
                radii[pointIndex] = baseRadius * rng.NextFloat(0.65f, 1f);
                angles[pointIndex] = startAngle + (pointIndex + rng.NextFloat(-0.25f, 0.25f)) * angleStep;
                largestRadius = math.max(largestRadius, radii[pointIndex]);
            }

            bool placed = false;
            float2 center = anchor;
            for (float offsetMetres = 0f; offsetMetres <= 8f; offsetMetres += 0.1f)
            {
                center = anchor + outwardNormal * offsetMetres;
                if (!PointInPolygon(center, detailedOutlineLocal) && DistanceToPolygon(center, detailedOutlineLocal) >= gapMetres + largestRadius)
                {
                    placed = true;
                    break;
                }
            }
            if (!placed)
            {
                continue;
            }

            List<float2> slab = new List<float2>(slabPointCount);
            for (int pointIndex = 0; pointIndex < slabPointCount; pointIndex++)
            {
                slab.Add(center + new float2(math.cos(angles[pointIndex]), math.sin(angles[pointIndex])) * radii[pointIndex]);
            }
            slabs.Add(slab);
        }
        return slabs;
    }

    public static float SignedArea(IReadOnlyList<float2> polygon)
    {
        float doubledArea = 0f;
        for (int pointIndex = 0; pointIndex < polygon.Count; pointIndex++)
        {
            float2 current = polygon[pointIndex];
            float2 next = polygon[(pointIndex + 1) % polygon.Count];
            doubledArea += current.x * next.y - next.x * current.y;
        }
        return doubledArea * 0.5f;
    }

    private static List<float2> NormaliseToCounterClockwise(IReadOnlyList<float2> polygon)
    {
        List<float2> copy = new List<float2>(polygon.Count);
        for (int pointIndex = 0; pointIndex < polygon.Count; pointIndex++)
        {
            copy.Add(polygon[pointIndex]);
        }
        if (copy.Count >= 3 && SignedArea(copy) < 0f)
        {
            copy.Reverse();
        }
        return copy;
    }

    private static EdgeDetail BuildEdgeDetail(float2 start, float2 end, in TerrainOutlineDetailSettings settings, uint seed, int edgeIndex)
    {
        Unity.Mathematics.Random rng = new Unity.Mathematics.Random(math.max(1u, math.hash(new uint2(seed, (uint)edgeIndex))));
        float2 vector = end - start;
        float lengthMetres = math.length(vector);
        EdgeDetail edge = new EdgeDetail
        {
            start = start,
            end = end,
            direction = math.normalizesafe(vector),
            lengthMetres = lengthMetres,
        };
        edge.outwardNormal = new float2(edge.direction.y, -edge.direction.x);

        float runMin = math.max(settings.runLengthMinMetres, MinPointSpacingMetres * 2f);
        float runMax = math.max(settings.runLengthMaxMetres, runMin);
        edge.boundaryDistances.Add(0f);
        float position = 0f;
        while (true)
        {
            float step = rng.NextFloat(runMin, runMax);
            if (lengthMetres - (position + step) < runMin)
            {
                break;
            }
            position += step;
            edge.boundaryDistances.Add(position);
        }
        edge.boundaryDistances.Add(lengthMetres);

        for (int boundaryIndex = 0; boundaryIndex < edge.boundaryDistances.Count; boundaryIndex++)
        {
            bool isInterior = boundaryIndex > 0 && boundaryIndex < edge.boundaryDistances.Count - 1;
            edge.boundaryJitters.Add(isInterior ? rng.NextFloat(-settings.jitterMetres, settings.jitterMetres) : 0f);
            edge.boundaryJitterEnabled.Add(false);
        }

        // Zero or negative means an asset serialized before the field existed.
        float sideSkewDegrees = settings.notchSideSkewMaxDegrees > 0f ? settings.notchSideSkewMaxDegrees : DefaultNotchSideSkewDegrees;
        sideSkewDegrees = math.min(sideSkewDegrees, 80f);
        int runCount = edge.boundaryDistances.Count - 1;
        for (int runIndex = 0; runIndex < runCount; runIndex++)
        {
            float roll = rng.NextFloat();
            NotchFeature notch = new NotchFeature();
            if (roll < settings.notchChancePerRun)
            {
                notch.kind = -1;
            }
            else if (roll < settings.notchChancePerRun + settings.jutChancePerRun)
            {
                notch.kind = 1;
            }
            notch.centerFraction = rng.NextFloat(0.35f, 0.65f);
            notch.widthMetres = rng.NextFloat(settings.notchWidthMinMetres, settings.notchWidthMaxMetres);
            notch.depthMetres = rng.NextFloat(settings.notchDepthMinMetres, settings.notchDepthMaxMetres);
            notch.skewStartMetres = math.tan(math.radians(rng.NextFloat(-sideSkewDegrees, sideSkewDegrees))) * notch.depthMetres;
            notch.skewEndMetres = math.tan(math.radians(rng.NextFloat(-sideSkewDegrees, sideSkewDegrees))) * notch.depthMetres;
            if (sideSkewDegrees > RaggedBiteSkewThresholdDegrees)
            {
                notch.raggedBite = true;
                notch.floorOffsetMetres = rng.NextFloat(0f, RaggedFloorOffsetFractionOfDepth) * notch.depthMetres;
                notch.floorOffsetOnEnd = rng.NextBool();
            }
            edge.notches.Add(notch);
        }
        return edge;
    }

    private static float2 BoundaryPoint(EdgeDetail edge, int boundaryIndex)
    {
        if (boundaryIndex == 0)
        {
            return edge.start;
        }
        if (boundaryIndex == edge.boundaryDistances.Count - 1)
        {
            return edge.end;
        }
        float jitter = edge.boundaryJitterEnabled[boundaryIndex] ? edge.boundaryJitters[boundaryIndex] : 0f;
        return edge.start + edge.direction * edge.boundaryDistances[boundaryIndex] + edge.outwardNormal * jitter;
    }

    private static void Assemble(List<EdgeDetail> edges, List<float2> outline, List<bool> isControl)
    {
        outline.Clear();
        isControl.Clear();
        foreach (EdgeDetail edge in edges)
        {
            outline.Add(edge.start);
            isControl.Add(true);
            int runCount = edge.boundaryDistances.Count - 1;
            for (int runIndex = 0; runIndex < runCount; runIndex++)
            {
                float2 runStart = BoundaryPoint(edge, runIndex);
                float2 runEnd = BoundaryPoint(edge, runIndex + 1);
                NotchFeature notch = edge.notches[runIndex];
                if (notch.enabled)
                {
                    AppendNotch(edge, notch, runStart, runEnd, outline, isControl);
                }
                if (runIndex + 1 < runCount)
                {
                    outline.Add(runEnd);
                    isControl.Add(false);
                }
            }
        }
        RemoveCloseNeighbours(outline, isControl);
    }

    private static void AppendNotch(EdgeDetail edge, NotchFeature notch, float2 runStart, float2 runEnd, List<float2> outline, List<bool> isControl)
    {
        float runLength = math.length(runEnd - runStart);
        float width = math.min(notch.widthMetres, runLength * 0.8f);
        if (width < MinNotchWidthMetres)
        {
            return;
        }
        float skewStart = notch.skewStartMetres;
        float skewEnd = notch.skewEndMetres;
        float floorWidthDeficit = 0.3f - (width + skewEnd - skewStart);
        if (floorWidthDeficit > 0f)
        {
            if (notch.raggedBite)
            {
                skewStart -= floorWidthDeficit * 0.5f;
                skewEnd += floorWidthDeficit * 0.5f;
            }
            else
            {
                skewStart = 0f;
                skewEnd = 0f;
            }
        }
        float2 runDirection = (runEnd - runStart) / runLength;
        float2 center = runStart + runDirection * (runLength * notch.centerFraction);
        float2 wallStart = center - runDirection * (width * 0.5f);
        float2 wallEnd = center + runDirection * (width * 0.5f);
        float2 push = edge.outwardNormal * (notch.kind * notch.depthMetres);
        outline.Add(wallStart);
        float2 floorOffset = edge.outwardNormal * (notch.kind * notch.floorOffsetMetres);
        outline.Add(wallStart + push + runDirection * skewStart + (notch.floorOffsetOnEnd ? float2.zero : floorOffset));
        outline.Add(wallEnd + push + runDirection * skewEnd + (notch.floorOffsetOnEnd ? floorOffset : float2.zero));
        outline.Add(wallEnd);
        for (int addedIndex = 0; addedIndex < 4; addedIndex++)
        {
            isControl.Add(false);
        }
    }

    private static bool AssembleSelfIntersects(List<EdgeDetail> edges)
    {
        List<float2> outline = new List<float2>();
        List<bool> isControl = new List<bool>();
        Assemble(edges, outline, isControl);
        return SelfIntersects(outline);
    }

    private static void RemoveCloseNeighbours(List<float2> outline, List<bool> isControl)
    {
        List<float2> keptPoints = new List<float2>(outline.Count);
        List<bool> keptIsControl = new List<bool>(outline.Count);
        for (int pointIndex = 0; pointIndex < outline.Count; pointIndex++)
        {
            int lastIndex = keptPoints.Count - 1;
            if (lastIndex >= 0 && math.distance(keptPoints[lastIndex], outline[pointIndex]) < MinPointSpacingMetres)
            {
                if (isControl[pointIndex] && !keptIsControl[lastIndex])
                {
                    keptPoints[lastIndex] = outline[pointIndex];
                    keptIsControl[lastIndex] = true;
                }
                continue;
            }
            keptPoints.Add(outline[pointIndex]);
            keptIsControl.Add(isControl[pointIndex]);
        }
        int finalIndex = keptPoints.Count - 1;
        if (finalIndex > 0 && !keptIsControl[finalIndex] && math.distance(keptPoints[finalIndex], keptPoints[0]) < MinPointSpacingMetres)
        {
            keptPoints.RemoveAt(finalIndex);
            keptIsControl.RemoveAt(finalIndex);
        }
        outline.Clear();
        outline.AddRange(keptPoints);
        isControl.Clear();
        isControl.AddRange(keptIsControl);
    }

    private static List<float2> ChaikinPass(List<float2> polygon)
    {
        List<float2> smoothed = new List<float2>(polygon.Count * 2);
        for (int pointIndex = 0; pointIndex < polygon.Count; pointIndex++)
        {
            float2 current = polygon[pointIndex];
            float2 next = polygon[(pointIndex + 1) % polygon.Count];
            smoothed.Add(math.lerp(current, next, 0.25f));
            smoothed.Add(math.lerp(current, next, 0.75f));
        }
        return smoothed;
    }

    private static bool SelfIntersects(List<float2> polygon)
    {
        int count = polygon.Count;
        for (int firstIndex = 0; firstIndex < count; firstIndex++)
        {
            float2 firstStart = polygon[firstIndex];
            float2 firstEnd = polygon[(firstIndex + 1) % count];
            for (int secondIndex = firstIndex + 2; secondIndex < count; secondIndex++)
            {
                if (firstIndex == 0 && secondIndex == count - 1)
                {
                    continue;
                }
                if (SegmentsCross(firstStart, firstEnd, polygon[secondIndex], polygon[(secondIndex + 1) % count]))
                {
                    return true;
                }
            }
        }
        return false;
    }

    private static bool SegmentsCross(float2 firstStart, float2 firstEnd, float2 secondStart, float2 secondEnd)
    {
        float sideOne = Cross(firstEnd - firstStart, secondStart - firstStart);
        float sideTwo = Cross(firstEnd - firstStart, secondEnd - firstStart);
        float sideThree = Cross(secondEnd - secondStart, firstStart - secondStart);
        float sideFour = Cross(secondEnd - secondStart, firstEnd - secondStart);
        return sideOne * sideTwo < 0f && sideThree * sideFour < 0f;
    }

    private static float Cross(float2 left, float2 right)
    {
        return left.x * right.y - left.y * right.x;
    }

    private static bool PointInPolygon(float2 point, IReadOnlyList<float2> polygon)
    {
        bool inside = false;
        int previousIndex = polygon.Count - 1;
        for (int pointIndex = 0; pointIndex < polygon.Count; pointIndex++)
        {
            float2 current = polygon[pointIndex];
            float2 previous = polygon[previousIndex];
            if ((current.y > point.y) != (previous.y > point.y)
                && point.x < (previous.x - current.x) * (point.y - current.y) / (previous.y - current.y) + current.x)
            {
                inside = !inside;
            }
            previousIndex = pointIndex;
        }
        return inside;
    }

    private static float DistanceToPolygon(float2 point, IReadOnlyList<float2> polygon)
    {
        float bestDistance = float.MaxValue;
        for (int pointIndex = 0; pointIndex < polygon.Count; pointIndex++)
        {
            float2 segmentStart = polygon[pointIndex];
            float2 segmentVector = polygon[(pointIndex + 1) % polygon.Count] - segmentStart;
            float lengthSquared = math.max(math.dot(segmentVector, segmentVector), 1e-8f);
            float fraction = math.saturate(math.dot(point - segmentStart, segmentVector) / lengthSquared);
            bestDistance = math.min(bestDistance, math.distance(point, segmentStart + segmentVector * fraction));
        }
        return bestDistance;
    }
}
