using Unity.Burst;
using Unity.Collections;
using Unity.Entities;

// A hero household arrives in one frame through its home door: the first body is the post holder, the rest are family.
[UpdateInGroup(typeof(SpawnInitSystemGroup))]
[UpdateAfter(typeof(PopulationSpawnResetSystem))]
[UpdateBefore(typeof(DesignRandomizeSystem))]
[BurstCompile]
public partial struct HeroHouseholdInitSystem : ISystem
{
    [BurstCompile]
    public void OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<HeroPost>();
        state.RequireForUpdate<PopulationSnapshot>();
    }

    [BurstCompile]
    public void OnUpdate(ref SystemState state)
    {
        // Two entities carry the snapshot once the save has put its copy on the GameData entity; the live one is the other.
        PopulationSnapshot populationSnapshot = default;
        foreach (RefRO<PopulationSnapshot> liveSnapshot in SystemAPI.Query<RefRO<PopulationSnapshot>>().WithNone<GameDataTag>())
        {
            populationSnapshot = liveSnapshot.ValueRO;
            break;
        }

        NativeHashMap<int, HeroHouseholdInitPost> postsBySpotId =
            new NativeHashMap<int, HeroHouseholdInitPost>(16, state.WorldUpdateAllocator);
        foreach ((RefRO<HeroPost> heroPost, RefRO<InteractionSpot> interactionSpot) in
                 SystemAPI.Query<RefRO<HeroPost>, RefRO<InteractionSpot>>())
        {
            int workSpotId = interactionSpot.ValueRO.spotId;
            int recordedHouseholdId = 0;
            for (int recordIndex = 0; recordIndex < populationSnapshot.heroSlots.Length; recordIndex++)
            {
                if (populationSnapshot.heroSlots[recordIndex].workSpotId == workSpotId)
                {
                    recordedHouseholdId = populationSnapshot.heroSlots[recordIndex].householdId;
                    break;
                }
            }

            postsBySpotId[workSpotId] = new HeroHouseholdInitPost
            {
                roleIndex = heroPost.ValueRO.roleIndex,
                familyRoleIndex = heroPost.ValueRO.familyRoleIndex,
                districtId = heroPost.ValueRO.districtId,
                homeSpotId = heroPost.ValueRO.homeSpotId,
                householdId = recordedHouseholdId,
            };
        }

        state.Dependency = new HeroHouseholdInitJob
        {
            postsBySpotId = postsBySpotId,
            slotKeysAlreadyHolderTaken = new NativeHashSet<int>(16, state.WorldUpdateAllocator),
        }.Schedule(state.Dependency);
    }
}

public struct HeroHouseholdInitPost
{
    public byte roleIndex;
    public byte familyRoleIndex;
    public int districtId;
    public int homeSpotId;
    public int householdId;
}

// WithPresent: the flag is disabled after an earlier life, and an EnabledRefRW alone would filter to enabled ones.
[BurstCompile]
[WithAll(typeof(NewlySpawned))]
[WithPresent(typeof(RandomizeDesign))]
public partial struct HeroHouseholdInitJob : IJobEntity
{
    [ReadOnly] public NativeHashMap<int, HeroHouseholdInitPost> postsBySpotId;
    public NativeHashSet<int> slotKeysAlreadyHolderTaken;

    public void Execute(
        in SpawnedForPopulationSlot spawnedForPopulationSlot,
        ref Citizen citizen,
        ref Resident resident,
        ref HouseholdMember householdMember,
        EnabledRefRW<RandomizeDesign> randomizeDesignEnabled)
    {
        int slotKey = spawnedForPopulationSlot.slotKey;
        if (slotKey == PopulationSlotKeys.Filler || slotKey == PopulationSlotKeys.MobReinforcement)
            return;
        if (!postsBySpotId.TryGetValue(slotKey, out HeroHouseholdInitPost post))
            return;

        bool isPostHolder = slotKeysAlreadyHolderTaken.Add(slotKey);

        citizen = new Citizen
        {
            kind = PopulationKind.Hero,
            roleIndex = isPostHolder ? post.roleIndex : post.familyRoleIndex,
            districtId = post.districtId,
        };
        resident = new Resident
        {
            homeSpotId = post.homeSpotId,
            workSpotId = isPostHolder ? slotKey : 0,
        };
        householdMember = new HouseholdMember
        {
            householdId = post.householdId,
            isPostHolder = isPostHolder,
        };
        randomizeDesignEnabled.ValueRW = true;
    }
}
