---
title: Next-session prompt — Open-world slice, Phase 1 (resources in the world)
status: to run
created: 2026-12-15
---

Paste the block below into a new Claude Code session started in `C:\Users\spenc\Documents\GitHub`.

```
We're working on Stitch Punk (C:\Users\spenc\Documents\GitHub\Stitch_Punk). You are the director: you spawn opus
leads in worktrees (Packages/com.worktreetoolkit/Tools~/worktree.py) and hand-gate their work in Unity; only you
touch Unity MCP and .unity scenes. Never merge without my explicit word. Never bring Unity to the front.

Build Phase 1 of Vault/Specs/OpenWorldSlice_System.md ("Resources in the world"). Read the whole spec first; the
owner decisions OS-D1 to OS-D10 are settled, do not re-ask them. In short: the player (and minions) can chop trees,
dig graves (one-time, 1 corpse each), mine rocks (new Ore resource) and pick trash heaps; player actions take ~2 s
and go straight to the ledger; raiders and wrecks drop salvage scrap; the smelter is the first placeable building
(1 ore + 1 wood -> 1 scrap, ~6 s, reusing the caravan's placement ghost). Placeholder art is fine. Tuning numbers go
in Assets/_Scripts/Data/ConstGameData.cs per RULES.md.

You also make the new committed slice scene (OS-D10): small, hand-placed, with the caravan start, trees, a graveyard
of 6-12 graves, rocks, trash heaps, the bandit camp and the rival station (see what Sandbox/TerrainWorld.unity holds
for reference; it is local-only and stays as is).

Plan the lead brief(s), show me the plan and any question you can't answer from the spec, then build. When it's
gated, set it up in Play so I can try it. Background: Vault/Spencer/Playtest_2026-12-15_Slice.md (my first-play
notes are folded into spec §2 and §5).
```
