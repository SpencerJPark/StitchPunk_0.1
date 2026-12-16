using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

[BurstCompile]
[UpdateInGroup(typeof(PlayerResourceSystemGroup))]
public partial struct ResourceChangeSystem : ISystem
{
    [BurstCompile]
    public void OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<Player>();
    }

    [BurstCompile]
    public void OnUpdate(ref SystemState state)
    {
        state.Dependency = new ResourceChangeJob().Schedule(state.Dependency);
    }
}

// Runs on every ledger holder: the Player, or the caravan once it has taken the ledger over.
[BurstCompile]
public partial struct ResourceChangeJob : IJobEntity
{
    public void Execute(
        ref DynamicBuffer<ResourceStack> stacks,
        ref DynamicBuffer<ResourceChangeRequest> requests,
        in DynamicBuffer<StorageCapacity> capacities)
    {
        for (int requestIndex = 0; requestIndex < requests.Length; requestIndex++)
        {
            ResourceChangeRequest request = requests[requestIndex];

            int stackIndex = -1;
            for (int searchIndex = 0; searchIndex < stacks.Length; searchIndex++)
            {
                if (stacks[searchIndex].resourceType == request.resourceType)
                {
                    stackIndex = searchIndex;
                    break;
                }
            }
            if (stackIndex < 0)
                continue;

            long cap = int.MaxValue;
            for (int capIndex = 0; capIndex < capacities.Length; capIndex++)
            {
                if (capacities[capIndex].resourceType == request.resourceType)
                {
                    cap = capacities[capIndex].cap;
                    break;
                }
            }

            ResourceStack stack = stacks[stackIndex];
            int requestedChange = request.value;
            // The stores at camp pay first, so what the caravan carries is still there when it drives off (OS-D35).
            if (request.changeType == ResourceChangeType.Add && requestedChange < 0)
            {
                int paidByCampStores = math.min(stack.inCampStores, -requestedChange);
                stack.inCampStores     -= paidByCampStores;
                stack.owedByCampStores += paidByCampStores;
                requestedChange        += paidByCampStores;
            }
            // long math so Add near int.MaxValue cannot wrap before the clamp
            long target = request.changeType == ResourceChangeType.Set
                ? requestedChange
                : (long)stack.amount + requestedChange;
            stack.amount = (int)math.clamp(target, 0L, math.max(cap, 0L));
            stacks[stackIndex] = stack;
        }
        requests.Clear();
    }
}
