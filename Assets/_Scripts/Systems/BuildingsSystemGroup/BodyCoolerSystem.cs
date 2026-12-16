using Unity.Collections;
using Unity.Entities;

// A body cooler keeps its bodies only while it has power (CampPower_System.md CP-D8). Without, it stays cold for a while and then loses them
// one by one. Not Burst: the player is told through the managed CommandFeedback toast queue.
[UpdateInGroup(typeof(BuildingsSystemGroup))]
[UpdateAfter(typeof(PowerGridSystem))]
public partial struct BodyCoolerSystem : ISystem
{
    public void OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<BodyCooler>();
    }

    public void OnUpdate(ref SystemState state)
    {
        float deltaTime = SystemAPI.Time.DeltaTime;
        foreach ((RefRW<BodyCooler> cooler, RefRW<PowerConsumer> consumer, DynamicBuffer<ResourceStack> stack, DynamicBuffer<ResourceChangeRequest> requests)
            in SystemAPI.Query<RefRW<BodyCooler>, RefRW<PowerConsumer>, DynamicBuffer<ResourceStack>, DynamicBuffer<ResourceChangeRequest>>())
        {
            int bodies = CargoSpace.AmountToTakeFrom(in stack, in requests, ResourceType.Corpse);
            consumer.ValueRW.wantsPower = bodies > 0;
            if (bodies <= 0)
            {
                cooler.ValueRW.warmSeconds = 0f;
                continue;
            }
            if (consumer.ValueRO.isPowered)
            {
                cooler.ValueRW.warmSeconds = Unity.Mathematics.math.max(
                    cooler.ValueRO.warmSeconds - deltaTime * ConstGameData.Power.COOLER_COOLS_DOWN_TIMES_FASTER, 0f);
                continue;
            }

            cooler.ValueRW.warmSeconds += deltaTime;
            if (PowerRules.SecondsUntilNextBodySpoils(cooler.ValueRO.warmSeconds) > 0f) continue;
            cooler.ValueRW.warmSeconds -= ConstGameData.Power.COOLER_SECONDS_PER_SPOILED_BODY;
            DynamicBuffer<ResourceChangeRequest> changes = requests;
            ResourceLedger.QueueTakeFromHolderOnly(ref changes, ResourceType.Corpse, 1);
            CommandFeedback.Post("A body spoiled: the cooler has no power");
        }
    }
}
