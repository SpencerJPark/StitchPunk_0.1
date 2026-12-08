using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

[UpdateInGroup(typeof(SpawnSystemGroup))]
[UpdateBefore(typeof(UnitSpawnerSystem))]
[BurstCompile]
public partial struct FillerPopulationSystem : ISystem
{
    private const float PassIntervalSeconds = 1f;
    private const int MaximumBodiesPerDoorPerPass = 3;

    private float secondsSinceLastPass;

    [BurstCompile]
    public void OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<SimulationTierSettings>();
        state.RequireForUpdate<District>();
    }

    [BurstCompile]
    public void OnUpdate(ref SystemState state)
    {
        secondsSinceLastPass += SystemAPI.Time.DeltaTime;
        if (secondsSinceLastPass < PassIntervalSeconds)
        {
            return;
        }
        secondsSinceLastPass = 0f;

        NativeHashMap<long, int> livingFillerCounts = new NativeHashMap<long, int>(64, Allocator.Temp);
        foreach ((RefRO<Citizen> citizen, Entity citizenEntity) in SystemAPI.Query<RefRO<Citizen>>().WithEntityAccess())
        {
            if (citizen.ValueRO.kind != PopulationKind.Filler || citizen.ValueRO.districtId == 0)
            {
                continue;
            }
            if (SystemAPI.HasComponent<Dead>(citizenEntity) && SystemAPI.IsComponentEnabled<Dead>(citizenEntity))
            {
                continue;
            }
            if (SystemAPI.HasComponent<PlayerUnitBrain>(citizenEntity) && SystemAPI.IsComponentEnabled<PlayerUnitBrain>(citizenEntity))
            {
                continue;
            }
            long countKey = ((long)citizen.ValueRO.districtId << 8) | citizen.ValueRO.roleIndex;
            livingFillerCounts.TryGetValue(countKey, out int currentCount);
            livingFillerCounts[countKey] = currentCount + 1;
        }

        bool hasPlayerPosition = false;
        float3 playerPosition = float3.zero;
        foreach (RefRO<LocalTransform> focusTransform in SystemAPI.Query<RefRO<LocalTransform>>().WithAll<TerrainNavFocus>())
        {
            playerPosition = focusTransform.ValueRO.Position;
            hasPlayerPosition = true;
            break;
        }
        if (!hasPlayerPosition)
        {
            foreach (RefRO<LocalTransform> playerTransform in SystemAPI.Query<RefRO<LocalTransform>>().WithAll<Player>())
            {
                playerPosition = playerTransform.ValueRO.Position;
                hasPlayerPosition = true;
                break;
            }
        }

        bool hasRoleLibrary = false;
        BlobAssetReference<CitizenRoleLibraryBlob> roleLibrary = default;
        float timeOfDay01 = 0f;
        if (SystemAPI.HasSingleton<CitizenRoleLibrary>() && SystemAPI.HasSingleton<WorldClock>())
        {
            Entity roleLibraryEntity = SystemAPI.GetSingletonEntity<CitizenRoleLibrary>();
            roleLibrary = SystemAPI.GetComponent<CitizenRoleLibrary>(roleLibraryEntity).library;
            Entity clockEntity = SystemAPI.GetSingletonEntity<WorldClock>();
            timeOfDay01 = SystemAPI.GetComponent<WorldClock>(clockEntity).timeOfDay01;
            hasRoleLibrary = roleLibrary.IsCreated;
        }

        NativeList<Entity> districtEntities = new NativeList<Entity>(Allocator.Temp);
        NativeList<int> districtIds = new NativeList<int>(Allocator.Temp);
        foreach ((RefRO<District> district, Entity districtEntity) in SystemAPI.Query<RefRO<District>>().WithEntityAccess())
        {
            districtEntities.Add(districtEntity);
            districtIds.Add(district.ValueRO.districtId);
        }

        NativeList<Entity> doorEntities = new NativeList<Entity>(Allocator.Temp);
        NativeList<int> doorDistrictIds = new NativeList<int>(Allocator.Temp);
        NativeList<float3> doorPositions = new NativeList<float3>(Allocator.Temp);
        if (hasPlayerPosition)
        {
            float puppetRadiusMetres = SystemAPI.GetComponent<SimulationTierSettings>(SystemAPI.GetSingletonEntity<SimulationTierSettings>()).puppetRadiusMetres;
            foreach ((RefRO<PopulationDoor> door, RefRO<LocalTransform> doorTransform, Entity doorEntity) in
                     SystemAPI.Query<RefRO<PopulationDoor>, RefRO<LocalTransform>>()
                         .WithAll<UnitSpawner>()
                         .WithOptions(EntityQueryOptions.IgnoreComponentEnabledState)
                         .WithEntityAccess())
            {
                if (SystemAPI.IsComponentEnabled<UnitSpawner>(doorEntity))
                {
                    continue;
                }
                if (GroundDistance(doorTransform.ValueRO.Position, playerPosition) > puppetRadiusMetres)
                {
                    continue;
                }
                doorEntities.Add(doorEntity);
                doorDistrictIds.Add(door.ValueRO.districtId);
                doorPositions.Add(doorTransform.ValueRO.Position);
            }
        }

        bool hasCameraView = false;
        CameraView cameraView = default;
        if (SystemAPI.HasSingleton<CameraView>())
        {
            cameraView = SystemAPI.GetComponent<CameraView>(SystemAPI.GetSingletonEntity<CameraView>());
            hasCameraView = true;
        }

        for (int districtIndex = 0; districtIndex < districtEntities.Length; districtIndex++)
        {
            int districtId = districtIds[districtIndex];
            DynamicBuffer<DistrictRoleQuota> quotas = SystemAPI.GetBuffer<DistrictRoleQuota>(districtEntities[districtIndex]);
            int largestShortfall = 0;
            for (int quotaIndex = 0; quotaIndex < quotas.Length; quotaIndex++)
            {
                DistrictRoleQuota quota = quotas[quotaIndex];
                long countKey = ((long)districtId << 8) | quota.roleIndex;
                livingFillerCounts.TryGetValue(countKey, out int liveCount);
                quota.liveCount = liveCount;
                bool roleIsAsleep = hasRoleLibrary
                    && ScheduleQuery.CurrentBlock(ref roleLibrary.Value, quota.roleIndex, timeOfDay01) == ScheduleBlock.Sleep;
                quota.wantedCount = roleIsAsleep ? 0 : quota.authoredCount;
                quotas[quotaIndex] = quota;
                largestShortfall = math.max(largestShortfall, quota.wantedCount - quota.liveCount);
            }
            if (largestShortfall <= 0)
            {
                continue;
            }

            int chosenDoorIndex = -1;
            bool chosenDoorIsOutOfView = false;
            float chosenDoorDistance = float.MaxValue;
            for (int doorIndex = 0; doorIndex < doorEntities.Length; doorIndex++)
            {
                if (doorDistrictIds[doorIndex] != districtId)
                {
                    continue;
                }
                bool doorIsOutOfView = !hasCameraView
                    || GroundDistance(doorPositions[doorIndex], cameraView.center) > cameraView.viewRadius;
                float doorDistance = GroundDistance(doorPositions[doorIndex], playerPosition);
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

            Entity chosenDoor = doorEntities[chosenDoorIndex];
            UnitSpawner spawner = SystemAPI.GetComponent<UnitSpawner>(chosenDoor);
            spawner.spawnCount = math.min(largestShortfall, MaximumBodiesPerDoorPerPass);
            spawner.populationSlotKey = 0;
            spawner.districtId = districtId;
            SystemAPI.SetComponent(chosenDoor, spawner);
            SystemAPI.SetComponentEnabled<UnitSpawner>(chosenDoor, true);
        }
    }

    private static float GroundDistance(float3 first, float3 second)
    {
        return math.distance(first.xz, second.xz);
    }
}
