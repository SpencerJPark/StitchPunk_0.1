using DotsAnimationToolkit;
using DotsMovementToolkit;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Physics;
using Unity.Transforms;

// Decides for and moves every animal (Wildlife_System.md). Animals are not units: no brain, no pathfinding, no collider.
// Each job is single-threaded on purpose: a few dozen animals at most.
[UpdateInGroup(typeof(CrowdLifeSystemGroup))]
[BurstCompile]
public partial struct WildlifeBehaviourSystem : ISystem
{
    private ComponentLookup<Dead> deadLookup;
    private ComponentLookup<Health> healthLookup;
    private ComponentLookup<Staggered> staggeredLookup;
    private ComponentLookup<Minion> minionLookup;
    private ComponentLookup<Player> playerLookup;
    private ComponentLookup<TreeFelling> treeLookup;

    [BurstCompile]
    public void OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<Animal>();
        state.RequireForUpdate<PhysicsWorldSingleton>();
        deadLookup = state.GetComponentLookup<Dead>(true);
        healthLookup = state.GetComponentLookup<Health>(true);
        staggeredLookup = state.GetComponentLookup<Staggered>(true);
        minionLookup = state.GetComponentLookup<Minion>(true);
        playerLookup = state.GetComponentLookup<Player>(true);
        treeLookup = state.GetComponentLookup<TreeFelling>(true);
    }

    [BurstCompile]
    public void OnUpdate(ref SystemState state)
    {
        deadLookup.Update(ref state);
        healthLookup.Update(ref state);
        staggeredLookup.Update(ref state);
        minionLookup.Update(ref state);
        playerLookup.Update(ref state);
        treeLookup.Update(ref state);

        NativeList<PersonSighting> people = new NativeList<PersonSighting>(64, state.WorldUpdateAllocator);
        NativeList<AnimalSighting> animals = new NativeList<AnimalSighting>(64, state.WorldUpdateAllocator);
        NativeList<float3> gunshots = new NativeList<float3>(8, state.WorldUpdateAllocator);

        state.Dependency = new SightPeopleJob { people = people, healthLookup = healthLookup, minionLookup = minionLookup, playerLookup = playerLookup }.Schedule(state.Dependency);
        state.Dependency = new SightAnimalsJob { animals = animals, deadLookup = deadLookup }.Schedule(state.Dependency);
        state.Dependency = new HearGunshotsJob { gunshots = gunshots }.Schedule(state.Dependency);

        AnimalBehaviourJob behaviourJob = new AnimalBehaviourJob
        {
            deltaTime = math.min(SystemAPI.Time.DeltaTime, 0.1f),
            isNight = SystemAPI.TryGetSingleton(out WorldClock worldClock) && WildlifeRules.IsNight(worldClock.timeOfDay01),
            people = people,
            animals = animals,
            gunshots = gunshots,
            collisionWorld = SystemAPI.GetSingleton<PhysicsWorldSingleton>().CollisionWorld,
            deadLookup = deadLookup,
            healthLookup = healthLookup,
            staggeredLookup = staggeredLookup,
            treeLookup = treeLookup,
        };
        if (SystemAPI.TryGetSingleton(out AnimationToolkitCameraData cameraData))
        {
            behaviourJob.flatCameraForward = math.normalizesafe(new float3(cameraData.forward.x, 0f, cameraData.forward.z));
        }
        if (SystemAPI.TryGetSingleton(out NavGridConfig navGridConfig)
            && SystemAPI.TryGetSingleton(out NavGridCostMap navGridCostMap)
            && SystemAPI.TryGetSingleton(out NavGridSettings navGridSettings)
            && navGridCostMap.costs.IsCreated)
        {
            behaviourJob.hasNavGrid = true;
            behaviourJob.navGridConfig = navGridConfig;
            behaviourJob.navGridCosts = navGridCostMap.costs;
            behaviourJob.wallCost = navGridSettings.wallCost;
        }
        else
        {
            // A job may not hold an uncreated container, even one it never reads.
            behaviourJob.navGridCosts = CollectionHelper.CreateNativeArray<byte>(1, state.WorldUpdateAllocator);
        }
        state.Dependency = behaviourJob.Schedule(state.Dependency);
    }
}

public struct PersonSighting
{
    public Entity entity;
    public float3 position;
    public bool isPlayer;
    public bool isOnPlayerSide;
}

public struct AnimalSighting
{
    public Entity entity;
    public AnimalKind kind;
    public AnimalActivity activity;
    public int groupId;
    public float3 position;
    public float3 heading;
    public float3 goal;
    public float3 home;
    public float activitySecondsLeft;
}

[BurstCompile]
[WithAny(typeof(UnitData), typeof(Player))]
[WithNone(typeof(Dead))]
public partial struct SightPeopleJob : IJobEntity
{
    public NativeList<PersonSighting> people;
    [ReadOnly] public ComponentLookup<Health> healthLookup;
    [ReadOnly] public ComponentLookup<Minion> minionLookup;
    [ReadOnly] public ComponentLookup<Player> playerLookup;

    private void Execute(Entity entity, in LocalTransform transform)
    {
        // A fallen player has no Dead switched on: game over is its own state.
        if (healthLookup.TryGetComponent(entity, out Health health) && health.healthAmount <= 0) return;
        bool isPlayer = playerLookup.HasComponent(entity);
        people.Add(new PersonSighting
        {
            entity = entity,
            position = transform.Position,
            isPlayer = isPlayer,
            // Every unit carries Minion; it is switched on only for the player's own.
            isOnPlayerSide = isPlayer
                || (minionLookup.HasComponent(entity) && minionLookup.IsComponentEnabled(entity)),
        });
    }
}

[BurstCompile]
public partial struct SightAnimalsJob : IJobEntity
{
    public NativeList<AnimalSighting> animals;
    [ReadOnly] public ComponentLookup<Dead> deadLookup;

    private void Execute(Entity entity, in Animal animal, in LocalTransform transform)
    {
        if (EntityUtils.IsDead(in deadLookup, entity)) return;
        animals.Add(new AnimalSighting
        {
            entity = entity,
            kind = animal.kind,
            activity = animal.activity,
            groupId = animal.groupId,
            position = transform.Position,
            heading = animal.heading,
            goal = animal.goal,
            home = animal.home,
            activitySecondsLeft = animal.activitySecondsLeft,
        });
    }
}

[BurstCompile]
public partial struct HearGunshotsJob : IJobEntity
{
    public NativeList<float3> gunshots;

    private void Execute(in Projectile projectile)
    {
        gunshots.Add(projectile.origin);
    }
}

[BurstCompile]
public partial struct AnimalBehaviourJob : IJobEntity
{
    public float deltaTime;
    public bool isNight;
    public float3 flatCameraForward;   // zero without a camera
    public bool hasNavGrid;
    public NavGridConfig navGridConfig;
    public byte wallCost;
    [ReadOnly] public NativeList<PersonSighting> people;
    [ReadOnly] public NativeList<AnimalSighting> animals;
    [ReadOnly] public NativeList<float3> gunshots;
    [ReadOnly] public NativeArray<byte> navGridCosts;
    [ReadOnly] public CollisionWorld collisionWorld;
    [ReadOnly] public ComponentLookup<Dead> deadLookup;
    [ReadOnly] public ComponentLookup<Health> healthLookup;
    [ReadOnly] public ComponentLookup<Staggered> staggeredLookup;
    [ReadOnly] public ComponentLookup<TreeFelling> treeLookup;

    private void Execute(Entity entity, ref Animal animal, ref LocalTransform transform)
    {
        AnimalTraits traits = ConstGameData.Wildlife.TraitsOf(animal.kind);
        float3 position = transform.Position;
        animal.activitySecondsLeft -= deltaTime;
        animal.secondsUntilNextThought -= deltaTime;
        animal.secondsUntilNextSwerve -= deltaTime;

        if (EntityUtils.IsDead(in deadLookup, entity))
        {
            LieDead(ref animal);
            return;
        }

        bool wasHurt = NoticeHurt(entity, ref animal);
        if (staggeredLookup.HasComponent(entity) && staggeredLookup.IsComponentEnabled(entity))
        {
            // Parried: the bite is lost and it stands there until the stagger ticks off.
            Begin(ref animal, AnimalActivity.Recovering, 0f);
            animal.speedNow = 0f;
            return;
        }

        if (wasHurt || animal.secondsUntilNextThought <= 0f)
        {
            animal.secondsUntilNextThought = animal.random.NextFloat(
                ConstGameData.Wildlife.THINK_SECONDS_MIN, ConstGameData.Wildlife.THINK_SECONDS_MAX);
            if (WildlifeRules.IsPredator(animal.kind)) ThinkAsPredator(entity, ref animal, in traits, position, wasHurt);
            else ThinkAsPrey(entity, ref animal, in traits, position, wasHurt);
        }

        if (animal.activity == AnimalActivity.Flying) position = Fly(entity, ref animal, in traits, position);
        else if (animal.activity == AnimalActivity.UpATree) position = SitUpATree(ref animal, position);
        else position = Walk(ref animal, in traits, position);

        transform.Position = position;
    }

    private void LieDead(ref Animal animal)
    {
        if (animal.activity != AnimalActivity.Dead)
        {
            Begin(ref animal, AnimalActivity.Dead, ConstGameData.Wildlife.CARCASS_SECONDS);
            animal.speedNow = 0f;
            animal.quarry = Entity.Null;
        }
        animal.height = math.max(0f, animal.height - ConstGameData.Wildlife.FALL_SPEED * deltaTime);
    }

    private bool NoticeHurt(Entity entity, ref Animal animal)
    {
        if (!healthLookup.TryGetComponent(entity, out Health health)) return false;
        bool wasHurt = health.healthAmount < animal.lastSeenHealth;
        animal.lastSeenHealth = health.healthAmount;
        return wasHurt;
    }

    private static void Begin(ref Animal animal, AnimalActivity activity, float seconds)
    {
        animal.activity = activity;
        animal.activitySecondsLeft = seconds;
    }

    // ---- Birds, rabbits, squirrels, deer ----

    private void ThinkAsPrey(Entity entity, ref Animal animal, in AnimalTraits traits, float3 position, bool wasHurt)
    {
        if (animal.activity == AnimalActivity.Flying)
        {
            AgreeOnLandingSpot(entity, ref animal);
            return;
        }

        bool sawThreat = FindNearestThreat(position, out float3 threatPosition, out float threatDistance);
        bool isThreatClose = sawThreat && threatDistance < traits.fleeMetres;
        bool heardGunshot = HearGunshot(position, out float3 gunshotPosition);
        bool mustRun = wasHurt || heardGunshot || isThreatClose;
        float3 runFrom = isThreatClose ? threatPosition
            : heardGunshot ? gunshotPosition
            : sawThreat ? threatPosition : position - animal.heading;

        if (animal.activity == AnimalActivity.UpATree)
        {
            if (mustRun) animal.activitySecondsLeft = ConstGameData.Wildlife.SQUIRREL_UP_A_TREE_SECONDS;
            return;
        }

        AnimalSighting alarmedFriend = default;
        bool friendIsAlarmed = !mustRun && animal.activity != AnimalActivity.Fleeing
            && FindAlarmedFriend(entity, in animal, out alarmedFriend);

        if (animal.kind == AnimalKind.Bird)
        {
            if (mustRun) TakeOff(ref animal, position, runFrom);
            else if (friendIsAlarmed) FollowFlock(ref animal, in alarmedFriend);
            else LiveQuietly(entity, ref animal, in traits, position, sawThreat, threatDistance, threatPosition);
            return;
        }

        if (mustRun)
        {
            // Keep the first escape line while it lasts: a new one every thought looks like dithering.
            bool needsNewLine = animal.activity != AnimalActivity.Fleeing || wasHurt || animal.activitySecondsLeft <= 0f
                || !WildlifeRules.StillLeadsAway(position, animal.goal, runFrom);
            if (needsNewLine) RunAway(ref animal, position, runFrom);
            else animal.activitySecondsLeft = math.max(animal.activitySecondsLeft, 0.5f);
            return;
        }
        if (friendIsAlarmed)
        {
            RunAway(ref animal, position, position - alarmedFriend.heading);
            return;
        }
        if (animal.activity == AnimalActivity.Fleeing)
        {
            if (animal.activitySecondsLeft > 0f) return;
            if (!TreeStands(animal.homeTree)) animal.home = position;
            Begin(ref animal, AnimalActivity.Watching, ConstGameData.Wildlife.WATCH_SECONDS);
            return;
        }
        LiveQuietly(entity, ref animal, in traits, position, sawThreat, threatDistance, threatPosition);
    }

    private void RunAway(ref Animal animal, float3 position, float3 runFrom)
    {
        Begin(ref animal, AnimalActivity.Fleeing, ConstGameData.Wildlife.FLEE_SECONDS);
        animal.secondsUntilNextSwerve = ConstGameData.Wildlife.RABBIT_ZIGZAG_SECONDS;
        if (TreeStands(animal.homeTree))
        {
            animal.goal = animal.home;
            return;
        }
        float spread = animal.random.NextFloat(-ConstGameData.Wildlife.FLEE_SPREAD_RADIANS, ConstGameData.Wildlife.FLEE_SPREAD_RADIANS);
        animal.goal = WildlifeRules.FleeGoal(position, runFrom, spread);
    }

    private void LiveQuietly(Entity entity, ref Animal animal, in AnimalTraits traits, float3 position,
        bool sawThreat, float threatDistance, float3 threatPosition)
    {
        if (animal.activity != AnimalActivity.Watching && sawThreat && threatDistance < traits.sightMetres
            && animal.random.NextFloat() < ConstGameData.Wildlife.WATCH_CHANCE_PER_THOUGHT)
        {
            Begin(ref animal, AnimalActivity.Watching, ConstGameData.Wildlife.WATCH_SECONDS);
            animal.heading = WildlifeRules.FlatDirection(position, threatPosition, animal.heading);
            return;
        }
        RestOrWander(entity, ref animal, in traits, position);
    }

    private void RestOrWander(Entity entity, ref Animal animal, in AnimalTraits traits, float3 position)
    {
        if (animal.activitySecondsLeft > 0f) return;

        bool hasRested = animal.activity != AnimalActivity.Wandering;
        if (hasRested && animal.kind == AnimalKind.Bird
            && animal.random.NextFloat() < ConstGameData.Wildlife.BIRDS_LEAVE_FOR_NO_REASON_CHANCE)
        {
            TakeOff(ref animal, position, position - animal.heading);
            return;
        }
        if (!hasRested || animal.random.NextFloat() > ConstGameData.Wildlife.MOVE_RATHER_THAN_REST_CHANCE)
        {
            Begin(ref animal, AnimalActivity.Resting, animal.random.NextFloat(traits.restSecondsMin, traits.restSecondsMax));
            return;
        }

        if (animal.kind != AnimalKind.Squirrel) StayWithTheGroup(entity, ref animal);
        float3 direction = WildlifeRules.TurnFlat(new float3(1f, 0f, 0f), animal.random.NextFloat(0f, 2f * math.PI));
        animal.goal = animal.home + direction * animal.random.NextFloat(0.3f, 1f) * traits.wanderMetres;
        float walkSeconds = math.distance(animal.goal.xz, position.xz) / math.max(0.1f, traits.walkSpeed);
        Begin(ref animal, AnimalActivity.Wandering, math.min(walkSeconds + 0.5f, 12f));
    }

    // The first animal of a group in the list leads; the rest wander around wherever it calls home.
    private void StayWithTheGroup(Entity entity, ref Animal animal)
    {
        for (int animalIndex = 0; animalIndex < animals.Length; animalIndex++)
        {
            if (animals[animalIndex].groupId != animal.groupId) continue;
            if (animals[animalIndex].entity != entity) animal.home = animals[animalIndex].home;
            return;
        }
    }

    private bool FindAlarmedFriend(Entity entity, in Animal animal, out AnimalSighting alarmedFriend)
    {
        alarmedFriend = default;
        bool isBird = animal.kind == AnimalKind.Bird;
        AnimalActivity alarm = isBird ? AnimalActivity.Flying : AnimalActivity.Fleeing;
        // Only a fresh alarm counts, or two friends would keep each other running for ever.
        float freshAbove = isBird
            ? ConstGameData.Wildlife.GROUP_ALARM_SECONDS
            : ConstGameData.Wildlife.FLEE_SECONDS - ConstGameData.Wildlife.GROUP_ALARM_SECONDS;
        for (int animalIndex = 0; animalIndex < animals.Length; animalIndex++)
        {
            AnimalSighting friend = animals[animalIndex];
            if (friend.groupId != animal.groupId || friend.entity == entity) continue;
            if (friend.activity != alarm || friend.activitySecondsLeft < freshAbove) continue;
            alarmedFriend = friend;
            return true;
        }
        return false;
    }

    private bool FindNearestThreat(float3 position, out float3 threatPosition, out float threatDistance)
    {
        threatPosition = default;
        threatDistance = float.MaxValue;
        for (int personIndex = 0; personIndex < people.Length; personIndex++)
        {
            float distance = math.distance(people[personIndex].position.xz, position.xz);
            if (distance >= threatDistance) continue;
            threatDistance = distance;
            threatPosition = people[personIndex].position;
        }
        for (int animalIndex = 0; animalIndex < animals.Length; animalIndex++)
        {
            if (!WildlifeRules.IsPredator(animals[animalIndex].kind)) continue;
            float distance = math.distance(animals[animalIndex].position.xz, position.xz);
            if (distance >= threatDistance) continue;
            threatDistance = distance;
            threatPosition = animals[animalIndex].position;
        }
        return threatDistance < float.MaxValue;
    }

    private bool HearGunshot(float3 position, out float3 gunshotPosition)
    {
        for (int gunshotIndex = 0; gunshotIndex < gunshots.Length; gunshotIndex++)
        {
            gunshotPosition = gunshots[gunshotIndex];
            if (math.distance(gunshotPosition.xz, position.xz) < ConstGameData.Wildlife.GUNSHOT_SCARES_WITHIN_METRES) return true;
        }
        gunshotPosition = default;
        return false;
    }

    private bool TreeStands(Entity tree)
    {
        return treeLookup.TryGetComponent(tree, out TreeFelling felling) && felling.phase == TreeFellingPhase.Standing;
    }

    private float3 SitUpATree(ref Animal animal, float3 position)
    {
        bool comesDown = animal.activitySecondsLeft <= 0f || !TreeStands(animal.homeTree);
        float climbMetres = ConstGameData.Wildlife.SQUIRREL_CLIMB_SPEED * deltaTime;
        float heightBefore = animal.height;
        animal.speedNow = 0f;
        animal.height = math.clamp(animal.height + (comesDown ? -climbMetres : climbMetres),
            0f, ConstGameData.Wildlife.SQUIRREL_PERCH_HEIGHT_METRES);
        animal.distanceMoved += math.abs(animal.height - heightBefore);
        if (!comesDown)
        {
            position.xz = math.lerp(position.xz, animal.home.xz, math.saturate(deltaTime * 10f));
            return position;
        }
        if (animal.height > 0f) return position;

        if (!TreeStands(animal.homeTree)) animal.home = position;
        animal.goal = animal.home + animal.heading * ConstGameData.Wildlife.SQUIRREL_FROM_TREE_METRES * 2f;
        Begin(ref animal, AnimalActivity.Wandering, 1.5f);
        return position;
    }

    // ---- Flight ----

    private void TakeOff(ref Animal animal, float3 position, float3 runFrom)
    {
        float spread = animal.random.NextFloat(-ConstGameData.Wildlife.FLEE_SPREAD_RADIANS, ConstGameData.Wildlife.FLEE_SPREAD_RADIANS);
        float3 away = WildlifeRules.TurnFlat(WildlifeRules.FlatDirection(runFrom, position, animal.heading), spread);
        animal.heading = away;
        // Off the map or inside a wall: come back down where it left.
        float3 landingSpot = position + away * ConstGameData.Wildlife.FLIGHT_LANDING_METRES;
        animal.goal = IsOpenGround(landingSpot) ? landingSpot : position;
        BeginFlight(ref animal);
    }

    // The flock shares a landing spot but every bird takes its own way there.
    private void FollowFlock(ref Animal animal, in AnimalSighting leader)
    {
        float2 spread = animal.random.NextFloat2Direction() * animal.random.NextFloat(0.5f, ConstGameData.Wildlife.FLIGHT_LANDING_SPREAD_METRES);
        animal.heading = leader.heading;
        animal.goal = leader.goal + new float3(spread.x, 0f, spread.y);
        BeginFlight(ref animal);
    }

    // Birds that went up in the same instant each picked a spot of their own: the first one's counts.
    private void AgreeOnLandingSpot(Entity entity, ref Animal animal)
    {
        for (int animalIndex = 0; animalIndex < animals.Length; animalIndex++)
        {
            AnimalSighting leader = animals[animalIndex];
            if (leader.groupId != animal.groupId || leader.activity != AnimalActivity.Flying) continue;
            bool isFarFromLeadersSpot = math.distance(leader.goal.xz, animal.goal.xz) > ConstGameData.Wildlife.FLIGHT_LANDING_SPREAD_METRES * 2f;
            if (leader.entity == entity || !isFarFromLeadersSpot) return;
            float2 spread = animal.random.NextFloat2Direction() * animal.random.NextFloat(0.5f, ConstGameData.Wildlife.FLIGHT_LANDING_SPREAD_METRES);
            animal.goal = leader.goal + new float3(spread.x, 0f, spread.y);
            return;
        }
    }

    private static void BeginFlight(ref Animal animal)
    {
        animal.swerveHeading = animal.heading;
        animal.secondsUntilNextSwerve = ConstGameData.Wildlife.FLIGHT_SWERVE_SECONDS_MIN;
        Begin(ref animal, AnimalActivity.Flying, animal.random.NextFloat(
            ConstGameData.Wildlife.FLIGHT_SECONDS_MIN, ConstGameData.Wildlife.FLIGHT_SECONDS_MAX));
    }

    private float3 Fly(Entity entity, ref Animal animal, in AnimalTraits traits, float3 position)
    {
        float distanceToGoal = math.distance(animal.goal.xz, position.xz);
        bool isLanding = animal.activitySecondsLeft <= 0f;
        if (isLanding || distanceToGoal > ConstGameData.Wildlife.FLIGHT_LANDING_METRES * 1.2f)
        {
            animal.swerveHeading = WildlifeRules.FlatDirection(position, animal.goal, animal.heading);
        }
        else if (animal.secondsUntilNextSwerve <= 0f)
        {
            animal.secondsUntilNextSwerve = animal.random.NextFloat(
                ConstGameData.Wildlife.FLIGHT_SWERVE_SECONDS_MIN, ConstGameData.Wildlife.FLIGHT_SWERVE_SECONDS_MAX);
            animal.swerveHeading = WildlifeRules.TurnFlat(animal.heading, animal.random.NextFloat(
                -ConstGameData.Wildlife.FLIGHT_SWERVE_RADIANS, ConstGameData.Wildlife.FLIGHT_SWERVE_RADIANS));
        }

        // On the final approach it slows with the distance left, or it would circle the spot for ever.
        bool isOnApproach = isLanding && distanceToGoal < ConstGameData.Wildlife.FLIGHT_HEIGHT_METRES * 1.5f;
        float speed = traits.runSpeed * (0.8f + 0.25f * math.sin(animal.distanceMoved * 0.6f + entity.Index));
        float wantedHeight = ConstGameData.Wildlife.FLIGHT_HEIGHT_METRES
            + math.sin(animal.distanceMoved * 0.45f + entity.Index * 1.7f) * ConstGameData.Wildlife.FLIGHT_BOB_METRES;
        if (isOnApproach)
        {
            speed = math.clamp(distanceToGoal * 1.6f, 0.8f, speed);
            wantedHeight = math.max(0f, distanceToGoal - 0.3f) * 0.6f;
            animal.heading = animal.swerveHeading;
        }
        else
        {
            animal.heading = WildlifeRules.SteerFlat(animal.heading, animal.swerveHeading,
                ConstGameData.Wildlife.FLIGHT_STEERING_RADIANS_PER_SECOND * deltaTime);
        }

        float climbMetres = ConstGameData.Wildlife.FLIGHT_CLIMB_SPEED * deltaTime;
        animal.height += math.clamp(wantedHeight - animal.height, -climbMetres, climbMetres);
        float stepMetres = isLanding ? math.min(speed * deltaTime, distanceToGoal) : speed * deltaTime;
        animal.speedNow = speed;
        animal.distanceMoved += stepMetres;
        position += animal.heading * stepMetres;
        position.y = GroundHeight(position);

        if (isOnApproach && animal.height <= 0.05f && distanceToGoal < 0.5f)
        {
            animal.height = 0f;
            animal.speedNow = 0f;
            animal.home = position;
            Begin(ref animal, AnimalActivity.Resting, animal.random.NextFloat(traits.restSecondsMin, traits.restSecondsMax));
        }
        return position;
    }

    // ---- Wolves and bears ----

    private void ThinkAsPredator(Entity entity, ref Animal animal, in AnimalTraits traits, float3 position, bool wasHurt)
    {
        if (animal.activity == AnimalActivity.WindingUp) return;
        bool isBusy = animal.activity == AnimalActivity.Recovering || animal.activity == AnimalActivity.Fleeing;
        if (isBusy && animal.activitySecondsLeft > 0f) return;

        // Predators only pick fights with the player. A zombie has to hurt one first, or get mixed up in a fight already going on.
        bool isInAFight = wasHurt || TryFindPerson(animal.quarry, out PersonSighting _);
        bool sawSomeone = FindNearestPlayerSide(position, !isInAFight, out PersonSighting person, out float personDistance);
        if (animal.kind == AnimalKind.Bear)
        {
            if (sawSomeone && ThinkAsBear(ref animal, in traits, in person, personDistance, position, wasHurt)) return;
        }
        else if (ThinkAsWolf(entity, ref animal, in traits, sawSomeone, in person, personDistance, position, wasHurt))
        {
            return;
        }

        if (isBusy || animal.activity == AnimalActivity.Charging || animal.activity == AnimalActivity.Stalking)
        {
            // Lost it or given up: this is home now.
            animal.quarry = Entity.Null;
            animal.home = position;
            Begin(ref animal, AnimalActivity.Resting, traits.restSecondsMin);
            return;
        }
        if (animal.activitySecondsLeft <= 0f && animal.activity != AnimalActivity.Wandering)
        {
            bool smellsSomeone = sawSomeone && isNight && animal.kind == AnimalKind.Wolf;
            float3 direction = smellsSomeone
                ? WildlifeRules.FlatDirection(animal.home, person.position, animal.heading)
                : WildlifeRules.TurnFlat(new float3(1f, 0f, 0f), animal.random.NextFloat(0f, 2f * math.PI));
            animal.home += direction * ConstGameData.Wildlife.PROWL_METRES;
        }
        RestOrWander(entity, ref animal, in traits, position);
    }

    // True while something has the wolf's attention.
    private bool ThinkAsWolf(Entity entity, ref Animal animal, in AnimalTraits traits, bool sawSomeone, in PersonSighting person,
        float personDistance, float3 position, bool wasHurt)
    {
        if (IsBadlyHurt(entity))
        {
            animal.quarry = Entity.Null;
            RunAway(ref animal, position, sawSomeone ? person.position : position - animal.heading);
            return true;
        }
        bool isAfterPerson = TryFindPerson(animal.quarry, out PersonSighting _);
        if (sawSomeone && personDistance < traits.sightMetres)
        {
            bool packIsFighting = wasHurt || isAfterPerson || FriendIsStalking(entity, in animal);
            if (WildlifeRules.WolvesDareAttack(isNight, packIsFighting, CountPlayerSideNear(person.position) - 1))
            {
                StalkOrCharge(entity, ref animal, in person, position);
                return true;
            }
        }
        if (FindNearestPlayerSide(position, false, out PersonSighting nearest, out float nearestDistance)
            && nearestDistance < ConstGameData.Wildlife.WOLF_KEEPS_AWAY_METRES)
        {
            animal.quarry = Entity.Null;
            RunAway(ref animal, position, nearest.position);
            return true;
        }
        if (isAfterPerson) animal.quarry = Entity.Null;
        return HuntPrey(ref animal, position);
    }

    private void StalkOrCharge(Entity entity, ref Animal animal, in PersonSighting person, float3 position)
    {
        bool isStalking = animal.activity == AnimalActivity.Stalking && animal.quarry == person.entity;
        bool isCharging = animal.activity == AnimalActivity.Charging && animal.quarry == person.entity && animal.activitySecondsLeft > 0f;
        if (!isStalking && !isCharging)
        {
            animal.quarry = person.entity;
            Begin(ref animal, AnimalActivity.Stalking, animal.random.NextFloat(
                ConstGameData.Wildlife.WOLF_CIRCLE_SECONDS_MIN, ConstGameData.Wildlife.WOLF_CIRCLE_SECONDS_MAX));
        }
        else if (isStalking && animal.activitySecondsLeft <= 0f && !FriendIsAttacking(entity, in animal))
        {
            Begin(ref animal, AnimalActivity.Charging, ConstGameData.Wildlife.CHASE_SECONDS);
        }

        // Odd and even wolves circle opposite ways, so the pack opens up around its target.
        float bearingOffset = (entity.Index & 1) == 0 ? 0.7f : -0.7f;
        animal.goal = animal.activity == AnimalActivity.Stalking
            ? WildlifeRules.CirclePoint(person.position, position, bearingOffset)
            : person.position;
    }

    // True while the bear has its mind on someone.
    private bool ThinkAsBear(ref Animal animal, in AnimalTraits traits, in PersonSighting person, float personDistance, float3 position, bool wasHurt)
    {
        bool isCharging = animal.activity == AnimalActivity.Charging || animal.activity == AnimalActivity.Recovering;
        if (wasHurt || isCharging)
        {
            bool isTiredOfIt = animal.activity == AnimalActivity.Charging && animal.activitySecondsLeft <= 0f;
            if (!wasHurt && (isTiredOfIt || personDistance > ConstGameData.Wildlife.BEAR_GIVES_UP_METRES)) return false;
            if (wasHurt || animal.activity != AnimalActivity.Charging)
            {
                Begin(ref animal, AnimalActivity.Charging, ConstGameData.Wildlife.CHASE_SECONDS);
            }
            animal.quarry = person.entity;
            animal.goal = person.position;
            return true;
        }

        if (personDistance > traits.fleeMetres) return false;
        animal.heading = WildlifeRules.FlatDirection(position, person.position, animal.heading);
        if (animal.activity != AnimalActivity.Watching)
        {
            Begin(ref animal, AnimalActivity.Watching, ConstGameData.Wildlife.BEAR_WARNING_SECONDS);
        }
        else if (animal.activitySecondsLeft <= 0f)
        {
            animal.quarry = person.entity;
            animal.goal = person.position;
            Begin(ref animal, AnimalActivity.Charging, ConstGameData.Wildlife.CHASE_SECONDS);
        }
        return true;
    }

    private bool HuntPrey(ref Animal animal, float3 position)
    {
        if (animal.quarry != Entity.Null)
        {
            if (EntityUtils.IsDead(in deadLookup, animal.quarry))
            {
                animal.quarry = Entity.Null;
                animal.home = position;
                Begin(ref animal, AnimalActivity.Resting, ConstGameData.Wildlife.EATING_SECONDS);
                return true;
            }
            if (!TryFindAnimal(animal.quarry, out AnimalSighting chased)) return false;
            if (animal.activity == AnimalActivity.Recovering) Begin(ref animal, AnimalActivity.Charging, ConstGameData.Wildlife.CHASE_SECONDS);
            animal.goal = chased.position;
            return animal.activity == AnimalActivity.Charging && animal.activitySecondsLeft > 0f;
        }

        bool isIdle = animal.activity == AnimalActivity.Wandering
            || (animal.activity == AnimalActivity.Resting && animal.activitySecondsLeft <= 0f);
        if (!isIdle) return false;

        float nearestDistance = ConstGameData.Wildlife.WOLF_HUNTS_PREY_WITHIN_METRES;
        for (int animalIndex = 0; animalIndex < animals.Length; animalIndex++)
        {
            AnimalSighting prey = animals[animalIndex];
            if (prey.kind != AnimalKind.Deer && prey.kind != AnimalKind.Rabbit) continue;
            float distance = math.distance(prey.position.xz, position.xz);
            if (distance >= nearestDistance) continue;
            nearestDistance = distance;
            animal.quarry = prey.entity;
            animal.goal = prey.position;
        }
        if (animal.quarry == Entity.Null) return false;
        Begin(ref animal, AnimalActivity.Charging, ConstGameData.Wildlife.CHASE_SECONDS);
        return true;
    }

    private bool IsBadlyHurt(Entity entity)
    {
        return healthLookup.TryGetComponent(entity, out Health health)
            && health.healthAmount < health.healthAmountMax * ConstGameData.Wildlife.WOLF_GIVES_UP_BELOW_HEALTH_SHARE;
    }

    private bool FriendIsStalking(Entity entity, in Animal animal)
    {
        for (int animalIndex = 0; animalIndex < animals.Length; animalIndex++)
        {
            AnimalSighting friend = animals[animalIndex];
            if (friend.groupId == animal.groupId && friend.entity != entity && friend.activity == AnimalActivity.Stalking) return true;
        }
        return false;
    }

    // One wolf goes in at a time and the next waits until it has recovered, or a pack kills the player before they can turn round.
    private bool FriendIsAttacking(Entity entity, in Animal animal)
    {
        for (int animalIndex = 0; animalIndex < animals.Length; animalIndex++)
        {
            AnimalSighting friend = animals[animalIndex];
            if (friend.groupId != animal.groupId || friend.entity == entity) continue;
            if (friend.activity == AnimalActivity.Charging || friend.activity == AnimalActivity.WindingUp
                || friend.activity == AnimalActivity.Recovering) return true;
            // Several can be waiting for their turn: the lowest index goes first, or they would all start together.
            bool isWaitingToo = friend.activity == AnimalActivity.Stalking && friend.activitySecondsLeft <= 0f;
            if (isWaitingToo && friend.entity.Index < entity.Index) return true;
        }
        return false;
    }

    private bool FindNearestPlayerSide(float3 position, bool onlyThePlayer, out PersonSighting nearest, out float nearestDistance)
    {
        nearest = default;
        nearestDistance = float.MaxValue;
        for (int personIndex = 0; personIndex < people.Length; personIndex++)
        {
            if (!people[personIndex].isOnPlayerSide || (onlyThePlayer && !people[personIndex].isPlayer)) continue;
            float distance = math.distance(people[personIndex].position.xz, position.xz);
            if (distance >= nearestDistance) continue;
            nearestDistance = distance;
            nearest = people[personIndex];
        }
        return nearestDistance < float.MaxValue;
    }

    private int CountPlayerSideNear(float3 centre)
    {
        int count = 0;
        for (int personIndex = 0; personIndex < people.Length; personIndex++)
        {
            if (people[personIndex].isOnPlayerSide
                && math.distance(people[personIndex].position.xz, centre.xz) < ConstGameData.Wildlife.COMPANY_WITHIN_METRES) count++;
        }
        return count;
    }

    private bool TryFindPerson(Entity entity, out PersonSighting found)
    {
        for (int personIndex = 0; personIndex < people.Length; personIndex++)
        {
            found = people[personIndex];
            if (found.entity == entity) return true;
        }
        found = default;
        return false;
    }

    private bool TryFindAnimal(Entity entity, out AnimalSighting found)
    {
        for (int animalIndex = 0; animalIndex < animals.Length; animalIndex++)
        {
            found = animals[animalIndex];
            if (found.entity == entity) return true;
        }
        found = default;
        return false;
    }

    private bool TryFindQuarry(Entity quarry, out float3 quarryPosition)
    {
        if (TryFindPerson(quarry, out PersonSighting person))
        {
            quarryPosition = person.position;
            return true;
        }
        bool foundAnimal = TryFindAnimal(quarry, out AnimalSighting prey);
        quarryPosition = prey.position;
        return foundAnimal;
    }

    // ---- On foot ----

    private float3 Walk(ref Animal animal, in AnimalTraits traits, float3 position)
    {
        animal.height = math.max(0f, animal.height - ConstGameData.Wildlife.FALL_SPEED * deltaTime);
        if (animal.activity == AnimalActivity.Charging) TryStartBite(ref animal, in traits, position);
        else if (animal.activity == AnimalActivity.WindingUp) FinishBite(ref animal, in traits, position);

        float wantedSpeed = 0f;
        if (animal.activity == AnimalActivity.Fleeing || animal.activity == AnimalActivity.Charging) wantedSpeed = traits.runSpeed;
        else if (animal.activity == AnimalActivity.Stalking) wantedSpeed = math.lerp(traits.walkSpeed, traits.runSpeed, 0.5f);
        else if (animal.activity == AnimalActivity.Wandering) wantedSpeed = traits.walkSpeed;

        float3 toGoal = animal.goal - position;
        toGoal.y = 0f;
        float distanceToGoal = math.length(toGoal);
        bool isRunningUpATree = animal.activity == AnimalActivity.Fleeing && TreeStands(animal.homeTree);
        // The trunk is a wall on the nav grid, so a squirrel is there as soon as it is beside it.
        bool arrived = distanceToGoal < (isRunningUpATree
            ? ConstGameData.Wildlife.SQUIRREL_FROM_TREE_METRES : ConstGameData.Wildlife.ARRIVED_METRES);
        if (arrived && wantedSpeed > 0f)
        {
            wantedSpeed = 0f;
            if (isRunningUpATree) Begin(ref animal, AnimalActivity.UpATree, ConstGameData.Wildlife.SQUIRREL_UP_A_TREE_SECONDS);
            else if (animal.activity == AnimalActivity.Wandering || animal.activity == AnimalActivity.Fleeing) animal.activitySecondsLeft = 0f;
        }
        animal.speedNow = math.lerp(animal.speedNow, wantedSpeed, math.saturate(ConstGameData.Wildlife.SPEED_CHANGE_PER_SECOND * deltaTime));
        if (animal.speedNow < 0.05f || arrived)
        {
            position.y = GroundHeight(position);
            return position;
        }

        float3 wantedHeading = math.normalizesafe(toGoal, animal.heading);
        if (animal.kind == AnimalKind.Rabbit && animal.activity == AnimalActivity.Fleeing)
        {
            wantedHeading = WildlifeRules.TurnFlat(wantedHeading, RabbitZigzag(ref animal));
        }
        animal.heading = WildlifeRules.SteerFlat(animal.heading, wantedHeading,
            ConstGameData.Wildlife.STEERING_RADIANS_PER_SECOND * deltaTime);

        float3 wantedStep = animal.heading * math.min(animal.speedNow * deltaTime, distanceToGoal);
        float3 step = hasNavGrid
            ? NavGridStep.Resolve(position, wantedStep, navGridConfig.width, navGridConfig.height, navGridCosts,
                navGridConfig.cellSize, navGridConfig.gridOrigin, wallCost)
            : wantedStep;
        float stepMetres = math.length(step);
        if (stepMetres < math.length(wantedStep) * 0.2f) TurnFromWall(ref animal, position);
        animal.distanceMoved += stepMetres;
        position += step;
        position.y = GroundHeight(position);
        return position;
    }

    // No pathfinding: a blocked animal just picks another way to go.
    private static void TurnFromWall(ref Animal animal, float3 position)
    {
        if (animal.activity == AnimalActivity.Wandering) animal.activitySecondsLeft = 0f;
        if (animal.activity != AnimalActivity.Fleeing) return;
        float turn = animal.random.NextFloat(0.8f, 2.4f) * (animal.random.NextBool() ? 1f : -1f);
        animal.heading = WildlifeRules.TurnFlat(animal.heading, turn);
        animal.goal = position + animal.heading * ConstGameData.Wildlife.FLEE_DISTANCE_METRES * 0.5f;
    }

    private static float RabbitZigzag(ref Animal animal)
    {
        if (animal.secondsUntilNextSwerve <= -ConstGameData.Wildlife.RABBIT_ZIGZAG_SECONDS)
        {
            animal.secondsUntilNextSwerve = ConstGameData.Wildlife.RABBIT_ZIGZAG_SECONDS;
        }
        return animal.secondsUntilNextSwerve > 0f
            ? ConstGameData.Wildlife.RABBIT_ZIGZAG_RADIANS
            : -ConstGameData.Wildlife.RABBIT_ZIGZAG_RADIANS;
    }

    private void TryStartBite(ref Animal animal, in AnimalTraits traits, float3 position)
    {
        if (!TryFindQuarry(animal.quarry, out float3 quarryPosition)) return;
        animal.goal = quarryPosition;
        if (animal.kind == AnimalKind.Wolf && math.any(flatCameraForward != 0f) && TryFindPerson(animal.quarry, out PersonSighting _)
            && WildlifeRules.TryFindStrikePointInSight(position, quarryPosition, flatCameraForward, traits.biteMetres, out float3 strikePoint))
        {
            animal.goal = strikePoint;
            return;
        }
        if (math.distance(quarryPosition.xz, position.xz) > traits.biteMetres) return;
        animal.heading = WildlifeRules.FlatDirection(position, quarryPosition, animal.heading);
        animal.speedNow = 0f;
        Begin(ref animal, AnimalActivity.WindingUp, ConstGameData.Wildlife.BITE_WIND_UP_SECONDS);
    }

    private void FinishBite(ref Animal animal, in AnimalTraits traits, float3 position)
    {
        if (animal.activitySecondsLeft > 0f) return;
        bool isInReach = TryFindQuarry(animal.quarry, out float3 quarryPosition)
            && math.distance(quarryPosition.xz, position.xz) <= traits.biteMetres + ConstGameData.Wildlife.BITE_REACH_EXTRA_METRES;
        if (isInReach) animal.biteTarget = animal.quarry;
        Begin(ref animal, AnimalActivity.Recovering, ConstGameData.Wildlife.BITE_RECOVER_SECONDS);
    }

    private bool IsOpenGround(float3 position)
    {
        return !hasNavGrid || PathfindingUtils.IsWalkable(position, navGridConfig.width, navGridConfig.height, navGridCosts,
            navGridConfig.cellSize, navGridConfig.gridOrigin, wallCost);
    }

    private float GroundHeight(float3 position)
    {
        GroundProbe.TryFindGroundHeight(in collisionWorld, 1u << ConstGameData.GROUND_LAYER, position, out float groundHeight);
        return groundHeight;
    }
}
