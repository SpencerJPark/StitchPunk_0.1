using DotsAnimationToolkit;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

// Bars are free-standing entities that own the link to their unit; the unit holds no handle,
// so a unit destroyed or despawned mid-frame can never leave a dangling reference behind.
[BurstCompile]
[UpdateInGroup(typeof(HealthSystemGroup), OrderLast = true)]
public partial struct HealthBarSystem : ISystem
{
    private ComponentLookup<Health> healthLookup;
    private ComponentLookup<HealthBarOverlay> overlayLookup;
    private ComponentLookup<Selected> selectedLookup;
    private ComponentLookup<Dead> deadLookup;
    private ComponentLookup<LocalTransform> localTransformLookup;
    private ComponentLookup<LocalToWorld> localToWorldLookup;
    private ComponentLookup<PostTransformMatrix> postTransformMatrixLookup;
    private ComponentLookup<HealthBarFill> healthBarFillLookup;
    private EntityQuery barQuery;

    [BurstCompile]
    public void OnCreate(ref SystemState state)
    {
        healthLookup              = state.GetComponentLookup<Health>(true);
        overlayLookup             = state.GetComponentLookup<HealthBarOverlay>(true);
        selectedLookup            = state.GetComponentLookup<Selected>(true);
        deadLookup                = state.GetComponentLookup<Dead>(true);
        localTransformLookup      = state.GetComponentLookup<LocalTransform>(false);
        localToWorldLookup        = state.GetComponentLookup<LocalToWorld>(false);
        postTransformMatrixLookup = state.GetComponentLookup<PostTransformMatrix>(true);
        healthBarFillLookup       = state.GetComponentLookup<HealthBarFill>(false);
        barQuery = SystemAPI.QueryBuilder().WithAll<HealthBarOverlayVisual>().Build();
        state.RequireForUpdate<EndSimulationEntityCommandBufferSystem.Singleton>();
    }

    [BurstCompile]
    public void OnUpdate(ref SystemState state)
    {
        healthLookup.Update(ref state);
        overlayLookup.Update(ref state);
        selectedLookup.Update(ref state);
        deadLookup.Update(ref state);
        localTransformLookup.Update(ref state);
        localToWorldLookup.Update(ref state);
        postTransformMatrixLookup.Update(ref state);
        healthBarFillLookup.Update(ref state);
        // The bar pass writes LocalTransform through a lookup on the main thread; movement jobs may still be writing it.
        state.CompleteDependency();

        EndSimulationEntityCommandBufferSystem.Singleton endSimulationEcbSingleton =
            SystemAPI.GetSingleton<EndSimulationEntityCommandBufferSystem.Singleton>();
        EntityCommandBuffer barDestroyBuffer = endSimulationEcbSingleton.CreateCommandBuffer(state.WorldUnmanaged);
        EntityCommandBuffer barSpawnBuffer   = endSimulationEcbSingleton.CreateCommandBuffer(state.WorldUnmanaged);

        quaternion billboardRotation = quaternion.identity;
        if (SystemAPI.TryGetSingleton(out AnimationToolkitCameraData cameraData))
        {
            float3 flatCameraForward = new float3(cameraData.forward.x, 0f, cameraData.forward.z);
            if (math.lengthsq(flatCameraForward) >= 1e-6f)
            {
                billboardRotation = quaternion.LookRotation(math.normalize(flatCameraForward), math.up());
            }
        }

        NativeHashMap<Entity, Entity> barByUnit =
            new NativeHashMap<Entity, Entity>(math.max(barQuery.CalculateEntityCount(), 1), state.WorldUpdateAllocator);

        foreach ((RefRO<HealthBarOverlayVisual> barVisual, Entity barEntity)
                 in SystemAPI.Query<RefRO<HealthBarOverlayVisual>>().WithEntityAccess())
        {
            barByUnit.TryAdd(barVisual.ValueRO.unit, barEntity);

            Entity unitEntity = barVisual.ValueRO.unit;
            if (!healthLookup.HasComponent(unitEntity) || !overlayLookup.HasComponent(unitEntity))
            {
                barDestroyBuffer.DestroyEntity(barEntity);
                continue;
            }

            Health health = healthLookup[unitEntity];
            bool deadEnabled = deadLookup.HasComponent(unitEntity) && deadLookup.IsComponentEnabled(unitEntity);
            bool selectedEnabled = selectedLookup.HasComponent(unitEntity) && selectedLookup.IsComponentEnabled(unitEntity);
            if (deadEnabled || health.healthAmount <= 0 || (health.healthAmount >= health.healthAmountMax && !selectedEnabled))
            {
                barDestroyBuffer.DestroyEntity(barEntity);
                continue;
            }

            if (!localTransformLookup.HasComponent(unitEntity)) continue;

            float3 barPosition = localTransformLookup[unitEntity].Position
                                 + math.up() * overlayLookup[unitEntity].heightAboveUnit;

            float fillFraction = math.saturate((float)health.healthAmount / math.max(health.healthAmountMax, 1));
            healthBarFillLookup[barEntity] = new HealthBarFill { Value = fillFraction };

            localTransformLookup[barEntity] = LocalTransform.FromPositionRotationScale(barPosition, billboardRotation, 1f);

            float4x4 barWorldMatrix = float4x4.TRS(barPosition, billboardRotation, new float3(1f));
            if (postTransformMatrixLookup.HasComponent(barEntity))
            {
                barWorldMatrix = math.mul(barWorldMatrix, postTransformMatrixLookup[barEntity].Value);
            }
            localToWorldLookup[barEntity] = new LocalToWorld { Value = barWorldMatrix };
        }

        HealthBarSpawnJob spawnJob = new HealthBarSpawnJob
        {
            barByUnit      = barByUnit,
            selectedLookup = selectedLookup,
            deadLookup     = deadLookup,
            postTransformMatrixLookup = postTransformMatrixLookup,
            billboardRotation = billboardRotation,
            ecb            = barSpawnBuffer.AsParallelWriter(),
        };
        state.Dependency = spawnJob.ScheduleParallel(state.Dependency);
    }
}

[BurstCompile]
public partial struct HealthBarSpawnJob : IJobEntity
{
    [ReadOnly] public NativeHashMap<Entity, Entity> barByUnit;
    [ReadOnly] public ComponentLookup<Selected> selectedLookup;
    [ReadOnly] public ComponentLookup<Dead> deadLookup;
    [ReadOnly] public ComponentLookup<PostTransformMatrix> postTransformMatrixLookup;
    public quaternion billboardRotation;
    public EntityCommandBuffer.ParallelWriter ecb;

    public void Execute(Entity entity, in HealthBarOverlay overlay, in Health health, in LocalTransform unitTransform,
        [ChunkIndexInQuery] int sortKey)
    {
        if (overlay.overlayPrefab == Entity.Null) return;
        if (barByUnit.ContainsKey(entity)) return;

        bool deadEnabled = deadLookup.HasComponent(entity) && deadLookup.IsComponentEnabled(entity);
        if (deadEnabled || health.healthAmount <= 0) return;

        bool selectedEnabled = selectedLookup.HasComponent(entity) && selectedLookup.IsComponentEnabled(entity);
        bool damaged = health.healthAmount < health.healthAmountMax;
        if (!damaged && !selectedEnabled) return;

        Entity barEntity = ecb.Instantiate(sortKey, overlay.overlayPrefab);
        ecb.SetComponent(sortKey, barEntity, new HealthBarOverlayVisual { unit = entity });

        // Playback is after TransformSystemGroup, so without this the new bar draws one frame at the prefab's origin.
        float3 barPosition = unitTransform.Position + math.up() * overlay.heightAboveUnit;
        ecb.SetComponent(sortKey, barEntity, LocalTransform.FromPositionRotationScale(barPosition, billboardRotation, 1f));
        float4x4 barWorldMatrix = float4x4.TRS(barPosition, billboardRotation, new float3(1f));
        if (postTransformMatrixLookup.HasComponent(overlay.overlayPrefab))
        {
            barWorldMatrix = math.mul(barWorldMatrix, postTransformMatrixLookup[overlay.overlayPrefab].Value);
        }
        ecb.SetComponent(sortKey, barEntity, new LocalToWorld { Value = barWorldMatrix });
    }
}
