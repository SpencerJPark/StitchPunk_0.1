// Player ledger rows (CampLoop_System.md §3 / PlayerResource_System.md §4). Append only: the HUD,
// the save snapshot and the baked starting ledger all index by these values.
public enum ResourceType { None, Wood, ScrapMetal, Corpse, Electricity, Currency, RevivalRound, PistolRounds, BlunderbussShot, RifleRounds, Bandage, Ore, Food }

// A negative Add on the player's ledger is paid by the stores at camp first. AddToHolderOnly never is: a zombie took it out of the caravan by hand.
public enum ResourceChangeType { Add, Set, AddToHolderOnly }
