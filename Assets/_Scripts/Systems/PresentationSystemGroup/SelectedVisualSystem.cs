using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;
using Unity.Transforms;

// Rings are pooled, free-standing entities that own the link to their unit, so a unit entity replaced
// by a save moment commit simply gets a ring again. A ring follows the Selected enabled bit every frame.
[UpdateInGroup(typeof(LateSimulationSystemGroup))]
[BurstCompile]
public partial struct SelectedVisualSystem : ISystem
{
    private EntityQuery selectionRingQuery;
    private EntityQuery selectedUnitQuery;

    [BurstCompile]
    public void OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<GameSceneTag>();
        state.RequireForUpdate<EndSimulationEntityCommandBufferSystem.Singleton>();
        selectionRingQuery = SystemAPI.QueryBuilder().WithAll<SelectionRing>().Build();
        selectedUnitQuery = SystemAPI.QueryBuilder().WithAll<Selected>().Build();
    }

    [BurstCompile]
    public void OnUpdate(ref SystemState state)
    {
        // One job behind the frame's movement jobs: the main thread no longer stops for the whole crowd to place a ring.
        NativeList<Entity> ringEntities = selectionRingQuery.ToEntityListAsync(
            state.WorldUpdateAllocator, state.Dependency, out JobHandle ringListHandle);
        NativeList<Entity> selectedUnitEntities = selectedUnitQuery.ToEntityListAsync(
            state.WorldUpdateAllocator, state.Dependency, out JobHandle selectedUnitListHandle);

        state.Dependency = new SelectedVisualJob
        {
            ringEntities = ringEntities,
            selectedUnitEntities = selectedUnitEntities,
            endOfSimulationCommands = SystemAPI.GetSingleton<EndSimulationEntityCommandBufferSystem.Singleton>()
                .CreateCommandBuffer(state.WorldUnmanaged),
            selectedLookup = SystemAPI.GetComponentLookup<Selected>(true),
            ringLookup = SystemAPI.GetComponentLookup<SelectionRing>(false),
            transformLookup = SystemAPI.GetComponentLookup<LocalTransform>(false),
            localToWorldLookup = SystemAPI.GetComponentLookup<LocalToWorld>(false),
            colorLookup = SystemAPI.GetComponentLookup<SelectionColor>(false),
        }.Schedule(JobHandle.CombineDependencies(ringListHandle, selectedUnitListHandle, state.Dependency));
    }
}

[BurstCompile]
public struct SelectedVisualJob : IJob
{
    [ReadOnly] public NativeList<Entity> ringEntities;
    [ReadOnly] public NativeList<Entity> selectedUnitEntities;
    public EntityCommandBuffer endOfSimulationCommands;
    [ReadOnly] public ComponentLookup<Selected> selectedLookup;
    public ComponentLookup<SelectionRing> ringLookup;
    public ComponentLookup<LocalTransform> transformLookup;
    public ComponentLookup<LocalToWorld> localToWorldLookup;
    public ComponentLookup<SelectionColor> colorLookup;

    public void Execute()
    {
        NativeHashMap<Entity, Entity> unitToRing = new NativeHashMap<Entity, Entity>(16, Allocator.Temp);
        NativeList<Entity> freeRings = new NativeList<Entity>(16, Allocator.Temp);
        NativeList<Entity> activeUnits = new NativeList<Entity>(16, Allocator.Temp);

        for (int ringIndex = 0; ringIndex < ringEntities.Length; ringIndex++)
        {
            Entity ringEntity = ringEntities[ringIndex];
            Entity unitEntity = ringLookup[ringEntity].unit;
            if (unitEntity == Entity.Null)
            {
                freeRings.Add(ringEntity);
                continue;
            }

            bool unitStillSelected = selectedLookup.HasComponent(unitEntity)
                && selectedLookup.IsComponentEnabled(unitEntity)
                && transformLookup.HasComponent(unitEntity)
                && !unitToRing.ContainsKey(unitEntity);

            if (unitStillSelected)
            {
                unitToRing.Add(unitEntity, ringEntity);
                activeUnits.Add(unitEntity);
                continue;
            }

            ringLookup[ringEntity] = new SelectionRing { unit = Entity.Null };
            if (transformLookup.HasComponent(ringEntity))
            {
                LocalTransform ringTransform = transformLookup[ringEntity];
                ringTransform.Scale = 0f;
                transformLookup[ringEntity] = ringTransform;
            }
            if (localToWorldLookup.HasComponent(ringEntity))
                localToWorldLookup[ringEntity] = new LocalToWorld { Value = float4x4.Scale(0f) };
            freeRings.Add(ringEntity);
        }

        for (int selectedIndex = 0; selectedIndex < selectedUnitEntities.Length; selectedIndex++)
        {
            Entity unitEntity = selectedUnitEntities[selectedIndex];
            if (unitToRing.ContainsKey(unitEntity)) continue;
            Selected selected = selectedLookup[unitEntity];

            if (freeRings.Length > 0)
            {
                Entity pooledRing = freeRings[freeRings.Length - 1];
                freeRings.RemoveAtSwapBack(freeRings.Length - 1);
                ringLookup[pooledRing] = new SelectionRing { unit = unitEntity };
                unitToRing.Add(unitEntity, pooledRing);
                activeUnits.Add(unitEntity);
            }
            else if (selected.ringPrefab != Entity.Null)
            {
                Entity newRing = endOfSimulationCommands.Instantiate(selected.ringPrefab);
                endOfSimulationCommands.SetComponent(newRing, new SelectionRing { unit = unitEntity });

                // Playback is after transforms; without a placement the new ring draws one frame at the prefab's origin.
                if (transformLookup.HasComponent(unitEntity) && transformLookup.HasComponent(selected.ringPrefab))
                {
                    LocalTransform prefabTransform = transformLookup[selected.ringPrefab];
                    float3 newRingPosition = transformLookup[unitEntity].Position + prefabTransform.Position;
                    float newRingScale = selected.showScale;
                    endOfSimulationCommands.SetComponent(newRing,
                        LocalTransform.FromPositionRotationScale(newRingPosition, prefabTransform.Rotation, newRingScale));
                    endOfSimulationCommands.SetComponent(newRing, new LocalToWorld
                    {
                        Value = float4x4.TRS(newRingPosition, prefabTransform.Rotation, new float3(newRingScale)),
                    });
                    if (colorLookup.HasComponent(selected.ringPrefab))
                        endOfSimulationCommands.SetComponent(newRing, new SelectionColor { Value = CommandTypeToColor(selected.commandType) });
                }
            }
        }

        for (int activeIndex = 0; activeIndex < activeUnits.Length; activeIndex++)
        {
            Entity unitEntity = activeUnits[activeIndex];
            Entity ringEntity = unitToRing[unitEntity];
            Selected selected = selectedLookup[unitEntity];

            float3 ringOffset = float3.zero;
            quaternion ringRotation = quaternion.identity;
            if (selected.ringPrefab != Entity.Null && transformLookup.HasComponent(selected.ringPrefab))
            {
                LocalTransform prefabTransform = transformLookup[selected.ringPrefab];
                ringOffset = prefabTransform.Position;
                ringRotation = prefabTransform.Rotation;
            }

            float3 ringPosition = transformLookup[unitEntity].Position + ringOffset;
            if (transformLookup.HasComponent(ringEntity))
                transformLookup[ringEntity] = LocalTransform.FromPositionRotationScale(ringPosition, ringRotation, selected.showScale);
            if (localToWorldLookup.HasComponent(ringEntity))
                localToWorldLookup[ringEntity] = new LocalToWorld
                {
                    Value = float4x4.TRS(ringPosition, ringRotation, new float3(selected.showScale)),
                };
            if (colorLookup.HasComponent(ringEntity))
                colorLookup[ringEntity] = new SelectionColor { Value = CommandTypeToColor(selected.commandType) };
        }
    }

    // Color map per command type. Alpha is always 1.
    private static float4 CommandTypeToColor(CommandType commandType)
    {
        return commandType switch
        {
            CommandType.Attack  => new float4(1f,   0.2f, 0.2f, 1f), // red
            CommandType.Defend  => new float4(1f,   0.9f, 0.1f, 1f), // yellow
            CommandType.Interact => new float4(0.2f, 0.5f, 1f,  1f), // blue
            CommandType.Follow  => new float4(0.2f, 1f,   0.3f, 1f), // green
            _                   => new float4(1f,   1f,   1f,   1f), // white (Move / no order)
        };
    }
}
