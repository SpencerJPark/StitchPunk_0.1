using System;
using System.Collections.Generic;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

// Goes beside CaravanAuthoring on an NPC-driven caravan (TravellerCaravanSim.prefab, TravellingCaravans_System.md).
// The wagon must not have a WorkstationAuthoring: that is what makes a caravan the player's.
public class TravellingCaravanAuthoring : MonoBehaviour
{
    [Serializable]
    public struct CargoRow
    {
        public ResourceType resourceType;
        public int amount;
        [Tooltip("What the player pays for one. 0 = not for sale.")]
        public int priceToBuyOne;
        [Tooltip("What the crew pay the player for one. 0 = they do not buy it.")]
        public int pricePaidForOne;
    }

    [Tooltip("Traders buy and sell while parked. Bandits chase the player. Travellers only travel.")]
    public CaravanCrewKind crewKind = CaravanCrewKind.Traveller;

    [Tooltip("What is aboard. The Currency row is the crew's purse. All of it can be stolen.")]
    public List<CargoRow> cargo = new List<CargoRow>();

    [Tooltip("The unit type of the driver and the passengers.")]
    public UnitType crewUnitType = UnitType.MaleCitizen;

    [Range(1, 4)]
    [Tooltip("Driver included. Passengers ride hidden inside and step out when the wagon parks.")]
    public int crewCount = 1;

    [Tooltip("How far to the left of the road centre line it drives, so two wagons pass each other.")]
    public float laneOffsetMetres = 2.5f;

    [Tooltip("At 0 the wagon is wrecked for good: the crew climb down and nobody can drive it.")]
    public int maxHealth = 200;

    [Tooltip("Whose wagon it is. Anyone who attacks this faction attacks the wagon too.")]
    public FactionType faction = FactionType.Citizens;

    [BakingVersion("stitchpunk", 6)]
    public class Baker : Baker<TravellingCaravanAuthoring>
    {
        public override void Bake(TravellingCaravanAuthoring authoring)
        {
            if (GetComponent<WorkstationAuthoring>(authoring) != null)
                Debug.LogWarning($"[TravellingCaravanAuthoring] {authoring.name} also has a WorkstationAuthoring: the player would be handed this wagon as their own. Remove it.", authoring);

            Entity entity = GetEntity(TransformUsageFlags.Dynamic);
            AddComponent(entity, new TravellingCaravan
            {
                phase = TravellingCaravanPhase.Parked,
                laneOffsetMetres = authoring.laneOffsetMetres,
                crewUnitType = authoring.crewUnitType,
                crewKind = authoring.crewKind,
                lastCampRerouteDay = -1,
                needsGrounding = true,
                lastSeenHealthAmount = authoring.maxHealth,
            });
            // On the player's caravan these three come from WorkstationAuthoring, which this wagon must not have.
            AddComponent(entity, new Health { healthAmount = authoring.maxHealth, healthAmountMax = authoring.maxHealth });
            AddComponent(entity, new Faction { factionType = authoring.faction });
            AddComponent<PlayerInteractable>(entity);
            AddComponent(entity, new CaravanAutoSteer());
            AddComponent(entity, new CaravanRouteProgress());
            AddBuffer<CaravanRouteWaypoint>(entity);
            AddComponent(entity, new CaravanItineraryOverride());
            SetComponentEnabled<CaravanItineraryOverride>(entity, false);

            DynamicBuffer<CaravanCargo> cargoRows = AddBuffer<CaravanCargo>(entity);
            foreach (CargoRow row in authoring.cargo)
            {
                if (row.resourceType == ResourceType.None || row.amount <= 0) continue;
                cargoRows.Add(new CaravanCargo
                {
                    resourceType = row.resourceType,
                    amount = row.amount,
                    priceToBuyOne = row.priceToBuyOne,
                    pricePaidForOne = row.pricePaidForOne,
                });
            }
            DynamicBuffer<CaravanCargoStock> stockRows = AddBuffer<CaravanCargoStock>(entity);
            foreach (CargoRow row in authoring.cargo)
            {
                if (row.resourceType == ResourceType.None || row.amount <= 0) continue;
                stockRows.Add(new CaravanCargoStock
                {
                    resourceType = row.resourceType,
                    amount = row.amount,
                    priceToBuyOne = row.priceToBuyOne,
                    pricePaidForOne = row.pricePaidForOne,
                });
            }
            AddComponent<CaravanShopOpen>(entity);
            SetComponentEnabled<CaravanShopOpen>(entity, false);
            AddComponent<CaravanSlidingUnseen>(entity);
            SetComponentEnabled<CaravanSlidingUnseen>(entity, false);
            AddComponent<CameraVisible>(entity);
            AddBuffer<CaravanShopRequest>(entity);

            DynamicBuffer<CaravanCrewSlot> crewSlots = AddBuffer<CaravanCrewSlot>(entity);
            for (int crewIndex = 0; crewIndex < math.max(1, authoring.crewCount); crewIndex++)
            {
                crewSlots.Add(new CaravanCrewSlot { isDriver = crewIndex == 0 });
            }
        }
    }
}
