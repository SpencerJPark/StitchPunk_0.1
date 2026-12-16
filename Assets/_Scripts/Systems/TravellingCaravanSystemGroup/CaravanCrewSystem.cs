using DotsMovementToolkit;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Rendering;
using Unity.Transforms;

// The people of an NPC caravan (TravellingCaravans_System.md NC-D6): spawns their bodies, walks them to the wagon when
// it is about to leave, seats them (driver on the seat, passengers hidden inside), and puts them back on the ground when
// it parks. A seated body has its brain off and is pinned out of the simulation tiers.
[BurstCompile]
[UpdateInGroup(typeof(TravellingCaravanSystemGroup), OrderFirst = true)]
public partial struct CaravanCrewSystem : ISystem
{

    private enum CrewWorkKind : byte { Spawn, CallAboard, Seat, StepOut }

    private struct CrewWork
    {
        public Entity caravan;
        public int slotIndex;
        public CrewWorkKind kind;
    }

    private float secondsUntilDeathCheck;

    [BurstCompile]
    public void OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<TravellingCaravan>();
        state.RequireForUpdate<UnitDataLibrary>();
        state.RequireForUpdate<WorldClock>();
    }

    [BurstCompile]
    public void OnUpdate(ref SystemState state)
    {
        double nowWorldSeconds = SystemAPI.GetSingleton<WorldClock>().totalWorldSeconds;
        secondsUntilDeathCheck -= SystemAPI.Time.DeltaTime;
        bool checkDeathsNow = secondsUntilDeathCheck <= 0f;
        if (checkDeathsNow) secondsUntilDeathCheck = ConstGameData.Caravan.CREW_DEATH_CHECK_INTERVAL_SECONDS;

        // First pass reads only the wagons' own data, so a frame with nothing to do never waits on a job.
        NativeList<CrewWork> crewWork = new NativeList<CrewWork>(8, Allocator.Temp);
        bool anyWagonBoarding = false;
        foreach ((RefRO<TravellingCaravan> travellingCaravan, DynamicBuffer<CaravanCrewSlot> crewSlots, Entity caravanEntity)
                 in SystemAPI.Query<RefRO<TravellingCaravan>, DynamicBuffer<CaravanCrewSlot>>().WithEntityAccess())
        {
            TravellingCaravanPhase phase = travellingCaravan.ValueRO.phase;
            bool crewBelongOnTheGround = phase == TravellingCaravanPhase.Parked || phase == TravellingCaravanPhase.Defending
                || phase == TravellingCaravanPhase.Abandoned;
            if (phase == TravellingCaravanPhase.Boarding) anyWagonBoarding = true;

            for (int slotIndex = 0; slotIndex < crewSlots.Length; slotIndex++)
            {
                CaravanCrewSlot crewSlot = crewSlots[slotIndex];
                if (crewSlot.isDead) continue;
                if (crewSlot.unit == Entity.Null)
                {
                    if (phase != TravellingCaravanPhase.Abandoned)
                        crewWork.Add(new CrewWork { caravan = caravanEntity, slotIndex = slotIndex, kind = CrewWorkKind.Spawn });
                    continue;
                }
                if (crewBelongOnTheGround && (crewSlot.isAboard || crewSlot.isWalkingToBoard))
                    crewWork.Add(new CrewWork { caravan = caravanEntity, slotIndex = slotIndex, kind = CrewWorkKind.StepOut });
                else if (phase == TravellingCaravanPhase.Boarding && !crewSlot.isAboard && travellingCaravan.ValueRO.isOnUnloadedTile)
                    // Nobody can walk where no ground is loaded, and nobody is there to see them not walk.
                    crewWork.Add(new CrewWork { caravan = caravanEntity, slotIndex = slotIndex, kind = CrewWorkKind.Seat });
                else if (phase == TravellingCaravanPhase.Boarding && !crewSlot.isAboard && !crewSlot.isWalkingToBoard)
                    crewWork.Add(new CrewWork { caravan = caravanEntity, slotIndex = slotIndex, kind = CrewWorkKind.CallAboard });
            }
        }

        if (crewWork.IsEmpty && !anyWagonBoarding && !checkDeathsNow)
        {
            crewWork.Dispose();
            return;
        }

        // Everything below reads and writes the crew bodies, which are other entities (Gotchas.md).
        state.CompleteDependency();

        if (checkDeathsNow) MarkDeadCrew(ref state);
        float vehicleZoomScale = SystemAPI.TryGetSingleton(out StrategicSizeScales sizeScales) ? sizeScales.vehicleScale : 1f;
        if (anyWagonBoarding) QueueCrewWhoReachedTheWagon(ref state, ref crewWork, nowWorldSeconds, vehicleZoomScale);

        for (int workIndex = 0; workIndex < crewWork.Length; workIndex++)
        {
            CrewWork work = crewWork[workIndex];
            switch (work.kind)
            {
                case CrewWorkKind.Spawn: SpawnCrewBody(ref state, work, vehicleZoomScale); break;
                case CrewWorkKind.CallAboard: CallAboard(ref state, work, vehicleZoomScale); break;
                case CrewWorkKind.Seat: Seat(ref state, work); break;
                case CrewWorkKind.StepOut: StepOut(ref state, work, vehicleZoomScale); break;
            }
        }
        crewWork.Dispose();
    }

    // A crew member is seated once it stands at the board point, or once the wagon has waited long enough.
    private void QueueCrewWhoReachedTheWagon(ref SystemState state, ref NativeList<CrewWork> crewWork, double nowWorldSeconds, float vehicleZoomScale)
    {
        foreach ((RefRO<TravellingCaravan> travellingCaravan, RefRO<Caravan> caravan, RefRO<LocalTransform> caravanTransform,
                     DynamicBuffer<CaravanCrewSlot> crewSlots, Entity caravanEntity)
                 in SystemAPI.Query<RefRO<TravellingCaravan>, RefRO<Caravan>, RefRO<LocalTransform>, DynamicBuffer<CaravanCrewSlot>>()
                     .WithEntityAccess())
        {
            if (travellingCaravan.ValueRO.phase != TravellingCaravanPhase.Boarding) continue;
            bool waitedTooLong = nowWorldSeconds - travellingCaravan.ValueRO.phaseStartedWorldSeconds > ConstGameData.Caravan.CREW_BOARD_TIMEOUT_SECONDS;
            float3 boardPoint = caravanTransform.ValueRO.TransformPoint(caravan.ValueRO.boardPointLocalOffset * vehicleZoomScale);

            for (int slotIndex = 0; slotIndex < crewSlots.Length; slotIndex++)
            {
                CaravanCrewSlot crewSlot = crewSlots[slotIndex];
                if (crewSlot.isDead || !crewSlot.isWalkingToBoard || !SystemAPI.HasComponent<LocalTransform>(crewSlot.unit)) continue;
                float distanceToBoardPoint = math.distance(SystemAPI.GetComponent<LocalTransform>(crewSlot.unit).Position.xz, boardPoint.xz);
                if (distanceToBoardPoint <= ConstGameData.Caravan.CREW_BOARD_REACH_METRES || waitedTooLong)
                    crewWork.Add(new CrewWork { caravan = caravanEntity, slotIndex = slotIndex, kind = CrewWorkKind.Seat });
            }
        }
    }

    private void MarkDeadCrew(ref SystemState state)
    {
        foreach ((DynamicBuffer<CaravanCrewSlot> crewSlotBuffer, RefRW<CaravanDriving> caravanDriving)
                 in SystemAPI.Query<DynamicBuffer<CaravanCrewSlot>, RefRW<CaravanDriving>>()
                     .WithAll<TravellingCaravan>()
                     .WithOptions(EntityQueryOptions.IgnoreComponentEnabledState))
        {
            // A foreach variable cannot be written through; a copy of the handle can.
            DynamicBuffer<CaravanCrewSlot> crewSlots = crewSlotBuffer;
            bool driverDied = false;
            for (int slotIndex = 0; slotIndex < crewSlots.Length; slotIndex++)
            {
                CaravanCrewSlot crewSlot = crewSlots[slotIndex];
                if (crewSlot.isDead || crewSlot.unit == Entity.Null) continue;
                bool bodyGone = !SystemAPI.Exists(crewSlot.unit) || !SystemAPI.HasComponent<Dead>(crewSlot.unit);
                if (!bodyGone && !SystemAPI.IsComponentEnabled<Dead>(crewSlot.unit)) continue;

                // A driver who dies on the seat falls at true size, not the size the zoomed-out view gave it.
                if (!bodyGone && SystemAPI.HasComponent<LocalTransform>(crewSlot.unit))
                    SystemAPI.GetComponentRW<LocalTransform>(crewSlot.unit).ValueRW.Scale = 1f;
                driverDied |= crewSlot.isDriver;
                crewSlot.isDead = true;
                crewSlot.isAboard = false;
                crewSlot.isWalkingToBoard = false;
                crewSlot.isDriver = false;
                crewSlot.unit = Entity.Null;
                crewSlots[slotIndex] = crewSlot;
            }
            if (!driverDied) continue;

            // The reins pass to the next living crew member; with none left the itinerary abandons the wagon.
            caravanDriving.ValueRW.driver = Entity.Null;
            for (int slotIndex = 0; slotIndex < crewSlots.Length; slotIndex++)
            {
                CaravanCrewSlot crewSlot = crewSlots[slotIndex];
                if (crewSlot.isDead || crewSlot.unit == Entity.Null) continue;
                crewSlot.isDriver = true;
                crewSlots[slotIndex] = crewSlot;
                if (SystemAPI.HasComponent<CaravanCrewMember>(crewSlot.unit))
                {
                    RefRW<CaravanCrewMember> crewMember = SystemAPI.GetComponentRW<CaravanCrewMember>(crewSlot.unit);
                    crewMember.ValueRW.isDriver = true;
                }
                if (crewSlot.isAboard)
                {
                    caravanDriving.ValueRW.driver = crewSlot.unit;
                    SetRendering(ref state, crewSlot.unit, true);
                }
                break;
            }
        }
    }

    private void SpawnCrewBody(ref SystemState state, CrewWork work, float vehicleZoomScale)
    {
        TravellingCaravan travellingCaravan = SystemAPI.GetComponent<TravellingCaravan>(work.caravan);
        Entity bodyPrefab = Entity.Null;
        DynamicBuffer<UnitPrefabEntry> unitPrefabs = SystemAPI.GetBuffer<UnitPrefabEntry>(SystemAPI.GetSingletonEntity<UnitDataLibrary>());
        for (int prefabIndex = 0; prefabIndex < unitPrefabs.Length; prefabIndex++)
        {
            if (unitPrefabs[prefabIndex].unitType == travellingCaravan.crewUnitType) bodyPrefab = unitPrefabs[prefabIndex].bodyPrefab;
        }
        if (bodyPrefab == Entity.Null) return;

        if (travellingCaravan.nameSeed == 0u)
        {
            travellingCaravan.nameSeed = math.max(1u, math.hash(new int3(work.caravan.Index, work.caravan.Version, (int)SystemAPI.Time.ElapsedTime)));
            SystemAPI.SetComponent(work.caravan, travellingCaravan);
        }

        float3 standPoint = CrewStandPoint(ref state, work.caravan, work.slotIndex, vehicleZoomScale);

        Entity crewBody = state.EntityManager.Instantiate(bodyPrefab);
        LocalTransform bodyTransform = state.EntityManager.GetComponentData<LocalTransform>(crewBody);
        bodyTransform.Position = standPoint;
        state.EntityManager.SetComponentData(crewBody, bodyTransform);
        // No PoolOwner: UnitPoolReturnSystem puts any pooled unit over 200 m from the player to sleep and hands its body
        // to the next spawner, and a crew crosses the whole country. A dead crew member is destroyed instead.
        state.EntityManager.SetComponentEnabled<NewlySpawned>(crewBody, true);
        state.EntityManager.SetComponentEnabled<ActionRequest>(crewBody, true);

        // Structural changes above invalidate the buffer handle: fetch it again.
        DynamicBuffer<CaravanCrewSlot> crewSlots = state.EntityManager.GetBuffer<CaravanCrewSlot>(work.caravan);
        CaravanCrewSlot crewSlot = crewSlots[work.slotIndex];
        crewSlot.unit = crewBody;
        crewSlots[work.slotIndex] = crewSlot;

        state.EntityManager.AddComponentData(crewBody, new CaravanCrewMember { caravan = work.caravan, isDriver = crewSlot.isDriver });
        state.EntityManager.SetComponentEnabled<CaravanCrewMember>(crewBody, false);
        // No StrategicSizeTag + PostTransformMatrix: 80 bytes on the root puts a citizen over UnitEntityLayoutRatchet's
        // limit. CaravanDriveSystem scales the seated driver's LocalTransform instead, and StepOut puts it back (NC-D4).
    }

    private void CallAboard(ref SystemState state, CrewWork work, float vehicleZoomScale)
    {
        DynamicBuffer<CaravanCrewSlot> crewSlots = state.EntityManager.GetBuffer<CaravanCrewSlot>(work.caravan);
        CaravanCrewSlot crewSlot = crewSlots[work.slotIndex];
        Entity crewBody = crewSlot.unit;
        if (!state.EntityManager.Exists(crewBody)) return;
        crewSlot.isWalkingToBoard = true;
        crewSlots[work.slotIndex] = crewSlot;
        WakeFromTheAbstractTier(ref state, crewBody);

        LocalTransform caravanTransform = state.EntityManager.GetComponentData<LocalTransform>(work.caravan);
        float3 boardPoint = caravanTransform.TransformPoint(
            state.EntityManager.GetComponentData<Caravan>(work.caravan).boardPointLocalOffset * vehicleZoomScale);

        // Brain off and out of the tiers before the walk, so nothing re-plans the body on the way.
        if (state.EntityManager.HasComponent<UtilityBrain>(crewBody)) state.EntityManager.SetComponentEnabled<UtilityBrain>(crewBody, false);
        if (state.EntityManager.HasComponent<CrowdAgent>(crewBody)) state.EntityManager.SetComponentEnabled<CrowdAgent>(crewBody, false);
        if (state.EntityManager.HasComponent<ActionInterruptRequest>(crewBody))
            state.EntityManager.SetComponentEnabled<ActionInterruptRequest>(crewBody, true);
        if (state.EntityManager.HasComponent<PathRequest>(crewBody))
        {
            state.EntityManager.SetComponentData(crewBody, new PathRequest
            {
                targetPosition = boardPoint,
                requestedMode = PathfindingMode.AStar,
                stoppingDistance = 0.5f,
            });
            state.EntityManager.SetComponentEnabled<PathRequest>(crewBody, true);
        }
        if (!state.EntityManager.HasComponent<PinnedActive>(crewBody)) state.EntityManager.AddComponent<PinnedActive>(crewBody);
    }

    private void Seat(ref SystemState state, CrewWork work)
    {
        DynamicBuffer<CaravanCrewSlot> crewSlots = state.EntityManager.GetBuffer<CaravanCrewSlot>(work.caravan);
        CaravanCrewSlot crewSlot = crewSlots[work.slotIndex];
        Entity crewBody = crewSlot.unit;
        if (!state.EntityManager.Exists(crewBody)) return;
        crewSlot.isWalkingToBoard = false;
        crewSlot.isAboard = true;
        crewSlots[work.slotIndex] = crewSlot;

        WakeFromTheAbstractTier(ref state, crewBody);
        state.EntityManager.SetComponentEnabled<CaravanCrewMember>(crewBody, true);
        if (state.EntityManager.HasComponent<PathRequest>(crewBody)) state.EntityManager.SetComponentEnabled<PathRequest>(crewBody, false);
        // Seated without having been called (an unloaded tile): the same brain-off, out-of-the-tiers state a called walker has.
        if (state.EntityManager.HasComponent<UtilityBrain>(crewBody)) state.EntityManager.SetComponentEnabled<UtilityBrain>(crewBody, false);
        if (state.EntityManager.HasComponent<CrowdAgent>(crewBody)) state.EntityManager.SetComponentEnabled<CrowdAgent>(crewBody, false);
        if (!state.EntityManager.HasComponent<PinnedActive>(crewBody)) state.EntityManager.AddComponent<PinnedActive>(crewBody);
        if (!crewSlot.isDriver) SetRendering(ref state, crewBody, false);
    }

    private void StepOut(ref SystemState state, CrewWork work, float vehicleZoomScale)
    {
        DynamicBuffer<CaravanCrewSlot> crewSlots = state.EntityManager.GetBuffer<CaravanCrewSlot>(work.caravan);
        CaravanCrewSlot crewSlot = crewSlots[work.slotIndex];
        Entity crewBody = crewSlot.unit;
        bool wasAboard = crewSlot.isAboard;
        crewSlot.isAboard = false;
        crewSlot.isWalkingToBoard = false;
        crewSlots[work.slotIndex] = crewSlot;
        if (!state.EntityManager.Exists(crewBody)) return;

        if (wasAboard)
        {
            float3 standPoint = CrewStandPoint(ref state, work.caravan, work.slotIndex, vehicleZoomScale);
            LocalTransform bodyTransform = state.EntityManager.GetComponentData<LocalTransform>(crewBody);
            bodyTransform.Position = standPoint;
            // Back to true size: the seat scaled the body with the wagon in the zoomed-out view.
            bodyTransform.Scale = 1f;
            state.EntityManager.SetComponentData(crewBody, bodyTransform);
            // The mover would otherwise walk the body back to wherever it last aimed before boarding.
            if (state.EntityManager.HasComponent<Movement>(crewBody))
            {
                Movement movement = state.EntityManager.GetComponentData<Movement>(crewBody);
                movement.targetPosition = standPoint;
                state.EntityManager.SetComponentData(crewBody, movement);
            }
            SetRendering(ref state, crewBody, true);
        }

        WakeFromTheAbstractTier(ref state, crewBody);
        state.EntityManager.SetComponentEnabled<CaravanCrewMember>(crewBody, false);
        if (state.EntityManager.HasComponent<PathRequest>(crewBody)) state.EntityManager.SetComponentEnabled<PathRequest>(crewBody, false);
        if (state.EntityManager.HasComponent<UtilityBrain>(crewBody)) state.EntityManager.SetComponentEnabled<UtilityBrain>(crewBody, true);
        if (state.EntityManager.HasComponent<PinnedActive>(crewBody)) state.EntityManager.RemoveComponent<PinnedActive>(crewBody);
    }

    // A body spawned where no tile was loaded went abstract (movement, gravity and brain off) before the wagon pinned it,
    // and a pinned body is never brought back by AbstractTransitionSystem: it would stand where it stepped out for good.
    private void WakeFromTheAbstractTier(ref SystemState state, Entity crewBody)
    {
        if (!state.EntityManager.HasComponent<AbstractSimulation>(crewBody) || !state.EntityManager.IsComponentEnabled<AbstractSimulation>(crewBody)) return;
        state.EntityManager.SetComponentEnabled<AbstractSimulation>(crewBody, false);
        if (state.EntityManager.HasComponent<Movement>(crewBody)) state.EntityManager.SetComponentEnabled<Movement>(crewBody, true);
        if (state.EntityManager.HasComponent<Gravity>(crewBody)) state.EntityManager.SetComponentEnabled<Gravity>(crewBody, true);
    }

    // Crew stand in a row beside the driver's side, back from the board point. Scaled with the wagon in the zoomed-out view so they never appear inside it.
    private float3 CrewStandPoint(ref SystemState state, Entity caravanEntity, int slotIndex, float vehicleZoomScale)
    {
        LocalTransform caravanTransform = state.EntityManager.GetComponentData<LocalTransform>(caravanEntity);
        float3 boardPointLocalOffset = state.EntityManager.GetComponentData<Caravan>(caravanEntity).boardPointLocalOffset;
        float3 standLocalOffset = boardPointLocalOffset * vehicleZoomScale - new float3(0f, 0f, ConstGameData.Caravan.CREW_SPACING_METRES * slotIndex);
        // Yaw only: the wagon body is tilted on a slope, the ground beside it is not the wagon's plane.
        float3 bodyForward = math.rotate(caravanTransform.Rotation, new float3(0f, 0f, 1f));
        quaternion yawRotation = quaternion.RotateY(math.radians(CaravanDriveMath.HeadingDegrees(bodyForward)));
        return caravanTransform.Position + math.rotate(yawRotation, standLocalOffset);
    }

    private void SetRendering(ref SystemState state, Entity crewBody, bool isDrawn)
    {
        if (!state.EntityManager.HasBuffer<LinkedEntityGroup>(crewBody)) return;
        NativeArray<LinkedEntityGroup> linkedEntities = state.EntityManager.GetBuffer<LinkedEntityGroup>(crewBody).ToNativeArray(Allocator.Temp);
        for (int linkedIndex = 0; linkedIndex < linkedEntities.Length; linkedIndex++)
        {
            Entity linkedEntity = linkedEntities[linkedIndex].Value;
            if (state.EntityManager.HasComponent<MaterialMeshInfo>(linkedEntity))
                state.EntityManager.SetComponentEnabled<MaterialMeshInfo>(linkedEntity, isDrawn);
        }
        linkedEntities.Dispose();
    }
}
