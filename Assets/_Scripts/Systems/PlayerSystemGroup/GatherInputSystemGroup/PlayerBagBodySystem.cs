using Unity.Entities;
using Unity.Mathematics;
using Unity.Physics;
using Unity.Transforms;

// Holding E over a dead NPC ties it up in a burlap sack; E on a sack puts it over the player's shoulder (BodySacks_System.md).
// What happens while it is carried is PlayerBodyCarrySystem's. Main-thread: structural changes on a key press.
[UpdateInGroup(typeof(GatherInputSystemGroup))]
[UpdateBefore(typeof(PlayerHarvestSystem))]
public partial struct PlayerBagBodySystem : ISystem
{
    private EntityQuery playerWhoNeverCarriedQuery;

    public void OnCreate(ref SystemState state)
    {
        playerWhoNeverCarriedQuery = SystemAPI.QueryBuilder().WithAll<Player>().WithAbsent<PlayerBodyCarry>().Build();
        state.RequireForUpdate<Player>();
        state.RequireForUpdate<BodySackPrefab>();
    }

    public void OnUpdate(ref SystemState state)
    {
        EntityManager entityManager = state.EntityManager;
        Entity playerEntity = SystemAPI.GetSingletonEntity<Player>();

        // Added here rather than baked: the player in a save from before sacks has neither.
        if (!playerWhoNeverCarriedQuery.IsEmptyIgnoreFilter)
        {
            entityManager.AddComponent(playerEntity, new ComponentTypeSet(ComponentType.ReadWrite<PlayerBagging>(), ComponentType.ReadWrite<PlayerBodyCarry>()));
            entityManager.SetComponentEnabled<PlayerBagging>(playerEntity, false);
            entityManager.SetComponentEnabled<PlayerBodyCarry>(playerEntity, false);
        }

        bool interactPressed = entityManager.IsComponentEnabled<OnInteractPlayerInput>(playerEntity);
        bool isBagging = entityManager.IsComponentEnabled<PlayerBagging>(playerEntity);
        if (!interactPressed && !isBagging) return;

        Entity targetEntity = entityManager.IsComponentEnabled<Target>(playerEntity)
            ? entityManager.GetComponentData<Target>(playerEntity).entity
            : Entity.Null;

        if (interactPressed && entityManager.HasComponent<BodySack>(targetEntity))
        {
            entityManager.SetComponentEnabled<OnInteractPlayerInput>(playerEntity, false);
            entityManager.SetComponentEnabled<PlayerBagging>(playerEntity, false);
            PickUp(entityManager, playerEntity, targetEntity);
            return;
        }

        if (!isBagging)
        {
            if (!BodySackRules.CanBeBagged(entityManager, targetEntity)) return;
            entityManager.SetComponentEnabled<OnInteractPlayerInput>(playerEntity, false);
            entityManager.SetComponentData(playerEntity, new PlayerBagging { body = targetEntity, timer = 0f });
            entityManager.SetComponentEnabled<PlayerBagging>(playerEntity, true);
        }

        PlayerBagging bagging = entityManager.GetComponentData<PlayerBagging>(playerEntity);
        if (!entityManager.IsComponentEnabled<InteractHeldPlayerInput>(playerEntity) || targetEntity != bagging.body
            || !BodySackRules.CanBeBagged(entityManager, bagging.body))
        {
            entityManager.SetComponentEnabled<PlayerBagging>(playerEntity, false);
            return;
        }

        bagging.timer += SystemAPI.Time.DeltaTime;
        entityManager.SetComponentData(playerEntity, bagging);
        if (bagging.timer < ConstGameData.Gathering.BAG_BODY_SECONDS) return;

        entityManager.SetComponentEnabled<PlayerBagging>(playerEntity, false);
        float3 bodyPosition = entityManager.GetComponentData<LocalTransform>(bagging.body).Position;
        if (SystemAPI.TryGetSingleton(out PhysicsWorldSingleton physicsWorld)
            && GroundProbe.TryFindGroundHeight(physicsWorld.CollisionWorld, 1u << ConstGameData.GROUND_LAYER, bodyPosition, out float groundHeight))
            bodyPosition.y = groundHeight;
        ReplaceBodyWithSack(entityManager, bagging.body, SystemAPI.GetSingleton<BodySackPrefab>().prefab, bodyPosition);
    }

    private static void ReplaceBodyWithSack(EntityManager entityManager, Entity body, Entity sackPrefab, float3 position)
    {
        Entity sack = entityManager.Instantiate(sackPrefab);
        entityManager.SetComponentData(sack, LocalTransform.FromPositionRotation(
            position, quaternion.RotateY(math.radians(ConstGameData.Gathering.BODY_SACK_YAW_DEGREES))));
        PlayerBodyCarrySystem.PlaySound(entityManager, SoundType.Pickup, sack);

        // The same way out as a body hauled off by a zombie: back to the pool it came from.
        if (entityManager.HasComponent<Despawn>(body)) entityManager.SetComponentEnabled<Despawn>(body, true);
        else entityManager.DestroyEntity(body);
    }

    private static void PickUp(EntityManager entityManager, Entity playerEntity, Entity sack)
    {
        entityManager.SetComponentData(sack, new BodySack { carrier = playerEntity });
        PlayerBodyCarrySystem.SetCanBeTaken(entityManager, sack, false);
        // Parented, so it keeps up with the player whatever moves them.
        entityManager.AddComponentData(sack, new Parent { Value = playerEntity });
        PlayerBodyCarrySystem.HoldAcrossTheShoulder(entityManager, playerEntity, sack);

        // Carrying slows the player through this factor, which only terrain scenes give them.
        if (!entityManager.HasComponent<SurfaceSpeedFactor>(playerEntity))
            entityManager.AddComponentData(playerEntity, new SurfaceSpeedFactor { factor = 1f });
        entityManager.SetComponentData(playerEntity, new PlayerBodyCarry { sack = sack, unloadPlace = Entity.Null });
        entityManager.SetComponentEnabled<PlayerBodyCarry>(playerEntity, true);
        PlayerBodyCarrySystem.PlaySound(entityManager, SoundType.Pickup, playerEntity);
    }
}
