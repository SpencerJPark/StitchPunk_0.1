using DotsAnimationToolkit;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

// Swell + white flash while a unit winds up a ranged shot. Writes only the Visual child's Scale (billboard owns its Rotation) and BodyPartFlash.
[UpdateInGroup(typeof(AnimationSystemGroup))]
[UpdateAfter(typeof(VisualBillboardSystem))]
[BurstCompile]
public partial struct WindUpPresentationSystem : ISystem
{
    public const float WIND_UP_FLASH_MAX = 0.55f;
    public const float WIND_UP_SCALE_MAX = 1.10f;

    private ComponentLookup<BodyPartFlash> bodyPartFlashLookup;
    private ComponentLookup<LocalTransform> localTransformLookup;
    private ComponentLookup<Parent> parentLookup;
    private ComponentLookup<RangedAim> rangedAimLookup;
    private BufferLookup<MergedGroupRef> mergedGroupRefLookup;
    private ComponentLookup<CameraVisible> cameraVisibleLookup;
    private ComponentLookup<HitFlash> hitFlashLookup;

    public static float WindUpEasedProgress(in RangedAim rangedAim)
    {
        float progress = rangedAim.windUpTotal > 0f
            ? math.saturate(1f - rangedAim.windUpRemaining / rangedAim.windUpTotal)
            : 1f;
        return math.smoothstep(0f, 1f, progress);
    }

    [BurstCompile]
    public void OnCreate(ref SystemState state)
    {
        bodyPartFlashLookup = state.GetComponentLookup<BodyPartFlash>();
        localTransformLookup = state.GetComponentLookup<LocalTransform>();
        parentLookup = state.GetComponentLookup<Parent>(true);
        rangedAimLookup = state.GetComponentLookup<RangedAim>(true);
        mergedGroupRefLookup = state.GetBufferLookup<MergedGroupRef>(true);
        cameraVisibleLookup = state.GetComponentLookup<CameraVisible>(true);
        hitFlashLookup = state.GetComponentLookup<HitFlash>(true);
    }

    [BurstCompile]
    public void OnUpdate(ref SystemState state)
    {
        float4 flashColor = new float4(1f, 1f, 1f, 1f);
        float flashMaximum = WIND_UP_FLASH_MAX;
        float scaleMaximum = WIND_UP_SCALE_MAX;
        if (SystemAPI.TryGetSingleton<WindUpPresentationConfig>(out WindUpPresentationConfig config))
        {
            flashColor = config.flashColor;
            flashMaximum = config.flashMaximum;
            scaleMaximum = config.scaleMaximum;
        }

        bodyPartFlashLookup.Update(ref state);
        localTransformLookup.Update(ref state);
        parentLookup.Update(ref state);
        rangedAimLookup.Update(ref state);
        mergedGroupRefLookup.Update(ref state);
        cameraVisibleLookup.Update(ref state);
        hitFlashLookup.Update(ref state);

        WindUpFlashJob flashJob = new WindUpFlashJob
        {
            flashColor = flashColor,
            flashMaximum = flashMaximum,
            bodyPartFlashLookup = bodyPartFlashLookup,
            mergedGroupRefLookup = mergedGroupRefLookup,
            cameraVisibleLookup = cameraVisibleLookup,
            rangedAimLookup = rangedAimLookup,
            hitFlashLookup = hitFlashLookup
        };
        state.Dependency = flashJob.ScheduleParallel(state.Dependency);

        WindUpSwellJob swellJob = new WindUpSwellJob
        {
            scaleMaximum = scaleMaximum,
            localTransformLookup = localTransformLookup,
            parentLookup = parentLookup,
            rangedAimLookup = rangedAimLookup,
            cameraVisibleLookup = cameraVisibleLookup
        };
        state.Dependency = swellJob.ScheduleParallel(state.Dependency);
    }
}

[BurstCompile]
public partial struct WindUpFlashJob : IJobEntity
{
    public float4 flashColor;
    public float flashMaximum;

    [ReadOnly] public ComponentLookup<RangedAim> rangedAimLookup;
    [ReadOnly] public ComponentLookup<HitFlash> hitFlashLookup;

    // Each unit root only writes its own body-part children.
    [NativeDisableParallelForRestriction] public ComponentLookup<BodyPartFlash> bodyPartFlashLookup;

    // Merged garment groups are not in the BodyPart buffer at runtime; flash them via the unit's MergedGroupRef.
    [ReadOnly] public BufferLookup<MergedGroupRef> mergedGroupRefLookup;
    [ReadOnly] public ComponentLookup<CameraVisible> cameraVisibleLookup;

    // Single place that picks a unit's flash colour; priority is hit flash, then wind-up, else clear (alpha 0).
    private float4 ResolveFlashColor(Entity unitEntity)
    {
        if (hitFlashLookup.HasComponent(unitEntity) && hitFlashLookup.IsComponentEnabled(unitEntity))
        {
            return hitFlashLookup[unitEntity].color;
        }
        if (rangedAimLookup.HasComponent(unitEntity) && rangedAimLookup.IsComponentEnabled(unitEntity))
        {
            RangedAim rangedAim = rangedAimLookup[unitEntity];
            return new float4(flashColor.xyz, WindUpPresentationSystem.WindUpEasedProgress(in rangedAim) * flashMaximum);
        }
        return float4.zero;
    }

    private void Execute(Entity unitEntity, in DynamicBuffer<BodyPart> bodyParts)
    {
        // Off screen: the flash is brought up to date on the frame the unit comes back into view.
        if (cameraVisibleLookup.HasComponent(unitEntity) && !cameraVisibleLookup.IsComponentEnabled(unitEntity))
        {
            return;
        }

        float4 target = ResolveFlashColor(unitEntity);
        bool targetIsClear = target.w <= 0f;

        for (int partIndex = 0; partIndex < bodyParts.Length; partIndex++)
        {
            Entity partEntity = bodyParts[partIndex].entity;
            if (!bodyPartFlashLookup.HasComponent(partEntity))
            {
                continue;
            }
            if (math.all(bodyPartFlashLookup[partEntity].Value == target))
            {
                // Only this job writes the flash and it writes every part alike, so a unit with nothing to show and
                // whose first part is already clear has nothing to do: one lookup a unit instead of sixteen.
                if (targetIsClear)
                {
                    return;
                }
                continue;
            }
            bodyPartFlashLookup[partEntity] = new BodyPartFlash { Value = target };
        }

        if (!mergedGroupRefLookup.TryGetBuffer(unitEntity, out DynamicBuffer<MergedGroupRef> mergedGroups))
        {
            return;
        }
        for (int groupIndex = 0; groupIndex < mergedGroups.Length; groupIndex++)
        {
            Entity groupEntity = mergedGroups[groupIndex].group;
            if (!bodyPartFlashLookup.HasComponent(groupEntity))
            {
                continue;
            }
            if (math.all(bodyPartFlashLookup[groupEntity].Value == target))
            {
                continue;
            }
            bodyPartFlashLookup[groupEntity] = new BodyPartFlash { Value = target };
        }
    }
}

[BurstCompile]
[WithAll(typeof(VisualBillboard))]
public partial struct WindUpSwellJob : IJobEntity
{
    public float scaleMaximum;

    [NativeDisableParallelForRestriction] public ComponentLookup<LocalTransform> localTransformLookup;
    [ReadOnly] public ComponentLookup<Parent> parentLookup;
    [ReadOnly] public ComponentLookup<RangedAim> rangedAimLookup;
    [ReadOnly] public ComponentLookup<CameraVisible> cameraVisibleLookup;

    private void Execute(Entity entity)
    {
        if (!parentLookup.HasComponent(entity) || !localTransformLookup.HasComponent(entity))
        {
            return;
        }
        Entity parent = parentLookup[entity].Value;
        if (cameraVisibleLookup.HasComponent(parent) && !cameraVisibleLookup.IsComponentEnabled(parent))
        {
            return;
        }

        float targetScale = 1f;
        if (rangedAimLookup.HasComponent(parent) && rangedAimLookup.IsComponentEnabled(parent))
        {
            RangedAim rangedAim = rangedAimLookup[parent];
            targetScale = math.lerp(1f, scaleMaximum, WindUpPresentationSystem.WindUpEasedProgress(in rangedAim));
        }

        if (localTransformLookup[entity].Scale == targetScale)
        {
            return;
        }
        RefRW<LocalTransform> visualTransform = localTransformLookup.GetRefRW(entity);
        visualTransform.ValueRW.Scale = targetScale;
    }
}
