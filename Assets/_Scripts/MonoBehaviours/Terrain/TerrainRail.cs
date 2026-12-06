using System.Collections.Generic;
using System;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Splines;

public static class TerrainRailEvents
{
    public static event Action<TerrainRail> RailChanged;

    public static void Raise(TerrainRail rail)
    {
        if (Application.isPlaying)
        {
            return;
        }

        RailChanged?.Invoke(rail);
    }
}

// A spline-authored rail line the terrain baker carves a smooth graded bed for and paints onto the splat masks.
[RequireComponent(typeof(SplineContainer))]
[ExecuteAlways]
public class TerrainRail : TerrainSplineStrip
{
    private const int BoundsSamplesPerSpline = 64;
    private const float FallbackBedWidthMetres = 5f;

    public TerrainRailProfile profile;

    [Tooltip("Highest priority wins where rails overlap")]
    public int priority;

    [Tooltip("Full bed width in metres. 0 uses the profile's width.")]
    [Min(0f)]
    public float widthOverrideMetres;

    [Tooltip("Where a road crosses this rail within 2 m. Written by the road bake, do not edit.")]
    public List<Vector3> levelCrossings = new List<Vector3>();

    public float EffectiveWidthMetres
    {
        get
        {
            if (widthOverrideMetres > 0f) return widthOverrideMetres;
            return profile != null ? profile.bedWidthMetres : FallbackBedWidthMetres;
        }
    }

    public float EffectiveHalfWidthMetres => EffectiveWidthMetres * 0.5f;

    private Vector3 lastPosition;
    private Quaternion lastRotation;
    private Vector3 lastScale;

    public override string StripNoun => "Rail";

    public override float MinimumHandleWidthMetres => 3f;

    public override float MaximumHandleWidthMetres => 12f;

    public override float WidthMetresAtFraction(float fractionOfLength) => EffectiveWidthMetres;

    // A rail has one width, so the knot and the whole-strip flag change nothing.
    public override void SetWidthFromHandle(int knotIndex, float widthMetres, bool wholeStrip)
    {
        widthOverrideMetres = widthMetres;
    }

    public override void RaiseChanged()
    {
        TerrainRailEvents.Raise(this);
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

        float horizontalExpand = profile != null
            ? EffectiveHalfWidthMetres + profile.carveShoulderMetres
            : FallbackBedWidthMetres;
        bounds.Expand(new Vector3(horizontalExpand * 2f, 2f, horizontalExpand * 2f));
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
                TerrainRailEvents.Raise(this);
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
            TerrainRailEvents.Raise(this);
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
        if (TerrainRebakeGate.SuppressRebakeEvents)
        {
            return;
        }

        SplineContainer container = Container;
        if (container == null)
        {
            return;
        }

        for (int splineIndex = 0; splineIndex < container.Splines.Count; splineIndex++)
        {
            if (container.Splines[splineIndex] == changedSpline)
            {
                TerrainRailEvents.Raise(this);
                return;
            }
        }
    }
}
