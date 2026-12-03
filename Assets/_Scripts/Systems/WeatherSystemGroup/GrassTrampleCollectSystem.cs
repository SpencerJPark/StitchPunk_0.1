using Unity.Burst;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

[UpdateInGroup(typeof(WeatherSystemGroup))]
public partial struct GrassTrampleCollectSystem : ISystem
{
    const int MaximumStampEntriesPerFrame = 4096;

    // Not Burst-compiled: creates the singleton through the managed-friendly EntityManager path.
    public void OnCreate(ref SystemState state)
    {
        Entity singletonEntity = state.EntityManager.CreateEntity(
            typeof(GrassTrampleWindowRequest), typeof(GrassTrampleStampEntry));
        state.EntityManager.SetName(singletonEntity, "GrassTrampleStampSingleton");
    }

    public void OnUpdate(ref SystemState state)
    {
        Entity singletonEntity = SystemAPI.GetSingletonEntity<GrassTrampleWindowRequest>();
        DynamicBuffer<GrassTrampleStampEntry> stampBuffer = SystemAPI.GetBuffer<GrassTrampleStampEntry>(singletonEntity);
        stampBuffer.Clear();

        GrassTrampleWindowRequest windowRequest = SystemAPI.GetComponent<GrassTrampleWindowRequest>(singletonEntity);
        if (windowRequest.sizeMetres <= 0f)
            return;

        CollectGrassTrampleStampsJob job = new CollectGrassTrampleStampsJob
        {
            windowOriginXZ = windowRequest.originXZ,
            windowSizeMetres = windowRequest.sizeMetres,
            singletonEntity = singletonEntity,
            stampBufferLookup = SystemAPI.GetBufferLookup<GrassTrampleStampEntry>(false),
        };
        state.Dependency = job.Schedule(state.Dependency);
    }

    [BurstCompile]
    partial struct CollectGrassTrampleStampsJob : IJobEntity
    {
        public float2 windowOriginXZ;
        public float windowSizeMetres;
        public Entity singletonEntity;

        [NativeDisableParallelForRestriction]
        public BufferLookup<GrassTrampleStampEntry> stampBufferLookup;

        void Execute(ref GrassTrampleStamp stamp, in LocalToWorld localToWorld)
        {
            float2 positionXZ = localToWorld.Position.xz;

            if (stamp.hasPrevious != 0)
            {
                float2 movement = positionXZ - stamp.previousPositionXZ;
                if (math.lengthsq(movement) > 1e-6f)
                {
                    stamp.directionXZ = math.normalize(movement);
                    stamp.previousPositionXZ = positionXZ;
                }
            }
            else
            {
                stamp.previousPositionXZ = positionXZ;
                stamp.hasPrevious = 1;
            }

            float2 offsetFromOrigin = positionXZ - windowOriginXZ;
            bool insideWindow = offsetFromOrigin.x >= 0f && offsetFromOrigin.y >= 0f
                                && offsetFromOrigin.x < windowSizeMetres && offsetFromOrigin.y < windowSizeMetres;
            if (!insideWindow)
                return;

            DynamicBuffer<GrassTrampleStampEntry> stampBuffer = stampBufferLookup[singletonEntity];
            if (stampBuffer.Length >= MaximumStampEntriesPerFrame)
                return;

            stampBuffer.Add(new GrassTrampleStampEntry
            {
                positionXZ = positionXZ,
                directionXZ = stamp.directionXZ,
                radiusMetres = stamp.radiusMetres,
            });
        }
    }
}
