using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

public enum TerrainRailViolationKind
{
    TooSteep,
    TooTight,
    CliffWall
}

public struct TerrainRailWallLoop
{
    public Vector2[] outlineWorldXZ;
    public float heightMetres;
}

public struct TerrainRailViolation
{
    public TerrainRailViolationKind kind;
    public int firstPointIndex;
    public int lastPointIndex;
    public float startArcMetres;
    public float lengthMetres;
    // Peak grade percent for TooSteep, smallest radius metres for TooTight.
    public float worstValue;
}

public static class TerrainRailConstraints
{
    public const float CurveWindowMetres = 8f;
    // A bank lower than this (a pond hollow, a kerb) is never a cliff for rail.
    public const float MinimumCliffHeightMetres = 0.5f;

    private const float MinimumSegmentLengthMetres = 1e-5f;
    private const float CollinearCrossThreshold = 1e-6f;

    public static List<TerrainRailViolation> Check(IReadOnlyList<Vector3> points, float maxGradePercent, float minCurveRadiusMetres)
    {
        List<TerrainRailViolation> violations = new List<TerrainRailViolation>();
        if (points == null || points.Count < 2)
        {
            return violations;
        }

        float[] arcAtPoint = BuildArcLengths(points);
        AppendSteepViolations(points, arcAtPoint, maxGradePercent, violations);
        AppendTightViolations(points, arcAtPoint, minCurveRadiusMetres, violations);
        return violations;
    }

    // One violation per deck segment that crosses a plateau outline: the carve would cut straight through the cliff there.
    public static List<TerrainRailViolation> FindWallCrossings(IReadOnlyList<Vector3> points, IReadOnlyList<TerrainRailWallLoop> loops,
        IReadOnlyList<TerrainViaductSpan> bridgedSpans = null)
    {
        List<TerrainRailViolation> violations = new List<TerrainRailViolation>();
        if (points == null || loops == null || points.Count < 2)
        {
            return violations;
        }

        float[] arcAtPoint = BuildArcLengths(points);
        for (int index = 0; index < points.Count - 1; index++)
        {
            float segmentMiddleArc = (arcAtPoint[index] + arcAtPoint[index + 1]) * 0.5f;
            if (IsInsideAnySpan(segmentMiddleArc, bridgedSpans))
            {
                continue;
            }
            float wallHeight;
            if (!TryFindWallHeightCrossedBySegment(points[index], points[index + 1], loops, out wallHeight))
            {
                continue;
            }
            TerrainRailViolation violation = new TerrainRailViolation();
            violation.kind = TerrainRailViolationKind.CliffWall;
            violation.firstPointIndex = index;
            violation.lastPointIndex = index + 1;
            violation.startArcMetres = arcAtPoint[index];
            violation.lengthMetres = arcAtPoint[index + 1] - arcAtPoint[index];
            violation.worstValue = wallHeight;
            violations.Add(violation);
        }
        return violations;
    }

    public static bool TryFindWallHeightCrossedBySegment(Vector3 from, Vector3 to, IReadOnlyList<TerrainRailWallLoop> loops, out float wallHeightMetres)
    {
        wallHeightMetres = 0f;
        bool crossed = false;
        Vector2 segmentStart = new Vector2(from.x, from.z);
        Vector2 segmentEnd = new Vector2(to.x, to.z);
        for (int loopIndex = 0; loopIndex < loops.Count; loopIndex++)
        {
            Vector2[] outline = loops[loopIndex].outlineWorldXZ;
            if (outline == null || outline.Length < 2 || Mathf.Abs(loops[loopIndex].heightMetres) < MinimumCliffHeightMetres)
            {
                continue;
            }
            for (int edgeIndex = 0; edgeIndex < outline.Length; edgeIndex++)
            {
                Vector2 edgeStart = outline[edgeIndex];
                Vector2 edgeEnd = outline[(edgeIndex + 1) % outline.Length];
                if (SegmentsIntersect(segmentStart, segmentEnd, edgeStart, edgeEnd))
                {
                    crossed = true;
                    wallHeightMetres = Mathf.Max(wallHeightMetres, loops[loopIndex].heightMetres);
                    break;
                }
            }
        }
        return crossed;
    }

    // Splits a deck polyline wherever a segment crosses a wall; the crossing segment itself is dropped.
    public static List<Vector3[]> SplitPointsAtWalls(Vector3[] points, IReadOnlyList<TerrainRailWallLoop> loops)
    {
        List<Vector3[]> runs = new List<Vector3[]>();
        if (points == null || points.Length < 2)
        {
            return runs;
        }
        if (loops == null || loops.Count == 0)
        {
            runs.Add(points);
            return runs;
        }

        List<Vector3> current = new List<Vector3>();
        current.Add(points[0]);
        for (int index = 1; index < points.Length; index++)
        {
            float ignoredHeight;
            if (TryFindWallHeightCrossedBySegment(points[index - 1], points[index], loops, out ignoredHeight))
            {
                if (current.Count >= 2)
                {
                    runs.Add(current.ToArray());
                }
                current = new List<Vector3>();
            }
            current.Add(points[index]);
        }
        if (current.Count >= 2)
        {
            runs.Add(current.ToArray());
        }
        return runs;
    }

    private static bool SegmentsIntersect(Vector2 firstStart, Vector2 firstEnd, Vector2 secondStart, Vector2 secondEnd)
    {
        Vector2 firstDirection = firstEnd - firstStart;
        Vector2 secondDirection = secondEnd - secondStart;
        float denominator = firstDirection.x * secondDirection.y - firstDirection.y * secondDirection.x;
        if (Mathf.Abs(denominator) < 1e-9f)
        {
            return false;
        }
        Vector2 offset = secondStart - firstStart;
        float firstFraction = (offset.x * secondDirection.y - offset.y * secondDirection.x) / denominator;
        float secondFraction = (offset.x * firstDirection.y - offset.y * firstDirection.x) / denominator;
        return firstFraction >= 0f && firstFraction <= 1f && secondFraction >= 0f && secondFraction <= 1f;
    }

    public static float CurveRadiusMetres(Vector3 previous, Vector3 current, Vector3 next)
    {
        float firstSide = HorizontalDistance(previous, current);
        float secondSide = HorizontalDistance(current, next);
        float thirdSide = HorizontalDistance(next, previous);
        float crossMagnitude = Mathf.Abs((current.x - previous.x) * (next.z - previous.z) - (current.z - previous.z) * (next.x - previous.x));
        if (crossMagnitude < CollinearCrossThreshold)
        {
            return float.PositiveInfinity;
        }
        return firstSide * secondSide * thirdSide / (2f * crossMagnitude);
    }

    public static string Describe(in TerrainRailViolation violation, float maxGradePercent, float minCurveRadiusMetres)
    {
        string start = Mathf.Round(violation.startArcMetres).ToString("0.#", CultureInfo.InvariantCulture);
        if (violation.kind == TerrainRailViolationKind.CliffWall)
        {
            string wallHeight = violation.worstValue.ToString(Mathf.Abs(violation.worstValue) < 10f ? "0.0" : "0", CultureInfo.InvariantCulture);
            return "This rail runs into a cliff " + wallHeight + " m high at " + start + " m; move the line or add a ramp";
        }
        if (violation.kind == TerrainRailViolationKind.TooSteep)
        {
            string length = Mathf.Round(violation.lengthMetres).ToString("0.#", CultureInfo.InvariantCulture);
            string worstGrade = violation.worstValue.ToString("0.#", CultureInfo.InvariantCulture);
            string limitGrade = maxGradePercent.ToString("0.#", CultureInfo.InvariantCulture);
            return "Too steep for " + length + " m from " + start + " m: " + worstGrade + "% against " + limitGrade + "%";
        }
        string worstRadius = Mathf.Round(violation.worstValue).ToString("0.#", CultureInfo.InvariantCulture);
        string limitRadius = Mathf.Round(minCurveRadiusMetres).ToString("0.#", CultureInfo.InvariantCulture);
        return "Too tight from " + start + " m: radius " + worstRadius + " m against " + limitRadius + " m";
    }

    private static bool IsInsideAnySpan(float arcMetres, IReadOnlyList<TerrainViaductSpan> spans)
    {
        if (spans == null)
        {
            return false;
        }
        for (int spanIndex = 0; spanIndex < spans.Count; spanIndex++)
        {
            if (arcMetres >= spans[spanIndex].startArcMetres && arcMetres <= spans[spanIndex].endArcMetres)
            {
                return true;
            }
        }
        return false;
    }

    private static float HorizontalDistance(Vector3 from, Vector3 to)
    {
        float deltaX = to.x - from.x;
        float deltaZ = to.z - from.z;
        return Mathf.Sqrt(deltaX * deltaX + deltaZ * deltaZ);
    }

    private static float[] BuildArcLengths(IReadOnlyList<Vector3> points)
    {
        float[] arcAtPoint = new float[points.Count];
        for (int index = 1; index < points.Count; index++)
        {
            arcAtPoint[index] = arcAtPoint[index - 1] + HorizontalDistance(points[index - 1], points[index]);
        }
        return arcAtPoint;
    }

    private static void AppendSteepViolations(IReadOnlyList<Vector3> points, float[] arcAtPoint, float maxGradePercent, List<TerrainRailViolation> violations)
    {
        bool inRun = false;
        TerrainRailViolation run = default;
        for (int index = 0; index < points.Count - 1; index++)
        {
            float horizontalLength = HorizontalDistance(points[index], points[index + 1]);
            if (horizontalLength <= MinimumSegmentLengthMetres)
            {
                continue;
            }

            float gradePercent = Mathf.Abs(points[index + 1].y - points[index].y) / horizontalLength * 100f;
            if (gradePercent > maxGradePercent)
            {
                if (!inRun)
                {
                    inRun = true;
                    run = new TerrainRailViolation
                    {
                        kind = TerrainRailViolationKind.TooSteep,
                        firstPointIndex = index,
                        startArcMetres = arcAtPoint[index],
                        worstValue = gradePercent
                    };
                }
                run.lastPointIndex = index + 1;
                run.lengthMetres = arcAtPoint[index + 1] - run.startArcMetres;
                run.worstValue = Mathf.Max(run.worstValue, gradePercent);
            }
            else if (inRun)
            {
                violations.Add(run);
                inRun = false;
            }
        }
        if (inRun)
        {
            violations.Add(run);
        }
    }

    private static void AppendTightViolations(IReadOnlyList<Vector3> points, float[] arcAtPoint, float minCurveRadiusMetres, List<TerrainRailViolation> violations)
    {
        float halfWindow = CurveWindowMetres * 0.5f;
        int lastIndex = points.Count - 1;
        bool inRun = false;
        TerrainRailViolation run = default;
        for (int index = 1; index < lastIndex; index++)
        {
            int earlierIndex = index - 1;
            while (earlierIndex > 0 && arcAtPoint[index] - arcAtPoint[earlierIndex] < halfWindow)
            {
                earlierIndex--;
            }
            int laterIndex = index + 1;
            while (laterIndex < lastIndex && arcAtPoint[laterIndex] - arcAtPoint[index] < halfWindow)
            {
                laterIndex++;
            }

            float radius = CurveRadiusMetres(points[earlierIndex], points[index], points[laterIndex]);
            if (radius < minCurveRadiusMetres)
            {
                if (!inRun)
                {
                    inRun = true;
                    run = new TerrainRailViolation
                    {
                        kind = TerrainRailViolationKind.TooTight,
                        firstPointIndex = index,
                        startArcMetres = arcAtPoint[index],
                        worstValue = radius
                    };
                }
                run.lastPointIndex = index;
                run.lengthMetres = arcAtPoint[index] - run.startArcMetres;
                run.worstValue = Mathf.Min(run.worstValue, radius);
            }
            else if (inRun)
            {
                violations.Add(run);
                inRun = false;
            }
        }
        if (inRun)
        {
            violations.Add(run);
        }
    }
}
