using Unity.Burst;
using Unity.Collections;
using Unity.Entities;

// A district door spawns a pooled body; on its arrival frame it becomes a new person: the role its district is
// shortest of, and a re-rolled look. Household members and mob reinforcements carry a slotKey and are left alone.
[UpdateInGroup(typeof(SpawnInitSystemGroup))]
[UpdateAfter(typeof(PopulationSpawnResetSystem))]
[UpdateBefore(typeof(DesignRandomizeSystem))]
[BurstCompile]
public partial struct CitizenRoleInitSystem : ISystem
{
    private BufferLookup<DistrictRoleQuota> _districtRoleQuotaLookup;

    [BurstCompile]
    public void OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<District>();
        _districtRoleQuotaLookup = state.GetBufferLookup<DistrictRoleQuota>(false);
    }

    [BurstCompile]
    public void OnUpdate(ref SystemState state)
    {
        _districtRoleQuotaLookup.Update(ref state);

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

        state.Dependency = new CitizenRoleInitJob
        {
            districtEntries = districtEntries,
            districtRoleQuotaLookup = _districtRoleQuotaLookup,
        }.Schedule(state.Dependency);
    }
}

public struct CitizenRoleInitDistrictEntry
{
    public int districtId;
    public Entity districtEntity;
}

// WithPresent: the flag is disabled after an earlier life, and an EnabledRefRW alone would filter to enabled ones.
[BurstCompile]
[WithAll(typeof(NewlySpawned))]
[WithPresent(typeof(RandomizeDesign))]
public partial struct CitizenRoleInitJob : IJobEntity
{
    [ReadOnly] public NativeList<CitizenRoleInitDistrictEntry> districtEntries;
    public BufferLookup<DistrictRoleQuota> districtRoleQuotaLookup;

    public void Execute(
        in SpawnedForPopulationSlot spawnedForPopulationSlot,
        ref Citizen citizen,
        EnabledRefRW<RandomizeDesign> randomizeDesignEnabled)
    {
        if (spawnedForPopulationSlot.districtId == 0 || spawnedForPopulationSlot.slotKey != 0)
            return;

        byte chosenRoleIndex = 0;
        for (int entryIndex = 0; entryIndex < districtEntries.Length; entryIndex++)
        {
            CitizenRoleInitDistrictEntry entry = districtEntries[entryIndex];
            if (entry.districtId != spawnedForPopulationSlot.districtId)
                continue;
            if (!districtRoleQuotaLookup.HasBuffer(entry.districtEntity))
                break;

            DynamicBuffer<DistrictRoleQuota> quotas = districtRoleQuotaLookup[entry.districtEntity];
            int bestElementIndex = -1;
            int bestShortfall = int.MinValue;
            for (int quotaIndex = 0; quotaIndex < quotas.Length; quotaIndex++)
            {
                int shortfall = quotas[quotaIndex].wantedCount - quotas[quotaIndex].liveCount;
                if (shortfall > bestShortfall)
                {
                    bestShortfall = shortfall;
                    bestElementIndex = quotaIndex;
                }
            }

            if (bestElementIndex >= 0)
            {
                DistrictRoleQuota bestQuota = quotas[bestElementIndex];
                chosenRoleIndex = bestQuota.roleIndex;
                bestQuota.liveCount += 1;
                quotas[bestElementIndex] = bestQuota;
            }
            break;
        }

        citizen = new Citizen
        {
            kind = PopulationKind.Filler,
            roleIndex = chosenRoleIndex,
            districtId = spawnedForPopulationSlot.districtId,
        };
        randomizeDesignEnabled.ValueRW = true;
    }
}
