using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

// Runs a chopped-through tree's topple clock and, when it lands, breaks the fallen top into 2-3 logs that share the tree's
// wood (OpenWorldSlice OS-D30). Also settles trees whose stump was restored by the ledger (no logs) and resets regrown ones.
// Main-thread on purpose: a handful of trees, and the logs must exist this frame so gatherers retarget them at once.
[BurstCompile]
[UpdateInGroup(typeof(TerrainSystemGroup))]
[UpdateAfter(typeof(HarvestedNodeRestoreSystem))]
[UpdateBefore(typeof(HarvestedNodeStumpPresentationSystem))]
public partial struct TreeFellingSystem : ISystem
{
    private struct LogSpawnRequest
    {
        public Entity logPrefab;
        public float3 treePosition;
        public float3 fallDirection;
        public float trunkLengthMetres;
        public int totalWood;
    }

    [BurstCompile]
    public void OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<TreeFelling>();
    }

    [BurstCompile]
    public void OnUpdate(ref SystemState state)
    {
        float deltaTime = SystemAPI.Time.DeltaTime;
        NativeList<LogSpawnRequest> logSpawnRequests = new NativeList<LogSpawnRequest>(Allocator.Temp);
        EntityCommandBuffer soundCommandBuffer = new EntityCommandBuffer(Allocator.Temp);

        foreach ((RefRW<TreeFelling> treeFelling, RefRO<ResourceNode> resourceNode, RefRO<LocalToWorld> treeLocalToWorld)
                 in SystemAPI.Query<RefRW<TreeFelling>, RefRO<ResourceNode>, RefRO<LocalToWorld>>())
        {
            ref TreeFelling felling = ref treeFelling.ValueRW;
            switch (felling.phase)
            {
                case TreeFellingPhase.Standing:
                    // The harvested-node ledger stumped it (tile reload, save load): it fell earlier, its logs are long gone.
                    if (resourceNode.ValueRO.remaining <= 0)
                    {
                        felling.phase = TreeFellingPhase.Felled;
                        felling.choppedWood = 0f;
                    }
                    break;

                case TreeFellingPhase.Toppling:
                    if (felling.toppleElapsedSeconds <= 0f)
                        SoundUtil.Play(ref soundCommandBuffer, SoundType.TreeFall, treeLocalToWorld.ValueRO.Position);
                    felling.toppleElapsedSeconds += deltaTime;
                    if (felling.toppleElapsedSeconds < ConstGameData.Gathering.TREE_TOPPLE_SECONDS)
                        break;
                    felling.phase = TreeFellingPhase.Felled;
                    logSpawnRequests.Add(new LogSpawnRequest
                    {
                        logPrefab = felling.logPrefab,
                        treePosition = treeLocalToWorld.ValueRO.Position,
                        fallDirection = felling.fallDirection,
                        trunkLengthMetres = felling.fallenTrunkLengthMetres,
                        totalWood = felling.woodForLogs,
                    });
                    felling.woodForLogs = 0;
                    break;

                case TreeFellingPhase.Felled:
                    // HarvestedNodeRestoreSystem regrew it.
                    if (resourceNode.ValueRO.remaining > 0)
                    {
                        felling.phase = TreeFellingPhase.Standing;
                        felling.choppedWood = 0f;
                        felling.toppleElapsedSeconds = 0f;
                    }
                    break;
            }
        }

        soundCommandBuffer.Playback(state.EntityManager);
        soundCommandBuffer.Dispose();
        for (int requestIndex = 0; requestIndex < logSpawnRequests.Length; requestIndex++)
            SpawnLogs(ref state, logSpawnRequests[requestIndex]);
        logSpawnRequests.Dispose();
    }

    private static void SpawnLogs(ref SystemState state, in LogSpawnRequest request)
    {
        if (request.logPrefab == Entity.Null || !state.EntityManager.Exists(request.logPrefab) || request.totalWood <= 0)
            return;

        uint treeSeed = TreeFellingRules.TreeSeed(request.treePosition);
        int logCount = TreeFellingRules.LogCountForWood(treeSeed, request.totalWood);
        for (int logIndex = 0; logIndex < logCount; logIndex++)
        {
            int woodInLog = TreeFellingRules.WoodForLog(request.totalWood, logCount, logIndex);
            Entity log = state.EntityManager.Instantiate(request.logPrefab);
            float3 logPosition = TreeFellingRules.LogPosition(request.treePosition, request.fallDirection, request.trunkLengthMetres, logIndex, logCount);
            quaternion logRotation = TreeFellingRules.LogRotation(request.fallDirection, treeSeed, logIndex);
            state.EntityManager.SetComponentData(log, LocalTransform.FromPositionRotation(logPosition, logRotation));
            ResourceNode logNode = state.EntityManager.GetComponentData<ResourceNode>(log);
            logNode.remaining = woodInLog;
            state.EntityManager.SetComponentData(log, logNode);
            state.EntityManager.SetComponentData(log, new LogPiece { woodAmount = woodInLog, carrier = Entity.Null });
        }
    }
}
