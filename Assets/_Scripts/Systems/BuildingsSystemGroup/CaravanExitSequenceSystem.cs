using Unity.Burst;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

// Plays finished summons out of the caravan as an exit line (Caravan_System.md §4, OS-D24, which supersedes CV-Q3):
// units raised in a row leave back to back, one every EXIT_SPACING_SECONDS, and the doors stay open while any unit
// is in the line. A smoke burst keeps its shake, burst and smoke, but its linger no longer blocks the next unit.
[BurstCompile]
[UpdateInGroup(typeof(BuildingsSystemGroup))]
[UpdateAfter(typeof(WorkstationSummonSystem))]
public partial struct CaravanExitSequenceSystem : ISystem
{

    [BurstCompile]
    public void OnUpdate(ref SystemState state)
    {
        float deltaTime = SystemAPI.Time.DeltaTime;
        if (SystemAPI.QueryBuilder().WithAll<CaravanExitLine>().Build().IsEmpty) return;
        // Main-thread lookup reads/writes on other entities wait for nothing on their own (Gotchas.md).
        state.CompleteDependency();

        foreach ((RefRW<CaravanExitLine> exitLine, DynamicBuffer<CaravanExitLineEntry> lineEntries,
                     DynamicBuffer<CaravanSummonExitDoor> exitDoors, RefRW<CaravanShake> caravanShake,
                     RefRW<CaravanPresentationEvents> presentationEvents, RefRO<CaravanExitTuning> exitTuning,
                     DynamicBuffer<PendingMinionSpawn> pendingSpawns, Entity caravanEntity)
                 in SystemAPI.Query<RefRW<CaravanExitLine>, DynamicBuffer<CaravanExitLineEntry>, DynamicBuffer<CaravanSummonExitDoor>,
                     RefRW<CaravanShake>, RefRW<CaravanPresentationEvents>, RefRO<CaravanExitTuning>,
                     DynamicBuffer<PendingMinionSpawn>>()
                     .WithEntityAccess())
        {
            CaravanExitLine line = exitLine.ValueRO;
            bool busy = lineEntries.Length > 0 || line.doorsHeldOpenSecondsRemaining > 0f;

            if (!busy)
            {
                if (line.ownsExitDoors)
                {
                    OverrideExitDoors(ref state, exitDoors, DoorOverride.None);
                    line.ownsExitDoors = false;
                    line.nextLandingSlotIndex = 0;
                    line.secondsUntilNextRelease = 0f;
                    exitLine.ValueRW = line;
                }
                continue;
            }

            line.secondsUntilNextRelease = math.max(0f, line.secondsUntilNextRelease - deltaTime);
            line.doorsHeldOpenSecondsRemaining = math.max(0f, line.doorsHeldOpenSecondsRemaining - deltaTime);
            CaravanExitTuning tuning = exitTuning.ValueRO;
            LocalTransform caravanPose = SystemAPI.GetComponent<LocalTransform>(caravanEntity);
            Caravan caravan = SystemAPI.GetComponent<Caravan>(caravanEntity);
            DoorOverride wantedOverride = DoorOverride.HoldOpen;

            if (lineEntries.Length > 0 && line.secondsUntilNextRelease <= 0f)
            {
                CaravanExitLineEntry head = lineEntries[0];
                float3 sideways = new float3(LandingSideOffsetMetres(line.nextLandingSlotIndex), 0f, 0f);
                bool releaseHead = false;

                if (head.style == CaravanExitStyle.WalkOutAndHop)
                {
                    // The unit does not wait for the doors; they swing open while it walks to the tailgate.
                    float3 interiorPoint = caravanPose.TransformPoint(caravan.interiorStartLocalOffset);
                    pendingSpawns.Add(new PendingMinionSpawn
                    {
                        unitType = head.unitType,
                        position = interiorPoint,
                        walksOutOfCaravan = true,
                        caravanExitWalker = new CaravanExitWalker
                        {
                            interiorPoint = interiorPoint,
                            tailgatePoint = caravanPose.TransformPoint(caravan.tailgateEdgeLocalOffset + sideways),
                            landingPoint = caravanPose.TransformPoint(caravan.hopLandingLocalOffset + sideways),
                            walkOutSeconds = tuning.walkOutSeconds,
                            hopSeconds = tuning.hopSeconds,
                            hopArcHeight = tuning.hopArcHeight,
                        },
                    });
                    line.doorsHeldOpenSecondsRemaining = math.max(line.doorsHeldOpenSecondsRemaining,
                        tuning.walkOutSeconds + tuning.hopSeconds + ConstGameData.Caravan.WALK_OUT_SETTLE_SECONDS);
                    releaseHead = true;
                }
                else
                {
                    float previousSeconds;
                    float elapsedSeconds;
                    bool startedThisFrame = !head.started;
                    if (startedThisFrame)
                    {
                        head.started = true;
                        head.elapsedSeconds = 0f;
                        head.doorsWereShutAtStart = !line.ownsExitDoors && AllExitDoorsAre(ref state, exitDoors, DoorPhase.Closed);
                        caravanShake.ValueRW = new CaravanShake { remainingSeconds = tuning.shakeBeforeBurstSeconds, amplitude = tuning.shakeBeforeBurstAmplitude, kind = CaravanShakeKind.BuildUp };
                        previousSeconds = 0f;
                        elapsedSeconds = 0f;
                    }
                    else
                    {
                        previousSeconds = head.elapsedSeconds;
                        elapsedSeconds = previousSeconds + deltaTime;
                    }

                    float burstAtSeconds = tuning.shakeBeforeBurstSeconds;
                    float revealAtSeconds = burstAtSeconds + tuning.smokeCoverDelaySeconds;

                    if (Crossed(previousSeconds, elapsedSeconds, burstAtSeconds) || (startedThisFrame && burstAtSeconds <= 0f))
                    {
                        if (head.doorsWereShutAtStart)
                        {
                            for (int doorIndex = 0; doorIndex < exitDoors.Length; doorIndex++)
                                if (SystemAPI.HasComponent<Door>(exitDoors[doorIndex].door))
                                    SystemAPI.GetComponentRW<Door>(exitDoors[doorIndex].door).ValueRW.burstRequested = true;
                        }
                        caravanShake.ValueRW = new CaravanShake { remainingSeconds = tuning.burstShakeSeconds, amplitude = tuning.burstShakeAmplitude, kind = CaravanShakeKind.Burst };
                        presentationEvents.ValueRW.smokeBurstCount++;
                    }

                    if (elapsedSeconds >= revealAtSeconds)
                    {
                        pendingSpawns.Add(new PendingMinionSpawn
                        {
                            unitType = head.unitType,
                            position = caravanPose.TransformPoint(caravan.smokeBurstSpawnLocalOffset + sideways),
                        });
                        line.doorsHeldOpenSecondsRemaining = math.max(line.doorsHeldOpenSecondsRemaining, tuning.smokeLingerSeconds);
                        releaseHead = true;
                    }
                    else
                    {
                        head.elapsedSeconds = elapsedSeconds;
                        DynamicBuffer<CaravanExitLineEntry> writableEntries = lineEntries;
                        writableEntries[0] = head;
                        if (head.doorsWereShutAtStart && elapsedSeconds < burstAtSeconds)
                            wantedOverride = DoorOverride.HoldShut;
                    }
                }

                if (releaseHead)
                {
                    line.secondsUntilNextRelease = ConstGameData.Caravan.EXIT_SPACING_SECONDS;
                    line.nextLandingSlotIndex = (line.nextLandingSlotIndex + 1) % ConstGameData.Caravan.EXIT_LANDING_SLOT_COUNT;
                    DynamicBuffer<CaravanExitLineEntry> writableEntries = lineEntries;
                    writableEntries.RemoveAt(0);
                }
            }

            OverrideExitDoors(ref state, exitDoors, wantedOverride);
            line.ownsExitDoors = true;
            exitLine.ValueRW = line;
        }
    }

    // Slot 0 is the centre; then +0.8, -0.8, +1.6 ... so back-to-back units do not land on one spot.
    public static float LandingSideOffsetMetres(int landingSlotIndex)
    {
        if (landingSlotIndex <= 0) return 0f;
        float magnitude = ((landingSlotIndex + 1) / 2) * ConstGameData.Caravan.EXIT_LANDING_SLOT_SPACING_METRES;
        return landingSlotIndex % 2 == 1 ? magnitude : -magnitude;
    }

    // While set, this beats the doors' zones; None hands them back.
    private void OverrideExitDoors(ref SystemState state, DynamicBuffer<CaravanSummonExitDoor> exitDoors, DoorOverride doorOverride)
    {
        for (int doorIndex = 0; doorIndex < exitDoors.Length; doorIndex++)
        {
            Entity doorEntity = exitDoors[doorIndex].door;
            if (SystemAPI.HasComponent<Door>(doorEntity))
                SystemAPI.GetComponentRW<Door>(doorEntity).ValueRW.scriptOverride = doorOverride;
        }
    }

    // True with no exit doors authored, so a caravan without doors still summons.
    private bool AllExitDoorsAre(ref SystemState state, DynamicBuffer<CaravanSummonExitDoor> exitDoors, DoorPhase phase)
    {
        for (int doorIndex = 0; doorIndex < exitDoors.Length; doorIndex++)
        {
            Entity doorEntity = exitDoors[doorIndex].door;
            if (SystemAPI.HasComponent<Door>(doorEntity) && SystemAPI.GetComponent<Door>(doorEntity).phase != phase) return false;
        }
        return true;
    }

    private static bool Crossed(float previousSeconds, float elapsedSeconds, float markSeconds)
    {
        return previousSeconds < markSeconds && elapsedSeconds >= markSeconds;
    }
}
