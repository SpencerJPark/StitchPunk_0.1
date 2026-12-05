using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

public enum TerrainRailViolationKind
{
    TooSteep,
    TooTight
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
