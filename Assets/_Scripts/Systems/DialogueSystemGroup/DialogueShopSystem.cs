using Unity.Burst;
using Unity.Entities;

// A conversation that raises DialogueIds.Events.OpenShop opens its speaker's shop (ShopLink) once it has ended, so the dialogue's own
// panel is gone before ShopUI shows its one. ShopTradeSystem closes it again like any other.
[BurstCompile]
[UpdateInGroup(typeof(DialogueSystemGroup))]
[UpdateAfter(typeof(DialogueStartSystem))]
public partial struct DialogueShopSystem : ISystem
{
    private Entity speakerToTradeWith;

    [BurstCompile]
    public void OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<DialogueManagerTag>();
        state.RequireForUpdate<ShopCounter>();
    }

    [BurstCompile]
    public void OnUpdate(ref SystemState state)
    {
        Entity managerEntity = SystemAPI.GetSingletonEntity<DialogueManagerTag>();
        // The speaker stays readable after the conversation has ended: only the enabled bit is cleared.
        if (SystemAPI.IsComponentEnabled<OnDialogueEvent>(managerEntity)
            && SystemAPI.GetComponent<OnDialogueEvent>(managerEntity).eventId == DialogueIds.Events.OpenShop)
            speakerToTradeWith = SystemAPI.GetComponent<ActiveDialogue>(managerEntity).speakerEntity;

        if (speakerToTradeWith == Entity.Null || SystemAPI.IsComponentEnabled<ActiveDialogue>(managerEntity)) return;
        Entity speaker = speakerToTradeWith;
        speakerToTradeWith = Entity.Null;
        if (!SystemAPI.HasComponent<ShopLink>(speaker)) return;

        int counterSpotId = SystemAPI.GetComponent<ShopLink>(speaker).counterSpotId;
        foreach ((RefRO<ShopCounter> counter, RefRW<ShopOpen> shopOpen, EnabledRefRW<ShopOpen> shopOpenEnabled)
            in SystemAPI.Query<RefRO<ShopCounter>, RefRW<ShopOpen>, EnabledRefRW<ShopOpen>>().WithOptions(EntityQueryOptions.IgnoreComponentEnabledState))
        {
            if (counter.ValueRO.spotId != counterSpotId || counter.ValueRO.owner != ShopOwner.Keeper) continue;
            shopOpen.ValueRW.speaker = speaker;
            shopOpenEnabled.ValueRW = true;
        }
    }
}
