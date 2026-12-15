using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

// Bypasses UnitSpawner because that spawns out of camera view at random points (CampLoop_System.md CL-A6).
[UpdateInGroup(typeof(SpawnSystemGroup))]
public partial struct WorkstationSummonSpawnSystem : ISystem
{

    public void OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<UnitDataLibrary>();
    }

    public void OnUpdate(ref SystemState state)
    {
        // Listing every minion's position reads LocalTransform, which stops the main thread for the frame's
        // jobs: only pay that on a frame with a summon waiting to be spawned.
        bool anySummonWaiting = false;
        foreach (DynamicBuffer<PendingMinionSpawn> waitingSpawns in SystemAPI.Query<DynamicBuffer<PendingMinionSpawn>>())
        {
            if (waitingSpawns.IsEmpty)
                continue;
            anySummonWaiting = true;
            break;
        }
        if (!anySummonWaiting)
            return;

        Entity libraryEntity = SystemAPI.GetSingletonEntity<UnitDataLibrary>();
        DynamicBuffer<UnitPrefabEntry> prefabs = SystemAPI.GetBuffer<UnitPrefabEntry>(libraryEntity);

        EntityCommandBuffer ecb = new EntityCommandBuffer(Allocator.Temp);
        double now = SystemAPI.Time.ElapsedTime;

        NativeList<float3> minionPositions = new NativeList<float3>(Allocator.Temp);
        foreach (RefRO<LocalTransform> minionTransform in
            SystemAPI.Query<RefRO<LocalTransform>>().WithAll<Minion>())
        {
            minionPositions.Add(minionTransform.ValueRO.Position);
        }

        float occupiedRadius = ConstGameData.Minions.FORMATION_DEFAULT_SPACING_METRES * 0.5f;

        foreach ((RefRO<Workstation> workstation,
                  RefRO<LocalTransform> stationTransform,
                  DynamicBuffer<PendingMinionSpawn> pendingSpawns,
                  DynamicBuffer<WorkstationRallyClaim> claims) in
            SystemAPI.Query<RefRO<Workstation>, RefRO<LocalTransform>,
                DynamicBuffer<PendingMinionSpawn>, DynamicBuffer<WorkstationRallyClaim>>())
        {
            if (pendingSpawns.IsEmpty)
                continue;

            PlayerMinionGroupsData ownerGroups = default;
            int unlockedSquadCount = 0;
            int activeSquadIndex = 0;
            Entity ownerPlayer = workstation.ValueRO.ownerPlayer;
            if (ownerPlayer != Entity.Null && SystemAPI.HasComponent<PlayerMinionGroupsData>(ownerPlayer))
            {
                ownerGroups = SystemAPI.GetComponent<PlayerMinionGroupsData>(ownerPlayer);
                unlockedSquadCount = ownerGroups.unlockedGroupCount;
                activeSquadIndex = ownerGroups.assignmentGroupIndex;
            }
            int raisedSquadIndex = SquadRules.SquadForRaisedUnit(activeSquadIndex, unlockedSquadCount);

            float3 rallyCenter = stationTransform.ValueRO.Position
                + math.rotate(stationTransform.ValueRO.Rotation, workstation.ValueRO.rallyLocalOffset);

            for (int claimIndex = claims.Length - 1; claimIndex >= 0; claimIndex--)
            {
                if (now - claims[claimIndex].claimedTime > ConstGameData.Population.WORKSTATION_SUMMON_CLAIM_LIFETIME_SECONDS)
                    claims.RemoveAt(claimIndex);
            }

            for (int index = 0; index < pendingSpawns.Length; index++)
            {
                PendingMinionSpawn pendingSpawn = pendingSpawns[index];
                Entity bodyPrefab = FindBodyPrefab(prefabs, pendingSpawn.unitType);
                if (bodyPrefab == Entity.Null)
                {
                    // Already paid for: make a missing library prefab loud rather than silently eating the cost.
                    UnityEngine.Debug.LogWarning($"[WorkstationSummon] No body prefab for {pendingSpawn.unitType} in the unit library; summon dropped.");
                    continue;
                }

                // Claims exist because a unit still walking to its slot isn't there yet, so position alone would double-book it.
                int slotIndex = FindFreeSlot(rallyCenter, pendingSpawn.position, claims, minionPositions, occupiedRadius);
                float3 slotPosition = rallyCenter + FormationSlots.RoundedSlotOffset(slotIndex, ConstGameData.Minions.FORMATION_DEFAULT_SPACING_METRES);
                claims.Add(new WorkstationRallyClaim { slotIndex = slotIndex, claimedTime = now });

                // The squad's order point wins over the caravan rally; the slot index spreads several new units around it.
                float3 destination = slotPosition;
                if (SquadRules.TryGetSquadOrderPoint(ownerGroups, raisedSquadIndex, out float3 squadOrderPoint))
                    destination = squadOrderPoint + FormationSlots.RoundedSlotOffset(slotIndex, ConstGameData.Minions.FORMATION_DEFAULT_SPACING_METRES);

                Entity newBody = ecb.Instantiate(bodyPrefab);
                ecb.SetComponent(newBody, LocalTransform.FromPosition(pendingSpawn.position));
                ecb.AddComponent(newBody, new PoolOwner { unitType = pendingSpawn.unitType });
                ecb.SetComponentEnabled<NewlySpawned>(newBody, true);
                ecb.SetComponentEnabled<ActionRequest>(newBody, true);
                ecb.AddComponent<SpawnAsPlayerMinion>(newBody);
                // New summons join the active squad (squad 1 when none is active) and walk to its order point, or stay at the caravan when it has none.
                ecb.SetComponent(newBody, new SquadMember { squadIndex = raisedSquadIndex });
                ecb.SetComponent(newBody, new OnMinionMoveCommand { destination = destination });
                // A walk-out summon takes its rally order only once CaravanExitWalkSystem lands it.
                if (pendingSpawn.walksOutOfCaravan)
                    ecb.AddComponent(newBody, pendingSpawn.caravanExitWalker);
                else
                    ecb.SetComponentEnabled<OnMinionMoveCommand>(newBody, true);
            }

            pendingSpawns.Clear();
        }

        ecb.Playback(state.EntityManager);
        ecb.Dispose();
        minionPositions.Dispose();
    }

    // Owner call CL-D22: the group grows outward from the spawn point — each summon takes the free slot
    // nearest the spawn, so the first stops just outside it and later ones fill in further out.
    private static int FindFreeSlot(
        float3 rallyCenter,
        float3 spawnPosition,
        DynamicBuffer<WorkstationRallyClaim> claims,
        NativeList<float3> minionPositions,
        float occupiedRadius)
    {
        int nearestSlot = -1;
        float nearestDistanceSquared = float.MaxValue;
        for (int slotIndex = 0; slotIndex < ConstGameData.Minions.RALLY_FORMATION_CAPACITY; slotIndex++)
        {
            if (!IsSlotFree(rallyCenter, slotIndex, claims, minionPositions, occupiedRadius))
                continue;

            float3 slotPosition = rallyCenter + FormationSlots.RoundedSlotOffset(slotIndex, ConstGameData.Minions.FORMATION_DEFAULT_SPACING_METRES);
            float distanceSquared = math.lengthsq(slotPosition.xz - spawnPosition.xz);
            if (distanceSquared >= nearestDistanceSquared)
                continue;
            nearestDistanceSquared = distanceSquared;
            nearestSlot = slotIndex;
        }
        if (nearestSlot >= 0)
            return nearestSlot;

        // The formation is full: grow it outward.
        for (int slotIndex = ConstGameData.Minions.RALLY_FORMATION_CAPACITY; slotIndex < ConstGameData.Population.WORKSTATION_SUMMON_MAXIMUM_SLOT_SEARCH; slotIndex++)
        {
            if (IsSlotFree(rallyCenter, slotIndex, claims, minionPositions, occupiedRadius))
                return slotIndex;
        }
        return ConstGameData.Population.WORKSTATION_SUMMON_MAXIMUM_SLOT_SEARCH;
    }

    private static bool IsSlotFree(
        float3 rallyCenter,
        int slotIndex,
        DynamicBuffer<WorkstationRallyClaim> claims,
        NativeList<float3> minionPositions,
        float occupiedRadius)
    {
        if (IsClaimed(claims, slotIndex))
            return false;
        float3 slotPosition = rallyCenter + FormationSlots.RoundedSlotOffset(slotIndex, ConstGameData.Minions.FORMATION_DEFAULT_SPACING_METRES);
        return !IsOccupiedByMinion(minionPositions, slotPosition, occupiedRadius);
    }

    private static bool IsClaimed(DynamicBuffer<WorkstationRallyClaim> claims, int slotIndex)
    {
        for (int claimIndex = 0; claimIndex < claims.Length; claimIndex++)
        {
            if (claims[claimIndex].slotIndex == slotIndex)
                return true;
        }
        return false;
    }

    private static bool IsOccupiedByMinion(NativeList<float3> minionPositions, float3 slotPosition, float occupiedRadius)
    {
        for (int minionIndex = 0; minionIndex < minionPositions.Length; minionIndex++)
        {
            float2 offsetXZ = minionPositions[minionIndex].xz - slotPosition.xz;
            if (math.lengthsq(offsetXZ) < occupiedRadius * occupiedRadius)
                return true;
        }
        return false;
    }

    private static Entity FindBodyPrefab(DynamicBuffer<UnitPrefabEntry> prefabs, UnitType unitType)
    {
        for (int index = 0; index < prefabs.Length; index++)
        {
            if (prefabs[index].unitType == unitType)
                return prefabs[index].bodyPrefab;
        }
        return Entity.Null;
    }
}
