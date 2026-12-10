using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// One shared description of the zoomed-out camera rig. CameraManager's prefab points at it, so every scene builds the same rig on start.
[CreateAssetMenu(menuName = "Stitch Punk/Terrain/Strategic Rig Settings")]
public class StrategicRigSettings : ScriptableObject
{
    public StrategicZoomProfile zoomProfile;
    [Tooltip("Post-processing the zoomed-out camera blends in.")]
    public VolumeProfile lookProfile;
    [Tooltip("Full-screen tilt-shift pass on the renderer; switched on only while zoomed out.")]
    public ScriptableRendererFeature tiltShiftFeature;
    [Tooltip("Edge-detect outline passes: fine at ground level, thick black borders from the miniature camera.")]
    public ScriptableRendererFeature[] outlineFeaturesOffWhileZoomed;

    [Header("Zoomed-out camera")]
    [Range(5f, 89f)] public float pitchDegrees = 28f;
    [Range(5f, 90f)] public float fieldOfView = 20f;
    [Min(100f)] public float farClipMetres = 4000f;
    [Tooltip("The camera sits at least this far from what it follows.")]
    [Min(10f)] public float minimumDistanceMetres = 510f;
    [Tooltip("Also at least this many times the close camera's own distance (third-person follow).")]
    [Min(1f)] public float thirdPersonDistanceMultiplier = 6f;
    [Tooltip("Also at least this many times the close camera's own distance (position composer).")]
    [Min(1f)] public float composerDistanceMultiplier = 3f;
}
