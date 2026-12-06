#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

// Scene-view overlay that marks the stretches of a rail deck breaking its profile's grade or curve limits.
public static class TerrainRailConstraintOverlay
{
    private const double EvaluationCacheSeconds = 0.5;
    private const float LiftMetres = 0.3f;
    private const float LineWidth = 6f;

    private class CachedEvaluation
    {
        public double evaluatedTime;
        public Vector3[] deckPoints;
        public List<TerrainRailViolation> violations;
    }

    private static readonly Dictionary<TerrainRail, CachedEvaluation> cacheByRail = new Dictionary<TerrainRail, CachedEvaluation>();
    private static readonly List<Vector3> scratchStretch = new List<Vector3>();

    public static List<TerrainRailViolation> Evaluate(TerrainRail rail, out Vector3[] deckPoints)
    {
        deckPoints = rail != null ? TerrainRoadBaker.SampleRailDeckPoints(rail) : null;
        if (rail == null || rail.profile == null || deckPoints == null || deckPoints.Length < 2)
        {
            return new List<TerrainRailViolation>();
        }

        List<TerrainRailViolation> violations = TerrainRailConstraints.Check(deckPoints, rail.profile.maxGradePercent, rail.profile.minCurveRadiusMetres);
        violations.AddRange(TerrainRailConstraints.FindWallCrossings(deckPoints, TerrainRoadBaker.BuildWallLoopsFromLoadedPlateaus(), TerrainRoadBaker.PlanRailViaductSpans(rail)));
        return violations;
    }

    public static List<string> DescribeLines(TerrainRail rail)
    {
        List<string> lines = new List<string>();
        if (rail == null || rail.profile == null)
        {
            return lines;
        }

        Vector3[] deckPoints;
        List<TerrainRailViolation> violations = Evaluate(rail, out deckPoints);
        for (int violationIndex = 0; violationIndex < violations.Count; violationIndex++)
        {
            TerrainRailViolation violation = violations[violationIndex];
            lines.Add(TerrainRailConstraints.Describe(in violation, rail.profile.maxGradePercent, rail.profile.minCurveRadiusMetres));
        }

        return lines;
    }

    public static void DrawInSceneView(TerrainRail rail)
    {
        if (rail == null)
        {
            return;
        }

        CachedEvaluation cached;
        if (!cacheByRail.TryGetValue(rail, out cached))
        {
            cached = new CachedEvaluation();
            cacheByRail[rail] = cached;
            cached.evaluatedTime = double.NegativeInfinity;
        }

        if (EditorApplication.timeSinceStartup - cached.evaluatedTime >= EvaluationCacheSeconds)
        {
            cached.violations = Evaluate(rail, out cached.deckPoints);
            cached.evaluatedTime = EditorApplication.timeSinceStartup;
        }

        if (cached.violations == null || cached.deckPoints == null)
        {
            return;
        }

        Color previousColor = Handles.color;
        for (int violationIndex = 0; violationIndex < cached.violations.Count; violationIndex++)
        {
            TerrainRailViolation violation = cached.violations[violationIndex];
            scratchStretch.Clear();
            int lastIndex = Mathf.Min(violation.lastPointIndex, cached.deckPoints.Length - 1);
            for (int pointIndex = Mathf.Max(violation.firstPointIndex, 0); pointIndex <= lastIndex; pointIndex++)
            {
                scratchStretch.Add(cached.deckPoints[pointIndex] + Vector3.up * LiftMetres);
            }

            if (scratchStretch.Count < 2)
            {
                continue;
            }

            Handles.color = violation.kind == TerrainRailViolationKind.TooSteep || violation.kind == TerrainRailViolationKind.CliffWall ? Color.red : new Color(1f, 0.55f, 0f, 1f);
            Handles.DrawAAPolyLine(LineWidth, scratchStretch.ToArray());
        }

        Handles.color = previousColor;
    }
}
#endif
