using DotsAnimationToolkit;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;

// Holds an actor's pose while HitStop is enabled (PlayerCombat_System §3.1) by zeroing every active layer's
// speed through PlaybackApi.SetSpeed, and puts each layer's own speed back the frame HitStop turns off.
// Playback time is CPU-advanced by PlaybackTimeSystem and VAT, flipbook and cutout actors all sample
// PlaybackLayer.time, so speed 0 freezes every actor kind with no jump on release.
// OrderLast: every game system that issues AnimationCommands this frame runs before it, and the toolkit's
// CommandApplySystem (AnimationToolkitSystemGroup, after this group) applies them in buffer order.
[BurstCompile]
[UpdateInGroup(typeof(AnimationSystemGroup), OrderLast = true)]
public partial struct HitStopSystem : ISystem
{
    // Hit stop touches only the player and the unit it is trading blows with, so this stays a handful of entries;
    // a side table instead of a baked component keeps the hundreds of idle units free of any per-frame cost.
    private NativeHashMap<Entity, HitStopLayerRestoreList> restoreSpeedsByFrozenEntity;
    private JobHandle previousFreezeJobHandle;
    private EntityQuery frozenActorQuery;

    [BurstCompile]
    public void OnCreate(ref SystemState state)
    {
        restoreSpeedsByFrozenEntity = new NativeHashMap<Entity, HitStopLayerRestoreList>(16, Allocator.Persistent);
        frozenActorQuery = SystemAPI.QueryBuilder()
            .WithAll<HitStop, PlaybackLayer, AnimationCommand>()
            .WithPresent<AnimationCommandPending>()
            .Build();
    }

    [BurstCompile]
    public void OnDestroy(ref SystemState state)
    {
        previousFreezeJobHandle.Complete();
        state.Dependency.Complete();
        if (restoreSpeedsByFrozenEntity.IsCreated)
            restoreSpeedsByFrozenEntity.Dispose();
    }

    [BurstCompile]
    public void OnUpdate(ref SystemState state)
    {
        // No main-thread early-out: IsEmpty on an enableable filter and map.Count both force a sync point,
        // and an empty list plus an empty map make this job near free.
        JobHandle inputDependency = JobHandle.CombineDependencies(state.Dependency, previousFreezeJobHandle);
        NativeList<Entity> frozenEntities = frozenActorQuery.ToEntityListAsync(
            state.WorldUpdateAllocator, inputDependency, out JobHandle frozenEntitiesHandle);

        HitStopFreezeAndRestoreJob freezeJob = new HitStopFreezeAndRestoreJob
        {
            frozenEntities = frozenEntities,
            restoreSpeedsByFrozenEntity = restoreSpeedsByFrozenEntity,
            hitStopLookup = SystemAPI.GetComponentLookup<HitStop>(true),
            playbackLayerLookup = SystemAPI.GetBufferLookup<PlaybackLayer>(true),
            animationCommandLookup = SystemAPI.GetBufferLookup<AnimationCommand>(false),
            animationCommandPendingLookup = SystemAPI.GetComponentLookup<AnimationCommandPending>(false),
        };

        state.Dependency = freezeJob.Schedule(JobHandle.CombineDependencies(inputDependency, frozenEntitiesHandle));
        previousFreezeJobHandle = state.Dependency;
    }
}

public struct HitStopLayerRestore
{
    public float restoreSpeed;
    public int clipIndex; // -1 = this layer was never frozen
}

public struct HitStopLayerRestoreList
{
    public FixedList128Bytes<HitStopLayerRestore> layers; // index = PlaybackLayer buffer index
    public byte framesWaitedForQuietCommandBuffer;
}

[BurstCompile]
public struct HitStopFreezeAndRestoreJob : IJob
{
    private const byte MaxFramesToWaitForQuietCommandBuffer = 3;

    [ReadOnly] public NativeList<Entity> frozenEntities;
    public NativeHashMap<Entity, HitStopLayerRestoreList> restoreSpeedsByFrozenEntity;
    [ReadOnly] public ComponentLookup<HitStop> hitStopLookup;
    [ReadOnly] public BufferLookup<PlaybackLayer> playbackLayerLookup;
    public BufferLookup<AnimationCommand> animationCommandLookup;
    public ComponentLookup<AnimationCommandPending> animationCommandPendingLookup;

    public void Execute()
    {
        for (int frozenIndex = 0; frozenIndex < frozenEntities.Length; frozenIndex++)
            FreezeActiveLayers(frozenEntities[frozenIndex]);

        RestoreReleasedActors();
    }

    // A layer still moving while frozen is either the first frame of the stop or a clip another system started
    // since; either way its speed is the one to restore, so it is recorded before being zeroed.
    private void FreezeActiveLayers(Entity actorEntity)
    {
        DynamicBuffer<AnimationCommand> commands = animationCommandLookup[actorEntity];
        // Someone else queued a command this frame (a death clip, a Stop). Zeroing after it would hide the new
        // clip's speed for good, so let it apply this frame and freeze it next frame with its real speed.
        if (commands.Length > 0)
            return;

        DynamicBuffer<PlaybackLayer> layers = playbackLayerLookup[actorEntity];
        bool hadRecord = restoreSpeedsByFrozenEntity.TryGetValue(actorEntity, out HitStopLayerRestoreList restoreList);
        bool recordedAnyLayer = false;

        for (int layerIndex = 0; layerIndex < layers.Length && layerIndex < restoreList.layers.Capacity; layerIndex++)
        {
            PlaybackLayer layer = layers[layerIndex];
            if ((layer.flags & PlaybackFlags.Active) == 0 || layer.speed == 0f)
                continue;

            while (restoreList.layers.Length <= layerIndex)
                restoreList.layers.Add(new HitStopLayerRestore { restoreSpeed = 0f, clipIndex = -1 });

            restoreList.layers[layerIndex] = new HitStopLayerRestore
            {
                restoreSpeed = layer.speed,
                clipIndex = layer.clipIndex
            };
            recordedAnyLayer = true;

            PlaybackApi.SetSpeed(ref commands,
                animationCommandPendingLookup.GetEnabledRefRW<AnimationCommandPending>(actorEntity),
                (byte)layerIndex, 0f);
        }

        if (recordedAnyLayer || hadRecord)
            restoreSpeedsByFrozenEntity[actorEntity] = restoreList;
    }

    private void RestoreReleasedActors()
    {
        if (restoreSpeedsByFrozenEntity.Count == 0)
            return;

        NativeArray<Entity> trackedEntities = restoreSpeedsByFrozenEntity.GetKeyArray(Allocator.Temp);
        for (int trackedIndex = 0; trackedIndex < trackedEntities.Length; trackedIndex++)
        {
            Entity actorEntity = trackedEntities[trackedIndex];
            if (!playbackLayerLookup.HasBuffer(actorEntity) || !hitStopLookup.HasComponent(actorEntity))
            {
                restoreSpeedsByFrozenEntity.Remove(actorEntity); // destroyed or stripped mid-stop
                continue;
            }

            if (hitStopLookup.IsComponentEnabled(actorEntity))
                continue;

            DynamicBuffer<AnimationCommand> commands = animationCommandLookup[actorEntity];
            HitStopLayerRestoreList restoreList = restoreSpeedsByFrozenEntity[actorEntity];
            // A command queued this frame may replace a frozen clip; restoring after it would overwrite the new
            // clip's speed. Wait for a quiet frame, but only a few: an actor commanded every frame would stay frozen forever.
            if (commands.Length > 0 && restoreList.framesWaitedForQuietCommandBuffer < MaxFramesToWaitForQuietCommandBuffer)
            {
                restoreList.framesWaitedForQuietCommandBuffer++;
                restoreSpeedsByFrozenEntity[actorEntity] = restoreList;
                continue;
            }

            DynamicBuffer<PlaybackLayer> layers = playbackLayerLookup[actorEntity];
            for (int layerIndex = 0; layerIndex < restoreList.layers.Length && layerIndex < layers.Length; layerIndex++)
            {
                HitStopLayerRestore layerRestore = restoreList.layers[layerIndex];
                PlaybackLayer layer = layers[layerIndex];
                bool layerStillHoldsFrozenClip = layerRestore.clipIndex >= 0
                    && (layer.flags & PlaybackFlags.Active) != 0
                    && layer.clipIndex == layerRestore.clipIndex
                    && layer.speed == 0f;
                if (!layerStillHoldsFrozenClip)
                    continue;

                PlaybackApi.SetSpeed(ref commands,
                    animationCommandPendingLookup.GetEnabledRefRW<AnimationCommandPending>(actorEntity),
                    (byte)layerIndex, layerRestore.restoreSpeed);
            }

            restoreSpeedsByFrozenEntity.Remove(actorEntity);
        }
        trackedEntities.Dispose();
    }
}
