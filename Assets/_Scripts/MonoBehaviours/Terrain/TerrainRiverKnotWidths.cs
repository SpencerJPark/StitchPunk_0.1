using System.Collections.Generic;
using UnityEngine;

// The list maths behind a river's one-width-per-knot, kept free of scene objects so it can be tested.
public static class TerrainRiverKnotWidths
{
    // knotPosition counts knots: 2.25 is a quarter of the way from knot 2 to knot 3. The blend eases at both knots so the banks do not kink.
    // A list whose length no longer matches the spline (an undo, a pasted spline) is stretched over the knots instead of read out of step.
    public static float WidthAtKnotPosition(IReadOnlyList<float> knotWidthsMetres, int knotCount, float knotPosition)
    {
        int widthCount = knotWidthsMetres.Count;
        if (widthCount == 1 || knotCount < 2)
        {
            return knotWidthsMetres[0];
        }

        float listPosition = widthCount == knotCount
            ? knotPosition
            : knotPosition / (knotCount - 1) * (widthCount - 1);
        listPosition = Mathf.Clamp(listPosition, 0f, widthCount - 1);
        int lowerIndex = Mathf.Min(Mathf.FloorToInt(listPosition), widthCount - 2);
        float blend = Mathf.SmoothStep(0f, 1f, listPosition - lowerIndex);
        return Mathf.Lerp(knotWidthsMetres[lowerIndex], knotWidthsMetres[lowerIndex + 1], blend);
    }

    public static void ScaleAll(List<float> knotWidthsMetres, float factor, float minimumWidthMetres, float maximumWidthMetres)
    {
        for (int knotIndex = 0; knotIndex < knotWidthsMetres.Count; knotIndex++)
        {
            knotWidthsMetres[knotIndex] = Mathf.Clamp(knotWidthsMetres[knotIndex] * factor, minimumWidthMetres, maximumWidthMetres);
        }
    }

    // knotCountAfterChange is the spline's count once the knot is already in or out; a list already in step is left alone.
    public static void FollowKnotInserted(List<float> knotWidthsMetres, int knotCountAfterChange, int knotIndex)
    {
        if (knotWidthsMetres.Count != knotCountAfterChange - 1 || knotIndex < 0 || knotIndex > knotWidthsMetres.Count)
        {
            return;
        }

        float widthBefore = knotWidthsMetres[Mathf.Max(knotIndex - 1, 0)];
        float widthAfter = knotWidthsMetres[Mathf.Min(knotIndex, knotWidthsMetres.Count - 1)];
        knotWidthsMetres.Insert(knotIndex, (widthBefore + widthAfter) * 0.5f);
    }

    public static void FollowKnotRemoved(List<float> knotWidthsMetres, int knotCountAfterChange, int knotIndex)
    {
        if (knotWidthsMetres.Count != knotCountAfterChange + 1 || knotIndex < 0 || knotIndex >= knotWidthsMetres.Count)
        {
            return;
        }

        knotWidthsMetres.RemoveAt(knotIndex);
    }
}
