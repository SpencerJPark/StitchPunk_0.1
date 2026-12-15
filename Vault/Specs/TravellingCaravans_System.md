# Travelling Caravans — NPC-driven caravans on the roads

> Status: 🔨 2026-12-14 (pbc-tc): Phases 0–6 built. Phase 5 is now whole: off-screen travel, population upkeep in the owner's 5–10 band (`CaravanPopulationSystem`), save and load (`TravellingCaravanSnapshot`), and cargo restock at town and city stops (`CaravanCargoRestockSystem`); their PlayMode fixtures pass 9 of 9 and each fails on revert (§10). Phase 7 (pbc-tc7, 2026-12-14) code built: in the big world the setup keeps stop zones and the road graph on land inside the coast band and ridge (`CaravanWorldEdgeGuard`), `BigWorldBuilder` runs it, and `CaravanItinerarySystem` reads `CaravanItineraryOverride`; still owed for Phase 7: running the setup in `_BigWorld` and the zoomed-out capture against `Claude/ExampleZoomOutFasterTravel.png`. NC-Q5 unmeasured; NC-Q3 and Q6 still open.
>
> Differences from the plan as built: no `Yielding` or `Abstract` phase (yielding is `CaravanYieldSystem` shortening the steer; off-screen is the `isOnUnloadedTile` flag); the seated driver is scaled through `LocalTransform.Scale`, not `StrategicSizeTag`; crew carry no `PoolOwner`; one traveller tint, not four; `CaravanItineraryOverride` is baked but nothing reads it yet. NC-Q5 (frame cost of the drive sync points with wagons driving) is not measured.

## 0. Owner answers, 2026-12-10 (arrived after Phases 0–4 were built on my defaults; these win)

1. **Who rides:** a mix. Mostly traders and travellers; bandits chase and attack the player. A parked trader buys and sells; the player can also kill and rob them. **Built:** `CaravanCrewKind` (Traveller, Trader, Bandit), one prefab and canvas colour each. A bandit wagon turns off the road for the player inside 45 m (`Hunting`), stops 12 m short, the crew jump down and fight, and it goes back to the road when the player has been gone 20 s. Seen in play: three bandits closed on the player and killed them.
2. **Run off roads:** forced only. Built as asked.
3. **When attacked:** brave crews stand, timid ones drive off. **Built:** a timid crew has a 30% chance (`abandonChanceWhenFrightened`) to jump down and run, leaving the wagon whole (not seen in play). Non-lethal theft: E beside a parked wagon opens its panel, *Steal the wagon* leaves it to the player and turns the crew on them; E again climbs on. Seen in play.
4. **Who attacks:** ordinary awareness, no scripted ambushes. Citizen crews leave the player alone until robbed or hit (seen: no damage before a theft, attacked straight after).
5. **Taking one:** drive only, no workstation. **Built:** `CaravanCargo` on every wagon (the Currency row is the crew's purse). *Steal the cargo* in the panel, or E on a wagon its crew have left, moves all of it to the player's ledger. Cargo does not restock yet.
6. **Far wagons:** route positions, 5–10 in the world. Built (six in the test world).
7. **Zones:** placed in the Terrain Editor. **Built:** the *Stops* tab (`TerrainStopsPanel` + `CaravanStopZoneTool`): click beside a road to place a stop, drag to slide it, kind and bays in the panel. Camps get a `Campfire` and towns two `Bench`es from the setup command, which the crew's own AI may use; nobody has watched a crew sit at night.
8. **Art:** the caravan model as a new vehicle type, colour changed. Built.
9. **Test place:** **Built:** the setup command puts a town (three bays, four placeholder houses, benches) and a camp on opposite sides of `TerrainWorld.unity`'s loop road, a city stop and a far camp on the other roads, and six wagons (three traders, two travellers, one bandit). The houses are grey placeholder boxes.

**Trade:** a parked trader's panel (`CaravanShopUI`, placeholder UI Toolkit) buys and sells one unit a press at the prices baked on each cargo row; the trader pays from its purse. Seen in play: 3 wood bought, 2 scrap sold, both purses right.

## 1. Context

The owner, 2026-12-10: NPC caravans "drive around the country, sometimes park and make camp at night, and may park at a town or the city, there will be designated zones for that". They follow roads, can be run off roads, can be attacked by other NPCs on the way, and in the zoomed-out view the vehicle grows and the people grow with it only while they sit in it. "The one rule is npcs won't drive your caravan, but you can drive theirs." Follow-up the same day: "They can run you over and hurt you, but most unless hostile will try to stop and not hit you", and the art is "the normal caravan model I already have in there, but maybe change the color slightly".

This is the "AI drivers" future item of `Verification/Caravan_System.md` (CV-D20). It builds on the player caravan, the road graph, the abstract tier, the simulation tiers, the world clock and the strategic size scaling.

### What exists and is reused

| Piece | Where | Use here |
|---|---|---|
| Kinematic drive, per-vehicle numbers | `CaravanDriveSystem`, `CaravanDriveMath`, `VehicleProfileSO` → `VehicleLibrary` | NPC caravans drive with the same handling. The driver is whatever entity `CaravanDriving.driver` names, and the steer is read from `CaravanDriveInput` on that entity, so an NPC driver only needs that component written. |
| Running units over | `CaravanCrashSystem` | Same shove, knock-over and damage. |
| Road routes | `RoadGraphQuery.TryFindRoute` (A* over `RoadGraphBlob`) | Itinerary legs. |
| Position as a function of world time | `AbstractRoute`, `AbstractRouteWaypoint`, `AbstractTravel.PointAlongRoute` / `BeginRoute` | A caravan on an unloaded tile. |
| Zoomed-out size | `StrategicSizeTag` (`Vehicle` category, `seatedUntilSeconds`), `StrategicSizeScaleSystem` | Already does "seated body scales with the vehicle, on foot it scales as itself". `CaravanSim.prefab` already carries the tag. |
| Night | `WorldClock.timeOfDay01` | When to head for a camp. |
| Leash to a point | `GuardPost` (bandit camp) | Crew stays by the parked wagon. |
| Bravery, flee, self-defence, damage reaction | existing brains | What the crew does once on foot. |

### What the code check found (these shape Phase 1)

1. **No scene bakes a road graph.** `TerrainRoadGraphAuthoring` is in no `.unity` or prefab (guid search, 2026-12-10). `RoadGraphSingleton` exists only in tests. Phase 0 has to place it.
2. **`CaravanDriveSystem` seats one driver a frame.** It keeps a single `seatedDriver` across the loop, so with two driven caravans only the last driver is placed on a seat.
3. **`CaravanDriveSystem` and `CaravanCrashSystem` call `state.CompleteDependency()` whenever any caravan is driven.** Today that is only while the player drives. With NPC caravans near the player it would be every frame. This is a frame-time cost (see `MainThreadFrameTime_System.md`) and is measured in Phase 1, NC-Q5.
4. **`Caravan` means "the player's workstation" in thirteen systems.** `CaravanBoardSystem` reads `Workstation` and `WorkstationSummonQueueEntry` off any `Caravan` target without checking; `CaravanLinkSystem` hands the player's ledger to any `Caravan` that has a `Workstation` with no owner. List them with: `grep -rln "Caravan" Assets/_Scripts/Systems | xargs grep -ln "Workstation"`.
5. **`CaravanCrashSystem` never hits a `Player`.** Correct for the player's own caravan, wrong for an NPC one.
6. **Citizens have no `StrategicSizeTag`.** Only `PlayerUnit.prefab` and `CaravanSim.prefab` do, so an NPC on the seat would not grow with the wagon today.
7. **`AbstractTransitionJob` needs unit components** (`StateMachine`, `Movement`, `PathRequest`…), so a vehicle cannot use it as is.

## 2. Skills Needed

`dots-feature-group` (the new group), `dots-system-scaffold`, `dots-authoring-baker`, `dots-test`. Editor work in Phase 6 follows `Packages/com.dotsanimationtoolkit/Documentation~/EditorStyleGuide.md`.

## 3. Settled decisions

Owner's words are quoted. The rest are calls made in the owner's absence from the defaults offered on 2026-12-10; the owner answered two of the nine questions and left the others, so they stand until changed.

| ID | Decision | Whose |
|---|---|---|
| NC-D1 | NPCs never drive the player's caravan; the player can drive theirs. Enforced by structure: the NPC drive systems only query `TravellingCaravan`, which the player's caravan never has. | Owner |
| NC-D2 | A driver who is not hostile to what is in front brakes for it. A hostile driver does not. Either way a hit hurts, the player included. | Owner |
| NC-D3 | Art is the existing caravan model with a slight colour change per caravan. | Owner |
| NC-D4 | Zoomed out, the wagon grows; crew grow with it only while seated; on foot they are the size of any other person. The wagon stays large. | Owner |
| NC-D5 | Parking is at designated zones (town, city). Night camps use designated camp zones too. | Owner for parking ("there will be designated zones"); camp zones are the owner's "I might do the same" taken as yes |
| NC-D6 | Crew: one driver on the seat plus 1–3 passengers. Passengers ride inside, hidden, and step out when the wagon parks. Neutral travellers on the citizen body. | Mine |
| NC-D7 | "Run off the road" means forced: a caravan leaves the road only when fleeing a threat or when the road ahead is blocked, and rejoins the nearest road afterwards. It never chooses a cross-country route. | Mine |
| NC-D8 | Under attack, the crew's average bravery decides: brave crews stop, get out and fight with their normal brains; timid crews drive on at full speed. A wagon at 0 health breaks (`CaravanBroken`, as the player's does) and the crew are put out on foot. | Mine |
| NC-D9 | Attackers are whoever the existing awareness makes hostile to the crew's faction (bandits, hostile undead, the player's side if the player attacks). No scripted ambush points in v1. Attackers target the driver, who is a visible unit; the wagon takes stray hits. | Mine |
| NC-D10 | The player can board an NPC caravan only when its seat is empty (crew out, dead or fled). Doing it while crew are alive and near is theft: they turn hostile. A taken caravan is drive-only: no workstation, no summoning, no ledger. NPCs never take it back. | Mine |
| NC-D11 | Far caravans are positions on a route, not simulated. The wagon entity always exists; crew entities exist only while the wagon is on a loaded tile. Default 6 caravans in the world. | Mine |
| NC-D12 | They drive on the left of the road centre line (it is England), so two caravans pass each other. | Mine |
| NC-D13 | New top-level group `TravellingCaravanSystemGroup`, after `CrowdLifeSystemGroup` and before `ItemSystemGroup`: decisions are made after the brains and before Movement reads the steer. | Mine |
| NC-D14 | Entry pattern: the caravan runs its own phase machine on `TravellingCaravan.phase`. Other features steer it with one enableable request on the caravan, `CaravanItineraryOverride { destinationZone }`. Seated crew are gated off AI the way a cutscene actor is; the brain pipeline is not touched. | Mine |

## 4. Data model

All new components in `Components/Structures/TravellingCaravanComponents.cs` unless noted.

```csharp
public enum TravellingCaravanPhase : byte
{
    Parked,        // in a bay, crew out, waiting for stayUntilWorldSeconds
    Boarding,      // crew walking back to the wagon
    Travelling,    // following the road
    Yielding,      // stopped for something in the way
    Fleeing,       // full speed, may leave the road (NC-D7)
    Defending,     // stopped, crew out and fighting
    Abandoned,     // no living crew, or taken by the player
    Abstract,      // on an unloaded tile: position comes from AbstractRoute
}

public struct TravellingCaravan : IComponentData
{
    public TravellingCaravanPhase phase;
    public Entity destinationZone;
    public int destinationBayIndex;
    public double stayUntilWorldSeconds;
    public double phaseStartedWorldSeconds;
    public float laneOffsetMetres;         // NC-D12
    public bool takenByPlayer;             // NC-D10: NPC systems skip it for good
    public uint randomState;
}

// The road polyline for the current leg, lane offset already applied.
public struct CaravanRouteWaypoint : IBufferElementData { public float3 position; }
public struct CaravanRouteProgress : IComponentData { public int nextWaypointIndex; public float blockedSeconds; }

// Who belongs to this wagon. `unit` is Entity.Null while the wagon is abstract (NC-D11).
public struct CaravanCrewSlot : IBufferElementData
{
    public Entity unit;
    public UnitType unitType;
    public uint designSeed;
    public float healthFraction;
    public bool isDriver;
    public bool isDead;
}

// On a crew unit. Enabled = riding: AI and movement are gated, the body is placed by the drive system (driver) or hidden (passenger).
public struct CaravanCrewMember : IComponentData, IEnableableComponent { public Entity caravan; }

// Enableable on the caravan; consumed by CaravanItinerarySystem.
public struct CaravanItineraryOverride : IComponentData, IEnableableComponent { public Entity destinationZone; }

public enum CaravanStopZoneKind : byte { TownParking, CityParking, Camp }
public struct CaravanStopZone : IComponentData { public CaravanStopZoneKind kind; public float minimumStayHours; public float maximumStayHours; }
public struct CaravanStopBay : IBufferElementData { public float3 position; public float headingDegrees; public Entity occupant; }

// Singleton, authored on the settings object in the persistent subscene.
public struct TravellingCaravanSettings : IComponentData
{
    public Entity caravanPrefab;
    public int wantedCaravanCount;             // 6
    public float cruiseSpeedFraction;          // of VehicleProfile.moveSpeed, 0.6
    public float campHourStart01;              // 0.79 = 19:00
    public float campHourEnd01;                // 0.25 = 06:00
    public float brakeLookaheadSeconds;        // 2.5
    public float blockedSecondsBeforeGoingRound; // 8
    public float fleeOffRoadSeconds;           // 12
    public float braveryToStandAndFight;       // 0.5
}
```

Changes to existing data:

- `StrategicSizeAuthoring` (category `Wanderer`) goes on the citizen prefab the crew use, so `seatedUntilSeconds` has somewhere to live. `wandererScale` is whatever the zoom profile already gives a person on foot.
- The NPC wagon is a prefab variant, `Prefabs/Vehicles/TravellerCaravanSim.prefab`, with `WorkstationAuthoring` removed and `TravellingCaravanAuthoring` added. It keeps `Caravan`, `Vehicle`, `CaravanDriveState`, `CaravanDriving`/`CaravanParked`, `Health`, `CaravanRecentHit`, `CaravanBroken`, doors and the vehicle rig. `VehicleType` gains `TravellerCaravan` with its own `VehicleProfileSO` (a copy of the Caravan numbers), so its speed can be tuned apart from the player's.
- Colour (NC-D3): `TravellingCaravanAuthoring.bodyTints` (four muted paint colours). The baker writes a per-instance colour override on the body renderers; which property that is depends on the caravan's shader and is checked first in Phase 1. If the shader has no tint input, four material variants instead.

## 5. Systems

In `Systems/TravellingCaravanSystemGroup/` unless a group is named.

| System | Does |
|---|---|
| `CaravanPopulationSystem` | Keeps `wantedCaravanCount` wagons alive: instantiates the prefab into a free bay of a random zone, rolls the crew slots and the tint. A wreck or an abandoned wagon out of sight for two days is removed and replaced. |
| `CaravanItinerarySystem` | `Parked` and time is up → picks the next zone (by day a town or city bay; from `campHourStart01` the nearest free bay of any kind, camps first), reserves the bay, finds the route, applies the lane offset, sets `Boarding`. Consumes `CaravanItineraryOverride`. |
| `CaravanCrewBoardingSystem` | `Boarding`: crew get a move order to the board point; each one that arrives is seated (driver on the seat, passengers hidden, `CaravanCrewMember` on). All living crew aboard → `Travelling`. On park, defend or break: crew are put out at the board point (scaled by the wagon's current zoom scale), `CaravanCrewMember` off, `GuardPost` set to the wagon. |
| `CaravanRoadFollowSystem` | `Travelling` / `Fleeing`: aims at a point a few metres ahead on the waypoint list and writes `CaravanDriveInput.steer` on the driver. Slows for bends and for the bay. Arrived → parks (`CaravanParked` on, `CaravanDriving` off). |
| `CaravanYieldSystem` | Sweeps the stopping distance ahead for units, the player and other vehicles. Not hostile to it → steer 0 (`Yielding`). Blocked longer than `blockedSecondsBeforeGoingRound` → steps the lane offset out to go round (NC-D7), back afterwards. |
| `CaravanThreatSystem` | Driver hit, wagon hit, or a hostile inside the driver's awareness radius → `Fleeing` or `Defending` by crew bravery (NC-D8). Quiet for 20 s → `Boarding`. Driver dead with a passenger alive → that passenger becomes the driver. No living crew → `Abandoned`. Raises `TierPromotionRequest` on crew so a fight near the player is fully simulated. |
| `CaravanAbstractTravelSystem` (`TerrainSystemGroup`) | Wagon's tile not loaded → `Abstract`: crew returned to the pool (slots keep type, seed, health), position from `AbstractTravel.PointAlongRoute`. Tile loaded and ground found → crew spawned and seated, phase restored. In a world with no tile streaming a wagon is never abstract. |

Changes to existing systems:

- `CaravanDriveSystem`: seat the driver of every driven caravan, not the last one (finding 2).
- `CaravanCrashSystem`: skip the player only when the player is the driver; never hit the wagon's own crew (finding 5, NC-D2).
- `CaravanBoardSystem`: an NPC caravan target takes a separate branch with no `Workstation` reads; allowed when the seat is empty; sets `takenByPlayer`; living crew within 25 m get the player as an attack faction (NC-D10). Parking it leaves it `Abandoned`.
- `CaravanLinkSystem` and the other eleven workstation systems (finding 4): each is read once and either already skips an entity without `Workstation` or gets a guard.
- `SystemGroups.cs` + `SystemGroupOrderTests`: the new group and its two edges.
- `Contracts.md`: rows for `CaravanItineraryOverride`, `CaravanCrewMember`, `TravellingCaravan.phase`.

## 6. File manifest

New: `Components/Structures/TravellingCaravanComponents.cs`, `Data/Enums/TravellingCaravanEnums.cs`, `Authoring/Buildings/TravellingCaravanAuthoring.cs`, `Authoring/Buildings/CaravanStopZoneAuthoring.cs`, `Authoring/Buildings/TravellingCaravanSettingsAuthoring.cs`, `Utils/Economy/CaravanRoadFollowMath.cs` (pure steering and braking maths, tested), the seven systems above, `Editor/Content/CaravanRoadsTestSceneBuilder.cs`, `Tests/CaravanRoadFollowMathTests.cs`, `Tests/PlayMode/TravellingCaravanTests.cs`, `Prefabs/Vehicles/TravellerCaravanSim.prefab`, `ScriptableObjects/Vehicles/TravellerCaravan.asset`, `Scenes/CaravanRoads.unity` + `SubScenes/CaravanRoads_Sub.unity`.

Edited: `CaravanDriveSystem.cs`, `CaravanCrashSystem.cs`, `CaravanBoardSystem.cs`, `SystemGroups.cs`, `VehicleType.cs`, the citizen prefab (size tag), and whichever workstation systems need a guard.

## 7. Build phases

Each phase ends with the compile gate, its fixtures, and a watched run in `CaravanRoads.unity`.

- **Phase 0 — a world to drive in.** `Stitch Punk > Content > Build Caravan Roads Test Scene`: ground, a road loop with one junction and a spur, `TerrainRoadGraphAuthoring` in the subscene, a `WorldClock`, one town zone (3 bays), one camp zone (2 bays), the player and the player's caravan. Check `RoadGraphSingleton` bakes and `TryFindRoute` returns a route between the zones.
- **Phase 1 — one wagon drives the loop.** Prefab variant, vehicle profile, tint, size tag on the citizen; the three existing-system fixes; `CaravanRoadFollowSystem` with a driver and no passengers. Measure the two `CompleteDependency` sync points with one and with six wagons driving (NC-Q5). Fixture: two driven caravans both have a seated driver (fails before the fix).
- **Phase 2 — stops and nights.** Zones, bays, itinerary, crew out and back in, passengers, camp at night.
- **Phase 3 — the road is shared.** Yielding, going round, lane offset, wagons passing, hitting the player.
- **Phase 4 — trouble.** Threat, flee or defend, broken wagon, abandoned wagon, the player taking one. A bandit group by the road in the test scene.
- **Phase 5 — the far world.** Abstract travel, population upkeep, save and load (`TravellingCaravanSnapshot`, a fixed list, since `IPersist` holds no buffers or entities).
- **Phase 6 — zones in the Terrain Editor.** A stop-zone tool: click to place a zone, drag bays, pick the kind. Built to the style guide with before and after captures. Until then zones are placed as plain objects with a gizmo.
- **Phase 7 — in a real world.** Road graph, zones and settings in `RandomWorld` or the big world; the zoomed-out look checked by capture against `Claude/ExampleZoomOutFasterTravel.png`.

## 8. Verification (becomes `verify-travelling-caravans.md`)

- A wagon leaves a town bay, follows the road on the left, and parks in another bay facing the bay's heading.
- Two wagons meeting on a road pass each other.
- Stand in the road: the wagon stops short of you and waits, then goes round. Make its crew hostile first: it does not stop, and you are knocked and hurt.
- At 19:00 a travelling wagon turns for a camp zone; the crew get out and stay by it until 06:00.
- Bandits by the road: a timid crew drives through at speed and may leave the road; a brave crew stops and fights.
- Kill the crew: the wagon is abandoned and you can drive it. It has no workstation. Park it: no NPC drives it again.
- No NPC ever boards the player's caravan.
- Zoomed out: wagon and seated driver are the same large scale; on foot the crew are the size of other people while the wagon stays large; the driver does not pop when boarding.
- Walk far enough for the wagon's tile to unload and come back: it has moved along its route and its crew are the same people at the same health.

## 9. Open decisions

- [x] **NC-Q1** Is NC-D7's reading of "run off the road" right (forced only), or should the player be able to shove a wagon off the road by ramming it? The drive model is kinematic, so a shove would be new work. **Answered (section 0, answer 2): forced only.** No shove.
- [x] **NC-Q2** Cargo: should a wagon carry loot, and how is it taken (walk-up prompt, or it joins your ledger when you take the wagon)? Not in v1. **Answered (section 0, answer 5): yes, `CaravanCargo` on every wagon; *Steal the cargo* in the panel, or E on a wagon its crew have left, moves it to the player's ledger. Drive only, no workstation.** Restocks at town and city stops (`CaravanCargoRestockSystem`, 2026-12-14).
- [ ] **NC-Q3** May the player throw a living driver off the seat, or only take an empty wagon (NC-D10)? ← DECISION
- [x] **NC-Q4** Who else rides: bandit wagons, guard patrols, traders tied into Trade orders? v1 is neutral travellers only. **Answered (section 0, answer 1): a mix of traders, travellers and bandits (`CaravanCrewKind`).** Guard patrols and Trade-order traders were not asked for.
- [ ] **NC-Q5** Frame cost. If the measured sync points in Phase 1 cost more than 0.1 ms with six wagons, the options are a job-based drive for NPC wagons or fewer wagons near the player. Owner's call once there is a number. ← DECISION
- [ ] **NC-Q6** The look of the stop-zone tool (Phase 6) and whether camp zones should also serve the player. ← DECISION

## 10. Build log

- 2026-12-14 (pbc-tc, Partly Built Cleanup run): TC-1 save and load (`TravellingCaravanSnapshot` on the Player, `TravellingCaravanSaveSyncSystem` / `TravellingCaravanLoadSyncSystem`), TC-2 population upkeep (`CaravanPopulationSystem`, `CaravanPopulation`, settings `minimumWagonCount` 5 / `maximumWagonCount` 10), TC-3 cargo restock (`CaravanCargoRestockSystem`, baked `CaravanCargoStock`), TC-4 NC-Q1, Q2, Q4 ticked. Fixtures: `CaravanCargoRestockSystemTests`, `CaravanPopulationSystemTests`, `TravellingCaravanSaveRoundTripTests`. Restock reads "town stops" as town and city parking. Baking versions bumped: a rebake is needed before play.
- 2026-12-14 (stage hand gate; the broker refuses PlayMode): at `37eedd49` 9 of 9 pass (`CaravanCargoRestockSystemTests` 3, `CaravanPopulationSystemTests` 3, `TravellingCaravanSaveRoundTripTests` 3). Revert-to-fail with Burst off, two throwaway commits. `3535ea03` (refill branch, population `Refill`, load cargo restore dropped) failed 5: `EmptiedWagonAtTownStop_RefillsToItsStock`, `WagonRobbedAfterRestock_StaysEmptyUntilItsNextStop`, `DestroyedWagons_AreReplacedUpToTheMinimum`, `MissingWagons_AreSpawnedFromTheirTemplate`, `SnapshotRoundTripsWagonsWithCargoAndItineraryPosition`. `627e8130` (town/city check, restamp guard, `RetireOneSurplus`, template `Prefab` tag, `SnapshotMatchesLive`, template spawn dropped) failed 7: `WagonAtCamp_IsNotRestocked`, `WagonRobbedAfterRestock_StaysEmptyUntilItsNextStop`, `DestroyedWagons_AreReplacedUpToTheMinimum`, `TemplatesAreNotCountedAsWagons`, `TooManyWagons_AreRetiredDownToTheMaximum`, `MissingWagons_AreSpawnedFromTheirTemplate`, `SaveThenSameFrameLoadSync_LeavesLiveWagonsAlone`. Every test fails under at least one. Editor-generated metas committed.
- 2026-12-14 (pbc-tc7, Partly Built Cleanup run): Phase 7 code. `CaravanWorldEdgeGuard` (Utils/Economy): safe land rectangle from `TerrainWorldAuthoring` (land minus 150 m coast on sea edges, 200 m ridge on the horizon edge, plus 30 m) and road-run splitting, so a road that leaves it becomes dead ends. `TravellingCaravanWorldSetup` applies it to stop zone sites and the captured road graph when `bakesWorldEdge` is on, and refuses if no stretch is left. `BigWorldBuilder.BuildBigWorld` runs the setup through its menu item after the world edge. `CaravanItinerarySystem` reads an enabled `CaravanItineraryOverride` at departure: replaces the zone pick, disables itself; a non-stop or own zone is dropped; a full or unroutable zone keeps it enabled and retries. Not saved.
- 2026-12-14 (stage hand gate, director, Burst off): at `c374a15e` `CaravanWorldEdgeGuardTests` 7/7 (EditMode), `CaravanItineraryOverrideTests` 3/3 (PlayMode); full PlayMode on the branch 618/624, the 6 failures the known ActorBakingAcceptance RigSlotRef and 5 PlayerRollTests. Mutants (throwaway, not on the branch): `da662bd3` (override reader off) failed all 3 override tests; `92a70a9b` (no margin, no ridge inset, coast 140, lone points kept, last run dropped) failed all 7 guard tests. Not done: the setup has not been run in `_BigWorld`, no capture.
