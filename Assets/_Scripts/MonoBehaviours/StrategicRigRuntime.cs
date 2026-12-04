using Unity.Cinemachine;
using UnityEngine;

// Builds the zoomed-out camera rig when a scene starts, so no scene has to carry one wired by hand.
public static class StrategicRigRuntime
{
    public const string MixObjectName = "CaravanZoomMix";
    public const string PlayerMixObjectName = "PlayerZoomMix";
    public const string StrategicCameraObjectName = "StrategicCamera";
    public const string RigObjectName = "StrategicZoomRig";

    // Wraps the on-foot and the vehicle camera each in a mix with its own zoomed-out camera and hands the mixes back for the manager's slots.
    // Each gameplay camera zooms out from where it is, so there is no hand-over between cameras at either end of the zoom.
    public static void EnsureRig(StrategicRigSettings settings, ref CinemachineVirtualCameraBase playerCamera, ref CinemachineVirtualCameraBase vehicleCamera)
    {
        if (settings == null || settings.zoomProfile == null)
            return;
        // A scene that still carries a hand-wired rig keeps it; two rigs would fight over the same cameras.
        if (Object.FindObjectsByType<StrategicRigDriver>(FindObjectsInactive.Include).Length > 0)
            return;

        System.Collections.Generic.List<StrategicZoomMix> zoomMixes = new System.Collections.Generic.List<StrategicZoomMix>();
        // On foot first: the driver falls back to the first mix for camera types that have none of their own.
        WrapInZoomMix(ref playerCamera, PlayerMixObjectName, CinemachineCameraType.Player, settings, zoomMixes);
        WrapInZoomMix(ref vehicleCamera, MixObjectName, CinemachineCameraType.Vehicle, settings, zoomMixes);
        if (zoomMixes.Count == 0)
            return;

        GameObject rigObject = new GameObject(RigObjectName);
        rigObject.SetActive(false);
        rigObject.AddComponent<StrategicViewToggle>().Initialise(settings.zoomProfile);
        rigObject.AddComponent<StrategicRigDriver>().Initialise(zoomMixes.ToArray(), settings.zoomProfile, settings.tiltShiftFeature, settings.outlineFeaturesOffWhileZoomed);
        rigObject.AddComponent<StrategicLodDriver>().Initialise(settings.zoomProfile);
        rigObject.SetActive(true);
    }

    private static void WrapInZoomMix(ref CinemachineVirtualCameraBase slotCamera, string mixObjectName, CinemachineCameraType cameraType,
        StrategicRigSettings settings, System.Collections.Generic.List<StrategicZoomMix> zoomMixes)
    {
        CinemachineCamera closeCamera = slotCamera as CinemachineCamera;
        if (closeCamera == null)
            return;

        // Built inactive so the mixing camera first looks for its children once both are in place.
        GameObject mixObject = new GameObject(mixObjectName);
        mixObject.SetActive(false);
        mixObject.transform.SetParent(closeCamera.transform.parent, false);
        CinemachineMixingCamera mixingCamera = mixObject.AddComponent<CinemachineMixingCamera>();
        closeCamera.transform.SetParent(mixObject.transform, true);

        GameObject strategicObject = new GameObject(StrategicCameraObjectName);
        strategicObject.transform.SetParent(mixObject.transform, false);
        CinemachineCamera strategicCamera = strategicObject.AddComponent<CinemachineCamera>();
        ConfigureStrategicCamera(strategicCamera, closeCamera, settings);

        // Mixing weights follow hierarchy order: close camera first, zoomed-out camera second.
        closeCamera.transform.SetSiblingIndex(0);
        strategicObject.transform.SetSiblingIndex(1);
        mixObject.SetActive(true);

        slotCamera = mixingCamera;
        zoomMixes.Add(new StrategicZoomMix { cameraType = cameraType, mixingCamera = mixingCamera, closeCamera = closeCamera, zoomedOutCamera = strategicCamera });
    }

    private static void ConfigureStrategicCamera(CinemachineCamera strategicCamera, CinemachineCamera closeCamera, StrategicRigSettings settings)
    {
        strategicCamera.Follow = closeCamera.Follow;
        strategicCamera.LookAt = closeCamera.LookAt;
        LensSettings lens = strategicCamera.Lens;
        lens.FieldOfView = settings.fieldOfView;
        lens.FarClipPlane = settings.farClipMetres;
        strategicCamera.Lens = lens;

        float distance = settings.minimumDistanceMetres;
        CinemachineThirdPersonFollow thirdPerson = closeCamera.GetComponent<CinemachineThirdPersonFollow>();
        if (thirdPerson != null)
            distance = Mathf.Max(distance, thirdPerson.CameraDistance * settings.thirdPersonDistanceMultiplier);
        CinemachinePositionComposer composer = closeCamera.GetComponent<CinemachinePositionComposer>();
        if (composer != null)
            distance = Mathf.Max(distance, composer.CameraDistance * settings.composerDistanceMultiplier);

        Quaternion viewRotation = Quaternion.Euler(settings.pitchDegrees, closeCamera.transform.eulerAngles.y, 0f);
        strategicCamera.transform.rotation = viewRotation;

        CinemachineFollow follow = strategicCamera.gameObject.AddComponent<CinemachineFollow>();
        follow.FollowOffset = viewRotation * Vector3.back * distance;
        follow.TrackerSettings.BindingMode = Unity.Cinemachine.TargetTracking.BindingMode.WorldSpace;
        follow.TrackerSettings.RotationDamping = Vector3.zero;

        if (settings.lookProfile != null)
            strategicCamera.gameObject.AddComponent<CinemachineVolumeSettings>().Profile = settings.lookProfile;
    }
}
