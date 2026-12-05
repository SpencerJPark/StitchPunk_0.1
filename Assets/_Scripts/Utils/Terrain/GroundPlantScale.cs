using Unity.Mathematics;

// Line-for-line mirror of Assets/Shaders/Terrain/Include/StitchPlantScale.hlsl: the one distance and zoom-out rule for every ground plant.
public static class GroundPlantScale
{
    public const float MaxSizeMultiplier = 16f;
    public const float MinZoomShare = 0.001f;
    public const float MinimumReferenceDistanceMetres = 40f;

    public static float DistanceScale(float cameraDistance, float referenceDistance, float maxScale)
    {
        return math.clamp(cameraDistance / math.max(referenceDistance, 0.001f), 1f, math.max(maxScale, 1f));
    }

    // The close view's own camera-to-focus distance, never below the on-foot value the look was tuned at.
    public static float ReferenceDistance(float closeViewDistance, float minimumReferenceDistance)
    {
        return math.max(closeViewDistance, minimumReferenceDistance);
    }

    public static float ZoomShare(float farViewPresence, float zoomedOut)
    {
        return math.lerp(1f, math.saturate(farViewPresence), math.saturate(zoomedOut));
    }

    public static float ShareKept(float farViewPresence, float zoomedOut, float distanceScale)
    {
        return ZoomShare(farViewPresence, zoomedOut) / (distanceScale * distanceScale);
    }

    // zoomShare is the zoom-out part of the kept share (before the distance part), so that shareKept * size^2 == farViewCoverage.
    public static float SizeOfKept(float distanceScale, float farViewCoverage, float zoomShare)
    {
        return math.min(distanceScale * math.sqrt(math.max(farViewCoverage, 0f) / math.max(zoomShare, MinZoomShare)), MaxSizeMultiplier);
    }
}
