using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

// While a district's mob is below its full size, opens the district's doors to spawn bodies that run to join it.
[UpdateInGroup(typeof(SpawnSystemGroup))]
[UpdateBefore(typeof(UnitSpawnerSystem))]
[BurstCompile]
public partial struct MobReinforcementSystem : ISystem
{
    private const int MaximumBodiesPerDoorPerUpdate = 3;
    private const float MaximumBankedAllowance = 6f;

    private float spawnAllowance;

    [BurstCompile]
    public void OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<SimulationTierSettings>();
        state.RequireForUpdate<District>();
    }

    [BurstCompile]
    public void OnUpdate(ref SystemState state)
    {
        SimulationTierSettings settings = SystemAPI.GetComponent<SimulationTierSettings>(SystemAPI.GetSingletonEntity<SimulationTierSettings>());
        spawnAllowance = math.min(spawnAllowance + SystemAPI.Time.DeltaTime * settings.mobReinforcementsPerSecond, MaximumBankedAllowance);
        if (spawnAllowance < 1f)
        {
            return;
        }

        NativeList<Entity> districtEntities = new NativeList<Entity>(Allocator.Temp);
        NativeList<District> districts = new NativeList<District>(Allocator.Temp);
        NativeList<float3> mobPositions = new NativeList<float3>(Allocator.Temp);
        foreach ((RefRO<District> district, RefRO<DistrictOutrage> outrage, Entity districtEntity) in
                 SystemAPI.Query<RefRO<District>, RefRO<DistrictOutrage>>().WithEntityAccess())
        {
            Entity mobHordeEntity = outrage.ValueRO.mobHordeEntity;
            if (mobHordeEntity == Entity.Null || !state.EntityManager.Exists(mobHordeEntity))
            {
                continue;
            }
            districtEntities.Add(districtEntity);
            districts.Add(district.ValueRO);
            mobPositions.Add(outrage.ValueRO.lastIncidentPosition);
        }
        if (districtEntities.Length == 0)
        {
            return;
        }

        NativeArray<int> aliveCounts = new NativeArray<int>(districtEntities.Length, Allocator.Temp);
        foreach ((RefRO<MobMember> member, Entity memberEntity) in SystemAPI.Query<RefRO<MobMember>>().WithEntityAccess())
        {
            if (SystemAPI.HasComponent<Dead>(memberEntity) && SystemAPI.IsComponentEnabled<Dead>(memberEntity))
            {
                continue;
            }
            int districtIndex = districtEntities.IndexOf(member.ValueRO.districtEntity);
            if (districtIndex >= 0)
            {
                aliveCounts[districtIndex] = aliveCounts[districtIndex] + 1;
            }
        }
        foreach ((RefRO<MobJoinRequest> joinRequest, Entity arrivedEntity) in SystemAPI.Query<RefRO<MobJoinRequest>>().WithEntityAccess())
        {
            if (SystemAPI.HasComponent<Dead>(arrivedEntity) && SystemAPI.IsComponentEnabled<Dead>(arrivedEntity))
            {
                continue;
            }
            // Already counted as a member this frame.
            if (SystemAPI.HasComponent<MobMember>(arrivedEntity) && SystemAPI.IsComponentEnabled<MobMember>(arrivedEntity))
            {
                continue;
            }
            int districtIndex = districtEntities.IndexOf(joinRequest.ValueRO.districtEntity);
            if (districtIndex >= 0)
            {
                aliveCounts[districtIndex] = aliveCounts[districtIndex] + 1;
            }
        }

        NativeArray<int> pendingCounts = new NativeArray<int>(districtEntities.Length, Allocator.Temp);
        NativeList<Entity> closedDoorEntities = new NativeList<Entity>(Allocator.Temp);
        NativeList<int> closedDoorDistrictIds = new NativeList<int>(Allocator.Temp);
        NativeList<float3> closedDoorPositions = new NativeList<float3>(Allocator.Temp);
        foreach ((RefRO<PopulationDoor> door, RefRO<LocalTransform> doorTransform, RefRO<UnitSpawner> spawner, Entity doorEntity) in
                 SystemAPI.Query<RefRO<PopulationDoor>, RefRO<LocalTransform>, RefRO<UnitSpawner>>()
                     .WithOptions(EntityQueryOptions.IgnoreComponentEnabledState)
                     .WithEntityAccess())
        {
            if (!SystemAPI.IsComponentEnabled<UnitSpawner>(doorEntity))
            {
                closedDoorEntities.Add(doorEntity);
                closedDoorDistrictIds.Add(door.ValueRO.districtId);
                closedDoorPositions.Add(doorTransform.ValueRO.Position);
                continue;
            }
            if (spawner.ValueRO.populationSlotKey != MobRules.MobReinforcementSlotKey)
            {
                continue;
            }
            for (int districtIndex = 0; districtIndex < districts.Length; districtIndex++)
            {
                if (districts[districtIndex].districtId == door.ValueRO.districtId)
                {
                    pendingCounts[districtIndex] = pendingCounts[districtIndex] + spawner.ValueRO.spawnCount;
                }
            }
        }

        bool hasCameraView = false;
        CameraView cameraView = default;
        if (SystemAPI.HasSingleton<CameraView>())
        {
            cameraView = SystemAPI.GetComponent<CameraView>(SystemAPI.GetSingletonEntity<CameraView>());
            hasCameraView = true;
        }

        for (int districtIndex = 0; districtIndex < districts.Length; districtIndex++)
        {
            int wholeAllowance = (int)math.floor(spawnAllowance);
            if (wholeAllowance < 1)
            {
                break;
            }
            District district = districts[districtIndex];
            int fullSize = math.min(district.mobFullSize, settings.mobFullSizeCeiling);
            int wanted = MobRules.ReinforcementsToSpawn(aliveCounts[districtIndex], pendingCounts[districtIndex], fullSize);
            if (wanted <= 0)
            {
                continue;
            }

            int chosenDoorIndex = -1;
            bool chosenDoorIsOutOfView = false;
            float chosenDoorDistance = float.MaxValue;
            for (int doorIndex = 0; doorIndex < closedDoorEntities.Length; doorIndex++)
            {
                if (closedDoorDistrictIds[doorIndex] != district.districtId)
                {
                    continue;
                }
                bool doorIsOutOfView = !hasCameraView
                    || GroundDistance(closedDoorPositions[doorIndex], cameraView.center) > cameraView.viewRadius;
                float doorDistance = GroundDistance(closedDoorPositions[doorIndex], mobPositions[districtIndex]);
                bool beatsChosen = chosenDoorIndex < 0
                    || (doorIsOutOfView && !chosenDoorIsOutOfView)
                    || (doorIsOutOfView == chosenDoorIsOutOfView && doorDistance < chosenDoorDistance);
                if (beatsChosen)
                {
                    chosenDoorIndex = doorIndex;
                    chosenDoorIsOutOfView = doorIsOutOfView;
                    chosenDoorDistance = doorDistance;
                }
            }
            if (chosenDoorIndex < 0)
            {
                continue;
            }

            int bodiesToSpawn = math.min(math.min(wanted, wholeAllowance), MaximumBodiesPerDoorPerUpdate);
            Entity chosenDoor = closedDoorEntities[chosenDoorIndex];
            UnitSpawner chosenSpawner = SystemAPI.GetComponent<UnitSpawner>(chosenDoor);
            chosenSpawner.spawnCount = bodiesToSpawn;
            chosenSpawner.populationSlotKey = MobRules.MobReinforcementSlotKey;
            chosenSpawner.districtId = district.districtId;
            SystemAPI.SetComponent(chosenDoor, chosenSpawner);
            SystemAPI.SetComponentEnabled<UnitSpawner>(chosenDoor, true);
            closedDoorEntities.RemoveAtSwapBack(chosenDoorIndex);
            closedDoorDistrictIds.RemoveAtSwapBack(chosenDoorIndex);
            closedDoorPositions.RemoveAtSwapBack(chosenDoorIndex);
            spawnAllowance -= bodiesToSpawn;
        }
    }

    private static float GroundDistance(float3 first, float3 second)
    {
        return math.distance(first.xz, second.xz);
    }
}
