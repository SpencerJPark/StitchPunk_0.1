using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Physics;
using Unity.Transforms;

// While the player carries a sack: E at the back doors of the caravan (or at a body store) unloads it, G puts it down. Takes every E press,
// so a player with their hands full never drives off, sits down at the work table or starts a conversation.
// Main-thread, no [BurstCompile]: it posts toasts through the managed CommandFeedback queue.
[UpdateInGroup(typeof(WorkstationInputSystemGroup))]
[UpdateBefore(typeof(ShopTalkSystem))]
public partial struct PlayerBodyCarrySystem : ISystem
{
    public void OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<Player>();
        state.RequireForUpdate<PlayerBodyCarry>();
    }

    public void OnUpdate(ref SystemState state)
    {
        EntityManager entityManager = state.EntityManager;
        Entity playerEntity = SystemAPI.GetSingletonEntity<Player>();
        if (!entityManager.HasComponent<PlayerBodyCarry>(playerEntity) || !entityManager.IsComponentEnabled<PlayerBodyCarry>(playerEntity)) return;

        Entity sack = entityManager.GetComponentData<PlayerBodyCarry>(playerEntity).sack;
        if (!entityManager.HasComponent<BodySack>(sack))
        {
            entityManager.SetComponentEnabled<PlayerBodyCarry>(playerEntity, false);
            return;
        }

        HoldAcrossTheShoulder(entityManager, playerEntity, sack);

        Entity unloadPlace = BodySackRules.FindUnloadPlace(entityManager, playerEntity);
        entityManager.SetComponentData(playerEntity, new PlayerBodyCarry { sack = sack, unloadPlace = unloadPlace });

        bool interactPressed = entityManager.IsComponentEnabled<OnInteractPlayerInput>(playerEntity);
        if (interactPressed) entityManager.SetComponentEnabled<OnInteractPlayerInput>(playerEntity, false);
        bool dropPressed = entityManager.IsComponentEnabled<OnDropPlayerInput>(playerEntity);
        if (dropPressed) entityManager.SetComponentEnabled<OnDropPlayerInput>(playerEntity, false);
        bool playerDied = entityManager.HasComponent<PlayerDeath>(playerEntity) && entityManager.IsComponentEnabled<PlayerDeath>(playerEntity);

        if (dropPressed || playerDied)
        {
            PutDown(ref state, entityManager, playerEntity, sack);
            return;
        }
        if (interactPressed) Unload(entityManager, playerEntity, sack, unloadPlace);
    }

    // Side on to the camera whichever way the player turns: from its end a sack looks like a box.
    public static void HoldAcrossTheShoulder(EntityManager entityManager, Entity playerEntity, Entity sack)
    {
        quaternion playerRotation = entityManager.GetComponentData<LocalTransform>(playerEntity).Rotation;
        quaternion acrossTheView = quaternion.RotateY(math.radians(ConstGameData.Gathering.BODY_SACK_YAW_DEGREES));
        entityManager.SetComponentData(sack, LocalTransform.FromPositionRotation(
            math.up() * ConstGameData.Gathering.BODY_SACK_CARRY_HEIGHT_METRES, math.mul(math.inverse(playerRotation), acrossTheView)));
    }

    private static void Unload(EntityManager entityManager, Entity playerEntity, Entity sack, Entity unloadPlace)
    {
        if (unloadPlace == Entity.Null)
        {
            CommandFeedback.Post("Take the body to the back of the caravan, or put it down [G]");
            return;
        }

        bool isStore = entityManager.HasComponent<CampStore>(unloadPlace);
        Entity ledger = BodySackRules.LedgerOf(entityManager, playerEntity, unloadPlace);
        if (PlayerCargo.AddUpToRoom(entityManager, ledger, ResourceType.Corpse, 1) < 1)
        {
            CommandFeedback.Post(isStore ? "This store is full" : PlayerCargo.NoRoomMessage(ResourceType.Corpse));
            return;
        }

        entityManager.SetComponentEnabled<PlayerBodyCarry>(playerEntity, false);
        entityManager.DestroyEntity(sack);
        PlaySound(entityManager, SoundType.RollLand, playerEntity);
        CommandFeedback.Post(isStore ? "Body stored" : "Body loaded");
    }

    private void PutDown(ref SystemState state, EntityManager entityManager, Entity playerEntity, Entity sack)
    {
        LocalTransform playerTransform = entityManager.GetComponentData<LocalTransform>(playerEntity);
        float3 forward = playerTransform.Forward();
        forward.y = 0f;
        float3 sackPosition = playerTransform.Position
            + math.normalizesafe(forward, new float3(0f, 0f, 1f)) * ConstGameData.Gathering.BODY_SACK_PUT_DOWN_DISTANCE_METRES;
        if (SystemAPI.TryGetSingleton(out PhysicsWorldSingleton physicsWorld)
            && GroundProbe.TryFindGroundHeight(physicsWorld.CollisionWorld, 1u << ConstGameData.GROUND_LAYER, sackPosition, out float groundHeight))
            sackPosition.y = groundHeight;

        entityManager.RemoveComponent<Parent>(sack);
        entityManager.SetComponentData(sack, LocalTransform.FromPositionRotation(
            sackPosition, quaternion.RotateY(math.radians(ConstGameData.Gathering.BODY_SACK_YAW_DEGREES))));
        entityManager.SetComponentData(sack, new BodySack { carrier = Entity.Null });
        SetCanBeTaken(entityManager, sack, true);
        entityManager.SetComponentEnabled<PlayerBodyCarry>(playerEntity, false);
        PlaySound(entityManager, SoundType.RollLand, sack);
    }

    // A carried sack is out of reach of E, of zombies sent for bodies, and of physics: its collider would shove the player about.
    public static void SetCanBeTaken(EntityManager entityManager, Entity sack, bool canBeTaken)
    {
        ResourceNode sackNode = entityManager.GetComponentData<ResourceNode>(sack);
        sackNode.remaining = canBeTaken ? 1 : 0;
        entityManager.SetComponentData(sack, sackNode);
        entityManager.SetComponentEnabled<PlayerInteractable>(sack, canBeTaken);
        if (entityManager.HasComponent<PhysicsWorldIndex>(sack))
            entityManager.SetSharedComponent(sack, new PhysicsWorldIndex(canBeTaken ? 0u : ConstGameData.Gathering.BODY_SACK_CARRIED_PHYSICS_WORLD));
    }

    public static void PlaySound(EntityManager entityManager, SoundType soundType, Entity source)
    {
        EntityCommandBuffer soundCommandBuffer = new EntityCommandBuffer(Allocator.Temp);
        SoundUtil.PlayOn(ref soundCommandBuffer, soundType, source);
        soundCommandBuffer.Playback(entityManager);
        soundCommandBuffer.Dispose();
    }
}
