---
title: Open-world slice Phase 2c — trees topple into logs (run spec)
created: 2026-12-15
area: run
status: "Ready to run 2026-12-15. One track: ows2c-trees. The director does OS-D28/OS-D29 (command colours, cursor art) on main."
---

# Open-world slice Phase 2c (run spec)

Owner, after Phase 2b: "for trees, the harvesting is weird. Right now they just go up to a tree, and the more they work
it, the tree just shrinks, which looks wrong. The tree should be able to topple. The top of the tree topples, and the
stump is what's left. After the tree topples, it should break into wood pieces, and that's what they pick up and bring.
Maybe 2-3 logs. They pick up those logs, which will be 2D objects, and that will be what they bring back."
Design: `Specs/OpenWorldSlice_System.md` OS-D30. Rules as in `OpenWorldSlice_P1b_Run.md` §4.

## Track ows2c-trees (lead: opus, workers: sonnet)

**What exists (read before designing):** a tree is a `ResourceNode` (Wood, `remaining` 10, `loadPerTrip` 1,
`harvestSeconds`) on `Assets/Prefabs/ResourceNodes/Tree.prefab`, root on layer 6 with its collider, and two flat card
children: the tree card and `StumpCard`. `HarvestedNodeStumpPresentationSystem` (TerrainSystemGroup) swaps whole/stump
parts and shrinks the "whole" parts step by step as `remaining` falls; that shrink is what the owner dislikes.
`ResourceNodeVisualStepSystem` scales nodes without parts. `HarvestedNodeRestoreSystem` regrows nodes. Gathering by
zombies is `MinionGatherSystem` (`MinionGatherOrder` phases ToNode → Harvesting → ToStation, delivers through
`ResourceLedger.HolderOf`); by the player it is `PlayerHarvestSystem` (hold E). Both must change the same way. Terrain
(world-generated) trees may use the same components; check and keep them consistent.

**Build:**
1. **Fell, don't shrink.** Chopping fills a per-tree "chopped" progress (total chop time about the old whole-tree
   harvest time, so a tree is not slower than before). The tree card stays full size while chopped.
2. **Topple.** At full progress the top card rotates down to the ground over ~0.6 s, falling away from the chopper,
   while the `StumpCard` shows. Keep it a simple transform tween in a system (no physics, no new animation stack).
3. **Break into logs.** When the topple lands, the fallen top disappears and **2-3 logs** (random, seeded per tree) appear
   spread along where the trunk lay. A log is a flat 2D card entity (new `Log.prefab` with a log sprite; generate a simple
   placeholder log texture if none exists, and say so) carrying its wood amount. The tree's wood is split across its logs
   (10 wood → e.g. 4/3/3), so the economy does not change.
4. **Carry logs.** A gather order on a tree (right-click, quick command, or continuing a gather loop) chops until it
   topples, then each zombie picks up one log, carries it (log card held/attached at the zombie), and delivers its wood to
   the caravan ledger on arrival. Right-clicking a log directly also works. When the tree's logs are gone, the gather
   loop moves on to the next tree as it does today. The player's hold E on a tree chops it the same way, and hold/press E
   on a log picks it up into the ledger directly (no carrying for the player in this phase).
5. **Stump and regrow.** The stump stays and is not a gather target. `HarvestedNodeRestoreSystem` regrowth (if any for
   trees) brings back a full standing tree.
6. Remove the step-shrink for trees only; graves, rocks and scrap keep their current visuals.

**Tests (PlayMode):** chop progress topples at full; logs spawn 2-3 with wood summing to the tree's; a zombie gather
picks up a log and delivers its wood; the gather loop moves to the next tree when logs run out. Keep existing
`MinionGatherSystemTests`, `PlayerHarvestSystemTests`, `HarvestedNode*` fixtures green (update them where the shrink was
the asserted behaviour, and say which).

**Never:** touch `.unity` scenes or Unity MCP (the director does), `AssetDatabase.SaveAssets`, the squad-colour/cursor
files (`UnitSelectionCursorUI`, `QuickCommandRadialUI`, `OnFootCommandRing`, `SquadHudUI`, `SelectedVisualSystem`).

## Director play check

In `OpenWorldSlice`: raise two zombies, right-click a tree; watch it topple (captures before/during/after in
`Vault/Captures/OWS2c/`), 2-3 logs appear, zombies carry them to the caravan, Wood rises by the tree's total (furnace off
for the count), stump stays, the zombies move on to the next tree. Player hold E on a tree and pick up a log.
