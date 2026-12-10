// TravellingCaravans_System.md. Append only: saved snapshots store these as bytes.
public enum TravellingCaravanPhase : byte
{
    Parked,        // in a bay or where it stopped, crew out
    Boarding,      // crew walking back to the wagon
    Travelling,    // following the road
    Fleeing,       // full speed, may leave the road
    Defending,     // stopped, crew out and fighting
    Abandoned,     // no living crew, or taken by the player: NPC systems leave it alone for good
}

public enum CaravanStopZoneKind : byte { TownParking, CityParking, Camp }
