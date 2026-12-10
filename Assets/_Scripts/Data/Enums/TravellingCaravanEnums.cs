// TravellingCaravans_System.md. Append only: saved snapshots store these as bytes.
public enum TravellingCaravanPhase : byte
{
    Parked,        // in a bay or where it stopped, crew out
    Boarding,      // crew walking back to the wagon
    Travelling,    // following the road
    Fleeing,       // full speed, may leave the road
    Defending,     // stopped, crew out and fighting
    Abandoned,     // no living crew, left by its crew, or taken by the player: NPC systems leave it alone for good
    Hunting,       // bandits only: off the road, straight at the player
}

// Who rides it. Traders buy and sell while parked; bandits chase the player (owner answer 1, 2026-12-10).
public enum CaravanCrewKind : byte { Traveller, Trader, Bandit }

public enum CaravanShopRequestKind : byte { Buy, Sell, StealCargo, StealWagon, Close }

public enum CaravanStopZoneKind : byte { TownParking, CityParking, Camp }
