using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Splines;

public static class TerrainWaterEvents
{
    public static event Action<TerrainRiver> RiverChanged;
    public static event Action<TerrainWaterBody> BodyChanged;
    public static event Action<TerrainCrossing> CrossingChanged;

    public static void RaiseRiver(TerrainRiver river)
    {
        if (Application.isPlaying)
        {
            return;
        }

        RiverChanged?.Invoke(river);
    }

    public static void RaiseBody(TerrainWaterBody body)
    {
        if (Application.isPlaying)
        {
            return;
        }

        BodyChanged?.Invoke(body);
    }

    public static void RaiseCrossing(TerrainCrossing crossing)
    {
        if (Application.isPlaying)
        {
            return;
        }

        CrossingChanged?.Invoke(crossing);
    }
}

// A spline-authored river the terrain baker carves a channel for and fills with water.
[RequireComponent(typeof(SplineContainer))]
[ExecuteAlways]
public class TerrainRiver : TerrainSplineStrip
{
    private const int BoundsSamplesPerSpline = 64;
    private const float FallbackHalfExtentMetres = 20f;
    private const float FallbackWidthMetres = 6f;

    public TerrainWaterProfile profile;

    [Tooltip("Water surface height at the river start; NaN starts at the terrain surface")]
    public float startWaterLevelMetres = float.NaN;

    [Tooltip("Highest priority wins where rivers overlap")]
    public int priority;

    [Tooltip("Full channel width in metres at each knot of the first spline. Empty uses the profile's width curve.")]
    public List<float> knotWidthsMetres = new List<float>();

    private Vector3 lastPosition;
    private Quaternion lastRotation;
    private Vector3 lastScale;

    public override string StripNoun => "River";

    public override float MinimumHandleWidthMetres => 1f;

    public override float MaximumHandleWidthMetres => 60f;

    public bool HasKnotWidths => knotWidthsMetres != null && knotWidthsMetres.Count > 0;

    public override float WidthMetresAtFraction(float fractionOfLength)
    {
        Spline spline = Container != null ? Container.Spline : null;
        if (!HasKnotWidths || spline == null || spline.Count < 2)
        {
            return profile != null ? profile.WidthAt(fractionOfLength) : FallbackWidthMetres;
        }

        float knotPosition = spline.ConvertIndexUnit(Mathf.Clamp01(fractionOfLength), PathIndexUnit.Normalized, PathIndexUnit.Knot);
        return TerrainRiverKnotWidths.WidthAtKnotPosition(knotWidthsMetres, spline.Count, knotPosition);
    }

    public override void SetWidthFromHandle(int knotIndex, float widthMetres, bool wholeStrip)
    {
        Spline spline = Container != null ? Container.Spline : null;
        if (spline == null || spline.Count < 2)
        {
            return;
        }

        FillKnotWidthsFromTheCurrentShape(spline);
        bool handleSitsOnAKnot = knotIndex >= 0 && knotIndex < knotWidthsMetres.Count;
        if (handleSitsOnAKnot && !wholeStrip)
        {
            knotWidthsMetres[knotIndex] = widthMetres;
            return;
        }

        float widthUnderTheHandle = handleSitsOnAKnot ? knotWidthsMetres[knotIndex] : WidthMetresAtFraction(0.5f);
        TerrainRiverKnotWidths.ScaleAll(knotWidthsMetres, widthMetres / Mathf.Max(0.01f, widthUnderTheHandle), MinimumHandleWidthMetres, MaximumHandleWidthMetres);
    }

    public override void RaiseChanged()
    {
        TerrainWaterEvents.RaiseRiver(this);
    }

    public void ClearKnotWidths()
    {
        knotWidthsMetres.Clear();
    }

    // The first handle drag turns the profile's curve into one width per knot, so the river keeps its shape and only the dragged knot moves.
    private void FillKnotWidthsFromTheCurrentShape(Spline spline)
    {
        if (knotWidthsMetres == null)
        {
            knotWidthsMetres = new List<float>();
        }

        if (knotWidthsMetres.Count == spline.Count)
        {
            return;
        }

        List<float> filled = new List<float>(spline.Count);
        for (int knotIndex = 0; knotIndex < spline.Count; knotIndex++)
        {
            float fraction = spline.ConvertIndexUnit(knotIndex, PathIndexUnit.Knot, PathIndexUnit.Normalized);
            filled.Add(WidthMetresAtFraction(fraction));
        }

        knotWidthsMetres = filled;
    }

    public override Bounds WorldBounds()
    {
        SplineContainer container = Container;
        if (container == null || container.Splines.Count == 0)
        {
            return new Bounds(transform.position, Vector3.zero);
        }

        Bounds bounds = new Bounds();
        bool hasPoint = false;
        for (int splineIndex = 0; splineIndex < container.Splines.Count; splineIndex++)
        {
            for (int step = 0; step <= BoundsSamplesPerSpline; step++)
            {
                float normalizedPosition = step / (float)BoundsSamplesPerSpline;
                // SplineContainer.EvaluatePosition already returns world space
                Vector3 worldPoint = container.EvaluatePosition(splineIndex, normalizedPosition);
                if (!hasPoint)
                {
                    bounds = new Bounds(worldPoint, Vector3.zero);
                    hasPoint = true;
                }
                else
                {
                    bounds.Encapsulate(worldPoint);
                }
            }
        }

        float horizontalExpand = FallbackHalfExtentMetres;
        if (profile != null)
        {
            float maximumWidthMetres = 0f;
            for (int step = 0; step <= BoundsSamplesPerSpline; step++)
            {
                maximumWidthMetres = Mathf.Max(maximumWidthMetres, WidthMetresAtFraction(step / (float)BoundsSamplesPerSpline));
            }

            horizontalExpand = maximumWidthMetres * 0.5f + profile.bankSlopeMetres;
        }

        // Bounds.Expand adds the amount to the full size, so double it for a per-side margin
        bounds.Expand(new Vector3(horizontalExpand * 2f, 3f * 2f, horizontalExpand * 2f));
        return bounds;
    }

    private void OnEnable()
    {
        TerrainRebakeGate.RememberSerializedState(this);
        Spline.Changed += HandleSplineChanged;
        RememberTransform();
    }

    private void OnDisable()
    {
        Spline.Changed -= HandleSplineChanged;
    }

    private void OnValidate()
    {
#if UNITY_EDITOR
        if (!TerrainRebakeGate.ShouldRaiseForValidate(this))
        {
            return;
        }

        UnityEditor.EditorApplication.delayCall += () =>
        {
            if (this != null && !TerrainRebakeGate.SuppressRebakeEvents)
            {
                TerrainWaterEvents.RaiseRiver(this);
            }
        };
#endif
    }

#if UNITY_EDITOR
    private void Update()
    {
        if (Application.isPlaying)
        {
            return;
        }

        if (transform.position != lastPosition
            || transform.rotation != lastRotation
            || transform.lossyScale != lastScale)
        {
            RememberTransform();
            TerrainWaterEvents.RaiseRiver(this);
        }
    }
#endif

    private void RememberTransform()
    {
        lastPosition = transform.position;
        lastRotation = transform.rotation;
        lastScale = transform.lossyScale;
    }

    private void HandleSplineChanged(Spline changedSpline, int knotIndex, SplineModification modification)
    {
        SplineContainer container = Container;
        if (container == null)
        {
            return;
        }

        for (int splineIndex = 0; splineIndex < container.Splines.Count; splineIndex++)
        {
            if (container.Splines[splineIndex] != changedSpline)
            {
                continue;
            }

            // Before the suppress check and for Unity's own spline tool too: a knot added or removed anywhere keeps every other knot's width.
            if (splineIndex == 0 && HasKnotWidths)
            {
                if (modification == SplineModification.KnotInserted)
                {
                    TerrainRiverKnotWidths.FollowKnotInserted(knotWidthsMetres, changedSpline.Count, knotIndex);
                }
                else if (modification == SplineModification.KnotRemoved)
                {
                    TerrainRiverKnotWidths.FollowKnotRemoved(knotWidthsMetres, changedSpline.Count, knotIndex);
                }
            }

            if (!TerrainRebakeGate.SuppressRebakeEvents)
            {
                TerrainWaterEvents.RaiseRiver(this);
            }

            return;
        }
    }
}
