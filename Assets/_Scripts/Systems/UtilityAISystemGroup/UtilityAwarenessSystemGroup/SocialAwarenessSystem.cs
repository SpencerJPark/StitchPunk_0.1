using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

// Initiator path of the Talk pipeline: units scan their socialFactions (UnitDataBlob, mirrors
// attackFactions) for the nearest available partner and emit a Talk option. Utility comes from
// the Social motivation curve on TalkAction — no context flag is set here; the decayed Social
// value drives the score directly. The full handshake: this option wins → Talk behavior runs
// Approach → RequestSocialResponse (SocialInvite on the partner) → SocialResponseSystem accepts
// or declines next frame.
[BurstCompile]
[UpdateInGroup(typeof(UtilityAwarenessSystemGroup))]
public partial struct SocialAwarenessSystem : ISystem
{
    private ComponentLookup<StateMachine>   _stateMachineLookup;
    private ComponentLookup<Player>         _playerLookup;

    [BurstCompile]
    public void OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<GameSceneTag>();
        state.RequireForUpdate<FactionSpatialIndex>();
        state.RequireForUpdate<UnitDataLibrary>();
        state.RequireForUpdate<BrainLibrary>();
        _stateMachineLookup = state.GetComponentLookup<StateMachine>(true);
        _playerLookup = state.GetComponentLookup<Player>(true);
    }

    [BurstCompile]
    public void OnUpdate(ref SystemState state)
    {
        _stateMachineLookup.Update(ref state);
        _playerLookup.Update(ref state);

        FactionSpatialIndex spatialIndex = SystemAPI.GetSingleton<FactionSpatialIndex>();
        BlobAssetReference<UnitLibraryBlob> unitLibrary =
            SystemAPI.GetSingleton<UnitDataLibrary>().library;
        BrainLibrary brainLibrary = SystemAPI.GetSingleton<BrainLibrary>();

        state.Dependency = new SocialAwarenessJob
        {
            stateMachineLookup = _stateMachineLookup,
            playerLookup       = _playerLookup,
            entriesByFactionAndCell = spatialIndex.entriesByFactionAndCell,
            unitLibrary        = unitLibrary,
            aiConfig           = brainLibrary.blob,
            timestamp          = SystemAPI.Time.ElapsedTime,
        }.ScheduleParallel(state.Dependency);
    }
}

[BurstCompile]
[WithAll(typeof(UtilityBrain), typeof(ActionRequest))]
[WithDisabled(typeof(Dead))]
[WithDisabled(typeof(CutsceneActor))]
public partial struct SocialAwarenessJob : IJobEntity
{
    [ReadOnly] public ComponentLookup<StateMachine>            stateMachineLookup;
    [ReadOnly] public ComponentLookup<Player>                  playerLookup;
    [ReadOnly] public NativeParallelMultiHashMap<int, FactionSpatialEntry> entriesByFactionAndCell;
    [ReadOnly] public BlobAssetReference<UnitLibraryBlob>      unitLibrary;
    [ReadOnly] public BlobAssetReference<BrainLibraryBlob>     aiConfig;
    public double timestamp;

    public void Execute(
        Entity                              self,
        in UtilityBrain                     brain,
        in Awareness                        awareness,
        in LocalTransform                   transform,
        in StateMachine                     stateMachine,
        in DynamicBuffer<RecentInteraction> recentInteractions,
        ref DynamicBuffer<UtilityActions>   actions)
    {
        // Already talking or in combat — no new social options.
        if (stateMachine.action == ActionType.Talk) return;
        if (stateMachine.action.IsCombatAction()) return;

        int talkDefIndex = BrainBlobUtils.GetActionDefIndex(ref aiConfig.Value, brain.unitType, ActionType.Talk);
        if (talkDefIndex < 0) return;

        int unitIndex = unitLibrary.Value.FindByUnitType(brain.unitType);
        if (unitIndex < 0) return;
        ref UnitDataBlob unitBlob = ref unitLibrary.Value.units[unitIndex];
        if (unitBlob.socialFactions.Length == 0) return;

        float3 myPos   = transform.Position;
        float  rangeSq = awareness.range * awareness.range;

        Entity nearestPartner    = Entity.Null;
        float  nearestDistanceSq = float.MaxValue;

        // Nearest cells first, and stop once no farther ring can hold a nearer partner: in a crowd that is the first ring or two.
        int2 ownCell = FactionSpatialIndexMath.CellOf(myPos);
        int ringCount = FactionSpatialIndexMath.RingCountCovering(awareness.range);
        for (int ring = 0; ring <= ringCount; ring++)
        {
            float nearestPossibleDistance = FactionSpatialIndexMath.NearestPossibleDistanceInRing(ring);
            if (nearestPossibleDistance * nearestPossibleDistance >= math.min(nearestDistanceSq, rangeSq))
                break;

            for (int cellOffsetX = -ring; cellOffsetX <= ring; cellOffsetX++)
            {
                for (int cellOffsetZ = -ring; cellOffsetZ <= ring; cellOffsetZ++)
                {
                    if (math.max(math.abs(cellOffsetX), math.abs(cellOffsetZ)) != ring)
                        continue;

                    int2 cell = ownCell + new int2(cellOffsetX, cellOffsetZ);
                    for (int socialFactionIndex = 0; socialFactionIndex < unitBlob.socialFactions.Length; socialFactionIndex++)
                    {
                        byte factionKey = (byte)unitBlob.socialFactions[socialFactionIndex];
                        ConsiderPartnersInCell(self, myPos, rangeSq, factionKey, cell, in recentInteractions, ref nearestPartner, ref nearestDistanceSq);
                    }
                }
            }
        }

        if (nearestPartner == Entity.Null) return;

        actions.Add(new UtilityActions
        {
            actionType      = ActionType.Talk,
            actionDefIndex  = talkDefIndex,
            targetEntity    = nearestPartner,
        });
    }

    private void ConsiderPartnersInCell(
        Entity self,
        float3 myPos,
        float rangeSq,
        byte factionKey,
        int2 cell,
        in DynamicBuffer<RecentInteraction> recentInteractions,
        ref Entity nearestPartner,
        ref float nearestDistanceSq)
    {
        if (!entriesByFactionAndCell.TryGetFirstValue(FactionSpatialIndexMath.KeyOf(factionKey, cell), out FactionSpatialEntry candidate,
                out NativeParallelMultiHashMapIterator<int> iterator))
            return;

        do
        {
            if (candidate.faction != factionKey || !candidate.cell.Equals(cell) || candidate.entity == self)
                continue;

            float distSq = math.distancesq(myPos, candidate.position);
            if (distSq > rangeSq || distSq >= nearestDistanceSq)
                continue;

            bool candidateHasStateMachine = stateMachineLookup.TryGetComponent(candidate.entity, out StateMachine candidateStateMachine);

            // Wagons and buildings carry a faction too: a trader walked under its own wagon to chat with it.
            if (!candidateHasStateMachine && !playerLookup.HasComponent(candidate.entity))
                continue;

            // Skip partners that are already talking or fighting — SocialResponseSystem would
            // decline anyway; filtering here avoids wasted approaches.
            if (candidateHasStateMachine
                && (candidateStateMachine.action == ActionType.Talk || candidateStateMachine.action.IsCombatAction()))
                continue;

            if (IsOnCooldown(candidate.entity, in recentInteractions))
                continue;

            nearestDistanceSq = distSq;
            nearestPartner    = candidate.entity;

        } while (entriesByFactionAndCell.TryGetNextValue(out candidate, ref iterator));
    }

    // Expiry-aware recency check: an entry only blocks while its cooldown is still running.
    private bool IsOnCooldown(Entity candidate, in DynamicBuffer<RecentInteraction> recentInteractions)
    {
        for (int i = 0; i < recentInteractions.Length; i++)
        {
            if (recentInteractions[i].entity != candidate) continue;
            if (recentInteractions[i].cooldownEndTime > (float)timestamp) return true;
        }
        return false;
    }
}
