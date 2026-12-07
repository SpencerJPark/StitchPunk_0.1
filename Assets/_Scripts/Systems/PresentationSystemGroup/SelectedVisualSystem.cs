using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

// Rings are pooled, free-standing entities that own the link to their unit, so a unit entity replaced
// by a save moment commit simply gets a ring again. A ring follows the Selected enabled bit every frame.
[UpdateInGroup(typeof(LateSimulationSystemGroup))]
[BurstCompile]
public partial struct SelectedVisualSystem : ISystem
{
    [BurstCompile]
    public void OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<GameSceneTag>();
    }

    [BurstCompile]
    public void OnUpdate(ref SystemState state)
    {
        // Main-thread writes through lookups below; earlier jobs may still be writing LocalTransform.
        state.CompleteDependency();
        ComponentLookup<Selected> selectedLookup = SystemAPI.GetComponentLookup<Selected>(true);
        ComponentLookup<SelectionRing> ringLookup = SystemAPI.GetComponentLookup<SelectionRing>(false);
        ComponentLookup<LocalTransform> transformLookup = SystemAPI.GetComponentLookup<LocalTransform>(false);
        ComponentLookup<LocalToWorld> localToWorldLookup = SystemAPI.GetComponentLookup<LocalToWorld>(false);
        ComponentLookup<SelectionColor> colorLookup = SystemAPI.GetComponentLookup<SelectionColor>(false);

        NativeHashMap<Entity, Entity> unitToRing = new NativeHashMap<Entity, Entity>(16, state.WorldUpdateAllocator);
        NativeList<Entity> heldRings = new NativeList<Entity>(16, state.WorldUpdateAllocator);
        NativeList<Entity> freeRings = new NativeList<Entity>(16, state.WorldUpdateAllocator);
        NativeList<Entity> activeUnits = new NativeList<Entity>(16, state.WorldUpdateAllocator);

        foreach ((RefRO<SelectionRing> ring, Entity ringEntity) in
            SystemAPI.Query<RefRO<SelectionRing>>().WithEntityAccess())
        {
            if (ring.ValueRO.unit == Entity.Null) freeRings.Add(ringEntity);
            else heldRings.Add(ringEntity);
        }

        for (int heldIndex = 0; heldIndex < heldRings.Length; heldIndex++)
        {
            Entity ringEntity = heldRings[heldIndex];
            Entity unitEntity = ringLookup[ringEntity].unit;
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

        EntityCommandBuffer commandBuffer = default;
        bool commandBufferCreated = false;

        foreach ((RefRO<Selected> selected, Entity unitEntity) in
            SystemAPI.Query<RefRO<Selected>>().WithEntityAccess())
        {
            if (unitToRing.ContainsKey(unitEntity)) continue;

            if (freeRings.Length > 0)
            {
                Entity pooledRing = freeRings[freeRings.Length - 1];
                freeRings.RemoveAtSwapBack(freeRings.Length - 1);
                ringLookup[pooledRing] = new SelectionRing { unit = unitEntity };
                unitToRing.Add(unitEntity, pooledRing);
                activeUnits.Add(unitEntity);
            }
            else if (selected.ValueRO.ringPrefab != Entity.Null)
            {
                if (!commandBufferCreated)
                {
                    commandBuffer = SystemAPI.GetSingleton<EndSimulationEntityCommandBufferSystem.Singleton>()
                        .CreateCommandBuffer(state.WorldUnmanaged);
                    commandBufferCreated = true;
                }
                Entity newRing = commandBuffer.Instantiate(selected.ValueRO.ringPrefab);
                commandBuffer.SetComponent(newRing, new SelectionRing { unit = unitEntity });

                // Playback is after transforms; without a placement the new ring draws one frame at the prefab's origin.
                if (transformLookup.HasComponent(unitEntity) && transformLookup.HasComponent(selected.ValueRO.ringPrefab))
                {
                    LocalTransform prefabTransform = transformLookup[selected.ValueRO.ringPrefab];
                    float3 newRingPosition = transformLookup[unitEntity].Position + prefabTransform.Position;
                    float newRingScale = selected.ValueRO.showScale;
                    commandBuffer.SetComponent(newRing,
                        LocalTransform.FromPositionRotationScale(newRingPosition, prefabTransform.Rotation, newRingScale));
                    commandBuffer.SetComponent(newRing, new LocalToWorld
                    {
                        Value = float4x4.TRS(newRingPosition, prefabTransform.Rotation, new float3(newRingScale)),
                    });
                    if (colorLookup.HasComponent(selected.ValueRO.ringPrefab))
                        commandBuffer.SetComponent(newRing, new SelectionColor { Value = CommandTypeToColor(selected.ValueRO.commandType) });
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
