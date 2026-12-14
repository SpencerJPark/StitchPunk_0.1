using Unity.Mathematics;

// BigWorldTest BW-D6, the focus may not leave a rectangle where the full zoom-out view stays inside land + sea + ridge.
public static class StrategicFocusLimit
{
    private const float HorizonRayThreshold = -1e-5f;

    public static float4 ComputeGroundFootprintExtents(float3 cameraOffsetFromFocus, float verticalFieldOfViewDegrees, float aspect, float farClipMetres)
    {
        if (math.lengthsq(cameraOffsetFromFocus) < 1e-8f)
        {
            return float4.zero;
        }

        float3 forward = math.normalize(-cameraOffsetFromFocus);
        float3 right = math.cross(new float3(0f, 1f, 0f), forward);
        // Looking straight down has no horizontal reference, so fall back to the world X axis.
        right = math.lengthsq(right) < 1e-8f ? new float3(1f, 0f, 0f) : math.normalize(right);
        float3 up = math.cross(forward, right);

        float tanVertical = math.tan(math.radians(verticalFieldOfViewDegrees * 0.5f));
        float tanHorizontal = tanVertical * aspect;

        float2 minimumGround = new float2(float.MaxValue, float.MaxValue);
        float2 maximumGround = new float2(float.MinValue, float.MinValue);

        for (int horizontalIndex = 0; horizontalIndex < 2; horizontalIndex++)
        {
            float horizontalSign = horizontalIndex == 0 ? -1f : 1f;
            for (int verticalIndex = 0; verticalIndex < 2; verticalIndex++)
            {
                float verticalSign = verticalIndex == 0 ? -1f : 1f;
                // Unnormalised, so the ray parameter equals the distance along forward and the far clip is a plain cap.
                float3 rayDirection = forward + right * tanHorizontal * horizontalSign + up * tanVertical * verticalSign;

                float rayParameter = farClipMetres;
                if (rayDirection.y < HorizonRayThreshold)
                {
                    float parameterToGround = -cameraOffsetFromFocus.y / rayDirection.y;
                    rayParameter = math.min(parameterToGround, farClipMetres);
                }

                float3 hitPoint = cameraOffsetFromFocus + rayDirection * rayParameter;
                minimumGround = math.min(minimumGround, hitPoint.xz);
                maximumGround = math.max(maximumGround, hitPoint.xz);
            }
        }

        return new float4(minimumGround.x, minimumGround.y, maximumGround.x, maximumGround.y);
    }

    public static float4 ComputeDrawnReachBeyondLand(TerrainWorldBounds worldBounds, float seaReachMetres)
    {
        return new float4(
            ReachOfEdge(worldBounds, TerrainWorldEdges.West, seaReachMetres),
            ReachOfEdge(worldBounds, TerrainWorldEdges.South, seaReachMetres),
            ReachOfEdge(worldBounds, TerrainWorldEdges.East, seaReachMetres),
            ReachOfEdge(worldBounds, TerrainWorldEdges.North, seaReachMetres));
    }

    public static bool TryComputeFocusRectangle(
        float2 landMinMetres,
        float2 landMaxMetres,
        float4 drawnReachWestSouthEastNorth,
        float4 footprintExtents,
        out float2 focusMinMetres,
        out float2 focusMaxMetres)
    {
        float2 coveredMin = landMinMetres - drawnReachWestSouthEastNorth.xy;
        float2 coveredMax = landMaxMetres + drawnReachWestSouthEastNorth.zw;

        // Footprint minimums are negative, so subtracting them moves the bound inward.
        focusMinMetres = math.max(coveredMin - footprintExtents.xy, landMinMetres);
        focusMaxMetres = math.min(coveredMax - footprintExtents.zw, landMaxMetres);

        float2 landCentre = (landMinMetres + landMaxMetres) * 0.5f;
        bool neitherAxisCollapsed = true;

        if (focusMinMetres.x > focusMaxMetres.x)
        {
            focusMinMetres.x = landCentre.x;
            focusMaxMetres.x = landCentre.x;
            neitherAxisCollapsed = false;
        }

        if (focusMinMetres.y > focusMaxMetres.y)
        {
            focusMinMetres.y = landCentre.y;
            focusMaxMetres.y = landCentre.y;
            neitherAxisCollapsed = false;
        }

        return neitherAxisCollapsed;
    }

    public static float3 ClampFocus(float3 focusPosition, float2 focusMinMetres, float2 focusMaxMetres)
    {
        return new float3(
            math.clamp(focusPosition.x, focusMinMetres.x, focusMaxMetres.x),
            focusPosition.y,
            math.clamp(focusPosition.z, focusMinMetres.y, focusMaxMetres.y));
    }

    private static float ReachOfEdge(TerrainWorldBounds worldBounds, byte edgeFlag, float seaReachMetres)
    {
        if ((worldBounds.seaEdges & edgeFlag) != 0)
        {
            return seaReachMetres;
        }

        return worldBounds.horizonEdge == edgeFlag ? worldBounds.horizonBackdropDistanceMetres : 0f;
    }
}
