using Unity.Burst;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

[BurstCompile]
[UpdateInGroup(typeof(WeatherSystemGroup))]
[UpdateAfter(typeof(WeatherBlendSystem))]
public partial struct LightningStrikeSystem : ISystem
{
    const uint RollIntervalPurpose = 3u;
    const uint StrikePurpose = 4u;

    EntityQuery lightningStrikeQuery;

    public void OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<WeatherState>();
        state.RequireForUpdate<WeatherLibrary>();
        state.RequireForUpdate<WorldClock>();
        lightningStrikeQuery = state.GetEntityQuery(ComponentType.ReadOnly<LightningStrike>());
    }

    [BurstCompile]
    public void OnUpdate(ref SystemState state)
    {
        // A strike entity lives exactly one frame: consumers read it the frame it appears, then it is destroyed here.
        state.EntityManager.DestroyEntity(lightningStrikeQuery);

        WeatherLibrary weatherLibrary = SystemAPI.GetSingleton<WeatherLibrary>();
        if (!weatherLibrary.library.IsCreated)
            return;
        ref WeatherLibraryBlob library = ref weatherLibrary.library.Value;

        Entity weatherEntity = SystemAPI.GetSingletonEntity<WeatherState>();
        if (!state.EntityManager.HasComponent<LightningStrikeTimer>(weatherEntity))
        {
            state.EntityManager.AddComponentData(weatherEntity, new LightningStrikeTimer
            {
                secondsUntilNextStrike = -1f,
                strikeCounter = 0,
                lastSeenTotalWorldSeconds = -1d
            });
            return;
        }

        // Structural changes below invalidate RefRW, so work on a copy and write it back.
        LightningStrikeTimer timer = state.EntityManager.GetComponentData<LightningStrikeTimer>(weatherEntity);
        WeatherState weatherState = SystemAPI.GetComponent<WeatherState>(weatherEntity);
        double totalWorldSeconds = SystemAPI.GetSingleton<WorldClock>().totalWorldSeconds;

        // Negative means resync after bake; a smaller clock means a load rewound it. Either way skip this frame's delta.
        if (timer.lastSeenTotalWorldSeconds < 0.0 || totalWorldSeconds < timer.lastSeenTotalWorldSeconds)
        {
            timer.lastSeenTotalWorldSeconds = totalWorldSeconds;
            state.EntityManager.SetComponentData(weatherEntity, timer);
            return;
        }

        float elapsedGameSeconds = (float)(totalWorldSeconds - timer.lastSeenTotalWorldSeconds);
        timer.lastSeenTotalWorldSeconds = totalWorldSeconds;

        if (weatherState.lightningMaxSeconds <= 0f)
        {
            timer.secondsUntilNextStrike = -1f;
            state.EntityManager.SetComponentData(weatherEntity, timer);
            return;
        }

        // The trade board's seed is 0 until the first week's orders are rolled, so fall back rather than freeze the weather.
        uint worldSeed = WeatherScheduleSystem.FallbackWorldSeed;
        if (SystemAPI.TryGetSingleton<TradeBoard>(out TradeBoard tradeBoard) && tradeBoard.worldSeed != 0u)
            worldSeed = tradeBoard.worldSeed;

        if (timer.secondsUntilNextStrike < 0f)
        {
            Random intervalRandom = WeatherScheduleSystem.RandomFor(worldSeed, timer.strikeCounter, RollIntervalPurpose);
            timer.secondsUntilNextStrike = RollIntervalSeconds(weatherState, ref intervalRandom);
            state.EntityManager.SetComponentData(weatherEntity, timer);
            return;
        }

        timer.secondsUntilNextStrike -= elapsedGameSeconds;
        if (timer.secondsUntilNextStrike > 0f)
        {
            state.EntityManager.SetComponentData(weatherEntity, timer);
            return;
        }

        Random random = WeatherScheduleSystem.RandomFor(worldSeed, timer.strikeCounter, StrikePurpose);

        float3 centre = float3.zero;
        foreach (RefRO<LocalTransform> playerTransform in SystemAPI.Query<RefRO<LocalTransform>>().WithAll<Player>())
        {
            centre = playerTransform.ValueRO.Position;
            break;
        }

        float3 rollPoint = RollStrikePoint(centre, library.strikeRollRadiusMetres, ref random);

        Entity nearestRod = Entity.Null;
        float nearestRodDistanceSquared = library.rodCatchRadiusMetres * library.rodCatchRadiusMetres;
        foreach ((RefRO<LocalTransform> rodTransform, Entity rodEntity) in
                 SystemAPI.Query<RefRO<LocalTransform>>().WithAll<LightningRod>().WithEntityAccess())
        {
            float distanceSquared = math.distancesq(rodTransform.ValueRO.Position.xz, rollPoint.xz);
            if (distanceSquared > nearestRodDistanceSquared)
                continue;
            nearestRodDistanceSquared = distanceSquared;
            nearestRod = rodEntity;
        }

        float3 strikePosition = rollPoint;
        Entity struckEntity = Entity.Null;
        byte wasRodCatch = 0;
        if (nearestRod != Entity.Null && random.NextFloat() < library.rodCatchChance01)
        {
            LocalTransform rodTransform = SystemAPI.GetComponent<LocalTransform>(nearestRod);
            strikePosition = rodTransform.Position;
            if (SystemAPI.HasComponent<Caravan>(nearestRod))
                strikePosition = rodTransform.TransformPoint(SystemAPI.GetComponent<Caravan>(nearestRod).chimneyTopLocalOffset);
            struckEntity = nearestRod;
            wasRodCatch = 1;
        }

        timer.strikeCounter++;
        timer.secondsUntilNextStrike = RollIntervalSeconds(weatherState, ref random);

        Entity strikeEntity = state.EntityManager.CreateEntity();
        state.EntityManager.AddComponentData(strikeEntity, new LightningStrike
        {
            position = strikePosition,
            energy = 1f,
            struckEntity = struckEntity,
            wasRodCatch = wasRodCatch,
            strikeSequence = timer.strikeCounter
        });
        state.EntityManager.SetComponentData(weatherEntity, timer);
    }

    public static float RollIntervalSeconds(WeatherState weatherState, ref Random random)
    {
        float low = math.min(weatherState.lightningMinSeconds, weatherState.lightningMaxSeconds);
        return random.NextFloat(low, weatherState.lightningMaxSeconds);
    }

    public static float3 RollStrikePoint(float3 centre, float radius, ref Random random)
    {
        float distance = radius * math.sqrt(random.NextFloat());
        float angle = random.NextFloat() * (2f * math.PI);
        return new float3(centre.x + distance * math.cos(angle), centre.y, centre.z + distance * math.sin(angle));
    }
}
