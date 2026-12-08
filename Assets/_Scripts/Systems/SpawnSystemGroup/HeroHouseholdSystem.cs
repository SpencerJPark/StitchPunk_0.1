using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

// Owns the hero slots: one household per work post, replaced whole some days after its post holder is gone.
[UpdateInGroup(typeof(SpawnSystemGroup))]
[UpdateBefore(typeof(UnitSpawnerSystem))]
[BurstCompile]
public partial struct HeroHouseholdSystem : ISystem
{
    private const float PassIntervalSeconds = 1f;
    // Written to vacantSinceWorldDay while Occupied: the household has not yet had a full pass to arrive.
    private const float JustMovedInMarker = -1f;

    private struct GatheredMember
    {
        public Entity entity;
        public int householdId;
        public bool isPostHolder;
        public float moveOutAtWorldDay;
        public bool stillCounts;
    }

    private struct GatheredPost
    {
        public int workSpotId;
        public HeroPost post;
    }

    private float secondsSinceLastPass;
    private Entity snapshotEntity;
    private bool hasWarnedSlotListFull;

    [BurstCompile]
    public void OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<SimulationTierSettings>();
        state.RequireForUpdate<WorldClock>();
        state.RequireForUpdate<HeroPost>();

        // The GameData entity carries a saved copy of the snapshot too; the live one is the entity without GameDataTag.
        EntityQuery snapshotQuery = new EntityQueryBuilder(Allocator.Temp)
            .WithAllRW<PopulationSnapshot>()
            .WithNone<GameDataTag>()
            .Build(ref state);
        if (snapshotQuery.IsEmptyIgnoreFilter)
        {
            // No CreateEntity(typeof(...)): its params array is managed, which Burst refuses in a player build (BC1028).
            snapshotEntity = state.EntityManager.CreateEntity();
            state.EntityManager.AddComponentData(snapshotEntity, new PopulationSnapshot { hasData = 1, nextHouseholdId = 1 });
        }
        else
        {
            snapshotEntity = snapshotQuery.GetSingletonEntity();
        }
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

        WorldClock worldClock = SystemAPI.GetSingleton<WorldClock>();
        if (worldClock.secondsPerDay <= 0f)
        {
            return;
        }
        SimulationTierSettings settings = SystemAPI.GetSingleton<SimulationTierSettings>();
        float today = (float)(worldClock.totalWorldSeconds / worldClock.secondsPerDay);

        NativeList<GatheredMember> members = new NativeList<GatheredMember>(64, Allocator.Temp);
        foreach ((RefRO<HouseholdMember> member, Entity memberEntity) in SystemAPI.Query<RefRO<HouseholdMember>>().WithEntityAccess())
        {
            if (member.ValueRO.householdId == 0)
            {
                continue;
            }
            bool isDead = SystemAPI.HasComponent<Dead>(memberEntity) && SystemAPI.IsComponentEnabled<Dead>(memberEntity);
            bool isZombified = SystemAPI.HasComponent<PlayerUnitBrain>(memberEntity) && SystemAPI.IsComponentEnabled<PlayerUnitBrain>(memberEntity);
            members.Add(new GatheredMember
            {
                entity = memberEntity,
                householdId = member.ValueRO.householdId,
                isPostHolder = member.ValueRO.isPostHolder,
                moveOutAtWorldDay = member.ValueRO.moveOutAtWorldDay,
                stillCounts = !isDead && !isZombified,
            });
        }

        NativeList<GatheredPost> posts = new NativeList<GatheredPost>(16, Allocator.Temp);
        foreach ((RefRO<HeroPost> heroPost, RefRO<InteractionSpot> spot) in SystemAPI.Query<RefRO<HeroPost>, RefRO<InteractionSpot>>())
        {
            if (spot.ValueRO.spotId == 0 || heroPost.ValueRO.homeDoorEntity == Entity.Null)
            {
                continue;
            }
            posts.Add(new GatheredPost { workSpotId = spot.ValueRO.spotId, post = heroPost.ValueRO });
        }

        EntityManager entityManager = state.EntityManager;
        PopulationSnapshot snapshot = entityManager.GetComponentData<PopulationSnapshot>(snapshotEntity);

        for (int postIndex = 0; postIndex < posts.Length; postIndex++)
        {
            GatheredPost gatheredPost = posts[postIndex];
            int slotIndex = FindSlotIndex(in snapshot, gatheredPost.workSpotId);
            if (slotIndex < 0)
            {
                if (snapshot.heroSlots.Length >= snapshot.heroSlots.Capacity)
                {
                    if (!hasWarnedSlotListFull)
                    {
                        hasWarnedSlotListFull = true;
                        UnityEngine.Debug.LogWarning("HeroHouseholdSystem: hero slot list is full, a post is skipped.");
                    }
                    continue;
                }
                snapshot.heroSlots.Add(new HeroSlotRecord { workSpotId = gatheredPost.workSpotId, state = HeroSlotState.Empty });
                slotIndex = snapshot.heroSlots.Length - 1;
            }

            HeroSlotRecord record = snapshot.heroSlots[slotIndex];
            switch (record.state)
            {
                case HeroSlotState.Empty:
                    MoveNewHouseholdIn(ref entityManager, ref snapshot, ref record, in gatheredPost);
                    break;
                case HeroSlotState.Occupied:
                    UpdateOccupied(ref entityManager, ref record, members, settings, today, in gatheredPost);
                    break;
                case HeroSlotState.MovingOut:
                    UpdateMovingOut(ref entityManager, ref record, members, today);
                    break;
                case HeroSlotState.WaitingForNewHousehold:
                    if (today >= record.refillAtWorldDay)
                    {
                        record.state = HeroSlotState.Empty;
                        record.householdId = 0;
                    }
                    break;
            }
            snapshot.heroSlots[slotIndex] = record;
        }

        entityManager.SetComponentData(snapshotEntity, snapshot);
    }

    private static int FindSlotIndex(in PopulationSnapshot snapshot, int workSpotId)
    {
        for (int slotIndex = 0; slotIndex < snapshot.heroSlots.Length; slotIndex++)
        {
            if (snapshot.heroSlots[slotIndex].workSpotId == workSpotId)
            {
                return slotIndex;
            }
        }
        return -1;
    }

    private static void MoveNewHouseholdIn(ref EntityManager entityManager, ref PopulationSnapshot snapshot, ref HeroSlotRecord record, in GatheredPost gatheredPost)
    {
        Entity doorEntity = gatheredPost.post.homeDoorEntity;
        if (!CanEnableHomeDoorSpawner(ref entityManager, doorEntity))
        {
            return;
        }

        record.householdId = snapshot.nextHouseholdId;
        snapshot.nextHouseholdId++;
        record.designSeed = (uint)math.hash(new int2(record.workSpotId, record.householdId));
        EnableHomeDoorSpawner(ref entityManager, in record, in gatheredPost);

        record.state = HeroSlotState.Occupied;
        record.vacantSinceWorldDay = JustMovedInMarker;
        record.refillAtWorldDay = 0f;
    }

    private static bool CanEnableHomeDoorSpawner(ref EntityManager entityManager, Entity doorEntity)
    {
        return entityManager.Exists(doorEntity)
            && entityManager.HasComponent<UnitSpawner>(doorEntity)
            && !entityManager.IsComponentEnabled<UnitSpawner>(doorEntity);
    }

    private static void EnableHomeDoorSpawner(ref EntityManager entityManager, in HeroSlotRecord record, in GatheredPost gatheredPost)
    {
        Entity doorEntity = gatheredPost.post.homeDoorEntity;
        int familySize = HouseholdRules.RollFamilySize(gatheredPost.post.minimumFamilySize, gatheredPost.post.maximumFamilySize, record.designSeed);
        UnitSpawner spawner = entityManager.GetComponentData<UnitSpawner>(doorEntity);
        spawner.spawnCount = familySize;
        spawner.populationSlotKey = record.workSpotId;
        spawner.districtId = gatheredPost.post.districtId;
        entityManager.SetComponentData(doorEntity, spawner);
        entityManager.SetComponentEnabled<UnitSpawner>(doorEntity, true);
    }

    private static void UpdateOccupied(ref EntityManager entityManager, ref HeroSlotRecord record, NativeList<GatheredMember> members, SimulationTierSettings settings, float today, in GatheredPost gatheredPost)
    {
        if (record.respawnHouseholdAfterLoad)
        {
            bool householdAlreadyInWorld = false;
            for (int memberIndex = 0; memberIndex < members.Length; memberIndex++)
            {
                if (members[memberIndex].householdId == record.householdId && members[memberIndex].stillCounts)
                {
                    householdAlreadyInWorld = true;
                    break;
                }
            }
            if (householdAlreadyInWorld)
            {
                record.respawnHouseholdAfterLoad = false;
            }
            else
            {
                if (CanEnableHomeDoorSpawner(ref entityManager, gatheredPost.post.homeDoorEntity))
                {
                    EnableHomeDoorSpawner(ref entityManager, in record, in gatheredPost);
                    record.respawnHouseholdAfterLoad = false;
                    record.vacantSinceWorldDay = JustMovedInMarker;
                }
                return;
            }
        }


        if (record.vacantSinceWorldDay == JustMovedInMarker)
        {
            // The spawn has had one pass to arrive; decide from the next pass on.
            record.vacantSinceWorldDay = 0f;
            return;
        }

        int survivorCount = 0;
        for (int memberIndex = 0; memberIndex < members.Length; memberIndex++)
        {
            GatheredMember member = members[memberIndex];
            if (member.householdId != record.householdId || !member.stillCounts)
            {
                continue;
            }
            if (member.isPostHolder)
            {
                return;
            }
            survivorCount++;
        }

        record.vacantSinceWorldDay = today;
        record.refillAtWorldDay = HouseholdRules.RefillWorldDay(today, settings.heroReplacementDelayDays, settings.heroReplacementRandomExtraDays, record.designSeed);
        int survivorIndex = 0;
        for (int memberIndex = 0; memberIndex < members.Length; memberIndex++)
        {
            GatheredMember member = members[memberIndex];
            if (member.householdId != record.householdId || !member.stillCounts)
            {
                continue;
            }
            HouseholdMember householdMember = entityManager.GetComponentData<HouseholdMember>(member.entity);
            householdMember.moveOutAtWorldDay = HouseholdRules.MoveOutWorldDay(record.vacantSinceWorldDay, record.refillAtWorldDay, survivorIndex, survivorCount);
            entityManager.SetComponentData(member.entity, householdMember);
            survivorIndex++;
        }
        record.state = HeroSlotState.MovingOut;
    }

    private static void UpdateMovingOut(ref EntityManager entityManager, ref HeroSlotRecord record, NativeList<GatheredMember> members, float today)
    {
        int survivorsLeft = 0;
        for (int memberIndex = 0; memberIndex < members.Length; memberIndex++)
        {
            GatheredMember member = members[memberIndex];
            if (member.householdId != record.householdId || !member.stillCounts)
            {
                continue;
            }
            survivorsLeft++;
            if (member.moveOutAtWorldDay > 0f && today >= member.moveOutAtWorldDay && entityManager.HasComponent<Despawn>(member.entity))
            {
                entityManager.SetComponentData(member.entity, new Despawn { mode = DespawnMode.ReturnToPool });
                entityManager.SetComponentEnabled<Despawn>(member.entity, true);
            }
        }
        if (survivorsLeft == 0)
        {
            record.state = HeroSlotState.WaitingForNewHousehold;
        }
    }
}
