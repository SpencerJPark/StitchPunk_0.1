using UnityEngine;

public struct CachedShadowRingState
{
    public bool isDrawn;
    public bool isDirty;
    public float widthMetres;
    public Vector2 centreInLightSpace;
}

// Decides which cached shadow ring is redrawn this frame. Three rings are kept fresh: the one the view fits in, the next one in
// (finer shadows around the focus, as a near cascade gives) and the next one out (so zooming out lands on a ring already drawn).
// Every other ring keeps what it has until its casters change.
public static class CachedShadowRefreshScheduler
{
    public const int NoRing = -1;

    // At most one ring a frame; the ring the view is in goes first, then the finer one inside it.
    public static int RingToRedrawThisFrame(CachedShadowRingState[] ringStates, int ringCount, int ringCoveringView,
        Vector2 focusInLightSpace, float viewHalfExtentMetres)
    {
        if (RingNeedsRedraw(ringStates[ringCoveringView], focusInLightSpace, viewHalfExtentMetres))
            return ringCoveringView;
        int nextRingIn = ringCoveringView - 1;
        // The view does not have to fit inside the finer ring, so it recentres at the plain quarter width.
        if (nextRingIn >= 0 && RingNeedsRedraw(ringStates[nextRingIn], focusInLightSpace, 0f))
            return nextRingIn;
        int nextRingOut = ringCoveringView + 1;
        if (nextRingOut < ringCount && RingNeedsRedraw(ringStates[nextRingOut], focusInLightSpace, viewHalfExtentMetres))
            return nextRingOut;
        return NoRing;
    }

    public static void MarkEveryRingChanged(CachedShadowRingState[] ringStates, int ringCount, int ringCoveringView)
    {
        for (int ringIndex = 0; ringIndex < ringCount; ringIndex++)
            MarkRingChanged(ref ringStates[ringIndex], IsKeptFresh(ringIndex, ringCoveringView));
    }

    public static void MarkRingsTouchingBoxChanged(CachedShadowRingState[] ringStates, int ringCount, int ringCoveringView,
        Bounds worldBox, in CachedShadowLightBasis basis)
    {
        for (int ringIndex = 0; ringIndex < ringCount; ringIndex++)
        {
            if (!ringStates[ringIndex].isDrawn)
                continue;
            if (CachedShadowRingMath.WorldBoxTouchesRing(worldBox, basis, ringStates[ringIndex].centreInLightSpace, ringStates[ringIndex].widthMetres))
                MarkRingChanged(ref ringStates[ringIndex], IsKeptFresh(ringIndex, ringCoveringView));
        }
    }

    private static bool IsKeptFresh(int ringIndex, int ringCoveringView)
    {
        return ringIndex >= ringCoveringView - 1 && ringIndex <= ringCoveringView + 1;
    }

    // A fresh ring keeps showing its old picture until the redraw lands; a ring nobody is refreshing would show a wrong one for good.
    private static void MarkRingChanged(ref CachedShadowRingState ringState, bool isKeptFresh)
    {
        if (!ringState.isDrawn)
            return;
        if (isKeptFresh)
            ringState.isDirty = true;
        else
            ringState.isDrawn = false;
    }

    private static bool RingNeedsRedraw(in CachedShadowRingState ringState, Vector2 focusInLightSpace, float viewHalfExtentMetres)
    {
        if (!ringState.isDrawn || ringState.isDirty)
            return true;
        float recentreDistanceMetres = CachedShadowRingMath.RecentreDistanceMetres(ringState.widthMetres, viewHalfExtentMetres);
        return CachedShadowRingMath.FocusHasLeftRingCentre(focusInLightSpace, ringState.centreInLightSpace, recentreDistanceMetres);
    }
}
