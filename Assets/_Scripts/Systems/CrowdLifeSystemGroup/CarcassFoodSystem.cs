using Unity.Burst;
using Unity.Collections;
using Unity.Entities;

// An animal that dies becomes a food node, so the player's harvest and the zombies' gather orders work on it as on any other.
// Added at death rather than baked: a living animal must never count as something to gather.
[BurstCompile]
[UpdateInGroup(typeof(CrowdLifeSystemGroup))]
[UpdateAfter(typeof(WildlifeBehaviourSystem))]
public partial struct CarcassFoodSystem : ISystem
{
    private EntityQuery newCarcassQuery;

    [BurstCompile]
    public void OnCreate(ref SystemState state)
    {
        newCarcassQuery = SystemAPI.QueryBuilder().WithAll<Animal, Dead>().WithNone<ResourceNode>().Build();
        state.RequireForUpdate(newCarcassQuery);
    }

    [BurstCompile]
    public void OnUpdate(ref SystemState state)
    {
        NativeArray<Entity> carcasses = newCarcassQuery.ToEntityArray(Allocator.Temp);
        for (int carcassIndex = 0; carcassIndex < carcasses.Length; carcassIndex++)
        {
            Entity carcass = carcasses[carcassIndex];
            AnimalKind kind = state.EntityManager.GetComponentData<Animal>(carcass).kind;
            int foodAmount = ConstGameData.Wildlife.TraitsOf(kind).foodAmount;
            state.EntityManager.AddComponentData(carcass, new ResourceNode
            {
                resourceType = ResourceType.Food,
                remaining = foodAmount,
                harvestSeconds = ConstGameData.Minions.GATHER_CORPSE_HARVEST_SECONDS,
                loadPerTrip = foodAmount, // a zombie takes the whole animal in one trip
            });
            state.EntityManager.AddComponentData(carcass, new ResourceNodePresentation
            {
                nodeName = CarcassName(kind),
                fullAmount = foodAmount,
                fullScale = 1f,
                emptyScale = 1f,
            });
            state.EntityManager.AddComponent<PlayerInteractable>(carcass);
        }
    }

    private static FixedString32Bytes CarcassName(AnimalKind kind)
    {
        switch (kind)
        {
            case AnimalKind.Rabbit: return "Dead rabbit";
            case AnimalKind.Squirrel: return "Dead squirrel";
            case AnimalKind.Deer: return "Dead deer";
            case AnimalKind.Wolf: return "Dead wolf";
            case AnimalKind.Bear: return "Dead bear";
            default: return "Dead bird";
        }
    }
}
