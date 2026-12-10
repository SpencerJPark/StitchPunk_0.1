using UnityEngine;

public struct CachedShadowLightBasis
{
    public Quaternion rotation;
    public Vector3 right;
    public Vector3 up;
    public Vector3 forward;
}

// Geometry of the cached sun shadow rings: squares seen down the sun's direction, each four times the width of the one inside it.
// "Light space" is the 2D position across the sun's direction (along its right and up axes), in metres.
public static class CachedShadowRingMath
{
    public const int MaximumRingCount = 4;
    public const float RingWidthGrowthPerRing = 4f;

    // A receiver standing above the ground plane sits further out in light space than the ground under it.
    private const float ViewExtentMargin = 1.15f;
    private const float LargestRecentreFractionOfWidth = 0.25f;
    private const float SmallestRecentreFractionOfWidth = 1f / 32f;
    private const float LowestSunDescentPerMetre = 0.05f;
    private const float DepthBiasTexels = 1.5f;
    private const float NormalBiasTexels = 1.5f;

    public static CachedShadowLightBasis LightBasis(Quaternion sunRotation)
    {
        CachedShadowLightBasis basis = new CachedShadowLightBasis();
        basis.rotation = sunRotation;
        basis.right = sunRotation * Vector3.right;
        basis.up = sunRotation * Vector3.up;
        basis.forward = sunRotation * Vector3.forward;
        return basis;
    }

    public static float RingWidthMetres(float innermostRingWidthMetres, int ringIndex)
    {
        return innermostRingWidthMetres * Mathf.Pow(RingWidthGrowthPerRing, ringIndex);
    }

    public static Vector2 LightSpacePoint(Vector3 worldPoint, in CachedShadowLightBasis basis)
    {
        return new Vector2(Vector3.Dot(worldPoint, basis.right), Vector3.Dot(worldPoint, basis.up));
    }

    // Whole texels only, so a ring redrawn a little further on lays its texels exactly over the old ones and nothing shimmers.
    public static Vector2 SnapToRingTexels(Vector2 lightSpacePoint, float ringWidthMetres, int ringResolution)
    {
        float texelMetres = ringWidthMetres / ringResolution;
        return new Vector2(
            Mathf.Floor(lightSpacePoint.x / texelMetres) * texelMetres,
            Mathf.Floor(lightSpacePoint.y / texelMetres) * texelMetres);
    }

    // The eye sits toward the sun, far enough back that every point of the ring between the two heights is in front of it.
    // Built from the snapped centre alone, so the same centre always gives the same box.
    public static void RingCaptureBox(Vector2 ringCentreInLightSpace, in CachedShadowLightBasis basis, float ringWidthMetres,
        float lowestHeightMetres, float highestHeightMetres, out Vector3 eyePosition, out float depthRangeMetres)
    {
        float sunDescentPerMetre = Mathf.Max(-basis.forward.y, LowestSunDescentPerMetre);
        Vector3 pointOnCentreLine = basis.right * ringCentreInLightSpace.x + basis.up * ringCentreInLightSpace.y;
        Vector3 centreAtHeightZero = pointOnCentreLine + basis.forward * (pointOnCentreLine.y / sunDescentPerMetre);

        float halfWidthMetres = ringWidthMetres * 0.5f;
        float heightSpreadAcrossRing = halfWidthMetres * (Mathf.Abs(basis.up.y) + Mathf.Abs(basis.right.y));
        float metresTowardSun = (highestHeightMetres + heightSpreadAcrossRing) / sunDescentPerMetre;
        float metresAwayFromSun = (heightSpreadAcrossRing - lowestHeightMetres) / sunDescentPerMetre;

        eyePosition = centreAtHeightZero - basis.forward * metresTowardSun;
        depthRangeMetres = metresTowardSun + metresAwayFromSun;
    }

    public static Matrix4x4 RingViewMatrix(Vector3 eyePosition, in CachedShadowLightBasis basis)
    {
        return Matrix4x4.Scale(new Vector3(1f, 1f, -1f)) * Matrix4x4.TRS(eyePosition, basis.rotation, Vector3.one).inverse;
    }

    public static Matrix4x4 RingProjectionMatrix(float ringWidthMetres, float depthRangeMetres)
    {
        float halfWidthMetres = ringWidthMetres * 0.5f;
        return Matrix4x4.Ortho(-halfWidthMetres, halfWidthMetres, -halfWidthMetres, halfWidthMetres, 0f, depthRangeMetres);
    }

    // World position to (u, v, depth as the depth buffer stores it). Same steps as URP's ShadowUtils.GetShadowTransform, which is private.
    public static Matrix4x4 WorldToRingTexture(Matrix4x4 viewMatrix, Matrix4x4 projectionMatrix, bool usesReversedDepthBuffer)
    {
        if (usesReversedDepthBuffer)
        {
            projectionMatrix.m20 = -projectionMatrix.m20;
            projectionMatrix.m21 = -projectionMatrix.m21;
            projectionMatrix.m22 = -projectionMatrix.m22;
            projectionMatrix.m23 = -projectionMatrix.m23;
        }

        Matrix4x4 scaleAndBias = Matrix4x4.identity;
        scaleAndBias.m00 = 0.5f;
        scaleAndBias.m11 = 0.5f;
        scaleAndBias.m22 = 0.5f;
        scaleAndBias.m03 = 0.5f;
        scaleAndBias.m13 = 0.5f;
        scaleAndBias.m23 = 0.5f;
        return scaleAndBias * projectionMatrix * viewMatrix;
    }

    // x = depth bias, y = normal bias, both in metres and negative, the form URP's ShadowCaster passes read from _ShadowBias.
    public static Vector4 ShadowCasterBias(float ringWidthMetres, int ringResolution)
    {
        float texelMetres = ringWidthMetres / ringResolution;
        return new Vector4(-DepthBiasTexels * texelMetres, -NormalBiasTexels * texelMetres, 0f, 0f);
    }

    // How far the visible ground reaches from the focus point, measured in light space. Rays that miss the ground give the largest extent.
    public static float ViewHalfExtentMetres(Vector3 cameraPosition, Vector3[] viewCornerDirections, Vector3 focusPoint,
        in CachedShadowLightBasis basis, float largestExtentMetres)
    {
        Vector2 focusInLightSpace = LightSpacePoint(focusPoint, basis);
        float halfExtentMetres = 0f;
        for (int cornerIndex = 0; cornerIndex < viewCornerDirections.Length; cornerIndex++)
        {
            Vector3 direction = viewCornerDirections[cornerIndex];
            float heightAboveGround = cameraPosition.y - focusPoint.y;
            if (direction.y > -0.0001f || heightAboveGround <= 0f)
                return largestExtentMetres;
            Vector3 groundPoint = cameraPosition + direction * (heightAboveGround / -direction.y);
            Vector2 fromFocus = LightSpacePoint(groundPoint, basis) - focusInLightSpace;
            halfExtentMetres = Mathf.Max(halfExtentMetres, Mathf.Max(Mathf.Abs(fromFocus.x), Mathf.Abs(fromFocus.y)));
        }
        return Mathf.Min(halfExtentMetres, largestExtentMetres);
    }

    // The smallest ring that still holds the whole view after the focus has moved a quarter of its width. The outermost ring is the fallback.
    public static int SmallestRingCoveringView(float viewHalfExtentMetres, float innermostRingWidthMetres, int ringCount)
    {
        for (int ringIndex = 0; ringIndex < ringCount; ringIndex++)
        {
            float ringWidthMetres = RingWidthMetres(innermostRingWidthMetres, ringIndex);
            if (ringWidthMetres * 0.5f >= viewHalfExtentMetres * ViewExtentMargin + ringWidthMetres * LargestRecentreFractionOfWidth)
                return ringIndex;
        }
        return ringCount - 1;
    }

    // A ring the view nearly fills (the outermost at full zoom-out) recentres sooner so the view still fits.
    public static float RecentreDistanceMetres(float ringWidthMetres, float viewHalfExtentMetres)
    {
        float roomLeftMetres = ringWidthMetres * 0.5f - viewHalfExtentMetres * ViewExtentMargin;
        return Mathf.Clamp(roomLeftMetres, ringWidthMetres * SmallestRecentreFractionOfWidth, ringWidthMetres * LargestRecentreFractionOfWidth);
    }

    public static bool FocusHasLeftRingCentre(Vector2 focusInLightSpace, Vector2 ringCentreInLightSpace, float recentreDistanceMetres)
    {
        Vector2 fromCentre = focusInLightSpace - ringCentreInLightSpace;
        return Mathf.Max(Mathf.Abs(fromCentre.x), Mathf.Abs(fromCentre.y)) > recentreDistanceMetres;
    }

    public static bool WorldBoxTouchesRing(Bounds worldBox, in CachedShadowLightBasis basis, Vector2 ringCentreInLightSpace, float ringWidthMetres)
    {
        Vector2 lowestCorner = new Vector2(float.MaxValue, float.MaxValue);
        Vector2 highestCorner = new Vector2(float.MinValue, float.MinValue);
        for (int cornerIndex = 0; cornerIndex < 8; cornerIndex++)
        {
            Vector3 corner = worldBox.center + Vector3.Scale(worldBox.extents, new Vector3(
                (cornerIndex & 1) == 0 ? -1f : 1f,
                (cornerIndex & 2) == 0 ? -1f : 1f,
                (cornerIndex & 4) == 0 ? -1f : 1f));
            Vector2 cornerInLightSpace = LightSpacePoint(corner, basis);
            lowestCorner = Vector2.Min(lowestCorner, cornerInLightSpace);
            highestCorner = Vector2.Max(highestCorner, cornerInLightSpace);
        }

        float halfWidthMetres = ringWidthMetres * 0.5f;
        return highestCorner.x >= ringCentreInLightSpace.x - halfWidthMetres && lowestCorner.x <= ringCentreInLightSpace.x + halfWidthMetres
            && highestCorner.y >= ringCentreInLightSpace.y - halfWidthMetres && lowestCorner.y <= ringCentreInLightSpace.y + halfWidthMetres;
    }
}
