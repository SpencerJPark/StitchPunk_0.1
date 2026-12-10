using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

// What a travelling caravan does when it or its crew are hurt (TravellingCaravans_System.md NC-D8): a timid driver
// whips the horse and flees along the road (or, by chance, the crew jump down and run, leaving the wagon whole), a
// brave one stops and the crew climb down to fight with their own AI. A bandit wagon needs no provoking: it turns for
// the player on sight. A wrecked wagon, or one with no crew left, is abandoned for good: the player may take it (NC-D10).
[BurstCompile]
[UpdateInGroup(typeof(TravellingCaravanSystemGroup))]
[UpdateAfter(typeof(CaravanItinerarySystem))]
public partial struct CaravanThreatSystem : ISystem
{
    private struct WagonToStop
    {
        public Entity caravan;
    }

    [BurstCompile]
    public void OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<TravellingCaravan>();
        state.RequireForUpdate<TravellingCaravanSettings>();
        state.RequireForUpdate<WorldClock>();
    }

    [BurstCompile]
    public void OnUpdate(ref SystemState state)
    {
        TravellingCaravanSettings settings = SystemAPI.GetSingleton<TravellingCaravanSettings>();
        double nowWorldSeconds = SystemAPI.GetSingleton<WorldClock>().totalWorldSeconds;
        // Threat and personality buffers belong to the crew, not the wagons this loop iterates: read-only lookups.
        BufferLookup<ThreatEntry> threatLookup = SystemAPI.GetBufferLookup<ThreatEntry>(true);
        BufferLookup<PersonalityAttributes> personalityLookup = SystemAPI.GetBufferLookup<PersonalityAttributes>(true);
        BufferLookup<CaravanStopBay> bayLookup = SystemAPI.GetBufferLookup<CaravanStopBay>(false);
        NativeList<WagonToStop> wagonsToStop = new NativeList<WagonToStop>(4, Allocator.Temp);
        bool waitedForJobs = false;
        bool playerCanBeHunted = false;
        float3 playerPosition = float3.zero;
        Entity playerEntity = Entity.Null;
        if (SystemAPI.TryGetSingletonEntity<Player>(out playerEntity))
            playerCanBeHunted = !SystemAPI.HasComponent<Dead>(playerEntity) || !SystemAPI.IsComponentEnabled<Dead>(playerEntity);
        ComponentLookup<LocalTransform> transformLookup = SystemAPI.GetComponentLookup<LocalTransform>(true);

        foreach ((RefRW<TravellingCaravan> travellingCaravan, RefRO<Health> health, DynamicBuffer<CaravanCrewSlot> crewSlots,
                     RefRO<LocalTransform> caravanTransform, Entity caravanEntity)
                 in SystemAPI.Query<RefRW<TravellingCaravan>, RefRO<Health>, DynamicBuffer<CaravanCrewSlot>, RefRO<LocalTransform>>()
                     .WithEntityAccess())
        {
            ref TravellingCaravan wagon = ref travellingCaravan.ValueRW;
            if (wagon.phase == TravellingCaravanPhase.Abandoned) continue;

            int healthAmount = health.ValueRO.healthAmount;
            bool wagonWasHit = healthAmount < wagon.lastSeenHealthAmount;
            wagon.lastSeenHealthAmount = healthAmount;

            int livingCrew = 0;
            Entity driverEntity = Entity.Null;
            for (int slotIndex = 0; slotIndex < crewSlots.Length; slotIndex++)
            {
                if (crewSlots[slotIndex].isDead) continue;
                livingCrew++;
                if (crewSlots[slotIndex].isDriver) driverEntity = crewSlots[slotIndex].unit;
            }

            bool isOnTheRoad = wagon.phase == TravellingCaravanPhase.Travelling || wagon.phase == TravellingCaravanPhase.Fleeing
                || wagon.phase == TravellingCaravanPhase.Hunting;
            bool isWrecked = healthAmount <= 0;
            if (isWrecked || (livingCrew == 0 && wagon.phase != TravellingCaravanPhase.Parked && wagon.phase != TravellingCaravanPhase.Boarding))
            {
                // Parked and Boarding wagons with no crew are abandoned by the itinerary, which also frees their bay.
                if (isOnTheRoad) wagonsToStop.Add(new WagonToStop { caravan = caravanEntity });
                ReleaseBay(ref bayLookup, wagon.destinationZone, wagon.destinationBayIndex, caravanEntity);
                ReleaseBay(ref bayLookup, wagon.occupiedZone, wagon.occupiedBayIndex, caravanEntity);
                wagon.destinationZone = Entity.Null;
                wagon.occupiedZone = Entity.Null;
                wagon.phase = TravellingCaravanPhase.Abandoned;
                wagon.phaseStartedWorldSeconds = nowWorldSeconds;
                continue;
            }

            bool onlyWatchesTheWagon = wagon.phase == TravellingCaravanPhase.Parked || wagon.phase == TravellingCaravanPhase.Boarding;
            if (onlyWatchesTheWagon) continue;

            // The crew's threat lists are written by the damage jobs: wait for them only on a frame a wagon is out on the road.
            if (!waitedForJobs)
            {
                state.CompleteDependency();
                waitedForJobs = true;
                if (playerCanBeHunted && transformLookup.TryGetComponent(playerEntity, out LocalTransform playerTransform))
                    playerPosition = playerTransform.Position;
                else
                    playerCanBeHunted = false;
            }

            bool huntsThePlayer = wagon.crewKind == CaravanCrewKind.Bandit && playerCanBeHunted && !wagon.isOnUnloadedTile;
            float metresToPlayer = huntsThePlayer ? math.distance(caravanTransform.ValueRO.Position.xz, playerPosition.xz) : float.MaxValue;

            bool crewAreUnderAttack = false;
            for (int slotIndex = 0; slotIndex < crewSlots.Length; slotIndex++)
            {
                CaravanCrewSlot crewSlot = crewSlots[slotIndex];
                if (crewSlot.isDead || crewSlot.unit == Entity.Null || !threatLookup.HasBuffer(crewSlot.unit)) continue;
                if (threatLookup[crewSlot.unit].Length > 0) crewAreUnderAttack = true;
            }
            // Bandits who have jumped down stay down while the player is still about.
            bool banditsStillSeeThePlayer = wagon.phase == TravellingCaravanPhase.Defending && metresToPlayer < settings.banditSpotsPlayerMetres;
            if (wagonWasHit || crewAreUnderAttack || banditsStillSeeThePlayer) wagon.lastHurtWorldSeconds = nowWorldSeconds;
            bool hasCalmedDown = nowWorldSeconds - wagon.lastHurtWorldSeconds >= settings.calmAfterAttackSeconds;

            switch (wagon.phase)
            {
                case TravellingCaravanPhase.Travelling:
                {
                    if (metresToPlayer < settings.banditSpotsPlayerMetres)
                    {
                        wagon.huntPosition = playerPosition;
                        wagon.phase = TravellingCaravanPhase.Hunting;
                        wagon.phaseStartedWorldSeconds = nowWorldSeconds;
                        break;
                    }
                    if (!wagonWasHit && !crewAreUnderAttack) break;
                    if (wagon.crewKind == CaravanCrewKind.Bandit
                        || BraveryOf(ref personalityLookup, driverEntity) >= settings.braveryToStandAndFight)
                    {
                        wagonsToStop.Add(new WagonToStop { caravan = caravanEntity });
                        wagon.phase = TravellingCaravanPhase.Defending;
                    }
                    else if (wagon.random.NextFloat() < settings.abandonChanceWhenFrightened)
                    {
                        // The crew jump down and run with their own AI; the wagon is left whole (owner answer 3).
                        wagonsToStop.Add(new WagonToStop { caravan = caravanEntity });
                        ReleaseBay(ref bayLookup, wagon.destinationZone, wagon.destinationBayIndex, caravanEntity);
                        wagon.destinationZone = Entity.Null;
                        wagon.phase = TravellingCaravanPhase.Abandoned;
                    }
                    else
                    {
                        wagon.phase = TravellingCaravanPhase.Fleeing;
                    }
                    wagon.phaseStartedWorldSeconds = nowWorldSeconds;
                    break;
                }

                case TravellingCaravanPhase.Hunting:
                {
                    wagon.huntPosition = playerPosition;
                    if (metresToPlayer <= settings.banditDismountMetres)
                    {
                        wagonsToStop.Add(new WagonToStop { caravan = caravanEntity });
                        wagon.lastHurtWorldSeconds = nowWorldSeconds;
                        wagon.phase = TravellingCaravanPhase.Defending;
                        wagon.phaseStartedWorldSeconds = nowWorldSeconds;
                    }
                    else if (metresToPlayer > settings.banditGivesUpMetres)
                    {
                        // The route is still on the wagon: it drives back to the road and carries on.
                        wagon.phase = TravellingCaravanPhase.Travelling;
                        wagon.phaseStartedWorldSeconds = nowWorldSeconds;
                    }
                    break;
                }

                case TravellingCaravanPhase.Fleeing:
                {
                    if (!hasCalmedDown) break;
                    wagon.phase = TravellingCaravanPhase.Travelling;
                    wagon.phaseStartedWorldSeconds = nowWorldSeconds;
                    break;
                }

                case TravellingCaravanPhase.Defending:
                {
                    if (!hasCalmedDown) break;
                    // The route is still on the wagon: boarding again picks it up where it stopped.
                    wagon.phase = TravellingCaravanPhase.Boarding;
                    wagon.phaseStartedWorldSeconds = nowWorldSeconds;
                    break;
                }
            }
        }

        // Applied after the loop: the query above iterates the wagons these bits belong to.
        for (int stopIndex = 0; stopIndex < wagonsToStop.Length; stopIndex++)
        {
            Entity caravanEntity = wagonsToStop[stopIndex].caravan;
            SystemAPI.SetComponent(caravanEntity, new CaravanDriving { driver = Entity.Null });
            SystemAPI.SetComponentEnabled<CaravanDriving>(caravanEntity, false);
            SystemAPI.SetComponentEnabled<CaravanParked>(caravanEntity, true);

            CaravanDriveState driveState = SystemAPI.GetComponent<CaravanDriveState>(caravanEntity);
            driveState.forwardSpeed = 0f;
            driveState.headingTurnVelocity = 0f;
            driveState.yawRateDegrees = 0f;
            driveState.steerInput = 0f;
            SystemAPI.SetComponent(caravanEntity, driveState);
        }
        wagonsToStop.Dispose();
    }

    // A driver with no personality (or none left alive to ask) is treated as timid: the wagon runs.
    private static float BraveryOf(ref BufferLookup<PersonalityAttributes> personalityLookup, Entity driverEntity)
    {
        if (driverEntity == Entity.Null || !personalityLookup.HasBuffer(driverEntity)) return 0f;
        DynamicBuffer<PersonalityAttributes> personality = personalityLookup[driverEntity];
        for (int attributeIndex = 0; attributeIndex < personality.Length; attributeIndex++)
        {
            if (personality[attributeIndex].personality == PersonalityTypes.Bravery) return personality[attributeIndex].value;
        }
        return 0f;
    }

    private static void ReleaseBay(ref BufferLookup<CaravanStopBay> bayLookup, Entity zoneEntity, int bayIndex, Entity caravanEntity)
    {
        if (zoneEntity == Entity.Null || !bayLookup.HasBuffer(zoneEntity)) return;
        DynamicBuffer<CaravanStopBay> bays = bayLookup[zoneEntity];
        if (bayIndex < 0 || bayIndex >= bays.Length || bays[bayIndex].occupant != caravanEntity) return;
        CaravanStopBay bay = bays[bayIndex];
        bay.occupant = Entity.Null;
        bays[bayIndex] = bay;
    }
}
