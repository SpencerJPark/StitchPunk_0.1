using Unity.Burst;
using Unity.Collections;
using Unity.Entities;

// A mob reinforcement arrives as an anonymous filler with a fresh look and asks to join its district's mob.
[UpdateInGroup(typeof(SpawnInitSystemGroup))]
[UpdateAfter(typeof(PopulationSpawnResetSystem))]
[UpdateBefore(typeof(DesignRandomizeSystem))]
[BurstCompile]
public partial struct MobReinforcementInitSystem : ISystem
{
    [BurstCompile]
    public void OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<District>();
    }

    [BurstCompile]
    public void OnUpdate(ref SystemState state)
    {
        NativeList<CitizenRoleInitDistrictEntry> districtEntries =
            new NativeList<CitizenRoleInitDistrictEntry>(8, state.WorldUpdateAllocator);
        foreach ((RefRO<District> district, Entity districtEntity) in SystemAPI.Query<RefRO<District>>().WithEntityAccess())
        {
            districtEntries.Add(new CitizenRoleInitDistrictEntry
            {
                districtId = district.ValueRO.districtId,
                districtEntity = districtEntity,
            });
        }

        state.Dependency = new MobReinforcementInitJob
        {
            districtEntries = districtEntries,
        }.Schedule(state.Dependency);
    }
}

// WithPresent: both flags are disabled on a recycled body, and an EnabledRefRW alone would filter to enabled ones.
[BurstCompile]
[WithAll(typeof(NewlySpawned))]
[WithPresent(typeof(RandomizeDesign), typeof(MobJoinRequest))]
public partial struct MobReinforcementInitJob : IJobEntity
{
    [ReadOnly] public NativeList<CitizenRoleInitDistrictEntry> districtEntries;

    public void Execute(
        in SpawnedForPopulationSlot spawnedForPopulationSlot,
        ref Citizen citizen,
        ref MobJoinRequest mobJoinRequest,
        EnabledRefRW<MobJoinRequest> mobJoinRequestEnabled,
        EnabledRefRW<RandomizeDesign> randomizeDesignEnabled)
    {
        if (spawnedForPopulationSlot.slotKey != PopulationSlotKeys.MobReinforcement)
            return;

        citizen = new Citizen
        {
            kind = PopulationKind.Filler,
            roleIndex = PopulationSlotKeys.NoRoleIndex,
            districtId = spawnedForPopulationSlot.districtId,
        };
        randomizeDesignEnabled.ValueRW = true;

        for (int entryIndex = 0; entryIndex < districtEntries.Length; entryIndex++)
        {
            CitizenRoleInitDistrictEntry entry = districtEntries[entryIndex];
            if (entry.districtId != spawnedForPopulationSlot.districtId)
                continue;
            mobJoinRequest.districtEntity = entry.districtEntity;
            mobJoinRequestEnabled.ValueRW = true;
            break;
        }
    }
}
