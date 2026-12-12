using System;
using System.Collections.Generic;
using Unity.Cinemachine;
using UnityEngine;

public class CameraManager : Singleton<CameraManager>
{
    [Header("Virtual Cameras")]
    [SerializeField] private CinemachineVirtualCameraBase playerCam;
    [SerializeField] private CinemachineVirtualCameraBase playerZoomCam;
    [SerializeField] private CinemachineVirtualCameraBase vehicleCam;
    [SerializeField] private CinemachineVirtualCameraBase controllUnitsCam;
    [SerializeField] private CinemachineVirtualCameraBase mapCam;
    [SerializeField] private CinemachineVirtualCameraBase cinematicCam;
    [SerializeField] private CinemachineCamera cutsceneCam;

    [Header("Zoomed-out view")]
    [Tooltip("Set on the prefab: every scene builds the zoomed-out rig from this on start. Empty = no zoomed-out view.")]
    [SerializeField] private StrategicRigSettings strategicRigSettings;

    [Header("Cinematic")]
    [Tooltip("Empty GameObject that the cinematic camera follows/looks at. Move this to frame each shot.")]
    [SerializeField] private Transform cinematicTarget;

    /// <summary>Fired whenever the active camera changes. Subscribe to recenter follow targets.</summary>
    public static event Action<CinemachineCameraType> OnCameraSwitch;

    private Dictionary<CinemachineCameraType, CinemachineVirtualCameraBase> cameraMap;
    private CinemachineCameraType currentCamera;
    private CinemachineCameraType _preCinematicCamera;
    private CinemachineCameraType _preCutsceneCamera;

    /// <summary>The cutscene vcam â€” CutsceneCameraBridge drives its transform/lens directly, never Follow/LookAt.</summary>
    public CinemachineCamera CutsceneCamera => cutsceneCam;

    private const int ACTIVE_PRIORITY = 20;
    private const int INACTIVE_PRIORITY = 1;

    private void Start()
    {
        if (GetComponent<CameraShakeDriver>() == null)
            gameObject.AddComponent<CameraShakeDriver>();

        // Before the map is built: the rig wraps the on-foot and vehicle cameras in zoom mixes, and the mixes are what those slots must switch to.
        StrategicRigRuntime.EnsureRig(strategicRigSettings, ref playerCam, ref vehicleCam);

        cameraMap = new Dictionary<CinemachineCameraType, CinemachineVirtualCameraBase>
        {
            { CinemachineCameraType.Player,       playerCam },
            { CinemachineCameraType.PlayerZoom,   playerZoomCam },
            { CinemachineCameraType.Vehicle,      vehicleCam },
            { CinemachineCameraType.ControlUnits, controllUnitsCam },
            { CinemachineCameraType.Map,          mapCam },
            { CinemachineCameraType.Cinematic,    cinematicCam },
            { CinemachineCameraType.Cutscene,     cutsceneCam },
        };

        // Ensure a default active camera
        SwitchCamera(CinemachineCameraType.Player);
    }

    public void SwitchCamera(CinemachineCameraType type)
    {
        currentCamera = type;

        foreach (KeyValuePair<CinemachineCameraType, CinemachineVirtualCameraBase> pair in cameraMap)
        {
            if (pair.Value == null)
                continue;

            pair.Value.Priority = (pair.Key == type)
                ? ACTIVE_PRIORITY
                : INACTIVE_PRIORITY;
        }

        OnCameraSwitch?.Invoke(type);
    }

    /// <summary>
    /// Moves the cinematic target to worldPosition and activates the cinematic camera.
    /// Call ExitCinematic() to return to the previous camera.
    /// </summary>
    public void EnterCinematic(Vector3 worldPosition)
    {
        _preCinematicCamera = currentCamera;
        if (cinematicTarget != null)
            cinematicTarget.position = worldPosition;
        SwitchCamera(CinemachineCameraType.Cinematic);
    }

    /// <summary>Restores the camera that was active before EnterCinematic was called.</summary>
    public void ExitCinematic()
    {
        SwitchCamera(_preCinematicCamera);
    }

    /// <summary>
    /// Activates the cutscene vcam. Unlike EnterCinematic, this does not move a follow target â€”
    /// CutsceneCameraBridge writes the vcam's transform/lens directly every frame from
    /// CutsceneCameraPose. Call ExitCutscene() to return to the previous camera.
    /// </summary>
    public void EnterCutscene()
    {
        _preCutsceneCamera = currentCamera;
        SwitchCamera(CinemachineCameraType.Cutscene);
    }

    /// <summary>Restores the camera that was active before EnterCutscene was called.</summary>
    public void ExitCutscene()
    {
        SwitchCamera(_preCutsceneCamera);
    }

    public bool HasCamera(CinemachineCameraType type)
    {
        return cameraMap != null && cameraMap.TryGetValue(type, out CinemachineVirtualCameraBase camera) && camera != null;
    }

    public CinemachineCameraType GetCurrentCamera()
    {
        return currentCamera;
    }
}