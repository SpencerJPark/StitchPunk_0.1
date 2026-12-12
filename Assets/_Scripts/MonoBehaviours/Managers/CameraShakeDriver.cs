using Unity.Cinemachine;
using Unity.Entities;
using UnityEngine;

public class CameraShakeDriver : MonoBehaviour
{
    [SerializeField] private float maxOffsetMetres = 0.35f;
    [SerializeField] private float noiseFrequency = 25f;
    [SerializeField] private float decayPerSecond = 1.5f;

    private EntityQuery cameraShakeQuery;
    private World queryWorld;
    private CinemachineCameraOffset shakenCameraOffset;
    private Vector3 lastAppliedShakeOffset;
    // CameraZoomController writes Offset absolutely; if Offset no longer equals what we left, zoom overwrote our shake and there is nothing to subtract.
    private Vector3 lastWrittenOffset;

    private void LateUpdate()
    {
        World world = World.DefaultGameObjectInjectionWorld;
        if (world == null || !world.IsCreated)
        {
            RemoveAppliedShake();
            queryWorld = null;
            return;
        }

        if (queryWorld != world)
        {
            queryWorld = world;
            cameraShakeQuery = world.EntityManager.CreateEntityQuery(ComponentType.ReadWrite<CameraShake>());
        }

        if (cameraShakeQuery.CalculateEntityCount() != 1)
        {
            RemoveAppliedShake();
            return;
        }

        CameraShake cameraShake = cameraShakeQuery.GetSingleton<CameraShake>();
        float trauma = Mathf.Clamp01(cameraShake.trauma);
        bool paused = Time.timeScale == 0f;

        Vector3 newShakeOffset = Vector3.zero;
        if (!paused && trauma > 0f)
        {
            float shake = trauma * trauma;
            float noiseTime = Time.time * noiseFrequency;
            float noiseX = Mathf.PerlinNoise(noiseTime, 0.37f) * 2f - 1f;
            float noiseY = Mathf.PerlinNoise(0.71f, noiseTime) * 2f - 1f;
            newShakeOffset = new Vector3(noiseX, noiseY, 0f) * (maxOffsetMetres * shake);
        }

        ApplyShake(newShakeOffset);

        if (!paused && cameraShake.trauma > 0f)
        {
            cameraShake.trauma = Mathf.Max(0f, trauma - decayPerSecond * Time.unscaledDeltaTime);
            cameraShakeQuery.SetSingleton(cameraShake);
        }
    }

    private void OnDisable()
    {
        RemoveAppliedShake();
    }

    private void ApplyShake(Vector3 newShakeOffset)
    {
        CinemachineCameraOffset liveOffset = FindLiveCameraOffset();
        if (liveOffset == null)
            return;

        if (liveOffset != shakenCameraOffset)
        {
            RemoveAppliedShake();
            shakenCameraOffset = liveOffset;
        }

        Vector3 baseOffset = shakenCameraOffset.Offset;
        if (baseOffset == lastWrittenOffset)
            baseOffset -= lastAppliedShakeOffset;

        lastWrittenOffset = baseOffset + newShakeOffset;
        shakenCameraOffset.Offset = lastWrittenOffset;
        lastAppliedShakeOffset = newShakeOffset;
    }

    private void RemoveAppliedShake()
    {
        if (shakenCameraOffset != null && lastAppliedShakeOffset != Vector3.zero)
        {
            Vector3 baseOffset = shakenCameraOffset.Offset;
            if (baseOffset == lastWrittenOffset)
                shakenCameraOffset.Offset = baseOffset - lastAppliedShakeOffset;
        }

        lastAppliedShakeOffset = Vector3.zero;
        lastWrittenOffset = shakenCameraOffset != null ? shakenCameraOffset.Offset : Vector3.zero;
    }

    private CinemachineCameraOffset FindLiveCameraOffset()
    {
        if (CinemachineBrain.ActiveBrainCount > 0)
        {
            ICinemachineCamera activeCamera = CinemachineBrain.GetActiveBrain(0).ActiveVirtualCamera;
            Component activeComponent = activeCamera as Component;
            if (activeComponent != null)
            {
                CinemachineCameraOffset activeOffset = activeComponent.GetComponent<CinemachineCameraOffset>();
                if (activeOffset != null)
                    return activeOffset;
            }
        }

        if (shakenCameraOffset != null)
            return shakenCameraOffset;

        return FindFirstObjectByType<CinemachineCameraOffset>();
    }
}
