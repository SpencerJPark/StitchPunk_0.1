---
title: Weather (one weather, rain and lightning look, thunderstorm harvest)
status: Phases 1 and 2 built and gated, merged to main 2026-12-15 on the owner's word (DECISIONs resolved 2026-12-15, see each marker). Phase 1 gate: 11 weather fixtures, six mutants each failed exactly their tests. Phase 2 final gate (2026-12-15, branch head before merge): EditMode 1696/1698 and PlayMode 653/659, known failures only; LightningStrikeMathTests 6/6 with two bolt mutants each failing exactly its test. Play checks in TerrainWorld (captures in Vault/Captures/Weather_2026-12-14/): Storm blends in with slanted rain, darker light, lightning and the rain and wind loops playing (volumes 0.60 and 0.40 at full storm); the schedule changes the weather on its own; soaked ground is about 14% darker and a little greyer (07); the bolt is jagged, forks near the ground, lands in view and keeps its screen width at mid zoom (10) and fully zoomed out (11). Phase 3 (thunderstorm harvest) next. Not verified: the save round trip, how the placeholder sounds actually sound (no one has listened), wet roads (TerrainWorld has no road SDF). | Phase 3 (thunderstorm harvest) built on spec/wx3 and gated 2026-12-15, NOT merged (waiting for the owner): 10 PlayMode fixtures pass, nine mutants each failed exactly their tests; full suites EditMode 1696/1698 and PlayMode 663/669, known failures only. Play check in TerrainWorld: a forced Storm strikes every 4–11 game seconds around the player; installing the rod with 5 scrap is refused with a 5-scrap shortfall, and with 25 scrap it charges 10 and enables the rod; parked by the caravan, 2 of 17 strikes hit the rod and Electricity rose 25 → 45. Owner questions: rod catches are rare at the defaults (about 12% of strikes even next to the caravan); and a struck corpse rises with its becomesUnitType faction, so feral may need its own faction. Not verified in Play: ground-strike damage and corpse rise (fixtures only; strikes rarely land within 4 m of a unit), and the rod's save round trip.
created: 2026-12-14
area: Weather, Terrain, Shaders, Audio, Gameplay (M5-2)
---

# Weather

## 1. Context

**Two weathers that never meet.** The game has two separate weather systems today, and neither knows about the other.

| | ECS `WeatherState` (2026-12-02 Grass + Weather run) | `WorldAtmosphereDriver` (MonoBehaviour) |
|---|---|---|
| Holds | wind direction, strength, gustiness; cloud cover and speed multipliers | its own `WeatherKind` Clear / Cloudy / Storm; ambient scale, saturation, rain rate, lightning interval |
| Changed by | `WeatherChangeRequest`, which **nothing in production sends** (`Contracts.md`: only `WeatherBlendSystemTests`) | its own `autoWeather` roll every 5–12 real minutes: `UnityEngine.Random`, unscaled time, not seeded, not saved |
| Drives | grass, tuft, card and tree shaders through `WeatherShaderBridge` (`_StitchWind`, `_StitchWindNoise`), cloud shadow through `TerrainGradeApplier.WeatherCloudScale` | sun and ambient through `TerrainLightingBridge`, a rain `ParticleSystem` (stretched billboards in a box round the focus, up to 9,000 a second), lightning **flashes** (`TriggerLightning`, a double flash) |
| In scenes | wherever a `WeatherAuthoring` is baked | `TerrainWorld`, `_BigWorld`, `RandomWorld`, `BiomeWorld`, `GrassSandbox`, the Edge recreations |

So during a storm the rain falls straight down while the grass sways in whatever the baked starting preset says, the clouds don't thicken, and the next storm comes on a timer that ignores the game clock and pausing.

**Where weather is headed (Roadmap).** M5 World events: "a storm rolls in" can interrupt travel. **M5-2 Thunderstorm harvest:** "a lightning rod on the caravan or planted in the field converts a strike to Electricity; strikes hurt units in the open; a struck corpse may rise on its own." Electricity is already a HUD resource (furnace burns wood for it). The rival engineer camp's art list has tesla coils.

**What the owner gets, in order.**
1. **One weather** (Phase 1): a storm *is* a storm everywhere. Wind, clouds, rain, lightning, light and wetness come from one state, change on the game clock, and can be saved.
2. **Rain and lightning that look like Stitch Punk** (Phase 2): streaks angled by the wind and stepped like the grass, splashes, ground that darkens when wet and dries after, a drawn lightning bolt, thunder that lags the flash by distance.
3. **Storms you play** (Phase 3, M5-2): lightning rods turn strikes into Electricity, strikes hurt whoever stands in the open, a struck corpse can rise, rain masks sound.

## 2. Skills needed

ECS (`ISystem`, blobs, enableable request entities), the weather seam in `Vault/Code/Shaders.md` ("Weather seam and grass cards"), `Vault/Code/Terrain.md`, `Contracts.md` rows for `WeatherState`/`WeatherChangeRequest`, `Gotchas.md` "No weather in a scene is three separate things, each silent" and the `WeatherLibrarySO` own-file trap. URP particles or a custom instanced shader for Phase 2; `AudioManager` for thunder.

## 3. Design

### 3.1 One weather state (Phase 1)

`WeatherState` becomes the only weather. It gains what the driver keeps privately today:

| New field | Meaning | Blended? |
|---|---|---|
| `rain01` | 0 dry … 1 downpour. The driver turns it into a particle rate (today's storm 6,500/s = 1) | yes, by `WeatherBlendSystem` |
| `lightningMinSeconds`, `lightningMaxSeconds` | interval between strikes; 0 = none | no: snaps to the target when the blend starts (a half-blended interval means nothing) |
| `ambientScale`, `saturation` | the driver's `WeatherLook` light values | yes |
| `wetness01` | how wet the ground is | **no**: integrated by a new `WeatherWetnessSystem`, rises while `rain01 > 0`, dries when it stops |

`WeatherPresetSO` and `WeatherPresetBlob` get the same fields, so presets carry the whole look. The driver's `clearLook / cloudyLook / stormLook` defaults become preset values:

| Preset | wind | gust | cloud cover | rain01 | lightning s | ambient | saturation |
|---|---|---|---|---|---|---|---|
| Calm | as today | as today | as today | 0 | 0 | 1.0 | 1.0 |
| Breezy | as today | as today | as today | 0 | 0 | 1.0 | 0.95 |
| Overcast | as today | as today | as today | 0 | 0 | 1.15 | 0.75 |
| **Rain** (new) | 0.45 | 0.4 | 1.6 | 0.55 | 0 | 0.85 | 0.65 |
| Storm | as today | as today | as today | 1.0 | 4–11 | 0.7 | 0.55 |

← DECISION 1: add a **Rain** preset (rain with no lightning)? *Recommended: yes; a storm every time it rains makes lightning ordinary.* **RESOLVED.** Owner 2026-12-15: keep the Rain preset (built).

**`WeatherScheduleSystem`** (new, `WeatherSystemGroup`) is the first production sender of `WeatherChangeRequest`. It replaces the driver's `autoWeather`:
- Counts down **game time** off `WorldClock` (pauses with the game; skips with a day skip), not real time.
- When the timer ends it rolls the next preset from a weight table on `WeatherLibrarySO` (`presetWeights[]`, `minutesBetweenChanges` range, `blendSeconds`), never the same preset twice in a row, and sends one request.
- Uses `Unity.Mathematics.Random` seeded from the world seed plus a change counter, so a reload replays the same weather.
- Its state (`WeatherSchedule`: seconds left, change counter, current preset) lives on the weather entity.

← DECISION 2: weights. *Recommended: Calm 30, Breezy 25, Overcast 20, Rain 15, Storm 10; 4–10 game minutes between changes; 40 s blend.* A world event (M5-1) will later be able to force a storm; the schedule just sends requests, so the event director can send its own. **RESOLVED.** Owner 2026-12-15: "Stormier": all five presets weight 20; timing unchanged at 4–10 game minutes and a 40 s blend.

← DECISION 3: save the weather? *Recommended: yes, a 16-byte `WeatherSnapshot` (preset, seconds left, change counter, wetness) through the existing persist registry. Without it a reload always starts Calm.* **RESOLVED.** Owner 2026-12-15: save it (built, `WeatherSnapshot`).

**`WorldAtmosphereDriver` becomes a reader.** It reads `rain01`, the lightning interval, `ambientScale` and `saturation` from `WeatherState` (same `EntityManager` query style as `WeatherShaderBridge`). Its `WeatherKind`, `autoWeather` and three looks stay only as the fallback when a scene bakes no `WeatherAuthoring`, so sandbox scenes keep working. The strategic HUD's weather word reads the current preset.

**Rain follows the wind.** The rain particles get a horizontal velocity of `windDirection × windStrength × 12 m/s`, so a storm's rain slants the way the grass bends. Wind already reaches the shaders; the rain was the one thing ignoring it.

**`_StitchWetness`** (new global, pushed by `WeatherShaderBridge`): x = `wetness01`. Phase 1 only pushes it; Phase 2's shaders read it. Wetness reaches 1 after about 90 s of full rain (faster in heavier rain) and dries over about 5 game minutes.

### 3.2 Rain and lightning look (Phase 2)

- **Streaks, stepped.** The grass already moves on stepped frames (`_StitchWindNoise.z`). Rain drawn smoothly at 60 fps will look like a different game. Replace the stretched-billboard material with an ink streak (dark core, pale edge, tapered) and step the particle positions at the same frames per second as the wind.
  ← DECISION 4: keep the `ParticleSystem` and quantise its time (cheap, fast to try), or a GPU "rain sheet" of instanced quads whose positions come from stepped time in the vertex shader (no CPU cost at any zoom)? *Recommended: try quantised particles first; switch only if the benchmark or the look says so.* **RESOLVED.** Owner 2026-12-15: stepped particles (built).
- **Splashes.** Small two- or three-frame rings at random points on the ground inside the rain box, sampling terrain height. Only near the camera (mix below 0.3).
- **Wet ground.** `PaintedGround`, grass and edge tufts darken and lose a little saturation by `wetness01`; roads (their own SDF) darken more and pick up a sheen. ← DECISION 5: puddles in low spots (needs a low-point mask per tile, more work) or darkening only? *Recommended: darkening first.* **RESOLVED.** Owner 2026-12-15: darkening only; puddles wait for the art pass.
- **Lightning bolt.** A procedural branching polyline (main channel plus two or three forks), drawn as an ink outline round a white core, held for 2–3 stepped frames, from the cloud layer down to a strike point. The existing double flash stays. Strike points in Phase 2 are random within view; Phase 3 gives them targets. *Build note (wx2b, 2026-12-15, owner look note "fix it now"):* `LightningStrikeMath.BuildBoltPolylines` makes the main channel by midpoint displacement (33 points, sideways kink 0.35 of each split segment at every level, pushed along the camera's sideways axis with only a little depth, because a kink toward or away from the camera is invisible; the lowest 100 m shows about 7 sharp on-screen kinks on average) and roots 2 or 3 short forks (0.04 to 0.14 of cloud height, 15 to 50 m at mid zoom, angled 25 to 60 degrees down) in the lowest 40% of the channel, the first in the lowest 25%; forks also go sideways on screen; core width `lightningCoreWidthMetres` 0.2 at the ground, 0.7 of that at the cloud (director 2026-12-15: 0.09 rendered about 1 px at mid zoom, broke into dashes and lost its outline; 0.25 read too heavy). Fixtures in `LightningStrikeMathTests`. Not yet seen in a capture.
- **Thunder.** A clip played `distance / 343 m/s` after the flash, louder and lower when close. Rain and wind ambience loops whose volume follows `rain01` and `windStrength`. ← DECISION 6: audio source: placeholder clips from a free library now, or wait for the audio pass (`Spencer/Audio.md` lists "open world road — wind")? *Recommended: placeholders behind one `WeatherAudioSO` so the swap is one asset.* **RESOLVED.** Owner 2026-12-15: placeholders now, behind one `WeatherAudioSO`. *Build note (wx2b, 2026-12-15):* `WeatherAudioSO` (`Data/Weather/`) holds a close and a distant thunder clip (picked by `closeThunderWithinMetres`, 150 m), rain and wind loops and their volume ranges; `WorldAtmosphereDriver.weatherAudio` replaces the bare `thunderClip` (same `distance / 343` delay and distance volume) and drives two looping 2D sources from `rain01` and `windStrength`, smoothed, silent with no asset. Placeholder clips are synthesised by `Tools/devloop/audio/make_weather_placeholders.py` into `Assets/Audio/Weather/Placeholder/`; the asset `Assets/ScriptableObjects/Weather/WeatherAudio_Placeholder.asset` is made in the Editor (the atmosphere setup menu assigns it when present). Not yet heard in Play.

### 3.3 Thunderstorm harvest (Phase 3, Roadmap M5-2)

- **`LightningStrikeSystem`** picks each strike (timing from `WeatherState`), writes a one-frame `LightningStrike` entity (position, energy). The Phase 2 visuals and the gameplay below both read it, so what you see and what happens can't disagree.
- **Targets.** A strike picks, in order: a **lightning rod** within its radius (say 25 m, high chance), else the tallest thing near the roll point (trees, buildings, the caravan chimney), else open ground.
- **Lightning rod.** ← DECISION 7: a caravan upgrade (craft at the workstation; always with you), a placeable rod (planted in the field, can be lost to raiders), or both as in the roadmap? *Recommended: both; the caravan rod first because the caravan already has a build menu.* A strike on a rod adds Electricity (say +10, capped by storage) with a crackle on the rod and a HUD pop. **RESOLVED.** Owner 2026-12-15: **caravan rod only**; no placeable field rod.
- **Strikes hurt.** Units within a few metres take damage and a stun; the existing ragdoll launch fields (`killLaunchForce*`) give a struck unit a good fling. ← DECISION 8: can lightning hit the player and your minions, or only others? *Recommended: anyone in the open; it's what makes the rod placement interesting.* **RESOLVED.** Owner 2026-12-15: anyone in the open, the player and minions included.
- **A struck corpse may rise** (roadmap): a corpse hit by a strike becomes a feral zombie with a set chance. Uses the existing zombify path.
- **Rain masks sound.** Feral zombies hunt by sound (Roadmap, demo scene 06); hearing range shrinks with `rain01`. Cheap, and it makes storms tactical. ← DECISION 9: also slow movement in heavy rain or mud? *Recommended: no; slowing the player feels bad.* **RESOLVED.** Owner 2026-12-15: no slowing (extras question left unanswered, so none were picked).
- *Rain masks sound waits for the hearing system:* main has no hunting-by-sound code yet, so Phase 3 builds nothing for it (wx3, 2026-12-15).
- **Wind and projectiles.** ← DECISION 10: does wind push thrown and fired things? *Recommended: no for bullets; maybe for thrown bodies or ragdolls later.* **RESOLVED.** Owner 2026-12-15: no wind push on bullets or bodies (extras question left unanswered, so none were picked).

#### Phase 3 build plan (wx3, 2026-12-15)

What the code already has, and how Phase 3 plugs in:
- **Strike timing.** `LightningStrikeSystem` (`WeatherSystemGroup`, after `WeatherBlendSystem`) takes over from `WorldAtmosphereDriver.TickLightning`: a `LightningStrikeTimer` on the weather entity counts `WorldClock.totalWorldSeconds` like `WeatherSchedule`, rolls with `WeatherScheduleSystem.RandomFor` (purpose 3). Each strike is a one-frame `LightningStrike` entity, destroyed by the same system on its next update, so Buildings/Combat this frame and the driver next frame each see it once (the driver also skips a `strikeSequence` it already showed). With no `WeatherState` the driver keeps its own timer.
- **Targets.** A rod within `rodCatchRadiusMetres` of the roll point catches it with `rodCatchChance01`, else open ground. No cheap height source exists for trees or buildings (trees are terrain-shader cards, buildings carry no height data), so "tallest thing nearby" is skipped.
- **Workstation action.** The workstation's actions are enableable request tags baked disabled on the caravan/workstation entity (`CraftAmmoRequest` and friends in `WorkstationComponents.cs`, baked by `WorkstationAuthoring`, raised by `WorkstationMenuUI`). The rod follows suit: `InstallLightningRodRequest` + an enableable `LightningRod` tag baked disabled (enabled = installed). `LightningRodSystem` (`BuildingsSystemGroup`) pays `lightningRodScrapCost` with `ResourceLedger.TrySpend` and enables the rod; the menu greys the button once installed.
- **Storage cap.** `ResourceChangeSystem` already clamps every `ResourceChangeRequest` to `StorageCapacity` (missing row = uncapped), so a rod catch only queues `+electricityPerRodStrike` Electricity to `ResourceLedger.HolderOf(owner)`; the HUD shows it through its normal resource path.
- **Save.** Only GameData and minions are written by `PersistentSaveSystem`, so the rod is a new `CaravanUpgradeSnapshot` on GameData with save/load sync systems, the same shape as `WeatherSnapshot`.
- **Damage/stun/fling.** `LightningDamageSystem` (`CombatExecutionSystemGroup`, before `AttackRequestSystem`, the `HazardZoneSystem` pattern) enqueues one single-target `DamageEvent` (`DamageSource.Lightning`, appended) per alive unit within `strikeDamageRadiusMetres` of a ground strike, with launch forces so a lethal hit flings through `RagdollLaunchInitSystem`, and stuns survivors with `StunnedState` (added or enabled like `CaravanCrashSystem`). Player and minions included (DECISION 8).
- **Corpse rise.** `ZombifySystem` only converts living units; corpses go through `ReviveRequestSystem`, which raises them as the player's minion. `ReviveRequest` gains `risesFeral`: the revive then leaves `Minion` and `PlayerUnitBrain` off and turns `UtilityBrain` on, so the corpse rises AI-driven with its `becomesUnitType` faction, as a zombified living unit does.
- **Numbers** live on `WeatherLibrarySO` (Lightning header) and its blob.

## 4. Data model

| Type | Kind | Where | Phase |
|---|---|---|---|
| `WeatherState` + `rain01`, lightning interval, `ambientScale`, `saturation`, `wetness01` | existing component, new fields | weather singleton entity | 1 |
| `WeatherPresetBlob` / `WeatherPresetSO` + the same look fields | existing, new fields | library blob | 1 |
| `WeatherPresetType.Rain` | enum value, **appended** so saved values keep meaning | `WeatherPresetSO.cs` | 1 |
| `WeatherLibrarySO.presetWeights`, `minutesBetweenChanges`, `blendSeconds` | new fields | library asset | 1 |
| `WeatherLibraryBlob` + weights, minutes range, blend seconds | new fields | blob | 1 |
| `WeatherSchedule` (secondsUntilNextChange, changeCounter, currentPreset) | new component | weather entity | 1 |
| `WeatherSnapshot` | new persist row, 16 B | save | 1 (if DECISION 3) |
| `_StitchWetness` | shader global | `StitchWeather.hlsl` | 1 push, 2 read |
| `LightningStrike` (position, energy) | one-frame signal entity | | 3 (Phase 2 may use it early) |
| `LightningRod` (radius, electricityPerStrike) | component | rod / caravan | 3 |

## 5. Systems and classes

| Name | Group | Does | Phase |
|---|---|---|---|
| `WeatherBlendSystem` | Weather | also blends `rain01`, `ambientScale`, `saturation`; snaps the lightning interval | 1 |
| `WeatherScheduleSystem` | Weather | game-time countdown, seeded weighted roll, sends `WeatherChangeRequest` | 1 |
| `WeatherWetnessSystem` | Weather | integrates `wetness01` from `rain01` | 1 |
| `WeatherShaderBridge` | MonoBehaviour | also pushes `_StitchWetness` | 1 |
| `WorldAtmosphereDriver` | MonoBehaviour | reads `WeatherState`; wind-slanted rain; old enum only as fallback | 1 |
| `LightningStrikeSystem`, `LightningRodSystem`, `LightningDamageSystem` | Weather / Combat | strikes, harvest, damage | 3 |

## 6. File manifest (Phase 1)

`Components/Weather/WeatherComponents.cs`, `Data/Weather/WeatherBlobs.cs`, `Data/Weather/WeatherPresetSO.cs`, `Data/Weather/WeatherLibrarySO.cs`, `Authoring/Weather/WeatherAuthoring.cs`, `Systems/WeatherSystemGroup/WeatherBlendSystem.cs`, new `WeatherScheduleSystem.cs` and `WeatherWetnessSystem.cs`, `MonoBehaviours/Terrain/WeatherShaderBridge.cs`, `MonoBehaviours/Terrain/WorldAtmosphereDriver.cs`, `Shaders/Terrain/Include/StitchWeather.hlsl` (declare the global only), PlayMode tests beside `WeatherBlendSystemTests.cs`. Preset assets get values set by the director in the Editor.

## 7. Build phases

1. **One weather.** §3.1. Verify: tests for schedule determinism (same seed → same sequence, never the same preset twice, pauses with the clock), blend of the new fields, wetness rise and dry; in Play, force Storm and see slanted rain, grass in the storm wind, lightning, darker light; force Calm and see it clear over the blend.
2. **Look.** §3.2. Verify by captures at three zooms in rain and storm, and wet against dry ground; frame time in the benchmark's storm leg (add one if missing).
3. **Harvest.** §3.3. Verify: a rod in a storm collects Electricity over five minutes; a unit under a strike takes damage; tests for target choice.

## 8. Risks

- **Weather entity in every world scene.** Without a baked `WeatherAuthoring` the driver falls back to its own enum, so nothing breaks, but the new schedule doesn't run. Phase 1 adds the authoring to `TerrainWorld` and `_BigWorld` (director, scenes are local).
- **Rain cost.** 9,000 particles a second zoomed out is already the driver's cap; stepping and splashes must not raise it. Phase 2 measures.
- **Enum order.** `WeatherPresetType` is stored in saves and requests; `Rain` is appended, never inserted.
- **`Contracts.md`** rows for `WeatherState` and `WeatherChangeRequest` change (first production producer) and must be updated in the same commit.

## 9. Open decisions

1. Rain preset (§3.1). 2. Weights and timing (§3.1). 3. Save the weather (§3.1). 4. Particles or rain sheet (§3.2). 5. Puddles (§3.2). 6. Placeholder audio (§3.2). 7. Rod form (§3.3). 8. Who lightning can hit (§3.3). 9. Rain slows movement (§3.3). 10. Wind pushes projectiles (§3.3).
