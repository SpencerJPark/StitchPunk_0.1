using DotsMovementToolkit;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Physics;
using Unity.Transforms;

// Keeps a few groups of animals around the player: new ones appear out of view, far ones are forgotten (Wildlife_System.md).
[UpdateInGroup(typeof(SpawnSystemGroup))]
[BurstCompile]
public partial struct WildlifeSpawnSystem : ISystem
{
    private const int KindCount = 6;

    [BurstCompile]
    public void OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<WildlifeSpawner>();
        state.RequireForUpdate<Player>();
    }

    [BurstCompile]
    public void OnUpdate(ref SystemState state)
    {
        double elapsedSeconds = SystemAPI.Time.ElapsedTime;
        WildlifeSpawner spawner = SystemAPI.GetSingleton<WildlifeSpawner>();
        if (elapsedSeconds < spawner.nextPassTime) return;
        spawner.nextPassTime = elapsedSeconds + ConstGameData.Wildlife.SPAWN_PASS_SECONDS;
        if (spawner.nextPredatorTime <= 0.0)
        {
            spawner.nextPredatorTime = elapsedSeconds + ConstGameData.Wildlife.PREDATORS_FIRST_AFTER_SECONDS;
        }

        float3 playerPosition = default;
        bool hasPlayerPosition = false;
        foreach (RefRO<LocalTransform> playerTransform in SystemAPI.Query<RefRO<LocalTransform>>().WithAll<Player>())
        {
            playerPosition = playerTransform.ValueRO.Position;
            hasPlayerPosition = true;
        }
        if (!hasPlayerPosition) return;

        bool hasCameraView = SystemAPI.TryGetSingleton(out CameraView cameraView);
        ForgetFarAndRotten(ref state, playerPosition, hasCameraView, in cameraView);

        NativeArray<int> groupCounts = CountGroups(ref state);
        bool isFirstFill = !spawner.hasFilledOnce;
        spawner.hasFilledOnce = true;
        for (int kindIndex = 0; kindIndex < KindCount; kindIndex++)
        {
            AnimalKind kind = (AnimalKind)kindIndex;
            if (WildlifeRules.IsPredator(kind)) continue;
            int missingGroups = ConstGameData.Wildlife.TraitsOf(kind).groupsNearPlayer - groupCounts[kindIndex];
            // After the first fill, one group per kind per pass: animals should trickle in.
            if (!isFirstFill) missingGroups = math.min(missingGroups, 1);
            for (int groupIndex = 0; groupIndex < missingGroups; groupIndex++)
            {
                TrySpawnGroup(ref state, ref spawner, kind, playerPosition, isFirstFill, hasCameraView, in cameraView);
            }
        }

        bool predatorsAreAbout = groupCounts[(int)AnimalKind.Wolf] + groupCounts[(int)AnimalKind.Bear] > 0;
        if (predatorsAreAbout)
        {
            spawner.nextPredatorTime = elapsedSeconds + ConstGameData.Wildlife.PREDATORS_AGAIN_AFTER_SECONDS;
        }
        else if (elapsedSeconds >= spawner.nextPredatorTime)
        {
            AnimalKind predator = spawner.random.NextFloat() < ConstGameData.Wildlife.BEAR_CHANCE ? AnimalKind.Bear : AnimalKind.Wolf;
            TrySpawnGroup(ref state, ref spawner, predator, playerPosition, false, hasCameraView, in cameraView);
        }
        SystemAPI.SetSingleton(spawner);
    }

    private void ForgetFarAndRotten(ref SystemState state, float3 playerPosition, bool hasCameraView, in CameraView cameraView)
    {
        NativeList<Entity> forgotten = new NativeList<Entity>(Allocator.Temp);
        foreach ((RefRO<Animal> animal, RefRO<LocalTransform> transform, Entity entity) in
            SystemAPI.Query<RefRO<Animal>, RefRO<LocalTransform>>().WithEntityAccess())
        {
            float3 position = transform.ValueRO.Position;
            bool isRotten = animal.ValueRO.activity == AnimalActivity.Dead && animal.ValueRO.activitySecondsLeft <= 0f;
            bool isFar = math.distance(position.xz, playerPosition.xz) > ConstGameData.Wildlife.FORGET_BEYOND_METRES
                && IsOutOfView(position, hasCameraView, in cameraView);
            if (isRotten || isFar) forgotten.Add(entity);
        }
        for (int forgottenIndex = 0; forgottenIndex < forgotten.Length; forgottenIndex++)
        {
            state.EntityManager.DestroyEntity(forgotten[forgottenIndex]);
        }
        forgotten.Dispose();
    }

    private NativeArray<int> CountGroups(ref SystemState state)
    {
        NativeArray<int> groupCounts = new NativeArray<int>(KindCount, Allocator.Temp);
        NativeHashSet<int> countedGroups = new NativeHashSet<int>(16, Allocator.Temp);
        foreach (RefRO<Animal> animal in SystemAPI.Query<RefRO<Animal>>())
        {
            if (animal.ValueRO.activity == AnimalActivity.Dead) continue;
            if (countedGroups.Add(animal.ValueRO.groupId)) groupCounts[(int)animal.ValueRO.kind]++;
        }
        countedGroups.Dispose();
        return groupCounts;
    }

    private void TrySpawnGroup(ref SystemState state, ref WildlifeSpawner spawner, AnimalKind kind, float3 playerPosition,
        bool mayBeInView, bool hasCameraView, in CameraView cameraView)
    {
        Entity prefab = Entity.Null;
        DynamicBuffer<WildlifePrefab> prefabs = SystemAPI.GetSingletonBuffer<WildlifePrefab>(true);
        for (int prefabIndex = 0; prefabIndex < prefabs.Length; prefabIndex++)
        {
            if (prefabs[prefabIndex].kind == kind) prefab = prefabs[prefabIndex].prefab;
        }
        if (prefab == Entity.Null) return;

        Entity homeTree = Entity.Null;
        float3 home;
        bool foundHome = kind == AnimalKind.Squirrel
            ? TryFindTree(ref state, ref spawner, playerPosition, mayBeInView, hasCameraView, in cameraView, out homeTree, out home)
            : TryFindOpenGround(ref state, ref spawner, playerPosition, mayBeInView, hasCameraView, in cameraView, out home);
        if (!foundHome) return;

        AnimalTraits traits = ConstGameData.Wildlife.TraitsOf(kind);
        int groupId = ++spawner.nextGroupId;
        int animalCount = spawner.random.NextInt(traits.groupSizeMin, traits.groupSizeMax + 1);
        for (int animalIndex = 0; animalIndex < animalCount; animalIndex++)
        {
            float2 direction = spawner.random.NextFloat2Direction();
            float spread = kind == AnimalKind.Squirrel
                ? ConstGameData.Wildlife.SQUIRREL_FROM_TREE_METRES
                : spawner.random.NextFloat(0.3f, 1f) * ConstGameData.Wildlife.GROUP_SPREAD_METRES;
            float3 position = home + new float3(direction.x, 0f, direction.y) * spread;

            Entity spawned = state.EntityManager.Instantiate(prefab);
            Animal animal = SystemAPI.GetComponent<Animal>(spawned);
            animal.groupId = groupId;
            animal.home = home;
            animal.goal = position;
            animal.heading = new float3(direction.x, 0f, direction.y);
            animal.homeTree = homeTree;
            animal.random = new Unity.Mathematics.Random(spawner.random.NextUInt(1u, uint.MaxValue));
            animal.activitySecondsLeft = animal.random.NextFloat(0f, traits.restSecondsMax);
            SystemAPI.SetComponent(spawned, animal);
            SystemAPI.SetComponent(spawned, LocalTransform.FromPosition(position));
        }
    }

    private bool TryFindOpenGround(ref SystemState state, ref WildlifeSpawner spawner, float3 playerPosition,
        bool mayBeInView, bool hasCameraView, in CameraView cameraView, out float3 home)
    {
        float nearestMetres = mayBeInView ? ConstGameData.Wildlife.FIRST_FILL_NEAREST_METRES : ConstGameData.Wildlife.SPAWN_NEAREST_METRES;
        for (int tryIndex = 0; tryIndex < ConstGameData.Wildlife.SPAWN_TRIES; tryIndex++)
        {
            float2 direction = spawner.random.NextFloat2Direction();
            float distance = nearestMetres + spawner.random.NextFloat() * ConstGameData.Wildlife.SPAWN_RING_METRES;
            home = playerPosition + new float3(direction.x, 0f, direction.y) * distance;
            if (!mayBeInView && !IsOutOfView(home, hasCameraView, in cameraView)) continue;
            if (TryStandOnOpenGround(ref state, ref home)) return true;
        }
        home = default;
        return false;
    }

    private bool TryFindTree(ref SystemState state, ref WildlifeSpawner spawner, float3 playerPosition,
        bool mayBeInView, bool hasCameraView, in CameraView cameraView, out Entity tree, out float3 home)
    {
        tree = Entity.Null;
        home = default;
        int suitableCount = 0;
        float furthestMetres = ConstGameData.Wildlife.SPAWN_NEAREST_METRES + ConstGameData.Wildlife.SPAWN_RING_METRES;
        foreach ((RefRO<TreeFelling> felling, RefRO<LocalTransform> transform, Entity entity) in
            SystemAPI.Query<RefRO<TreeFelling>, RefRO<LocalTransform>>().WithEntityAccess())
        {
            if (felling.ValueRO.phase != TreeFellingPhase.Standing) continue;
            float3 position = transform.ValueRO.Position;
            if (math.distance(position.xz, playerPosition.xz) > furthestMetres) continue;
            if (!mayBeInView && !IsOutOfView(position, hasCameraView, in cameraView)) continue;
            // Each suitable tree takes over with chance 1/n, which picks evenly without a list.
            suitableCount++;
            if (spawner.random.NextInt(suitableCount) != 0) continue;
            tree = entity;
            home = position;
        }
        return suitableCount > 0;
    }

    private static bool IsOutOfView(float3 position, bool hasCameraView, in CameraView cameraView)
    {
        return !hasCameraView
            || math.distance(position.xz, cameraView.center.xz) > cameraView.viewRadius + ConstGameData.Wildlife.OUT_OF_VIEW_MARGIN_METRES;
    }

    private bool TryStandOnOpenGround(ref SystemState state, ref float3 position)
    {
        if (SystemAPI.TryGetSingleton(out NavGridConfig navGridConfig)
            && SystemAPI.TryGetSingleton(out NavGridCostMap navGridCostMap)
            && SystemAPI.TryGetSingleton(out NavGridSettings navGridSettings)
            && navGridCostMap.costs.IsCreated
            && !PathfindingUtils.IsWalkable(position, navGridConfig.width, navGridConfig.height, navGridCostMap.costs,
                navGridConfig.cellSize, navGridConfig.gridOrigin, navGridSettings.wallCost)) return false;

        if (!SystemAPI.TryGetSingleton(out PhysicsWorldSingleton physicsWorld)) return true;
        if (!GroundProbe.TryFindGroundHeight(physicsWorld.CollisionWorld, 1u << ConstGameData.GROUND_LAYER, position, out float groundHeight)) return false;
        position.y = groundHeight;
        return true;
    }
}
