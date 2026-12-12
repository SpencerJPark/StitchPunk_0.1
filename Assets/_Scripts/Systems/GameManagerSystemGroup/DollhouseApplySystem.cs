using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Rendering;

[BurstCompile]
[UpdateInGroup(typeof(GameManagerSystemGroup))]
[UpdateAfter(typeof(DollhouseFadeSystem))]
public partial struct DollhouseApplySystem : ISystem
{
    ComponentLookup<DollhouseFade> dollhouseFadeLookup;

    public void OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<DollhouseRenderer>();
        dollhouseFadeLookup = state.GetComponentLookup<DollhouseFade>(true);
    }

    [BurstCompile]
    public void OnUpdate(ref SystemState state)
    {
        dollhouseFadeLookup.Update(ref state);
        state.Dependency = new DollhouseApplyJob { dollhouseFadeLookup = dollhouseFadeLookup }
            .ScheduleParallel(state.Dependency);
    }

    // The material property doubles as "last applied", so the MaterialMeshInfo bit is only written on the frame a piece reaches 0 or leaves it.
    [BurstCompile]
    [WithPresent(typeof(MaterialMeshInfo))]
    partial struct DollhouseApplyJob : IJobEntity
    {
        [ReadOnly] public ComponentLookup<DollhouseFade> dollhouseFadeLookup;

        void Execute(
            in DollhouseRenderer dollhouseRenderer,
            ref DollhouseFadeMaterialProperty dollhouseFadeMaterialProperty,
            EnabledRefRW<MaterialMeshInfo> materialMeshInfoEnabled)
        {
            if (!dollhouseFadeLookup.TryGetComponent(dollhouseRenderer.pieceRoot, out DollhouseFade rootFade)) return;
            if (rootFade.shown01 == dollhouseFadeMaterialProperty.shown01) return;

            bool wasGone = dollhouseFadeMaterialProperty.shown01 <= 0f;
            bool isGone = rootFade.shown01 <= 0f;
            dollhouseFadeMaterialProperty.shown01 = rootFade.shown01;

            if (isGone && !wasGone) materialMeshInfoEnabled.ValueRW = false;
            else if (wasGone && !isGone) materialMeshInfoEnabled.ValueRW = true;
        }
    }
}
