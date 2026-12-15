---
title: Open-world slice Phase 2e — build grid that hugs the ground, footprint-only highlight (run spec)
created: 2026-12-15
area: run
status: "Ready to run 2026-12-15, in parallel with ows2c-trees (no shared files). One track: ows2e-grid."
---

# Open-world slice Phase 2e (run spec)

Owner: "For building, right now it's sort of a circle around the caravan. Make it a grid, and for the item, only
highlight the grid spaces that it takes up. Make a space like 1 meter each, so it's like a cube. The grid should also
form to the ground beneath it. If something's at a super extreme curve, you just can't place it there. But most of the
ground should be somewhat flat, so if there's a slight lift, keep it as a grid but have it conform to that."
Design: `Specs/OpenWorldSlice_System.md` OS-D32 (and OS-D17 ghost build mode). Rules as in `OpenWorldSlice_P1b_Run.md` §4.

## Track ows2e-grid (lead: opus, workers: sonnet)

**What exists:** `BuildPreviewSystem` / `BuildPlacementSystem` (PlayerSystemGroup/WorkstationInputSystemGroup),
`BuildGridMath` and `BuildCellValidation` (Utils/Building, EditMode `BuildGridMathTests`), components in
`PlayerBuildModeComponents.cs`, tuning in `ConstGameData.Building` (`CELL_SIZE_METRES` 1, `CAMP_ZONE_RADIUS_METRES` 20,
`OVERLAY_WINDOW_CELLS` 15, slope limit `MAXIMUM_SLOPE_NORMAL_Y`). `MonoBehaviours/BuildGridOverlayPresenter.cs` builds one
dynamic mesh: a 15x15 window of flat per-cell quads (each at one `groundHeight`) tinted free/blocked/outside/footprint, and
a flat amber ring (`AppendZoneRing`) at the camp radius. `BuildModeSystemTests` (PlayMode) covers placement.

**Build:**
1. **Square zone.** The camp zone becomes a square of whole cells centred on the camp (half-size from the old radius, a
   `ConstGameData.Building` constant), aligned to the existing world grid. Placement validation uses the square, not the
   circle. Replace the ring with the zone's outline drawn along the grid.
2. **Grid lines that drape.** Draw faint grid lines over the zone (or a generous window around the cursor if the whole zone
   is too many lines, your call, say which), with each line vertex at the ground height sampled at that grid corner (raycast
   down, the way cells already find `groundHeight`), lifted by `OVERLAY_HEIGHT_OFFSET_METRES`. Sample heights once per
   corner and cache them while the zone is unchanged; don't raycast every corner every frame.
3. **Footprint only.** Highlight only the cells the ghost building occupies: valid colour or blocked colour. Each highlighted
   cell is a quad whose four corners use the same draped corner heights, so it sits on the slope. Drop the free/blocked
   window tint.
4. **Steep ground.** Keep the existing per-cell slope rule; a footprint touching a too-steep cell is blocked (red).
5. Keep the ghost building itself and the placement flow unchanged.

**Tests:** EditMode for the square-zone membership and corner-index math; keep `BuildGridMathTests` and the PlayMode
`BuildModeSystemTests` green (update what asserted the circle, and say which).

**Never:** scenes, Unity MCP, `AssetDatabase.SaveAssets`, the squad-colour/cursor files, anything ows2c-trees owns
(resource nodes, gather, tree prefabs).

## Director play check

In `OpenWorldSlice`: enter build mode on foot near the caravan; captures of the grid over flat ground and over a slope, a
valid and a blocked footprint (`Vault/Captures/OWS2e/`).
