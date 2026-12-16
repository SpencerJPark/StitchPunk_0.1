using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;
using Unity.Transforms;

// Electricity through wires (CampPower_System.md). Buildings joined by wires are one grid: wind and water feed what is switched on, wood is
// burned for what is still missing or to charge, the rest charges the caravan and then the batteries. Too little: batteries pay, and when
// they are empty the buildings last in PowerUse go off first. Single job on purpose: a grid touches many buildings and ledgers.
[BurstCompile]
[UpdateInGroup(typeof(BuildingsSystemGroup))]
[UpdateAfter(typeof(PowerSourceSystem))]
public partial struct PowerGridSystem : ISystem
{
    private EntityQuery _nodeQuery;
    private EntityQuery _wireQuery;
    private ComponentLookup<PowerNode> _nodeLookup;
    private ComponentLookup<PowerGenerator> _generatorLookup;
    private ComponentLookup<GeneratorFuel> _fuelLookup;
    private ComponentLookup<PowerConsumer> _consumerLookup;
    private ComponentLookup<PowerStorage> _storageLookup;
    private ComponentLookup<LocalTransform> _transformLookup;
    private ComponentLookup<CaravanParked> _caravanParkedLookup;
    private BufferLookup<ResourceStack> _stackLookup;
    private BufferLookup<StorageCapacity> _capacityLookup;
    private BufferLookup<ResourceChangeRequest> _requestLookup;

    [BurstCompile]
    public void OnCreate(ref SystemState state)
    {
        _nodeQuery = SystemAPI.QueryBuilder().WithAll<PowerNode, LocalTransform>().Build();
        _wireQuery = SystemAPI.QueryBuilder().WithAll<PowerWire>().Build();
        _nodeLookup = state.GetComponentLookup<PowerNode>(false);
        _generatorLookup = state.GetComponentLookup<PowerGenerator>(false);
        _fuelLookup = state.GetComponentLookup<GeneratorFuel>(false);
        _consumerLookup = state.GetComponentLookup<PowerConsumer>(false);
        _storageLookup = state.GetComponentLookup<PowerStorage>(false);
        _transformLookup = state.GetComponentLookup<LocalTransform>(true);
        _caravanParkedLookup = state.GetComponentLookup<CaravanParked>(true);
        _stackLookup = state.GetBufferLookup<ResourceStack>(true);
        _capacityLookup = state.GetBufferLookup<StorageCapacity>(true);
        _requestLookup = state.GetBufferLookup<ResourceChangeRequest>(false);
        state.RequireForUpdate(_nodeQuery);
        state.RequireForUpdate<EndSimulationEntityCommandBufferSystem.Singleton>();
    }

    [BurstCompile]
    public void OnUpdate(ref SystemState state)
    {
        _nodeLookup.Update(ref state);
        _generatorLookup.Update(ref state);
        _fuelLookup.Update(ref state);
        _consumerLookup.Update(ref state);
        _storageLookup.Update(ref state);
        _transformLookup.Update(ref state);
        _caravanParkedLookup.Update(ref state);
        _stackLookup.Update(ref state);
        _capacityLookup.Update(ref state);
        _requestLookup.Update(ref state);

        state.Dependency = new PowerGridJob
        {
            nodeEntities = _nodeQuery.ToEntityArray(state.WorldUpdateAllocator),
            wireEntities = _wireQuery.ToEntityArray(state.WorldUpdateAllocator),
            wires = _wireQuery.ToComponentDataArray<PowerWire>(state.WorldUpdateAllocator),
            nodeLookup = _nodeLookup,
            generatorLookup = _generatorLookup,
            fuelLookup = _fuelLookup,
            consumerLookup = _consumerLookup,
            storageLookup = _storageLookup,
            transformLookup = _transformLookup,
            caravanParkedLookup = _caravanParkedLookup,
            stackLookup = _stackLookup,
            capacityLookup = _capacityLookup,
            requestLookup = _requestLookup,
            commandBuffer = SystemAPI.GetSingleton<EndSimulationEntityCommandBufferSystem.Singleton>().CreateCommandBuffer(state.WorldUnmanaged),
            deltaTime = SystemAPI.Time.DeltaTime,
        }.Schedule(state.Dependency);
    }
}

[BurstCompile]
public struct PowerGridJob : IJob
{
    private const float NEGLIGIBLE = 0.001f;

    [ReadOnly] public NativeArray<Entity> nodeEntities;
    [ReadOnly] public NativeArray<Entity> wireEntities;
    [ReadOnly] public NativeArray<PowerWire> wires;
    public ComponentLookup<PowerNode> nodeLookup;
    public ComponentLookup<PowerGenerator> generatorLookup;
    public ComponentLookup<GeneratorFuel> fuelLookup;
    public ComponentLookup<PowerConsumer> consumerLookup;
    public ComponentLookup<PowerStorage> storageLookup;
    [ReadOnly] public ComponentLookup<LocalTransform> transformLookup;
    [ReadOnly] public ComponentLookup<CaravanParked> caravanParkedLookup;
    [ReadOnly] public BufferLookup<ResourceStack> stackLookup;
    [ReadOnly] public BufferLookup<StorageCapacity> capacityLookup;
    public BufferLookup<ResourceChangeRequest> requestLookup;
    public EntityCommandBuffer commandBuffer;
    public float deltaTime;

    public void Execute()
    {
        NativeArray<int> gridOfNode = new NativeArray<int>(nodeEntities.Length, Allocator.Temp);
        NativeArray<int> wireCounts = new NativeArray<int>(nodeEntities.Length, Allocator.Temp);
        FindGrids(gridOfNode, wireCounts);

        NativeList<Entity> gridMembers = new NativeList<Entity>(nodeEntities.Length, Allocator.Temp);
        for (int gridNumber = 0; gridNumber < nodeEntities.Length; gridNumber++)
        {
            gridMembers.Clear();
            for (int nodeIndex = 0; nodeIndex < nodeEntities.Length; nodeIndex++)
            {
                if (gridOfNode[nodeIndex] != gridNumber) continue;
                gridMembers.Add(nodeEntities[nodeIndex]);
                PowerNode node = nodeLookup[nodeEntities[nodeIndex]];
                node.gridNumber = gridNumber;
                node.wireCount = wireCounts[nodeIndex];
                nodeLookup[nodeEntities[nodeIndex]] = node;
            }
            if (gridMembers.Length > 0) RunGrid(gridMembers.AsArray());
        }
    }

    // Each node ends up with the lowest node number of its grid.
    private void FindGrids(NativeArray<int> gridOfNode, NativeArray<int> wireCounts)
    {
        NativeHashMap<Entity, int> indexOfNode = new NativeHashMap<Entity, int>(nodeEntities.Length, Allocator.Temp);
        for (int nodeIndex = 0; nodeIndex < nodeEntities.Length; nodeIndex++)
        {
            gridOfNode[nodeIndex] = nodeIndex;
            indexOfNode.Add(nodeEntities[nodeIndex], nodeIndex);
        }

        for (int wireIndex = 0; wireIndex < wires.Length; wireIndex++)
        {
            PowerWire wire = wires[wireIndex];
            if (!indexOfNode.TryGetValue(wire.firstNode, out int firstIndex) || !indexOfNode.TryGetValue(wire.secondNode, out int secondIndex)
                || HasDrivenOff(wire.firstNode) || HasDrivenOff(wire.secondNode))
            {
                commandBuffer.DestroyEntity(wireEntities[wireIndex]);
                continue;
            }

            wireCounts[firstIndex]++;
            wireCounts[secondIndex]++;
            int keptGrid = math.min(gridOfNode[firstIndex], gridOfNode[secondIndex]);
            int joinedGrid = math.max(gridOfNode[firstIndex], gridOfNode[secondIndex]);
            if (keptGrid == joinedGrid) continue;
            for (int nodeIndex = 0; nodeIndex < gridOfNode.Length; nodeIndex++)
            {
                if (gridOfNode[nodeIndex] == joinedGrid) gridOfNode[nodeIndex] = keptGrid;
            }
        }
    }

    private bool HasDrivenOff(Entity node) => caravanParkedLookup.HasComponent(node) && !caravanParkedLookup.IsComponentEnabled(node);

    private void RunGrid(NativeArray<Entity> members)
    {
        float freePerMinute = 0f;
        float woodPerMinute = 0f;
        float wantedPerMinute = 0f;
        bool hasRoomToCharge = false;
        bool hasCharge = false;
        for (int memberIndex = 0; memberIndex < members.Length; memberIndex++)
        {
            Entity member = members[memberIndex];
            if (fuelLookup.TryGetComponent(member, out GeneratorFuel fuel)) woodPerMinute += PowerRules.HasFuel(in fuel) ? PowerRules.WoodGeneratorPerMinute : 0f;
            else if (generatorLookup.TryGetComponent(member, out PowerGenerator generator)) freePerMinute += generator.currentPerMinute;
            if (consumerLookup.TryGetComponent(member, out PowerConsumer consumer) && consumer.wantsPower) wantedPerMinute += PowerRules.DrawPerMinute(consumer.use);
            if (!storageLookup.TryGetComponent(member, out PowerStorage storage)) continue;
            hasRoomToCharge |= RoomIn(member) > 0;
            hasCharge |= !storage.onlyTakes && (ChargeIn(member) > 0 || storage.partialCharge > NEGLIGIBLE);
        }

        float missingPerMinute = hasRoomToCharge ? woodPerMinute : math.max(wantedPerMinute - freePerMinute, 0f);
        float woodShare01 = woodPerMinute > 0f ? math.saturate(missingPerMinute / woodPerMinute) : 0f;
        BurnWood(members, woodShare01);

        float madePerMinute = freePerMinute + woodPerMinute * woodShare01;
        float leftPerMinute = madePerMinute;
        for (int use = 0; use < PowerRules.POWER_USE_COUNT; use++)
        {
            float drawPerMinute = PowerRules.DrawPerMinute((PowerUse)use);
            for (int memberIndex = 0; memberIndex < members.Length; memberIndex++)
            {
                if (!consumerLookup.TryGetComponent(members[memberIndex], out PowerConsumer consumer) || (int)consumer.use != use) continue;
                consumer.isPowered = consumer.wantsPower && (hasCharge || leftPerMinute + NEGLIGIBLE >= drawPerMinute);
                if (consumer.isPowered) leftPerMinute -= drawPerMinute;
                consumerLookup[members[memberIndex]] = consumer;
            }
        }

        float change = leftPerMinute * deltaTime / 60f;
        if (change > 0f) Charge(members, change);
        else if (change < 0f) Drain(members, -change);

        for (int memberIndex = 0; memberIndex < members.Length; memberIndex++)
        {
            PowerNode node = nodeLookup[members[memberIndex]];
            node.gridMakesPerMinute = madePerMinute;
            node.gridWantsPerMinute = wantedPerMinute;
            nodeLookup[members[memberIndex]] = node;
        }
    }

    private void BurnWood(NativeArray<Entity> members, float woodShare01)
    {
        for (int memberIndex = 0; memberIndex < members.Length; memberIndex++)
        {
            Entity member = members[memberIndex];
            if (!fuelLookup.TryGetComponent(member, out GeneratorFuel fuel) || !generatorLookup.TryGetComponent(member, out PowerGenerator generator)) continue;

            bool burns = woodShare01 > 0f && PowerRules.HasFuel(in fuel);
            generator.currentPerMinute = burns ? PowerRules.WoodGeneratorPerMinute * woodShare01 : 0f;
            generatorLookup[member] = generator;
            if (!burns) continue;

            fuel.burnSecondsLeft -= deltaTime * woodShare01;
            if (fuel.burnSecondsLeft <= 0f && fuel.woodInHopper > 0)
            {
                fuel.woodInHopper -= 1;
                fuel.burnSecondsLeft += ConstGameData.Power.WOOD_GENERATOR_SECONDS_PER_WOOD;
            }
            fuelLookup[member] = fuel;
        }
    }

    // The caravan first, so it leaves camp full. With no room anywhere the rest is lost, like wind nobody catches.
    private void Charge(NativeArray<Entity> members, float amount)
    {
        Entity fillsNow = Entity.Null;
        bool fillsTheCaravan = false;
        for (int memberIndex = 0; memberIndex < members.Length && !fillsTheCaravan; memberIndex++)
        {
            if (!storageLookup.TryGetComponent(members[memberIndex], out PowerStorage candidate) || RoomIn(members[memberIndex]) <= 0) continue;
            if (fillsNow != Entity.Null && !candidate.onlyTakes) continue;
            fillsNow = members[memberIndex];
            fillsTheCaravan = candidate.onlyTakes;
        }
        if (fillsNow == Entity.Null) return;

        PowerStorage storage = storageLookup[fillsNow];
        storage.partialCharge += amount;
        int wholeUnits = math.min((int)math.floor(storage.partialCharge), RoomIn(fillsNow));
        if (wholeUnits > 0)
        {
            storage.partialCharge -= wholeUnits;
            DynamicBuffer<ResourceChangeRequest> requests = requestLookup[fillsNow];
            ResourceLedger.QueueAdd(ref requests, ResourceType.Electricity, wholeUnits);
        }
        storageLookup[fillsNow] = storage;
    }

    private void Drain(NativeArray<Entity> members, float amount)
    {
        for (int memberIndex = 0; memberIndex < members.Length && amount > 0f; memberIndex++)
        {
            Entity member = members[memberIndex];
            if (!storageLookup.TryGetComponent(member, out PowerStorage storage) || storage.onlyTakes) continue;

            int wholeUnits = math.min((int)math.ceil(math.max(amount - storage.partialCharge, 0f)), ChargeIn(member));
            if (wholeUnits > 0)
            {
                storage.partialCharge += wholeUnits;
                DynamicBuffer<ResourceChangeRequest> requests = requestLookup[member];
                ResourceLedger.QueueTakeFromHolderOnly(ref requests, ResourceType.Electricity, wholeUnits);
            }
            float paid = math.min(storage.partialCharge, amount);
            storage.partialCharge -= paid;
            amount -= paid;
            storageLookup[member] = storage;
        }
    }

    private int RoomIn(Entity ledger)
    {
        if (!stackLookup.TryGetBuffer(ledger, out DynamicBuffer<ResourceStack> stack)
            || !capacityLookup.TryGetBuffer(ledger, out DynamicBuffer<StorageCapacity> capacities)
            || !requestLookup.TryGetBuffer(ledger, out DynamicBuffer<ResourceChangeRequest> requests)) return 0;
        return CargoSpace.RoomFor(in stack, in capacities, in requests, ResourceType.Electricity);
    }

    private int ChargeIn(Entity ledger)
    {
        if (!stackLookup.TryGetBuffer(ledger, out DynamicBuffer<ResourceStack> stack)
            || !requestLookup.TryGetBuffer(ledger, out DynamicBuffer<ResourceChangeRequest> requests)) return 0;
        return CargoSpace.AmountToTakeFrom(in stack, in requests, ResourceType.Electricity);
    }
}
