using UnityEngine;
using UnityEngine.Splines;

// A spline with a width that the Scene-view strip tool edits by its knots, tangents and width handles: a road or a river.
public abstract class TerrainSplineStrip : MonoBehaviour
{
    private SplineContainer cachedContainer;

    public SplineContainer Container
    {
        get
        {
            if (cachedContainer == null)
            {
                cachedContainer = GetComponent<SplineContainer>();
            }

            return cachedContainer;
        }
    }

    public abstract string StripNoun { get; }

    public abstract float MinimumHandleWidthMetres { get; }

    public abstract float MaximumHandleWidthMetres { get; }

    public abstract Bounds WorldBounds();

    // Full width in metres at a fraction of the first spline's length.
    public abstract float WidthMetresAtFraction(float fractionOfLength);

    // knotIndex is the knot the width handles sit on, or -1 when they sit mid-strip. wholeStrip asks for the same change everywhere.
    public abstract void SetWidthFromHandle(int knotIndex, float widthMetres, bool wholeStrip);

    public abstract void RaiseChanged();
}
