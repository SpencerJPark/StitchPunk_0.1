---
title: Open-world slice Phase 2d — zombies feed the smelter and haul its scrap (run spec)
created: 2026-12-15
area: run
status: "Queued 2026-12-15: starts after ows2c-trees merges (both change MinionGatherSystem). One track: ows2d-smelter."
---

# Open-world slice Phase 2d (run spec)

Owner: "I want zombies to gather it and put it straight on the smelter. And then once it's smelted, if it runs up, one
will move it to a storage if there is storage." Design: `Specs/OpenWorldSlice_System.md` OS-D31 (and OS-D26: fixed
sequences, no utility brain). Rules as in `OpenWorldSlice_P1b_Run.md` §4.

## Track ows2d-smelter (lead: opus, workers: sonnet)

**What exists:** the smelter (`Smelter` with `oreInHopper`/`woodInHopper`, hopper cap `SMELTER_HOPPER_CAP` 10) is also a
`ResourceNode` (ScrapMetal output pile, cap `SMELTER_OUTPUT_CAP` 20, KeepWhenEmptied). `SmelterSystem` smelts 1 ore + 1 wood
→ 1 scrap every 6 s from the hopper only. The player loads it with hold E (`PlayerHarvestSystem`, pulls 1+1 from the ledger).
Zombie gathering is `MinionGatherSystem` (`MinionGatherOrder` ToNode → Harvesting → ToStation, delivers to
`ResourceLedger.HolderOf`). After ows2c-trees, wood arrives as carried logs; read what that lead changed first.

**Build:**
1. **Delivery destination rule** in one place (a small rules helper, EditMode-testable): for a carried load of ore or wood,
   the destination is the nearest built smelter (same camp/owner) with hopper room for that resource, else the caravan.
   Keep the helper the seam Phase 3 storage will extend (OS-Q6).
2. **Deliver into the hopper:** a zombie whose destination is a smelter walks there and adds its load to `oreInHopper` /
   `woodInHopper` (clamped to the cap; any surplus goes on to the caravan in the same trip or the next, your call, say which).
3. **Haul scrap when it runs up:** when the smelter's output pile reaches a threshold (`ConstGameData.Gathering`, default
   12 of 20), the next zombie that delivers to that smelter picks up one load of scrap and carries it to storage if any
   exists (none yet: leave a clear hook) else the caravan, then resumes its gather loop. Only one zombie hauls per smelter at
   a time.
4. Right-clicking the smelter itself still collects its scrap as today (check it works for zombies; fix if not).
5. Smelter status panel: show when zombies are feeding it ("Fed by 2") if cheap; otherwise skip and say so.

**Tests:** EditMode for the destination rule; PlayMode: an ore gatherer delivers into the hopper when there is room and to
the caravan when full; a delivery past the threshold sends that zombie off with scrap and back to its loop; only one hauler.

**Never:** scenes, Unity MCP, `AssetDatabase.SaveAssets`, the squad-colour/cursor files.

## Director play check

In `OpenWorldSlice`: build a smelter, raise zombies, right-click an ore rock and a tree; hopper ore and wood rise without
the player loading it, scrap smelts, and once the pile passes the threshold a zombie carries scrap to the caravan and
returns to gathering. Captures in `Vault/Captures/OWS2d/`.
