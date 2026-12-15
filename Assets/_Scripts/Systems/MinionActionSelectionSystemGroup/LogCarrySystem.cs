using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

// Keeps a picked-up log in its zombie's arms, and drops it back on the ground with its wood if the carry ends any way other
// than delivery: the zombie dies, gets a new order, or is gone (OS-D30). Delivery is MinionGatherSystem's, which clears the
// carrier before destroying the log. Main-thread: a few logs at most, and each reads a different entity's transform.
[BurstCompile]
[UpdateInGroup(typeof(MinionActionSelectionSystemGroup))]
[UpdateAfter(typeof(MinionGatherSystem))]
public partial struct LogCarrySystem : ISystem
{
    private EntityQuery carriedLogQuery;

    [BurstCompile]
    public void OnCreate(ref SystemState state)
    {
        carriedLogQuery = SystemAPI.QueryBuilder().WithAll<LogPiece, LocalTransform, ResourceNode>().Build();
        state.RequireForUpdate(carriedLogQuery);
    }

    [BurstCompile]
    public void OnUpdate(ref SystemState state)
    {
        state.CompleteDependency();
        NativeArray<Entity> logEntities = carriedLogQuery.ToEntityArray(Allocator.Temp);
        for (int logIndex = 0; logIndex < logEntities.Length; logIndex++)
        {
            Entity log = logEntities[logIndex];
            LogPiece logPiece = SystemAPI.GetComponent<LogPiece>(log);
            if (logPiece.carrier == Entity.Null)
                continue;

            LocalTransform logTransform = SystemAPI.GetComponent<LocalTransform>(log);
            if (IsStillCarriedBy(ref state, logPiece.carrier, log))
            {
                LocalTransform carrierTransform = SystemAPI.GetComponent<LocalTransform>(logPiece.carrier);
                logTransform.Position = carrierTransform.Position + math.up() * ConstGameData.Gathering.LOG_CARRY_HEIGHT_METRES;
                SystemAPI.SetComponent(log, logTransform);
                continue;
            }

            float3 dropPosition = SystemAPI.HasComponent<LocalTransform>(logPiece.carrier)
                ? SystemAPI.GetComponent<LocalTransform>(logPiece.carrier).Position
                : logTransform.Position - math.up() * ConstGameData.Gathering.LOG_CARRY_HEIGHT_METRES;
            logTransform.Position = dropPosition;
            SystemAPI.SetComponent(log, logTransform);

            ResourceNode logNode = SystemAPI.GetComponent<ResourceNode>(log);
            logNode.remaining = logPiece.woodAmount;
            SystemAPI.SetComponent(log, logNode);
            logPiece.carrier = Entity.Null;
            SystemAPI.SetComponent(log, logPiece);
        }
        logEntities.Dispose();
    }

    private bool IsStillCarriedBy(ref SystemState state, Entity carrier, Entity log)
    {
        if (!SystemAPI.Exists(carrier) || !SystemAPI.HasComponent<MinionGatherOrder>(carrier) || !SystemAPI.HasComponent<LocalTransform>(carrier))
            return false;
        if (SystemAPI.HasComponent<Dead>(carrier) && SystemAPI.IsComponentEnabled<Dead>(carrier))
            return false;
        MinionGatherOrder gatherOrder = SystemAPI.GetComponent<MinionGatherOrder>(carrier);
        return gatherOrder.carriedLog == log && gatherOrder.phase == GatherPhase.ToStation && gatherOrder.carriedAmount > 0;
    }
}
