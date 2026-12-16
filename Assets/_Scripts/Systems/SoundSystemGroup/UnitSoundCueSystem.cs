using DotsAnimationToolkit;
using DotsMovementToolkit;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

// Gathering strokes, groans, and footsteps for units with no walk clip. It watches what units are doing instead of being called by movement and gathering,
// and keeps no state on them. Presentation only, so CameraVisible may filter it.
[BurstCompile]
[UpdateInGroup(typeof(SoundSystemGroup))]
[UpdateBefore(typeof(VoiceSelectionSystem))]
public partial struct UnitSoundCueSystem : ISystem
{
    private ComponentLookup<Undead> _undeadLookup;
    private ComponentLookup<ResourceNode> _resourceNodeLookup;

    [BurstCompile]
    public void OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<EndSimulationEntityCommandBufferSystem.Singleton>();
        _undeadLookup = state.GetComponentLookup<Undead>(true);
        _resourceNodeLookup = state.GetComponentLookup<ResourceNode>(true);
    }

    [BurstCompile]
    public void OnUpdate(ref SystemState state)
    {
        _undeadLookup.Update(ref state);
        _resourceNodeLookup.Update(ref state);
        double elapsedSeconds = SystemAPI.Time.ElapsedTime;
        float deltaSeconds = SystemAPI.Time.DeltaTime;
        EndSimulationEntityCommandBufferSystem.Singleton commandBufferSingleton =
            SystemAPI.GetSingleton<EndSimulationEntityCommandBufferSystem.Singleton>();

        state.Dependency = new TimedFootstepJob
        {
            undeadLookup = _undeadLookup,
            elapsedSeconds = elapsedSeconds,
            deltaSeconds = deltaSeconds,
            commandBuffer = commandBufferSingleton.CreateCommandBuffer(state.WorldUnmanaged).AsParallelWriter(),
        }.ScheduleParallel(state.Dependency);

        state.Dependency = new GroanJob
        {
            elapsedSeconds = elapsedSeconds,
            deltaSeconds = deltaSeconds,
            commandBuffer = commandBufferSingleton.CreateCommandBuffer(state.WorldUnmanaged).AsParallelWriter(),
        }.ScheduleParallel(state.Dependency);

        state.Dependency = new MinionGatherStrokeJob
        {
            resourceNodeLookup = _resourceNodeLookup,
            elapsedSeconds = elapsedSeconds,
            deltaSeconds = deltaSeconds,
            commandBuffer = commandBufferSingleton.CreateCommandBuffer(state.WorldUnmanaged),
        }.Schedule(state.Dependency);

        state.Dependency = new PlayerGatherStrokeJob
        {
            resourceNodeLookup = _resourceNodeLookup,
            elapsedSeconds = elapsedSeconds,
            deltaSeconds = deltaSeconds,
            commandBuffer = commandBufferSingleton.CreateCommandBuffer(state.WorldUnmanaged),
        }.Schedule(state.Dependency);
    }

    // Only for units with no animated body, such as the player: an animated walk clip marks its own foot plants (AnimEventSoundSystem).
    // Animals are Units too, and have no sounds yet. The player never carries CameraVisible, so they are let in by name.
    [BurstCompile]
    [WithAll(typeof(Unit))]
    [WithAny(typeof(CameraVisible), typeof(Player))]
    [WithNone(typeof(Animal), typeof(PlaybackLayer))]
    [WithDisabled(typeof(Dead))]
    private partial struct TimedFootstepJob : IJobEntity
    {
        [ReadOnly] public ComponentLookup<Undead> undeadLookup;
        public double elapsedSeconds;
        public float deltaSeconds;
        public EntityCommandBuffer.ParallelWriter commandBuffer;

        private void Execute([EntityIndexInQuery] int sortKey, Entity unitEntity, in Movement movement)
        {
            if (!movement.isMoving) return;
            float metresPerSecond = movement.isRunning ? movement.runSpeed : movement.moveSpeed;
            if (!SoundMixRules.BeatFallsThisFrame(elapsedSeconds, deltaSeconds, SoundMixRules.FootstepsPerSecond(metresPerSecond), (uint)unitEntity.Index)) return;

            bool isUndead = undeadLookup.HasComponent(unitEntity) && undeadLookup.IsComponentEnabled(unitEntity);
            SoundUtil.PlayOn(ref commandBuffer, sortKey, SoundType.Footstep, unitEntity, 1f, SoundMixRules.FootstepPitch(isUndead));
        }
    }

    [BurstCompile]
    [WithAll(typeof(Unit), typeof(CameraVisible), typeof(Undead))]
    [WithDisabled(typeof(Dead))]
    private partial struct GroanJob : IJobEntity
    {
        public double elapsedSeconds;
        public float deltaSeconds;
        public EntityCommandBuffer.ParallelWriter commandBuffer;

        private void Execute([EntityIndexInQuery] int sortKey, Entity unitEntity)
        {
            uint seed = (uint)unitEntity.Index;
            float secondsBetweenGroans = math.lerp(ConstGameData.Sound.SHORTEST_SECONDS_BETWEEN_GROANS,
                ConstGameData.Sound.LONGEST_SECONDS_BETWEEN_GROANS, SoundMixRules.SeedFraction(seed + 1u));
            if (SoundMixRules.BeatFallsThisFrame(elapsedSeconds, deltaSeconds, 1f / secondsBetweenGroans, seed))
                SoundUtil.PlayOn(ref commandBuffer, sortKey, SoundType.ZombieGroan, unitEntity);
        }
    }

    [BurstCompile]
    [WithDisabled(typeof(Dead))]
    private partial struct MinionGatherStrokeJob : IJobEntity
    {
        [ReadOnly] public ComponentLookup<ResourceNode> resourceNodeLookup;
        public double elapsedSeconds;
        public float deltaSeconds;
        public EntityCommandBuffer commandBuffer;

        private void Execute(Entity minionEntity, in MinionGatherOrder gatherOrder)
        {
            // Hauling a body has no ResourceNode, and makes no stroke.
            if (gatherOrder.phase != GatherPhase.Harvesting || !resourceNodeLookup.HasComponent(gatherOrder.node)) return;
            PlayStrokeOnTheBeat(ref commandBuffer, minionEntity, gatherOrder.resourceType, elapsedSeconds, deltaSeconds);
        }
    }

    [BurstCompile]
    [WithAll(typeof(Player))]
    private partial struct PlayerGatherStrokeJob : IJobEntity
    {
        [ReadOnly] public ComponentLookup<ResourceNode> resourceNodeLookup;
        public double elapsedSeconds;
        public float deltaSeconds;
        public EntityCommandBuffer commandBuffer;

        private void Execute(Entity playerEntity, in PlayerHarvest playerHarvest)
        {
            // A store has no ResourceNode: moving goods makes no stroke.
            if (!resourceNodeLookup.TryGetComponent(playerHarvest.node, out ResourceNode resourceNode)) return;
            PlayStrokeOnTheBeat(ref commandBuffer, playerEntity, resourceNode.resourceType, elapsedSeconds, deltaSeconds);
        }
    }

    private static void PlayStrokeOnTheBeat(ref EntityCommandBuffer commandBuffer, Entity worker, ResourceType resourceType, double elapsedSeconds, float deltaSeconds)
    {
        SoundType stroke = SoundMixRules.GatherStroke(resourceType);
        if (stroke == SoundType.None) return;
        if (SoundMixRules.BeatFallsThisFrame(elapsedSeconds, deltaSeconds, 1f / ConstGameData.Sound.SECONDS_BETWEEN_GATHER_STROKES, (uint)worker.Index))
            SoundUtil.PlayOn(ref commandBuffer, stroke, worker);
    }
}
