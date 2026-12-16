---
title: Camp electricity - generators, wires, batteries
status: active
created: 2026-12-16
area: code
---

# Camp electricity (CP)

Owner, 2026-12-16: "work on a system for wiring electricity, like generators excettera. Some will be fuel burning, some will be
wind (only works in wind) and some will be water (only works placed along a river) then you can wire them and have electricity working"

Earlier, same day (OS-D35): storage "will have different needs to be met, both to like make it and maybe to maintain it"; bodies could
need "like a cooler" that burns electricity.

## 1. How it plays

1. In build mode, place a generator. A wood burner goes anywhere, a wind turbine goes anywhere, a water wheel only beside a river.
2. Pick **Wire** on the build bar, click one building, then another. Up to 12 m a wire; **power poles** carry it farther.
3. Everything joined by wires is one **grid**. Generators feed what is switched on; what is left over charges the caravan and batteries.
   When they make too little, batteries make up the rest. When those are empty, the least important thing goes off first.

## 2. Decisions (the owner asked for the system; these choices are the director's, change freely)

| id | Choice |
|----|--------|
| CP-D1 | Wires only. Nothing is powered by standing near something. Electricity still moves by hand or zombie between a battery and the caravan. |
| CP-D2 | **Wood generator:** 12 a minute, 3 for each wood (the caravan's furnace gives 2). Burns only as much as the grid needs. Hold E to load, Shift+E switches it off and on, right-click assigns a zombie that keeps it fed. |
| CP-D3 | **Wind turbine:** 0 in calm weather, about 4 to 8 a minute in ordinary wind, 20 in a storm. |
| CP-D4 | **Water wheel:** a steady 8 a minute, day and night. Must stand at the water's edge; it turns itself to face the river. |
| CP-D5 | Wires are free and at most 12 m; poles cost 2 wood. Any number of wires on a building. Hold X over a building takes it down, wires and all; wiring two joined buildings again takes that wire off. |
| CP-D6 | The caravan can be wired while parked. It only takes: it never feeds the camp, so it cannot be drained by accident. Driving off drops its wires. |
| CP-D7 | The caravan's furnace now fills batteries only when they are wired to the caravan (before: any battery at camp). |
| CP-D8 | **Body cooler** (new, holds 12 bodies): 3 a minute while it holds any. Without power it stays cold for 2 minutes, then loses a body a minute. Bodies in the caravan keep. |
| CP-D9 | **Smelter:** works unwired as before; wired and powered it smelts twice as fast for 4 a minute. |
| CP-D10 | When there is too little, coolers come first, then smelters. |
| CP-D11 | Buildings and wires are saved (2026-12-16: `CampSaveCapture`, `CampRestoreSystem`). |

Left for later: lamps, a food cooler, electric fences, damage to wires, generator upgrades.

## 3. Data

- `PowerNode` (anything a wire can go to), `PowerWire` (an entity per wire: two ends), `PowerGenerator`, `GeneratorFuel`, `PowerConsumer`,
  `PowerStorage`, `BodyCooler`: `Components/Structures/PowerComponents.cs`. Numbers: `ConstGameData.Power`.
- `RiverSegment` buffer on one entity: `RiverCoursePublisher` samples every `TerrainRiver` in a loaded scene, so any river works.
- `BuildingDefinitionSO.placement`: Anywhere, BesideRiver, Wire. The wire is a catalog entry, so the bar, wheel and costs need nothing special.

## 4. Systems

| System | Group | Does |
|--------|-------|------|
| `BuildWireSystem` | WorkstationInput, before placement | the wire tool |
| `PowerSourceSystem` | Buildings | what wind and water give right now |
| `PowerGridSystem` | Buildings, after it | drops dead wires, finds the grids, burns fuel, powers consumers, fills or drains batteries |
| `BodyCoolerSystem`, `GeneratorSpinSystem`, `SmelterSystem` | Buildings | use the result |
| `MinionGeneratorWorkSystem` | MinionActionSelection | the zombie that feeds a wood generator |

## 5. Build order

| Step | What | Check |
|------|------|-------|
| **CP-1** | Grid, generators, wires, batteries | Tests; three kinds wired to a battery fill it |
| **CP-2** | Build mode: wire tool, river rule, art | Place and wire all of it with the mouse |
| **CP-3** | Cooler, smelter, zombie at the generator | Bodies spoil without power; the zombie keeps it fed |
| **CP-4** | A stream in `OpenWorldSlice` | The whole loop in the owner's scene |

**All four steps built 2026-12-16.** What was checked and what is left for the owner: `Verification/verify-camp-power.md`.
