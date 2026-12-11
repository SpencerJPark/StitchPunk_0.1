using DotsAnimationToolkit;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

// Flips CameraVisible on rig roots and their BodyPart children from the CameraView singleton, which
// AudioManager writes each LateUpdate (one frame stale; the padding absorbs that).
// PRESENTATION ONLY: simulation systems must never gate on CameraVisible.
[BurstCompile]
[UpdateInGroup(typeof(GameManagerSystemGroup))]
public partial struct CameraVisibilitySystem : ISystem
{
    // Hysteresis: visible inside radius + ENABLE, invisible only outside radius + DISABLE (stops edge flicker).
    private const float ENABLE_PADDING = 5f;
    private const float DISABLE_PADDING = 10f;
    // How far outside the view's side planes a unit still counts as on screen (its body, its shadow, one stale frame).
    // Measured square to the plane: the close view's top and bottom planes lie shallow to the ground, so 7 m here was
    // 15 m of ground and kept 990 of 1,000 units "on screen".
    private const float METRES_OUTSIDE_THE_VIEW_TO_BECOME_VISIBLE = 2f;
    private const float METRES_OUTSIDE_THE_VIEW_TO_STAY_VISIBLE = 3f;

    // A wagon is 7 m long and drawn up to 2x, so it needs more slack than a unit.
    private const float METRES_OUTSIDE_THE_VIEW_FOR_A_VEHICLE_TO_BECOME_VISIBLE = 6f;
    private const float METRES_OUTSIDE_THE_VIEW_FOR_A_VEHICLE_TO_STAY_VISIBLE = 8f;

    private ComponentLookup<CameraVisible> partVisibleLookup;
    private ComponentLookup<Prefab> prefabLookup;

    [BurstCompile]
    public void OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<CameraView>();

        partVisibleLookup = state.GetComponentLookup<CameraVisible>(false);
        prefabLookup = state.GetComponentLookup<Prefab>(true);
    }

    [BurstCompile]
    public void OnUpdate(ref SystemState state)
    {
        CameraView cameraView = SystemAPI.GetSingleton<CameraView>();

        partVisibleLookup.Update(ref state);
        prefabLookup.Update(ref state);

        float enableRadius = cameraView.viewRadius + ENABLE_PADDING;
        float disableRadius = cameraView.viewRadius + DISABLE_PADDING;
        SystemAPI.TryGetSingleton<CameraSidePlanes>(out CameraSidePlanes cameraSidePlanes);

        state.Dependency = new CameraVisibilityJob
        {
            partVisibleLookup = partVisibleLookup,
            prefabLookup = prefabLookup,
            viewCenter = cameraView.center,
            enableRadiusSq = enableRadius * enableRadius,
            disableRadiusSq = disableRadius * disableRadius,
            cameraSidePlanes = cameraSidePlanes,
            metresOutsideTheViewToBecomeVisible = METRES_OUTSIDE_THE_VIEW_TO_BECOME_VISIBLE,
            metresOutsideTheViewToStayVisible = METRES_OUTSIDE_THE_VIEW_TO_STAY_VISIBLE,
        }.ScheduleParallel(state.Dependency);

        // Toolkit actors also carry AnimVisible; mirror the root's CameraVisible onto it so there is one authority.
        state.Dependency = new AnimVisibleMirrorJob().ScheduleParallel(state.Dependency);

        state.Dependency = new VehicleCameraVisibilityJob
        {
            viewCenter = cameraView.center,
            enableRadiusSq = enableRadius * enableRadius,
            disableRadiusSq = disableRadius * disableRadius,
            cameraSidePlanes = cameraSidePlanes,
            metresOutsideTheViewToBecomeVisible = METRES_OUTSIDE_THE_VIEW_FOR_A_VEHICLE_TO_BECOME_VISIBLE,
            metresOutsideTheViewToStayVisible = METRES_OUTSIDE_THE_VIEW_FOR_A_VEHICLE_TO_STAY_VISIBLE,
        }.ScheduleParallel(state.Dependency);
    }
}

// Wagons have no BodyPart buffer, so CameraVisibilityJob never matches them. WithPresent: an EnabledRef alone would
// skip wagons that are currently invisible and they could never come back.
[BurstCompile]
[WithAll(typeof(Vehicle))]
[WithPresent(typeof(CameraVisible))]
public partial struct VehicleCameraVisibilityJob : IJobEntity
{
    public float3 viewCenter;
    public float enableRadiusSq;
    public float disableRadiusSq;
    public CameraSidePlanes cameraSidePlanes;
    public float metresOutsideTheViewToBecomeVisible;
    public float metresOutsideTheViewToStayVisible;

    public void Execute(in LocalTransform vehicleTransform, EnabledRefRW<CameraVisible> cameraVisibleEnabled)
    {
        bool currentlyVisible = cameraVisibleEnabled.ValueRO;
        bool shouldBeVisible;
        if (cameraSidePlanes.hasBeenWritten)
        {
            float3 bodyPoint = vehicleTransform.Position + new float3(0f, 1f, 0f);
            float metresAllowedOutside = currentlyVisible ? metresOutsideTheViewToStayVisible : metresOutsideTheViewToBecomeVisible;
            shouldBeVisible = cameraSidePlanes.SignedDistanceInsideMetres(bodyPoint) >= -metresAllowedOutside;
        }
        else
        {
            float distanceSq = math.lengthsq(vehicleTransform.Position.xz - viewCenter.xz);
            shouldBeVisible = currentlyVisible ? distanceSq <= disableRadiusSq : distanceSq <= enableRadiusSq;
        }

        if (shouldBeVisible != currentlyVisible)
            cameraVisibleEnabled.ValueRW = shouldBeVisible;
    }
}

// Must run after CameraVisibilityJob so it reads this frame's result.
// WithPresent on both: an EnabledRef parameter alone only visits entities where the component is enabled, and then
// this job could never switch AnimVisible off or back on (it did nothing until 2026-12-08).
[BurstCompile]
[WithPresent(typeof(AnimVisible), typeof(CameraVisible))]
public partial struct AnimVisibleMirrorJob : IJobEntity
{
    public void Execute(EnabledRefRO<CameraVisible> cameraVisibleEnabled, EnabledRefRW<AnimVisible> animVisibleEnabled)
    {
        if (animVisibleEnabled.ValueRO != cameraVisibleEnabled.ValueRO)
            animVisibleEnabled.ValueRW = cameraVisibleEnabled.ValueRO;
    }
}

// IgnoreComponentEnabledState so off-screen roots are still iterated and can be re-enabled. Each part
// belongs to one root, so parallel part writes are safe.
// CameraVisible is deliberately not an Execute parameter: query access to a type also held by a
// writable ComponentLookup of the same type throws an aliasing error at schedule time, RO or RW.
[BurstCompile]
[WithAll(typeof(CameraVisible))]
[WithOptions(EntityQueryOptions.IgnoreComponentEnabledState)]
public partial struct CameraVisibilityJob : IJobEntity
{
    [NativeDisableParallelForRestriction] public ComponentLookup<CameraVisible> partVisibleLookup;
    [ReadOnly] public ComponentLookup<Prefab> prefabLookup;

    public float3 viewCenter;
    public float enableRadiusSq;
    public float disableRadiusSq;
    public CameraSidePlanes cameraSidePlanes;
    public float metresOutsideTheViewToBecomeVisible;
    public float metresOutsideTheViewToStayVisible;

    public void Execute(
        Entity rootEntity,
        in LocalTransform rootTransform,
        in DynamicBuffer<BodyPart> bodyParts)
    {
        float2 offsetFromCamera = rootTransform.Position.xz - viewCenter.xz;
        float distanceSq = math.lengthsq(offsetFromCamera);

        bool currentlyVisible = partVisibleLookup.IsComponentEnabled(rootEntity);
        bool shouldBeVisible;
        if (cameraSidePlanes.hasBeenWritten)
        {
            // The planes are the real view. The circle is clamped to 120 m, less than the far views show, so it is
            // only the fallback for a world whose camera has not written planes.
            float3 chestPoint = rootTransform.Position + new float3(0f, 1f, 0f);
            float metresAllowedOutside = currentlyVisible ? metresOutsideTheViewToStayVisible : metresOutsideTheViewToBecomeVisible;
            shouldBeVisible = cameraSidePlanes.SignedDistanceInsideMetres(chestPoint) >= -metresAllowedOutside;
        }
        else
        {
            shouldBeVisible = currentlyVisible
                ? distanceSq <= disableRadiusSq
                : distanceSq <= enableRadiusSq;
        }

        if (shouldBeVisible != currentlyVisible)
            partVisibleLookup.SetComponentEnabled(rootEntity, shouldBeVisible);

        // Also resync drifted parts: on the spawn frame the buffer still holds the PREFAB's part
        // entities (until BodyPartInitSystem rebuilds it), so a transition can be missed.
        bool needsPropagate = shouldBeVisible != currentlyVisible;

        if (!needsPropagate)
        {
            for (int partIndex = 0; partIndex < bodyParts.Length; partIndex++)
            {
                Entity partEntity = bodyParts[partIndex].entity;
                if (!partVisibleLookup.HasComponent(partEntity) || prefabLookup.HasComponent(partEntity))
                    continue;

                needsPropagate = partVisibleLookup.IsComponentEnabled(partEntity) != shouldBeVisible;
                break;
            }
        }

        if (!needsPropagate)
            return;

        for (int partIndex = 0; partIndex < bodyParts.Length; partIndex++)
        {
            Entity partEntity = bodyParts[partIndex].entity;

            // Prefab guard: stale spawn-frame refs would corrupt the prefab's baked enable state.
            if (!partVisibleLookup.HasComponent(partEntity) || prefabLookup.HasComponent(partEntity))
                continue;

            partVisibleLookup.SetComponentEnabled(partEntity, shouldBeVisible);
        }
    }
}
