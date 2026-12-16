public enum FactionType : byte
{
    None = 0,
    Player = 1,
    StoryNPC = 2,
    Citizens = 3,
    Animals = 4,
    Rottens = 5,
    Army = 6,
    NorthenForces = 7,
    Church,
    Elites,
    Bandits,        // CampLoop Phase 5. Append only: FactionRegistry and assets key by the byte.
    Predators,      // Wolves and bears. Harmless animals have no faction, so nobody hunts them.
    
    
}


public enum UnitType {
    None,
    Player,
    MaleCitizen,
    FemaleCitizen,
    MaleRotter,
    FemaleZombie,
    PlayerZombie,
    // Camp Loop station-summon variants (CampLoop_System.md §4). Append only: assets serialize the int.
    PlayerZombieBrute,
    PlayerZombieRunner,
    Bandit,         // CampLoop Phase 5 camp guard; revives into PlayerZombie.
    MobMember,      // Simulation Tiers Wave 7b: the small brain a human is swapped to while in an angry mob.
    RivalEngineer,  // CampLoop Phase 7: the Rottens corpse engineer who keeps the rival station.
}
