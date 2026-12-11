# Caravan Lanes — two-lane roads and lane-keeping NPC wagons

> Status: 🔨 built 2026-12-11 (Waves 1–4), checked in play in `TerrainWorld.unity` by captures and entity state; the owner has not driven it. Play checks: `verify-caravan-lanes.md`. What the build changed from this spec is in section 8. Decision ids are `CL-D` (settled) and `CL-Q` (open, each has a default the build used).
>
> Follow-up to `TravellingCaravans_System.md`. Written to be run by a fresh session that orchestrates subagents; section 6 is the run protocol.

## 1. Context

The owner, 2026-12-11: roads are too small and NPC caravans "drive a little crazy on them", ramming trees. Wanted:

1. Two caravans can pass each other on a road. Each keeps to one side, chosen by its direction of travel.
2. Close to the camera they drive "a bit more creative". Fully zoomed out they follow the road line "almost perfectly", still on their own side.
3. Zoomed out, caravans are drawn larger, so there must be room for two *scaled-up* caravans to pass.
4. The existing shake animation stays; nothing here replaces it.

### What the code check found (2026-12-11)

| Fact | Where | Consequence |
|---|---|---|
| A wagon is 3.5 m wide (`halfWidth: 1.75`) | `Assets/ScriptableObjects/Vehicles/TravellerCaravan.asset` | |
| Roads are 4 m wide | `DirtTrack_RoadProfile.asset` `widthMetres: 4`; `TerrainTestWorldContent.RoadWidthMetres = 4f` | One wagon is nearly the whole road. |
| Lane offset is 1.6 m to the left | `TravellerCaravanSim.prefab` `laneOffsetMetres: 1.6` | Opposing wagons are 3.2 m apart centre to centre with 3.5 m bodies: **they overlap by 0.3 m**, and each hangs 1.35 m off the road edge. |
| A blocked wagon swings 6.5 m sideways | `CaravanYieldSystem` `goRoundMetres = halfWidth * 2 + GoRoundClearanceMetres` | On a 4 m road that is into the trees. Every head-on meeting ends this way. |
| Steering is pure pursuit at 6 m lookahead through the heading smooth-damp | `CaravanRoadFollowSystem`, `CaravanDriveSystem` lines 113–147 | Cuts corners and never corrects sideways drift. |
| The lane offset is baked into the waypoints when the leg is planned | `CaravanItinerarySystem.TryPlanLeg` line 325 | It cannot change with zoom. |
| Zoomed out a vehicle is drawn at 2× | `StrategicZoomProfile.asset` `vehicleZoomedScale: 2`; `StrategicSizeScales.vehicleScale` (blended, 1 at ground level) | A zoomed-out wagon is 7 m wide. The collider does not scale. |
| The zoom mix is readable in Burst | singleton `SimulationViewState.strategicMix01` (`SimulationTierComponents.cs`) | Rail-following can key off it. |
| The far view draws roads at its own width | `TerrainStrategicProfile.asset` `roadWidthMetres: 3` | Can be widened without touching the real road. |
| Bays sit 9 m from the road centre | `BayOffsetFromRoadCentreMetres = 9f` in `TravellingCaravanWorldSetup.cs` and `CaravanStopZoneTool.cs` | Too close once lanes spread zoomed out. |

## 2. Design

### The numbers (CL-D1)

| | Near view (scale 1) | Fully zoomed out (scale 2) |
|---|---|---|
| Lane offset from centre line | 2.5 m | 5 m (`laneOffsetMetres × vehicleScale`) |
| Wagon body spans | 0.75 m … 4.25 m | 1.5 m … 8.5 m |
| Gap between two passing wagons | 1.5 m | 3 m |
| Real road width | 10 m | 10 m (wagons overhang it by 3.5 m) |
| Kept clear of trees and rocks | 4 m beyond each road edge = 9 m from centre | same strip; this is what the overhang drives on |
| Road drawn in the far view | — | 18 m |
| Bay centre from road centre | 14 m | |

A 10 m road with an 18 m tree-free corridor, instead of an 18 m road, keeps the road believable up close while two scaled wagons still pass in the far view.

### Lanes move to steer time (CL-D2)

`CaravanRouteWaypoint` stores the **centre line** plus `isOnRoad`. The bay approach point and the bay itself are `isOnRoad = false` and are never shifted. Each frame the follow job and the off-screen job build a Temp lane polyline with `CaravanRoadFollowMath.BuildLaneWaypoints(centreLine, travellingCaravan.laneOffsetMetres * vehicleScale, ref laneWaypoints)` and run the existing math on it unchanged. Routes are a few hundred points and there are six wagons; the cost is nothing.

"Left of travel" already gives each direction its own side. That stays (NC-D12).

### Rail blend (CL-D3)

`railBlend01 = smoothstep(railFollowStartsAtStrategicMix01, railFollowFullAtStrategicMix01, strategicMix01)`, and 0 whenever the wagon is not in phase `Travelling` or `avoidOffsetMetres != 0`.

- **Lookahead** = `lerp(lookaheadMetres, railLookaheadMetres, railBlend01)` (6 m → 3 m).
- **Lane wander** (the "creative" part) = `LaneWanderMetres(position, wagonSeed, laneWanderMetres, laneWanderWavelengthMetres) × (1 − railBlend01)`, added sideways to the aim point. Stateless simplex noise on world position, seeded by `Entity.Index`. 0.5 m amplitude stays inside the 0.75 m lane margin.
- **Lane correction** = the sideways vector from the wagon to `ClosestPointOnCurrentLeg(laneWaypoints, …)`, × `railBlend01` × `laneCorrectionPerSecond`, written to `CaravanAutoSteer.laneCorrectionMetresPerSecond`. `CaravanDriveSystem` adds it × `deltaTime` to the wagon's position, capped at half its forward speed, only while rolling on auto steer. This is what makes it "almost perfect": the normal drive still does speed, braking, grounding and walls; the wagon is just pulled onto its line.

Near the camera `railBlend01` is 0 and none of the pull applies: the wagon drives as today, minus the head-on jams.

### Sharing the road (CL-D4)

- `goRoundMetres` is capped at `2 × laneOffsetMetres × vehicleScale`: going round means using the other lane, never the verge.
- The bumper cast ignores a hit entity that has `TravellingCaravan` and whose forward is opposed to this wagon's (dot < −0.5). On a bend the straight cast clips the oncoming lane and brakes for a wagon that will pass cleanly.

### Unseen wagons slide along their lane (CL-D6, Wave 4, measure first)

The owner, 2026-12-11: "if it is more performant for them just to follow the spline … they should also be driving like they're perfectly following the spline if you cannot see them."

**Where the cost is.** Per wagon the real drive is one wall sphere cast, the wheel ground rays and up to three yield casts: small for six wagons. The cost that matters is that `CaravanDriveSystem` (line 75) and `CaravanCrashSystem` (line 37) call `state.CompleteDependency()` on the main thread whenever *any* entity has `CaravanDriving`, which with NPC wagons is every frame (NC-Q5, never measured). So the saving only exists if an unseen wagon stops counting as driven for those two systems. Skipping casts alone saves almost nothing.

**NC-Q5 measured 2026-12-11** (Editor play mode, `TerrainWorld.unity`, near view, five to six wagons driving, 300 frames, `ProfilerRecorder` on the `Default World <System>` Burst markers): `CaravanDriveSystem` mean 0.388 ms (max 1.69), `CaravanCrashSystem` mean 0.036 ms (max 0.17). With no `CaravanDriving` both early-out before `CompleteDependency`, so about 0.42 ms is the most Wave 4 can save, and only on frames where every NPC wagon is unseen and the player is not driving. Above the 0.3 ms threshold: Wave 4 built.

**Design.** A new enableable `CaravanSlidingUnseen` on every NPC wagon, baked disabled.
- **Off screen is decided the way it is for animation** (owner, 2026-12-11: "whatever we did to commit that is what we should do here"). The wagon gets the same `CameraVisible` enableable that rig roots carry, baked enabled, and `CameraVisibilitySystem` flips it. `CameraVisibilityJob` only visits entities with a `BodyPart` buffer, which a wagon has not, so the system gains a second job, `VehicleCameraVisibilityJob`, over `Vehicle` + `CameraVisible` with the same plane test and its own wider padding (a wagon is 7 m long and drawn at up to 2×): becomes visible 6 m outside the view, stays visible until 8 m outside. No caravan code reads the camera.
- `CaravanOffScreenTravelJob` enables `CaravanSlidingUnseen` when the wagon's `CameraVisible` is disabled and it is rolling (`Travelling`, not `Fleeing`, `avoidOffsetMetres == 0`), and disables it otherwise. The padding means both switches happen off screen.
- While enabled the job slides the wagon along the lane polyline exactly as it does on an unloaded tile, and takes its height from `TerrainHeightSampler.TrySampleGroundHeight` (as `CaravanGroundingJob` does) instead of setting `needsGrounding`. No tilt: nobody can see it.
- `CaravanRoadFollowJob` and `CaravanYieldJob` return early for it, as they do for `isOnUnloadedTile`.
- `CaravanDriveSystem` and `CaravanCrashSystem` add `.WithNone<CaravanSlidingUnseen>()` to both their early-out query and their loop, so with every NPC wagon unseen neither system completes dependencies.

- The driver is carried by a small job in the same system (see W10). Wagons have a driver and nobody else for now (CL-D7), so there are no passengers to carry.

**What it costs in behaviour.** A sliding wagon does not brake for, collide with or hurt anything. Off screen it passes through a unit standing on the road. It is also the first simulation code to gate on `CameraVisible`, which the comment in `CameraVisibilityComponents.cs` forbids: the owner asked for this one, and the comment is updated to name it as the single exception.

### One driver per wagon (CL-D7)

The owner, 2026-12-11: "Wagon crew, we don't have to worry about right now … it is one driver for now." Every NPC wagon is baked with `crewCount` 1. The passenger code stays; it just has nobody to act on.

### Roads and the world (CL-D5)

Scope is `Assets/Scenes/TerrainWorld.unity` only, the scene the caravans were built in. `_BigWorld`, `RandomWorld` and `GrassSandbox` keep their widths.

## 3. Open decisions

- **CL-Q1 Road width 10 m.** ← DECISION. Default 10. The owner judges it from the Wave 3 captures.
- **CL-Q2 Far-view road 18 m.** ← DECISION. Default 18. Same capture.
- **CL-Q3 The 4 m verge clears every scattered feature, not only trees and rocks.** ← DECISION. Default: every feature `TerrainFeatureBaker` places; grass is baked elsewhere and still grows there.
- **CL-Q4 Zoom thresholds 0.15 → 0.45.** ← DECISION. Default as written; tuned on `TravellingCaravanSettingsAuthoring`.
- **CL-Q5 Unseen wagons pass through units on the road and hurt nobody.** ← DECISION. Default: accepted, it is the price of the saving. Only matters if Wave 4 is built.

## 4. Skills Needed

None of the `dots-*` scaffolds: no new system, group, authoring or library. `dots-test` conventions apply to the fixture file.

## 5. File manifest

| File | Change |
|---|---|
| `Assets/_Scripts/Utils/CaravanRoadFollowMath.cs` | + `BuildLaneWaypoints`, `ClosestPointOnCurrentLeg`, `LaneWanderMetres`; `ApplyLaneOffset` deleted in Wave 2 close |
| `Assets/_Scripts/Tests/CaravanRoadFollowMathTests.cs` | + 3 fixtures, − `TheLaneOffsetIsToTheLeftOfTravel` |
| `Assets/_Scripts/Components/Structures/TravellingCaravanComponents.cs` | + `CaravanRouteWaypoint.isOnRoad`, `CaravanAutoSteer.laneCorrectionMetresPerSecond`, 6 settings fields |
| `Assets/_Scripts/Authoring/Buildings/TravellingCaravanSettingsAuthoring.cs` | + 6 fields, `BakingVersion` 3 → 4 |
| `Assets/_Scripts/Authoring/Buildings/TravellingCaravanAuthoring.cs` | default `laneOffsetMetres` 1.6 → 2.5 |
| `Assets/_Scripts/Systems/TravellingCaravanSystemGroup/CaravanRoadFollowSystem.cs` | lanes, blend, wander, correction |
| `Assets/_Scripts/Systems/TravellingCaravanSystemGroup/CaravanItinerarySystem.cs` | centre-line route, `isOnRoad` |
| `Assets/_Scripts/Systems/TravellingCaravanSystemGroup/CaravanOffScreenTravelSystem.cs` | slides along the lane polyline |
| `Assets/_Scripts/Systems/TravellingCaravanSystemGroup/CaravanYieldSystem.cs` | go-round cap, ignore oncoming |
| `Assets/_Scripts/Systems/MovementSystemGroup/MovementExecutionSystemGroup/CaravanDriveSystem.cs` | applies the lane correction |
| `Assets/_Scripts/Editor/Terrain/TerrainTileSampler.cs`, `…/Features/TerrainFeatureBaker.cs` | road verge keep-clear |
| `Assets/_Scripts/Editor/Terrain/TerrainTestWorldContent.cs` | `RoadWidthMetres` 4 → 10 |
| `Assets/_Scripts/Editor/ContentAuthoring/TravellingCaravanWorldSetup.cs`, `…/Terrain/Stops/CaravanStopZoneTool.cs` | `BayOffsetFromRoadCentreMetres` 9 → 14; `BuildingClearOfRoadsMetres` 9 → 16 |
| `Assets/Prefabs/Vehicles/TravellerCaravanSim.prefab` | `laneOffsetMetres: 2.5` |
| `Assets/ScriptableObjects/Terrain/Roads/DirtTrack_RoadProfile.asset` | `widthMetres: 10` |
| `Assets/Terrain/Profiles/TerrainStrategicProfile.asset` | `roadWidthMetres: 18` |

## 6. Run protocol (token-aware)

The session that runs this is the **orchestrator**. It reads this spec, `RULES.md`, and the "Travelling Caravans" section of `Memories/Code/Systems.md` (grep the heading, read 15 lines). It does **not** read the system files itself: the workers do, and the snippets they need are in their task below.

- Before anything: `ListAgents`. A peer on `main` → work in a worktree. `git status`: the tree had uncommitted terrain assets on 2026-12-11 that are not this spec's. Never `git add -A`; stage by path and check the index before each commit.
- Spawn `worker` for edits and `verifier` for read-only checks, never `general-purpose`. Every brief: the task text below verbatim, "run `python Tools/devloop/devloop.py gate <assembly>` before writing your report", "at turn 30 stop editing and write your report", "report in 30 lines or fewer", "no Unity MCP".
- **A wave is one message with all its Agent calls**, so they run at once. Tasks in a wave touch disjoint files.
- A capped worker is not resumed. Read its diff and spawn a fresh one with what is left.
- Only the orchestrator touches Unity MCP, edits `.asset`/`.prefab` files, and commits. One commit per wave.
- Unity is never brought to the front.

### Wave 1 — five agents in parallel [parallel-safe]

**W1 · math** — `CaravanRoadFollowMath.cs`, `CaravanRoadFollowMathTests.cs`. Additive only; leave `ApplyLaneOffset` in place. Add:

```csharp
// Road points move left of travel by the lane offset; points with isOnRoad false (bay approach, bay) are copied as they are.
public static void BuildLaneWaypoints(in NativeArray<CaravanRouteWaypoint> centreLineWaypoints, float laneOffsetMetres,
    ref NativeList<CaravanRouteWaypoint> laneWaypoints)
// Nearest point on the leg from waypoint nextWaypointIndex - 1 to nextWaypointIndex (the waypoint itself when the index is 0).
public static float3 ClosestPointOnCurrentLeg(in NativeArray<CaravanRouteWaypoint> waypoints, int nextWaypointIndex, float3 position)
// Signed sideways drift in metres, within ±amplitudeMetres, from noise.snoise on position.xz / wavelengthMetres offset by the seed.
public static float LaneWanderMetres(float3 position, uint wagonSeed, float amplitudeMetres, float wavelengthMetres)
```

`BuildLaneWaypoints` uses the same left-of-travel rule as `ApplyLaneOffset` (direction from the previous to the next point). It needs `isOnRoad` from W2: if the field is not there yet when you start, add `public bool isOnRoad;` to `CaravanRouteWaypoint` yourself and say so in the report. Fixtures, each must fail if the new function is stubbed:
- `LaneWaypointsSitLeftOfTravelOnRoadPointsOnly` — straight road north, offset 2: road points at x = −2, the two `isOnRoad = false` points unmoved.
- `OpposingWagonsOnOneRoadAreTwoLaneOffsetsApart` — the same centre line forwards and reversed, offset 2.5: lane points 5 m apart.
- `TheClosestPointOnTheCurrentLegIsLevelWithTheWagon` — wagon 3 m to the side of the middle of a leg returns the middle of the leg.

Gate: `StitchPunk.Utils` and `StitchPunk.Tests` (check the asmdef names in the folders).

**W2 · data** — `TravellingCaravanComponents.cs`, `TravellingCaravanSettingsAuthoring.cs`. Add `public bool isOnRoad;` to `CaravanRouteWaypoint` and change its comment to "The current leg along the road centre line; the lane offset is applied each frame." Add `public float2 laneCorrectionMetresPerSecond;` to `CaravanAutoSteer` with a one-line why. Add to `TravellingCaravanSettings` and, under a new `[Header("Lanes")]`, to the authoring with these defaults and a tooltip each: `railFollowStartsAtStrategicMix01 = 0.15f`, `railFollowFullAtStrategicMix01 = 0.45f`, `railLookaheadMetres = 3f`, `laneWanderMetres = 0.5f`, `laneWanderWavelengthMetres = 45f`, `laneCorrectionPerSecond = 3f`. Bake all six; `BakingVersion` 3 → 4.

**W3 · verge** — `TerrainTileSampler.cs`, `TerrainFeatureBaker.cs`. First find how a scattered feature is kept off a road today: `TerrainTileSampler.IsOnRoad` is at line 95 and only `GrassCoverGridBaker` calls it; read `TerrainTileSampler.cs` lines 140–180 and grep `TerrainFeatureBaker.cs` for the sampler call that accepts or rejects a position. Add `public bool IsWithinMetresOfRoad(float worldX, float worldZ, float marginMetres)` (centre plus eight probes on a ring of that radius, each through `IsOnRoad`) and make the feature baker reject a position when it returns true for `private const float RoadVergeClearMetres = 4f;`. If features are already kept off roads by another mechanism, extend that one by 4 m instead and report which. No test: this is a bake rule seen in the capture.

**W4 · constants** — `TerrainTestWorldContent.cs` (`RoadWidthMetres` 4f → 10f), `TravellingCaravanWorldSetup.cs` (`BayOffsetFromRoadCentreMetres` 9f → 14f, `BuildingClearOfRoadsMetres` 9f → 16f). Check each use of the three constants still makes sense at the new value (the crossing footprint at `TerrainTestWorldContent.cs:367` is `RoadWidthMetres + 2f`) and report anything that does not.

**V1 · recon (verifier)** — read-only, answer in 30 lines: (a) from `Assets/_Vault/Memories/Code/Terrain.md`, the exact menu command or static method that re-bakes roads, features, grass cover, nav and the strategic layer for every tile of `TerrainWorld.unity` after a road width change, in the order they must run; (b) in `TerrainStrategicBuilder.cs`, how `roadWidthMetres` is used (drawn width, or a minimum) and whether changing the asset needs a strategic re-bake; (c) whether the three roads in `TerrainWorld.unity` use `widthOverrideMetres` or the profile width (grep the scene for `widthOverrideMetres:`); (d) what `Stitch Punk/Content/Add Travelling Caravans To Open World` does to stops and wagons that already exist when it is run again.

**Orchestrator, while they run:** `CaravanStopZoneTool.cs` line 19 `9f` → `14f`; `TravellingCaravanAuthoring.cs` line 36 `1.6f` → `2.5f`; `TravellerCaravanSim.prefab` line 109 → `2.5`. One driver (CL-D7): `TravellingCaravanAuthoring.cs` line 33 default `2` → `1`, `TravellerCaravanSim.prefab` line 108 `crewCount: 1`, the `crewCount` override in `BanditCaravanSim.prefab` (line 68, set its value to 1), and after W4 reports, `TravellingCaravanWorldSetup.cs` line 397 `crewCount = 3` → `1`. Then gate the touched assemblies, commit Wave 1.

### Wave 2 — four workers in parallel [parallel-safe], after Wave 1 is committed

Paste into each brief the three W1 signatures and the W2 field names.

**W5 · follow** — `CaravanRoadFollowSystem.cs` (108 lines, read it whole). In `OnUpdate` read `SimulationViewState` and `StrategicSizeScales` with `SystemAPI.TryGetSingleton`, defaulting to mix 0 and scale 1, and pass `strategicMix01` and `vehicleScale` into the job. In `Execute` (add `Entity caravanEntity` as the first parameter): zero `autoSteer.laneCorrectionMetresPerSecond` beside the existing `autoSteer.steer = float2.zero`; after the `waypoints.Length < 2` check build `laneWaypoints` (`NativeList<CaravanRouteWaypoint>`, `Allocator.Temp`) with `BuildLaneWaypoints(in waypoints, travellingCaravan.laneOffsetMetres * vehicleScale, ref laneWaypoints)` and use `laneWaypoints.AsArray()` for every later math call; compute `railBlend01` per CL-D3; lookahead, wander (sideways of the aim direction, same construction as the existing `rightOfAim` block) and lane correction per CL-D3. The hunting branch is untouched.

**W6 · routes** — `CaravanItinerarySystem.cs`, `CaravanOffScreenTravelSystem.cs`. Itinerary: read lines 300–360 only. Remove the `ApplyLaneOffset` call at line 325. `WriteRoute` must set `isOnRoad`: `TryPlanLeg` gains `out int roadPointCount` (the list length before the two bay points are added; 0 on the no-road-graph path) and `WriteRoute` takes it and marks indices below it. Grep the file for other `WriteRoute(` and `routeWaypoints.Add(` callers and give each the right value. Off-screen: after `waypoints` is taken at line 73, build the lane polyline the same way as W5 (pass `vehicleScale` into the job from `StrategicSizeScales`, default 1) and slide along that.

**W7 · drive** — `CaravanDriveSystem.cs`; read lines 100–150 and 240–260 only. Where the steer is taken from `CaravanAutoSteer` (line 116) also take `laneCorrectionMetresPerSecond`; it stays zero on the `CaravanDriveInput` branch. After the forward move for this frame is added to the position and before the wall and ground handling, when `forwardSpeed > ROLLING_SPEED`, add `laneCorrectionMetresPerSecond * deltaTime` to position xz, with its length capped at `forwardSpeed * deltaTime * 0.5f`. Report the line you put it at and what runs after it.

**W8 · yield** — `CaravanYieldSystem.cs` (206 lines, read it whole). Pass `vehicleScale` in as W6 does. `goRoundMetres = math.min(profile.halfWidth * 2f + GoRoundClearanceMetres, 2f * travellingCaravan.laneOffsetMetres * vehicleScale)`. In `ClearMetresAhead` skip a hit entity that has `TravellingCaravan` and whose forward (from a `[ReadOnly] ComponentLookup<LocalTransform>`) has a dot below −0.5 with this wagon's forward. The job already takes `in LocalTransform` and `in TravellingCaravan`; a read-only lookup of the same type beside an `in` parameter is expected to be allowed. If the gate or the safety system says otherwise, read the other wagon's heading from a `[ReadOnly] ComponentLookup<CaravanDriveState>` instead and say so.

**Orchestrator, after all four report:** delete `ApplyLaneOffset` and the fixture `TheLaneOffsetIsToTheLeftOfTravel`; `python Tools/devloop/devloop.py gate` on every touched assembly; `python Tools/devloop/devloop.py lint`; commit Wave 2.

### Wave 3 — orchestrator, Editor open

1. `refresh_unity` → poll `isCompiling` → `read_console`. Burst errors only show here.
2. `run_tests` filtered to `CaravanRoadFollowMathTests` and `CaravanDriveMathTests`. Not the whole suite.
3. Set the two assets (`DirtTrack_RoadProfile.asset` → 10, `TerrainStrategicProfile.asset` → 18) and, per V1 (c), the roads' `widthOverrideMetres` in `TerrainWorld.unity`.
4. Re-bake `TerrainWorld.unity` with the recipe from V1 (a), then run the setup command per V1 (d) so the road graph is re-captured and the bays move to 14 m. Reopen the subscene.
5. Play `TerrainWorld.unity`. Captures into `Assets/_Vault/Tasks/Verification/Captures/CaravanLanes/`:
   - near view, two wagons passing on a straight;
   - near view, a wagon on a bend;
   - fully zoomed out, two wagons passing;
   - fully zoomed out, the road verge with trees.
   To get two wagons to meet without waiting, move one onto the other's road through `execute_code`.
6. Read the captures. The task is not done on a green gate. Pass = no body overlap in either pass, no wagon inside a tree, zoomed-out wagons within about half a metre of their lane line (log `math.distance` to `ClosestPointOnCurrentLeg` for 30 s through `execute_code`).
7. ⏸ **Owner checkpoint:** show the four captures and CL-Q1–Q4.

### Wave 4 — unseen wagons slide (CL-D6), only if the measurement says so

Runs after the Wave 3 checkpoint, on its own commit, so it can be dropped without touching the lanes.

1. **Measure (orchestrator, play mode, six wagons driving, near view).** Profiler markers for `CaravanDriveSystem` and `CaravanCrashSystem`, main thread, 300 frames, through `execute_code` with `ProfilerRecorder`. Then the same with every wagon parked (no `CaravanDriving`). The difference is the most Wave 4 can save. Write both numbers into this spec under NC-Q5. **Under 0.3 ms: stop, record "not worth it", skip to Retiring.**
2. **Four workers in parallel [parallel-safe]:**
   - **W9 · data** — `TravellingCaravanComponents.cs`, `TravellingCaravanAuthoring.cs`: `public struct CaravanSlidingUnseen : IComponentData, IEnableableComponent { }` with a one-line why, baked on every NPC wagon and `SetComponentEnabled(entity, false)`; also bake `CameraVisible` on the wagon, left enabled. `BakingVersion` 3 → 4.
   - **W10 · slide** — `CaravanOffScreenTravelSystem.cs` only. Per CL-D6. `CaravanOffScreenTravelJob` gains `[WithPresent(typeof(CameraVisible), typeof(CaravanSlidingUnseen))]`, `EnabledRefRO<CameraVisible> cameraVisibleEnabled` and `EnabledRefRW<CaravanSlidingUnseen> caravanSlidingUnseenEnabled` (without `WithPresent` an `EnabledRef` parameter only visits entities where the component is enabled: see the note on `AnimVisibleMirrorJob`), and the loaded `TerrainTileHeightField` array built as `CaravanGroundingSystem.OnUpdate` builds it. The unloaded-tile path is unchanged. Then a second job in the same system, scheduled after the first with `.Schedule()`: `CarryDriverOfSlidingWagonJob`, `[WithAll(typeof(CaravanSlidingUnseen))]`, `Execute(Entity caravanEntity, in CaravanDriving caravanDriving)`, which copies the wagon's position and rotation onto `caravanDriving.driver` through one writable `ComponentLookup<LocalTransform>`. `LocalTransform` must not be an `Execute` parameter of that job: a query parameter beside a writable lookup of the same type throws at schedule time (the comment on `CameraVisibilityJob` records this). The exact seat offset does not matter, nobody can see it; `CaravanDriveSystem` re-seats the driver the frame the wagon is seen again.
   - **W11 · skip** — `CaravanDriveSystem.cs`, `CaravanCrashSystem.cs`: `.WithNone<CaravanSlidingUnseen>()` on the early-out query (lines 73 and 35) and on the loop in each.
   - **W12 · visibility** — `CameraVisibilitySystem.cs`, `CameraVisibilityComponents.cs`. Add `VehicleCameraVisibilityJob` per CL-D6: `[WithAll(typeof(Vehicle))]`, `[WithPresent(typeof(CameraVisible))]`, `Execute(in LocalTransform vehicleTransform, EnabledRefRW<CameraVisible> cameraVisibleEnabled)`, the same plane test and circle fallback as `CameraVisibilityJob` with constants `METRES_OUTSIDE_THE_VIEW_FOR_A_VEHICLE_TO_BECOME_VISIBLE = 6f` and `…_TO_STAY_VISIBLE = 8f`, scheduled after the existing two jobs. Check that the existing `CameraVisibilityJob` still cannot match a wagon (it needs `BodyPart`). In the components file, change the hard-rule comment to name the one exception: `CaravanOffScreenTravelSystem` slides an unseen NPC wagon (CaravanLanes CL-D6, owner 2026-12-11).
   - Orchestrator: the early returns in `CaravanRoadFollowJob` and `CaravanYieldJob` (one `[WithNone(typeof(CaravanSlidingUnseen))]` on each job struct), gate, commit.
3. **Check in play:** repeat the step 1 measurement with every wagon out of view and write the saving down. Then follow one wagon with the camera from out of view to in view: capture the frame it enters; it must already be on its lane, on the ground, with its driver on the seat.

### Retiring

`git mv` this file to `Tasks/Verification/`, write `verify-caravan-lanes.md`, fix the `Plans/README.md` row, and update the "Travelling Caravans" section of `Memories/Code/Systems.md` (routes are centre lines, lanes are applied per frame, the rail blend, the verge rule).

## 7. Traps

- **A left offset folds on the inside of a tight bend.** At 5 m offset a bend tighter than about 6 m radius crosses itself. The roads here are gentler; if a capture shows a wagon looping at a corner, this is why, and the fix is to drop lane points whose leg direction reverses against the centre line, in `BuildLaneWaypoints`.
- **The lane offset now changes with zoom, mid-drive.** `nextWaypointIndex` is an index, so it survives; the wagon is simply pulled across as the scale blends over `transitionSeconds`.
- **Stops placed by hand before this spec stay 9 m from the centre.** Only the setup command's stops move. Drag them in the Stops tab.
- **`CaravanDriveSystem` runs on the main thread and completes dependencies** (NC-Q5, unmeasured). This spec adds no new sync point; do not add one.
- **`WithNone` on an enableable component matches "absent or disabled".** That is what lets one query cover the player's caravan (no `CaravanSlidingUnseen`) and a seen NPC wagon (disabled). Check it against `Library/PackageCache` before relying on it.
- **A wagon's driver has a body on a loaded tile.** Wave 4 moves the wagon without `CaravanDriveSystem`, so `CarryDriverOfSlidingWagonJob` carries the driver. If passengers come back (CL-D7 is "for now"), they need the same or they are left standing where the slide began.
- **The wagon's `CameraVisible` is only ever flipped by the new vehicle job.** If a capture shows a visible wagon sliding through things, check that job ran and that the wagon was baked with the tag.
- **Width changes re-bake many tile assets.** Commit code first, bake second, so the asset churn is its own commit.

## 8. What the build did differently (2026-12-11)

- **Far-view road is still the real 10 m, not 18 m (CL-Q2 not built).** `TerrainStrategicProfile.roadWidthMetres` is read by nothing: `TerrainStrategicBuilder` draws road wherever the baked road mask is set. The asset was left at 3. Zoomed-out wagons overhang the drawn road on both sides (`03b_zoomed_out_passing_closeup.png`). Widening it means dilating the road mask in `TerrainStrategicBuilder.BuildTexture` across tile borders.
- **The roads in `TerrainWorld.unity` carried `widthOverrideMetres: 4`**, which beats the profile. All three were set to 10; the profile is 10 as well.
- **The verge rule is in `TerrainTileSampler.TryGetBiomeInternal`, not `TerrainFeatureBaker`.** The feature baker never asked about roads; before this nothing kept scattered features off a road. Nearest forest trees after the re-bake: 4.5–6 m from the road edge.
- **House setbacks** in `TravellingCaravanWorldSetup.DressZone` are `BuildingClearOfRoadsMetres + 3` and `+ 7` (19 m, 23 m). At the old 13 m and 17 m the new 16 m clearance dropped about half of them.
- **`BuildLaneWaypoints` takes a road point's direction from its road neighbours only.** With the bay approach as a neighbour the last road point was shifted at an angle.
- **Hand-placed start-area objects sat inside the wider road** and wedged a wagon for good. In `TerrainWorld_Sub.unity` the player's caravan, `Gravestones` and `PlayerUnit` moved 7 m south; five `Tree` objects and two `ScrapPile` objects moved 9 m north. `TestRotter`, `MaleCitizen`, `CutsceneMinionB` and `CutsceneCart` are still on the road at the origin and were left alone.
- **Wave 4's flag covers more than a rolling wagon.** As specced (unseen + `Travelling` + loaded tile) the early-out almost never fired: parked, boarding and far-tile wagons all carry `CaravanDriving`. `CaravanSlidingUnseen` is now enabled on any unseen wagon that is `Parked`, `Boarding`, or `Travelling` with no avoid offset, on loaded and unloaded tiles alike; only a rolling one on a loaded tile is slid with sampled ground height, and only a rolling one carries its driver. So `CaravanDriveSystem` no longer touches an unseen wagon on an unloaded tile either.
- **`IsEmpty` on the early-out query completes `CaravanOffScreenTravelJob`** (the query now has an enableable type, `EntityQuery.cs` `SyncEnableableTypes`). Measured cost is inside the numbers below.
- **Wave 4 measured** (same method as NC-Q5, all six wagons unseen): `CaravanDriveSystem` 0.007 ms, `CaravanCrashSystem` 0.005 ms, down from 0.388 and 0.036. `CaravanOffScreenTravelSystem` is 0.04–0.06 ms. One visible wagon, or the player driving, brings the full cost back.

**Not fixed, seen in play**
- **Going round can deadlock.** With one lane blocked and traffic coming the other way, the wagons that go round meet head-on and all stop (seen once, when the test player stood in a lane with four wagons converging).
- **A wagon wedged against a static obstacle never frees itself**; a stopped cart only pivots.
- One wagon's lane error peaked at 1.48 m zoomed out (mean 0.07 m); not traced.
