// StitchPlantScale.hlsl
// The only distance and zoom-out rule for every ground plant (GP-D6). Kept line-for-line equal to Assets/_Scripts/Utils/Terrain/GroundPlantScale.cs.
//   distanceScale = clamp(cameraDistance / referenceDistance, 1, maxScale)
//   zoomShare     = lerp(1, farViewPresence, zoomedOut)
//   shareKept     = zoomShare / distanceScale^2                       (survive threshold)
//   sizeOfKept    = distanceScale * sqrt(farViewCoverage / zoomShare)  so shareKept * sizeOfKept^2 = farViewCoverage

#ifndef STITCH_PLANT_SCALE_INCLUDED
#define STITCH_PLANT_SCALE_INCLUDED

// Pushed by GrassCarpetRenderer every frame. x = reference distance m (the current close view's camera-to-focus distance, never below 40),
// y = effective carpet fade-out distance m, z = farViewCoverage (1 = same cover as close up), w = max distance scale.
float4 _StitchGrassDistanceRule;

#define STITCH_PLANT_MAX_SIZE_MULTIPLIER 16.0
#define STITCH_PLANT_MIN_ZOOM_SHARE 0.001

float StitchPlantDistanceScale(float cameraDistance, float referenceDistance, float maxScale)
{
    return clamp(cameraDistance / max(referenceDistance, 0.001), 1.0, max(maxScale, 1.0));
}

float StitchPlantZoomShare(float farViewPresence, float zoomedOut)
{
    return lerp(1.0, saturate(farViewPresence), saturate(zoomedOut));
}

float StitchPlantShareKept(float farViewPresence, float zoomedOut, float distanceScale)
{
    return StitchPlantZoomShare(farViewPresence, zoomedOut) / (distanceScale * distanceScale);
}

float StitchPlantSizeOfKept(float distanceScale, float farViewCoverage, float zoomShare)
{
    return min(distanceScale * sqrt(max(farViewCoverage, 0.0) / max(zoomShare, STITCH_PLANT_MIN_ZOOM_SHARE)), STITCH_PLANT_MAX_SIZE_MULTIPLIER);
}

#endif
