using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Physics;
using Unity.Transforms;
using UnityEngine;

[UpdateInGroup(typeof(WorkstationInputSystemGroup))]
public partial struct WorkstationPlacementSystem : ISystem
{

    public void OnUpdate(ref SystemState state)
    {
        bool hasPhysicsWorld = SystemAPI.TryGetSingleton<PhysicsWorldSingleton>(out PhysicsWorldSingleton physicsWorldSingleton);

        foreach ((
            RefRO<LocalTransform> playerTransform,
            RefRO<PlayerWorkstationLink> workstationLink,
            RefRW<PlayerWorkstationPlacement> placement,
            EnabledRefRW<PlayerWorkstationPlacement> playerWorkstationPlacementEnabled,
            EnabledRefRW<OnDeployWorkstationInput> onDeployWorkstationInputEnabled,
            EnabledRefRO<WorkstationMounted> workstationMountedEnabled,
            Entity playerEntity)
            in SystemAPI.Query<
                RefRO<LocalTransform>,
                RefRO<PlayerWorkstationLink>,
                RefRW<PlayerWorkstationPlacement>,
                EnabledRefRW<PlayerWorkstationPlacement>,
                EnabledRefRW<OnDeployWorkstationInput>,
                EnabledRefRO<WorkstationMounted>>()
                .WithAll<Player>()
                .WithOptions(EntityQueryOptions.IgnoreComponentEnabledState)
                .WithEntityAccess())
        {
            if (onDeployWorkstationInputEnabled.ValueRO)
            {
                onDeployWorkstationInputEnabled.ValueRW = false;

                if (playerWorkstationPlacementEnabled.ValueRO)
                {
                    playerWorkstationPlacementEnabled.ValueRW = false;
                }
                else
                {
                    Entity linkedWorkstation = workstationLink.ValueRO.workstation;
                    bool alreadyHasWorkstation = linkedWorkstation != Entity.Null && state.EntityManager.Exists(linkedWorkstation);
                    if (alreadyHasWorkstation)
                    {
                        // A linked caravan means camp: B opens build mode (OpenWorldSlice OS-D14).
                        if (SystemAPI.HasComponent<Caravan>(linkedWorkstation)
                            && SystemAPI.HasComponent<OnBuildModeEntryRequest>(playerEntity))
                        {
                            SystemAPI.SetComponentEnabled<OnBuildModeEntryRequest>(playerEntity, true);
                        }
                        else
                        {
                            Debug.Log("Workstation already deployed; pack it up before deploying another.");
                        }
                    }
                    else if (workstationMountedEnabled.ValueRO)
                    {
                        Debug.Log("Cannot deploy a workstation while mounted.");
                    }
                    else
                    {
                        playerWorkstationPlacementEnabled.ValueRW = true;
                    }
                }
            }

            if (!playerWorkstationPlacementEnabled.ValueRO)
            {
                continue;
            }

            float3 flattenedForward = math.mul(playerTransform.ValueRO.Rotation, new float3(0f, 0f, 1f));
            flattenedForward.y = 0f;
            flattenedForward = math.lengthsq(flattenedForward) > 0.0001f
                ? math.normalize(flattenedForward)
                : new float3(0f, 0f, 1f);

            float3 candidatePosition = playerTransform.ValueRO.Position + flattenedForward * ConstGameData.Player.WORKSTATION_PLACEMENT_DISTANCE_IN_FRONT_OF_PLAYER_METRES;
            float3 up = new float3(0f, 1f, 0f);
            float3 placementPosition = candidatePosition;
            bool isValid = false;

            if (hasPhysicsWorld)
            {
                RaycastInput raycastInput = new RaycastInput
                {
                    Start = candidatePosition + up * ConstGameData.Player.WORKSTATION_PLACEMENT_RAY_HALF_HEIGHT_METRES,
                    End = candidatePosition - up * ConstGameData.Player.WORKSTATION_PLACEMENT_RAY_HALF_HEIGHT_METRES,
                    Filter = CollisionFilter.Default
                };

                Unity.Physics.RaycastHit hit;
                if (physicsWorldSingleton.CollisionWorld.CastRay(raycastInput, out hit))
                {
                    placementPosition = hit.Position;
                    // The ray also hits units (and the player); a station never stands on someone's head.
                    bool hitIsUnit = SystemAPI.HasComponent<UnitData>(hit.Entity) || SystemAPI.HasComponent<Player>(hit.Entity);
                    isValid = !hitIsUnit && hit.SurfaceNormal.y >= ConstGameData.Player.WORKSTATION_MINIMUM_SURFACE_NORMAL_Y;
                }
            }

            if (isValid)
            {
                float minimumDistanceSquared = ConstGameData.Player.WORKSTATION_MINIMUM_DISTANCE_TO_OTHER_WORKSTATION_METRES * ConstGameData.Player.WORKSTATION_MINIMUM_DISTANCE_TO_OTHER_WORKSTATION_METRES;
                foreach (RefRO<LocalTransform> otherWorkstationTransform
                    in SystemAPI.Query<RefRO<LocalTransform>>().WithAll<Workstation>())
                {
                    if (math.distancesq(otherWorkstationTransform.ValueRO.Position, placementPosition) < minimumDistanceSquared)
                    {
                        isValid = false;
                        break;
                    }
                }
            }

            placement.ValueRW.position = placementPosition;
            placement.ValueRW.rotation = quaternion.LookRotationSafe(flattenedForward, up);
            placement.ValueRW.isValid = isValid;
        }
    }
}
