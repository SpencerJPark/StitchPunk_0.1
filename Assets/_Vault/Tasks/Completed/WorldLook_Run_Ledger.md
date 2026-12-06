# World Look + World Builder run: ledger

Status 2026-12-05: CLOSED with its spec. Open gates carried to Verification/verify-world-look.md.

Append only. Spec: `WorldLook_WorldBuilder_Run.md`. After a context summary read spec sections 0-4 and the last three entries here.

## Entry 0 (2026-11-29, start, base commit 8ec30a0a)

**Phase:** 0 (harness), not started. Peer `stitch-punk-b0` idle; working on main.

**Decision D-1 (director, stands for the whole run): references are a STRUCTURE target, not a paint target.**
The five reference images are screenshots of another studio's game. The owner confirmed (2026-11-29) the goal is the
terrain generation and edge structure for a dev-side tool, and that the real art style will differ. So:

- Taken from the references: outline shapes (smooth lobes), the five-zone recipe (fill, rock margin, rim, face, foot),
  zone widths, relative value order between neighbouring zones, tier stacking, banks, shelves, cast and contact shadows.
- Not taken: hue, grade, mood, brush technique, props, cave mouths, creatures. Colours and textures come from the
  project's own `TerrainPalette` and the flat-vector direction (`Docs/Terrain`, guide rules A1-A8).
- No pixel of a reference is copied, traced into a texture, or blended into shipped art. Tracing is for outline
  geometry of the test layouts only.

**Rubric as amended by D-1** (rows not listed are unchanged):

| Row | Amended pass condition |
|---|---|
| R4 Face | One calm mass, vertical cracks only, no horizontal bands, no facet reads as a plane. Colour from the palette; it must sit darker or lighter than the margin in the same direction as the reference. No hue or luminance match |
| R6 Fills | Each fill reads as a distinct, non-tiling surface at full size in the project's own style; luminance spread within 30 % of the reference zone's (structure of variation, not its colour) |
| R7 Value order | Brightest-to-darkest ZONE ORDER equals the reference's. Grade and mood are not judged |
| R8 Scene specific | Edges1: T-junction tier joins with no slot or seam; cast shadow on the lower ground. Edges2: cap overhangs a thin lip, bank is a low slope. Edges3: fill fades into a darker rock margin inside one outline, shelf visible under water, a waterline, no strap wall |
| R9 Thumbnail | At 500 px a fresh verifier's three most obvious STRUCTURAL differences (shape, zone present or missing, zone order, hard line where the reference has none) are all absent. Colour, style and prop differences never count |

**Harness changes from D-1:** `contact.png` shows reference | ours | outline overlay (no 50/50 pixel blend).
`metrics.json` keeps outline error, boundary profile step count, zone value ORDER and luminance spread; it drops
per-zone hue and mean-luminance deltas as pass criteria (still logged for information).

**Next:** Phase 0. Haiku inventory of the existing recreation tools, then workers for H1-H7.

## Entry 1 (2026-11-29, Phase 0 harness built, round 0 baseline)

**Built:** `.claude/agents/round-lead.md`; `LookRoundRunner.Start(round, scenes)` / `Status()`; `WideWorldRecreationScene.Build()`
(seed 20261129, 5 plateaus, river, pond, 9 tiles); `look_round_report.py`, `look_zones.json`, `look_outlines.json`.
One `Start` call produced `Tasks/Captures/WorldLook_Round00/contact.png` + `metrics.json` for all four scenes. Gate
StitchPunk.Editor PASS, Editor console clean. No look parameter changed.

**Round 0 baseline (director's look, structure only per D-1; no verifiers yet):**

| Scene | Outline err px (rim / foot) | Value order | Biggest structural difference |
|---|---|---|---|
| Edges1 | 25.5 / 84.6 | differs | Rim is a bright continuous lip stripe (R3) and the rim run is straighter than the reference's lobes (R1); foot is a heavy even dab stripe |
| Edges2 | 17.5 / 19.4 | differs | Plateau is framed about 2x too large and the face is one pale slab with horizontal banding (R1, R4); trees cover most zones |
| Edges3 | 3.4 / 32.2 | differs | Shelves stand pale ABOVE the water as raised slabs with a dark strap wall; reference shelves are darker than the fill and sit under the waterline (R8, R7) |
| WideWorld | 59 / 129 | differs | Phase 2 item: no rock margin on any top, no tier shadow, flat untextured lower ground, camera does not match |

**Harness defects found (fix before round 1 is judged):**
1. Bake wait never stabilises (60 s cap hit on every scene: exact-hash compare vs drifting cloud dapple or water). Use a tolerance.
2. Trees and props cover the fixed zones (Edges2 face, foot, cap crops are pine needles). Judged captures hide trees and props.
3. Edges3 reference `foot` line is the shelf contour, not the foot under the sand rim; Edges1 rim / foot traces sit 15-20 px high in places.

**Decisions:** D-2 judged captures are taken with trees, props and cards hidden (they are out of scope for every rubric row);
a second capture with them on is kept for the record only. D-3 WideWorld stays out of the Phase 1 verdict, captured every round.

**Next:** harness fix lead (defects 1-3), then round 1 with three scene verifiers.

## Entry 2 (2026-11-29, Phase 1 round 1: harness fixes + silhouette attempt) — FAIL, Edges1 regressed

**Harness:** tolerance bake wait and tree-free judged captures (`{Scene}_roundNN.png`, plus `_dressed.png`) work in the Editor;
whole round ran in under 4 minutes. Outline metric is now `{ref_to_ours, ours_to_ref, combined}` per key; Edges3 has `rim`, `foot`, `shelf`.

**Changed (EdgeRecreationScenes.cs):** `Edges1MainHeightMetres` 5.8 -> 6.5; `Edges1LeftTierExtraMetres` 1 -> 1.5; `Edges1Rim` 7 -> 13
points on the reference lobes; `Edges1LeftTierRim` 7 -> 6 points; `Edges2OutcropHeightMetres` 4 -> 3; `Edges2Rim` 12 -> 15 points;
NEW nested step plateaus `Edges1_CliffStepB` (7.5 m), `Edges1_CliffStepC` (8.5 m), `Edges1_LeftTierStep` (10.5 m), `Edges2_OutcropBay` (4 m).

**Verdict (director's look; verifiers not spawned, see D-5):**

| Scene | R1 | Biggest structural difference |
|---|---|---|
| Edges1 | FAIL (rim 13.5, foot 54.7) | The nested step plateaus read as three separate prismatic towers with dark slots between them. The reference is ONE continuous wall. Worse than round 0 |
| Edges2 | FAIL (rim 28.3, foot 48.7) | Outcrop is now the right size and place (better), but the bay block adds a second boxy mass; face is ribbed with horizontal bands |
| Edges3 | unchanged | Uniform dark strap band around the sand with a hard inner edge; shelves pale with outlined walls |

**Lesson (rule):** the lead matched the foot METRIC by stacking plateaus, i.e. geometry chasing a number (spec section 1, items 3
and 10). The reference wall's pixel height varies because of perspective and uneven lower ground, not because the wall is stepped.

**Decisions:**
- D-4 One plateau per wall. The nested step plateaus are removed next round; the new rim control points stay. A foot line that a
  single-height wall cannot match is accepted; R1's number is `ref_to_ours` on the RIM only, the foot is judged by the picture.
- D-5 The three scene verifiers are spawned only in rounds where the director sees no obvious structural fail in a scene. An
  obvious fail needs no second opinion; a pass always does.
- D-6 `ours_to_ref` counts every plateau in the scene (islands, shelves, tiers) against a reference that traces only the main
  wall, so `combined` is noise. Report script to score `ref_to_ours` per key as the headline.

**Next (round 2, two leads, files do not overlap):** (A) remove the step plateaus, keep rims, headline metric per D-6.
(B) rock margin + rim in the ground shader, judged on all three scenes: margin of wandering width with the fill breaking up
over it, no constant-width stripe, no bright lip band.

## Entry 3 (2026-11-29, Phase 1 round 2: steps removed, rock margin + rim attempt) — FAIL

**Changed:** nested step plateaus removed (D-4), `Edges2OutcropHeightMetres` 3 -> 4 (restored). `PaintedCliffFace.shader`: forced
"solid snow lip" removed; `RimAndFootDabGrid` forced full coverage within 0.1 x rimDepth of the top removed. `PaintedGround.shader`:
new `_RockMargin` (x strength, y width scale, z lift toward fill, w fill-wins), default (0,1,0.35,1). Scenes: `RecreationRockMargin`
(1,1,0.35,1), `Edges3RockMarginWidthScale` 1.2, Edges1 `_EdgeBandTopColour` (0.62,0.65,0.78) -> (0.34,0.37,0.46) (`Edges1TopBandColour`).
Report: `outline_headline_px` = rim `ref_to_ours`.

**Verdict (one verifier on R1-R3 + director's look, structure only):**

| Scene | R1 | R2 margin | R3 rim | Biggest structural difference |
|---|---|---|---|---|
| Edges1 | FAIL (rim 2.6 px, but slot at the tier join x~790-840 and a near-straight left run) | FAIL: 0 px of bare rock on the top; ref 40-80 px patchy | FAIL: regular row of pale dabs 40-70 px thick along the whole rim | No rock margin on the top at all |
| Edges2 | FAIL (rim 2.3 px, but straight left edge and straight diagonal at bottom right, vertical seams x~1290, 1560) | FAIL: fill runs to a sharp edge | FAIL: pale knife-edge stroke + regular green triangle teeth | No rock margin; toothed lip |
| Edges3 | PASS (rim 3.4 px) | FAIL: constant ~10 px inner outline, no rock patches | FAIL: pale bevelled lip 12-25 px with outline | Constant-width outline instead of a wandering margin |

**Probe (director, one call):** on Edges1 ground materials `_RockMargin` = (1,1,0.35,1), `_WallFieldTex` bound, `_WallFieldBounds`
valid, keywords `_CLIFFS,_SECOND_SAMPLE,_SPLAT_WORLDTEXTURE` only. So the margin is switched on but draws nothing. Suspects: (a) the
code sits behind an edge-band keyword or branch that these materials do not enable; (b) "fill wins where its luminance exceeds the
margin's" is always true for snow and sand, so the fill erases the whole margin.

**Decision D-7:** the fill-wins test must use the fill's DAB COVERAGE mask (a 0-1 pattern), never a luminance comparison between
fill and margin colours, because every bright fill beats every rock colour.

**Strike count:** R2 fails round 2 (first round it was attempted) on all scenes: strike 1. R3: strike 1.

**Stray files:** `Assets/Terrain/Strategic/Strategic_*` (8 files) are modified by the recreation rebuilds; not committed, not reverted.

**Next (round 3):** one lead: make the margin actually draw (debug view first), D-7 mask, then the rim dab row / teeth / lip outline.

## Entry 4 (2026-11-29, Phase 1 round 3: margin draws, rim row removed) — FAIL, but first round with a visible rock margin

**Root cause of the invisible margin (confirmed):** fill-wins compared luminance; snow and sand always won. Now D-7 coverage mask.

**Changed:** `PaintedGround.shader`: `RimFillDabCoverage(worldXZ, fillFraction01)` (constants: threshold lerp 0.72 to -0.1, patch scale
0.7 m, soft width 0.07), margin runs whenever `_RockMargin.x > 0` and a rim distance exists, `_GroundEdgeDebugView` 2 = margin as red.
`PaintedCliffFace.shader`: lip band removed (`lipWeight` 0), rim dashed ink 0, rim dab ROW removed (foot climb kept), `rimSpillMask`
reuses the top's mask at the rim point. `Edges2RimLipMultiplier` (1.25,1.22,1.2,1) -> (1,1,1,1).

**Verdict (director, contact sheet + Edges1 at full size; structure only):**

| Scene | R1 | R2 | R3 | Biggest structural difference |
|---|---|---|---|---|
| Edges1 | FAIL: tier join is an open slot with the tier's east wall twisting through it as a ribbon (x~620-840) | FAIL (closer): a rock band ~80-100 px now sits on the top beside the rim, but it is a flat untextured tint with a metaball inner edge and near-constant width | FAIL: rim spill draws big pale blobs that smear straight down the face as translucent columns; a thin pale knife line still marks the rim; no visible rounded shoulder | Rim spill smears + tier join slot |
| Edges2 | FAIL: straight left edge, boxy | FAIL: faint | FAIL: toothed strip still there | Boxy outcrop with ribbed face |
| Edges3 | PASS | closer: sand now breaks into darker patches toward the rim | FAIL: outlined lip remains | Outlined lip + raised pale shelves |

**Strikes:** R2 strike 2 (Edges1, Edges2), R3 strike 2 (all). Next failure of either triggers section 5 escalation 1 (authored texture).

**Cause guess for the smears (for the lead to confirm):** the rim spill evaluates a world-XZ mask on a near-vertical wall, so one
XZ point covers the whole column below it. Spill on the wall must use wall coordinates (distance along the rim x depth below it).

**Next (round 4, two leads):** (A) shader: rim spill in wall coordinates fading within the shoulder, rounded shoulder shading with no
knife line, margin gets the rock's own slab/crack texture and a wandering width. (B) scene geometry: Edges1 tier T-junction closed
(no slot, no ribbon), Edges2 outcrop outline lobed on its left and bottom-right runs.

## Entry 5 (2026-11-29, Phase 1 round 4: rim spill, shoulder, margin texture, tier join) — FAIL; R8 Edges1 join fixed, R3 strike 3

**Changed.** `PaintedCliffFace.shader`: rim spill capped at depth `lerp(0.18,0.42,noise)` m with torn edge (was fade over rimDepth),
`ringTerm` 0.85 -> 1.0; shoulder: `albedo = lerp(albedo, faceColour*0.85, upFacing*0.6)` then a 12 % lift at the rim fading over 0.45 m.
`PaintedGround.shader`: margin width smoothstep edges 0.25/0.75 -> 0.38/0.62, slab contrast x2, inner edge distance jitter +-0.45 m,
fill coverage = max of two patch scales (0.7 m, ~1.9 m); margin blends toward `_CliffFaceColour*1.12` over its first 0.6 m (weight 0.7).
`EdgeRecreationScenes.cs`: `BuildEdges1MainPolygon` shares the tier's corner point; `Edges1LeftTierEastSide` now a near-vertical
return (756,240)..(754,0); `Edges1LeftTierRim` 7 lobed points; `Edges2Rim` ends and `Edges2OutcropEastSide` (6 points) curved.

**Verdict (director: Edges1 full size, Edges2/3 thumbnails; structure only):**

| Scene | R1 | R2 | R3 | R8 | Biggest structural difference |
|---|---|---|---|---|---|
| Edges1 | closer: one continuous face, rim steps down at the join | FAIL: margin mostly hidden; where it shows it is rounded grey tabs | FAIL: the shoulder is now a saturated pale-lilac BAND of constant ~40 px with a hard torn lower edge and a thin dark line inside it | T-junction PASS by my look (needs a verifier): no slot, no seam | Pale lip band on the shoulder (spec section 1 item 8, second of the three wrong bevels, again) |
| Edges2 | closer (lobed ends) | FAIL | FAIL: regular green triangle teeth along the rim and along the left bank | cap/lip FAIL | Toothed strip; face much paler than the ground (zone order reversed) |
| Edges3 | PASS | closer: patchy darker margin on the sand | FAIL: stroked lip + inner contour rings on the shelves | shelves raised and pale (water still lowered) | Double outline strokes on every top |

**Three-strike rule fires on R3** (rounds 2, 3, 4). Escalation 1 (spec section 5): author the rim-to-face transition as a texture.
**Oscillation:** the shoulder lift (12 %) is a value answer to a structure problem; frozen out: next round removes it, no brightening
term on the shoulder at all. The lip band has now come back twice by two different routes.

**Decision D-8:** the rim transition is ONE authored mask strip in wall coordinates (u along the wall, v depth below the rim, from
the shoulder to ~40 % of wall height): R = fill dab coverage in deliberate clusters thinning with depth, G = soft value ramp from
the margin's value to the face's value with no edge. The shoulder has no colour of its own.

**Next (round 5, two leads):** (A) shaders: D-8, delete the shoulder lift and its torn edge. (B) find and switch off the Edges2
tooth strip (rim and bank) and the Edges3 lip / contour strokes through existing properties; report sources.

## Entry 6 (2026-11-29, Phase 1 round 5: authored rim strip, teeth and strokes off) — FAIL; lip band gone, Edges2 reads as rock

**Changed.** `PaintedCliffFace.shader`: shoulder lift, `faceColour*0.85` lerp and `rimSpillMask` deleted; `atlasPlanarBlend` 0 on all
7 `SampleAtlasBlendedForUpFacing` calls; `lightingNormalWS` flattens the fillet normal to the wall's outward normal; `rimInk` faded
in over 0.3-0.5 m; new `_RimTransitionTex` + `_RimTransition` (default (0,0,0.4,8)). New `Tools/terrain_edge_mock/rim_transition_strip.py`
-> `Assets/Textures/Terrain/Cliffs/RimTransitionStrip.png` (authored dab list, 5 clusters). `EdgeRecreationScenes.cs`:
`RimTransitionValues` (1,1,0.4,8) bound on the shared `M_CliffFace_Rock.mat`; Edges2 tuft atlases off (stone `EdgeTufts_MossCap`
4.0/0.95 -> none, grass/forest `EdgeTufts_ForestGrass` 1.6/0.85 -> none); Edges3 `_RimDarken` (0.6,0,0,0) -> 0, `_RimDarkenWidth` 1.8 ->
0.001; `Edges2WallFaceColour` (0.90,0.85,1.00) -> (0.315,0.2975,0.35); `Edges2WallLipColour` and `rainGrey.wallLipColour` -> face colour.

**Verdict (director: Edges1 full size, Edges2/3 thumbnails; structure only):**

| Scene | R3 rim | Other | Biggest structural difference |
|---|---|---|---|
| Edges1 | FAIL, new cause: the pale lip band is GONE (first time), but the rim strip is drawn upside down and mid-wall: dabs are stalagmites, solid at ~40 % depth with a hard pale horizontal line there, thinning UPWARD toward the rim | R8 join still closed. R2: almost no margin visible on the top; a faint lilac sliver at the rim | Inverted rim strip with a hard horizontal line across the face |
| Edges2 | closer: teeth gone; a thin pale stroke still outlines the top | R4/R7: face now darker than the lit ground, the outcrop reads as a rock mass for the first time | Stroke around the top; no margin, no cap overhang |
| Edges3 | FAIL: lip stroke around every top remains; contour ring weaker | small white inverted dabs on rock walls whose top is sand (wrong fill colour, wrong place) | Stroked lips |

**Bugs, not look calls:** (1) strip v is flipped (PNG row 0 is the top, Unity v 0 is the bottom) and the v clamp smears the solid row
into a line; (2) dab colour is the snow colour on every wall regardless of what the top's fill is.
**Kept:** deleting the shoulder treatment removed the lip band on all three scenes. Do not add any shoulder brightening back.
**Strikes:** R3 strike 4 (cause changed: now a bug). R2 strike 3 on Edges1/Edges2 -> escalation next round: the margin gets an
authored mask too (D-9).

**Decision D-9:** the top margin is driven by the same kind of authored cluster mask as the rim strip, sampled in (along-rim,
distance-from-rim) space; the wall field gains what is needed to give the ground an along-rim coordinate, or, if that breaks the
10 ms bake budget, the mask is sampled in world XZ at a scale where its clusters read (never a noise threshold).
**Decision D-10:** rim dabs take the TOP's fill colour through one per-grade "cap" colour and cover value; cover 0 = no dabs.

**Next (round 6, two leads):** (A) wall shader + strip: flip v, no clamp line, re-author dabs as clusters (not beaded stacks), D-10.
(B) ground shader: D-9 margin mask; remove the remaining top stroke on Edges2/Edges3.

## Entry 7 (2026-11-29, Phase 1 round 6: strip flipped and re-authored, authored margin mask) — FAIL; first round where Edges1 shows all five zones in order

**Changed.** `PaintedCliffFace.shader`: strip v = 1 - saturate((heightBelowTop + 0.08) / (span + 0.08)), clamp fade
`1 - smoothstep(0.85, 1, depthFraction)`, dab strength x `saturate(_CliffSnowCover.x * 4)`. Strip re-authored: 6 lobed clusters per 8 m
(74 dabs, row-0 coverage 70 %). `PaintedGround.shader`: `RimFillDabCoverage`, both noise coverage calls, inner-edge jitter and the
blend toward `_CliffFaceColour*1.12` removed; new `_MarginClusterTex` (world XZ / 12 m), fill wins where mask >
`lerp(1.05, -0.05, saturate(rimDistance / width))`, width = `_RockMargin.y` x wander 1.2-3.0 m (cap 2.9); layer-boundary highlight
(`_RimColor`) zeroed inside the margin band. New `margin_cluster_mask.py` -> `Textures/Cliffs/MarginClusterMask.png`.
`EdgeRecreationScenes.cs`: `EnsureDataMaskImportSettings`, `MarginClusterMaskPath` bound per ground material. Grade presets
`Grade_DuskOlive`, `Grade_RainGrey`: lip colour = face colour (from round 5, committed here).

**Cause of the thin margin (lead B, by arithmetic):** old threshold gave ~45 % fill at 0.5 m and ~95 % at 1 m from the rim.
**Fact from the verifier:** both Edges1 and Edges2 references have a dark 3 px ink line along the rim; ours has a 2 px one. The dark
rim line is structurally right and is no longer counted as a defect. Pale strokes and bands still are.

**Verdict (director: Edges1 full size, Edges2/3 thumbnails; structure only):**

| Scene | R2 margin | R3 rim | Biggest structural difference |
|---|---|---|---|
| Edges1 | CLOSE: a grey rock band 80-150 px now runs along the whole rim with the snow torn over it. Still flat (no slab cracks) and the snow's inner edge is angular shards, where the reference has rounded patches | FAIL: dabs now hang from the rim (right way up), but as large flat white bibs 150-250 px wide with a hard two-tone split (white above, grey below), far bigger and higher contrast than the reference's small faint clusters, and they hang where the top above them is bare rock | Oversized two-tone rim bibs |
| Edges2 | not visible at thumbnail size | stroke weaker | Needs a full-size look next round |
| Edges3 | OVERSHOT: the margin now eats most of each top; sand and shelf fills are reduced to islands inside a wide dark band. Reference: sand is mostly fill, margin widest at the front | lip stroke weaker | Margin too wide for small plateaus |

**Decisions:**
- D-11 Rim dabs are sparse and small by rule, because the top beside the rim is mostly bare margin: strip row-0 coverage <= 25 %,
  largest lobe <= 0.8 m wide, depth <= 25 % of wall height, one flat tone (no two-tone split), drawn at reduced contrast against
  the face.
- D-12 Margin width is limited by the plateau, not only by a scale: it may not exceed about a quarter of the local top width, so
  small tops keep most of their fill. Until the wall field can supply that, Edges3 uses a per-scene width scale.

**Parameter log:** `Edges3RockMarginWidthScale` 1.2 (set round 2) -> to be lowered next round (first move down; one more reversal freezes it).

**Next (round 7, two leads):** (A) wall: D-11 and the cause of the two-tone split. (B) ground: slab cracks in the margin, rounder
fill patches at the inner edge, D-12. Then three scene verifiers on the round 7 captures (first full verifier round).

## Entry 8 (2026-11-29, Phase 1 round 7: sparse rim dabs, round fill patches, margin takes the wall colour) — FAIL

**Owner, mid-round (2026-11-29):** "you have the right trim now, but you aren't blending the trim into the same material as the
rock wall." **Rule from now on (D-13): the margin is the WALL'S material turned over the rim onto the top, not a second material.**
Same rock colour pipeline and the same rock texture on both sides of the rim line; only the lighting differs (top lighter than face).

**Changed.** `PaintedCliffFace.shader`: droop lobes behind the two-tone split removed, `RIM_CAP_TINT_STRENGTH` 0.55 (new),
`RIM_CAP_MAX_DEPTH_FRACTION` 0.4 -> 0.25. Strip re-authored: 8 clusters, row-0 coverage 20.7 %, largest lobe 0.70 x 0.77 m.
`PaintedGround.shader`: margin base colour = `_CliffFaceColour` when `_CliffGradeColoursEnabled` >= 0.5 and the colour is set (then no
0.35 pull toward the fill), else `_EdgeBandTopColour`. `margin_cluster_mask.py`: round blobs from explicit lists, warp removed.
`Edges3RockMarginWidthScale` 1.2 -> 0.5 (first move down).

**Verdict (director: Edges1 full size, Edges2/3 thumbnails; structure only):**

| Scene | R2 margin | R3 rim | Biggest structural difference |
|---|---|---|---|
| Edges1 | FAIL, new cause: the margin is now a flat near-black navy band, DARKER than the lit wall face below it and untextured. It reads as a thick shadow outline around the snow, not as the wall's rock. Inner snow edge is now rounded scallops (better) | CLOSE: rim dabs are small, sparse, one tone, from the rim down. No lip band | Margin darker than the wall and flat |
| Edges2 | FAIL: near-black band around the outcrop top and along the bank | - | same |
| Edges3 | FAIL: black bands around every top read as a heavy outline. Fill share of each top is right again (width scale 0.5 works) | - | same |

**Why (probe + reading):** the margin uses the RAW `_CliffFaceColour` (probe: (0.21, 0.23, 0.24) with WideWorld open). The wall's
visible albedo is that colour times its atlas and multipliers, which is much lighter, so the raw colour lands far below the wall.
Matching the colour constant is not matching the material. Note `_CliffGradeColoursEnabled` read 0 as a GLOBAL in the probe, yet
the dark margin shows, so the enable flag reaches the ground material some other way: the lead must confirm how.

**Also seen (R4, for later):** the Edges1 face carries a lighter band under the rim ending in a dark serrated horizontal line
~100 px down. A horizontal band on the face is a rubric fail; attack after R2/R3.

**Decision D-14 (how D-13 is met):** the margin samples the wall's OWN rock texture (the cliff face atlas region the wall uses for
its upper face, projected on world XZ) through the wall's own albedo expression, replacing the slab texture sample (so still one
sample). Success is measured in the capture: mean colour of a 20 px strip just above the rim line vs just below it, same hue
(within 8 degrees), top value 1.0-1.35 x the face value. A verifier measures it.

**Strikes:** R2 strike 5 (cause changed each of the last three rounds; the structure is right, the material is not).

**Next (round 8):** one lead on D-14 only, both shaders. Nothing else moves this round.

## Entry 9 (2026-11-29, Phase 1 round 8: margin is the wall's material) — FAIL overall; D-13 met on hue and texture

**Changed.** `PaintedGround.shader`: when grade colours are on, the margin samples the wall's rock atlas on world XZ (u = x/16;
grade atlas at v = z/`_CliffGradeFaceAtlasMetres`, else `_CliffFaceAtlasForMargin` body row v = 0.2 + 0.6 frac(z / bodyTileMetres))
through the wall's colour expression; slab formula kept only as the fallback. New globals `_CliffFaceAtlasForMargin`,
`_CliffFaceAtlasForMarginEnabled`, `_CliffFaceAtlasForMarginBodyTileMetres`. `TerrainGradeApplier` (runtime MonoBehaviour):
`BindMarginAtlasFromWallMaterial(Material)`, field `wallMaterialForMarginAtlas`; `EdgeRecreationScenes.ApplyRecreationWallValues`
binds from `M_CliffFace_Rock.mat`. Measurement tool kept: `Tools/terrain_edge_mock/rim_margin_measure.py <captureFolder> <roundNN>`.

**Bug found and fixed inside the round:** the first capture was identical to round 7. Probe: atlas bound, tile 4, but
`_CliffFaceAtlasForMarginEnabled` = 0, because the scene's `TerrainGradeApplier` re-pushed globals every Update with its own field
unassigned. Now it only binds (and only clears on disable) when its field is set. Offline gate reported CS0117 for
StitchPunk.Editor on a stale MonoBehaviours DLL; the Editor compile was clean.

**Measured (strip above the rim vs strip below, 6 points per scene):**

| Scene | Hue top / face (deg) | dHue | Value ratio top / face | Target |
|---|---|---|---|---|
| Edges1 | 227.3 / 226.7 | 0.6 | 0.90 | dHue <= 8, ratio 1.0-1.35 |
| Edges2 | 29.0 / 30.2 | 1.2 | 0.83 | |
| Edges3 | 208.0 / 209.3 | 1.3 | 0.88 | |

**Verdict (director, Edges1 full size):** the margin now reads as the wall's own rock turned over the rim: same hue, the atlas's
cracks continue onto the top. This is the owner's ask. Value sits ~10-17 % UNDER the face where it should be at or above it; part
of that is the face's own lighter band just under the rim (the R4 item from entry 8), which the strip below the rim samples.
R2 on Edges1: structure and material right, value order marginally wrong -> still FAIL, no "marginal".

**Game-world gap (Phase 2 item):** the margin atlas fallback needs `wallMaterialForMarginAtlas` assigned on each world's
`TerrainGradeApplier`; no game scene has it yet. Recreation globals are lost on a domain reload until the next rebuild.

**Next:** three scene verifiers on the round 8 captures (first full rubric pass, R1-R9). Round 9 from their rows + mine.

## Entry 10 (2026-11-29, round 8 verifier pass: first full rubric R1-R9 on all three scenes)

Three Sonnet verifiers, one per scene, on the round 8 captures (structure only, harsh). A row passes only if verifier AND director agree.

| Row | Edges1 | Edges2 | Edges3 |
|---|---|---|---|
| R1 Silhouette | PASS (5.6 px) | FAIL: boxy, straight left edge x~1150-1290, square corner (1800,555) | FAIL (verifier): notch near (1530,435), straight runs on the lower shelf. Director had PASS; now FAIL |
| R2 Margin | FAIL: reads as a near-constant strip, fill does not break over it, darker than the fill where the reference's is the brightest zone | FAIL: no rock band on the top | FAIL: sand ends at a sharp edge; ring of tiers |
| R3 Rim | FAIL (verifier: regular dab row). Director: dabs are sparse; disagree -> FAIL stands | FAIL: pale hatched strip + dot row on the bank rim | FAIL: tick row, pale strokes doubling the outline |
| R4 Face | FAIL: dark saw-tooth horizontal band across the whole face y~340-600, second step y~640-720 | FAIL: horizontal ribs, vertical seams x~1285, 1570, 1850 | FAIL: 3-5 stacked horizontal tone bands (strap) |
| R5 Foot | FAIL: near-continuous snow line, hard-edged wedge below it, no cast or contact shadow | FAIL: hard edge, no climb, no shadow | FAIL: bright stripe, hard double line |
| R6 Fills | FAIL: lower_ground spread 1.55 | FAIL: 3.21 / 2.21 | FAIL: shelf spread 1.41 |
| R7 Value order | FAIL: fill brightest in ours, margin in ref | FAIL | FAIL: shelf brightest in ours |
| R8 Scene | FAIL (verifier: join reads as a step + seam at x~770; no cast shadow). Director had the join as closed; a seam still shows -> FAIL | FAIL: no cap lip; bank is strip + dark wall | FAIL |
| R9 Thumbnail | FAIL: face band, rim line + dabs, foot wedge | FAIL | FAIL: concentric tiers, hard tops, ink lines |

Caveats: the zone crops for rim/foot are slivers and were unreadable to two verifiers (harness defect: enlarge those crops in
the report); the Edges3 verifier did not open the reference image, so its rows rest on the thumbnail pair and metrics.

**What this says:** the most common failure across all three scenes is now R4: horizontal banding on the face (saw-tooth band,
ribs, stacked tiers). It is also the first item on two of three thumbnails. Margin value: in the reference the margin is a LIT TOP
surface, brighter than the fill's shadowed parts and far brighter than the face; ours sits below the face. Same hue is met (D-13);
the top/face value relation is not. That is lighting of tops vs vertical faces, not a rim brightening.

**Decision D-15:** attack order from here follows the verifier table, most common row first: R4 face banding (all scenes), then
margin value and break-up (R2), then foot (R5), then fills/value order (R6, R7), then Edges2/Edges3 outlines (R1).
**Decision D-16:** the face is lit as a vertical surface in shade and the top as a lit surface, by one shared lighting rule in
both shaders (top/face value ratio measured on the reference and matched as a ratio, hue untouched).

**Next (round 9, two leads):** (A) wall shader + formation: remove every horizontal band, tone step, rib and tier from the face.
(B) ground: margin breaks up under the fill on all three scenes and is lit as a top (D-16); report enlarges rim/foot crops.

## Entry 11 (2026-11-29, Phase 1 round 9: face band sources removed, margin lit + broken up) — FAIL; root cause of the Edges1 saw-tooth band found by probe

**Changed.** `PaintedCliffFace.shader`: low-bank branch `paleEdgeMask`, `visibleBandDepth`, `belowBandMask`, `bandSeamMask` deleted,
`bankColour` ramp 0.55-1.0 -> 0.93-1.0; face samples the atlas BODY row only (mirrored repeat), foot/lip rows and `footFade` /
`lipFade` removed; `FacetToneStep` bypassed (`facetTone` 1), `_LedgeShade` / `treadZone` lines deleted. `cliff_face_atlas.py`:
`ROCK_SOFT_STRATA_AMPLITUDE` 3.5 -> 0; `CliffFace_Plateau.png` re-authored from terraced ledges to vertical folds and cracks
(row-mean spread 0.066 -> 0.0095). `PaintedGround.shader`: `_RockMarginTopLightGain` (new, scenes set 1.5); margin wander periods
9/14 m -> 5/8 m, range 1.2-3.0 -> 0.7-3.0 m; piecewise fill threshold (fill 10/35/70 % at 25/50/75 % of width, was 4/22/41 %).
`look_round_report.py`: crops with a short side under 120 px are upscaled.

**Measured (rim_margin_measure):** top/face value ratio Edges1 0.93, Edges2 0.94, Edges3 1.02 (round 8: 0.90 / 0.83 / 0.88);
dHue 1.1 / 9.7 / 2.2 deg. Reference ratio per lead B's verifier: ~1.4-1.7 (Edges1, Edges3).

**Verdict (director: Edges1 full size, Edges2/3 thumbnails):**
- Edges1 R4 FAIL: the light band under the rim with the dark SAW-TOOTH lower edge is still there, unchanged by any of the removals.
- Edges1 R2: margin is the wall's rock, lighter than before; reads as a saturated lilac band. Value relation still short of the reference.
- Edges2: the outcrop is now a dark rock mass with vertical streaks (ribs gone at thumbnail size). No margin on its top yet.
- Edges3: the concentric rings round each top remain.

**Probe (director, two calls): main light shadows OFF on Edges1 -> the saw-tooth band disappears completely.** So the band is the
SHADOW MAP: the rounded shoulder is lit, the face below it is in the wall's own shadow, and the terminator is a stair-stepped
shadow-map edge. Not the atlas, not a tone step, not the low-bank branch. Rounds 4-9 chased it in the wrong place. With shadows
off the whole face is evenly lit and pale, and only a faint relief ledge line remains about a quarter of the way down.

**Decision D-17 (replaces the gain in D-16):** cliff walls do not receive the main light's shadow map (no self-shadowing). The
face takes ONE uniform shade factor from the grade (a vertical face away from the light), the shoulder included, so there is no
terminator anywhere on the wall. Walls still CAST shadows onto the ground (the foot's cast shadow needs it). The top/face ratio
then comes from that shade factor; `_RockMarginTopLightGain` goes back to 1 and is removed if the ratio holds without it.

**Still open after this:** faint relief ledge line (mesh, `LookTuningReliefScale` 0.25, frozen: needs its own decision); Edges3
concentric rings (check whether they are the same shadow terminator on low leaning walls before touching anything else); Edges2
margin presence; dotted line under the rim (rim strip).

**Next (round 10):** one lead on D-17, then re-measure. A second lead checks Edges2 margin presence with debug view 2 notes.

## Entry 12 (2026-11-29, Phase 1 round 10: walls do not self-shadow) — FAIL; saw-tooth band gone

**Changed.** `PaintedGroundCore.hlsl`: `PaintedLighting_float` body moved to `PaintedLightingCore` (ground unchanged), new
`PaintedLightingUnshadowedFace_float` (shadow-map term replaced by one uniform factor). `PaintedCliffFace.shader` uses it with global
`_CliffFaceShade` (1 when no grade). `TerrainGradePreset.wallFaceShade01` (new, default 0.6; NightBlue 0.40, DuskOlive 0.40,
RainGrey 0.45), pushed by `TerrainGradeApplier`. `RecreationRockMarginTopLightGain` 1.5 -> 1.0 (reversal: FROZEN at 1.0).
Offline gate showed CS1061 on `wallFaceShade01` for MonoBehaviours and Editor (stale Data DLL); Editor compile clean.

**Measured:** top/face value ratio Edges1 1.04, Edges2 0.90, Edges3 1.04; dHue 1.8 / 5.9 / 3.4 deg. Lead's prediction was ~1.5
(ambient is not scaled by the shade, as it warned).

**Verdict (director: Edges1 full size, Edges3 thumbnail):**
- Edges1 R4: the saw-tooth band is GONE; the face is a calm dark mass with vertical cracks. What remains is a soft horizontal
  step about a quarter of the way down (a slightly lighter strip above it), following the rim. Still a horizontal band -> FAIL.
- Edges1 R2/D-13: margin and face are now the same rock at the same value (ratio 1.04); reads as the wall turning over the rim.
  Reference wants the top clearly lighter (1.4-1.7).
- Edges3: rings unchanged.
- Lost, accepted: tree and prop shadows no longer fall across wall faces.

**Cause of the remaining step and of the Edges3 rings (lead's read + verifier):** real geometry. The wall mesh has 14 relief rows:
foot and skirt, FOUR STACKED COURSES, shoulder, with per-block level offsets (1.8 m blocks). Stacked courses are horizontal strata
drawn with mesh, which spec section 1 item 3 and zone 4 ("no stacked blocks, no chunky 3D relief") rule out.

**Decision D-18:** `LookTuningReliefScale` 0.25 -> 0 (same direction as round 19's 1 -> 0.25, not a reversal): the wall is shoulder,
one plain face, foot. If 0 still leaves course rows with different normals or levels, the courses are collapsed in the builder
so the face is a single ruled surface between shoulder and foot. One formation for all walls stays (MC-D14).
**Decision D-19:** the wall's shade factor scales its whole lighting (ambient included), since a face turned from the light also
sees less sky; one move of `wallFaceShade01` per grade to land the ratio at ~1.45, then it is left alone.

**Next (round 11, two leads):** (A) D-18 + D-19. (B) foot, rubric R5, all scenes: contact shadow and cast shadow on the lower
ground from the wall field, sparse climbing dabs instead of a stripe; plus why Edges2's top shows no margin.

## Entry 13 (2026-11-29, Phase 1 round 11: flat face, whole-lighting shade, foot fringe + shadows) — FAIL

**Changed.** `TerrainSurfaceTileMeshBuilder.LookTuningReliefScale` 0.25 -> 0 (per-block offsets now multiplied by the scale).
`PaintedLightingUnshadowedFace_float`: the face shade scales the wall's whole lighting. `wallFaceShade01`: NightBlue 0.40 -> 0.61,
DuskOlive 0.40 -> 0.53, RainGrey 0.45 -> 0.62. Foot: `_WallFootShadow` (new; scenes (0.35, 0.4, 0.30, 0.6)), `_CliffFootContactShadow`
(new; (0.35, 0.5)), `_CliffFootFringeColour` (new), wall foot climb dabs off, strip gains a B channel (foot fringe, 45.8 % at the
foot line), ground foot drift gated by a fringe mask, cobble band -> `footStoneScatter`. Fixtures: five relief tests pin scale 1
themselves; new `ShippedReliefScaleLeavesTheFaceAsOneRuledSurface`. Not run yet.
**Caught before capture:** `PaintedGround.shader` failed to compile (variable declared inside an `#if`, used outside); a verifier
had read the diff and missed it. The director's pre-capture `ShaderUtil.GetShaderMessages` check caught it. Keep that check.

**Measured:** top/face value ratio 0.95 / 0.92 / 1.04 (target ~1.45). The lead moved the shade the WRONG WAY: once the shade scales
all of the wall's light, the ratio is inversely proportional to it, so the face had to get darker, not lighter.

**Verdict (director: Edges1 full size, Edges2/3 thumbnails):**
- Edges1 foot: the continuous white stripe and the cobble band are GONE. In their place: sparse white spiky tufts along the foot
  (right idea, shapes read as teeth) and a wide dark band on the lower ground with a hard lower edge. That band was there before
  the stripe was removed (it is the wall's REAL shadow-map cast shadow, sun travelling toward the camera); the new fake cast term
  doubles it.
- Edges1 face: flat, calm, vertical cracks, no relief ledge. Two soft horizontal tone steps remain, each following the rim at a
  constant depth: one at about a quarter of wall height, one lower. Suspects by depth: the rim strip's G-channel face ramp ending
  at its 25 % cap, and the body atlas's mirrored repeat turning round at the 4 m body tile.
- Edges2: white teeth at the outcrop's foot (fringe colour fell back to white; the lower ground there is grass).
- Edges3: rings round every top unchanged with relief at 0, so they are not courses: low walls lean far outward (wide aprons).

**Decisions:**
- D-20 `wallFaceShade01` is calibrated ONCE by measurement now that it is linear, then frozen: NightBlue 0.61 x 0.95/1.45 = 0.40,
  DuskOlive 0.53 x 0.92/1.45 = 0.34, RainGrey 0.62 x 1.04/1.45 = 0.44. (Round 11's move changed the factor's meaning, so this is
  a recalibration, not an oscillation; any further move is.)
- D-21 The rim strip's G-channel face ramp is deleted (subtract). The face has no lightening term at all.
- D-22 No fake cast shadow: `_WallFootShadow` z -> 0. The real shadow map casts it; the contact term stays.
- D-23 A wall's outward lean is proportional to its height (foot at most ~0.25 x height out from the rim), so a 0.6-1.3 m step is
  a narrow riser, not an apron. Shape rule, same formation for all walls.

**Next (round 12, two leads):** (A) wall shader: D-20, D-21, the mirrored-repeat step, fringe colour from the lower ground's
fill and clumped fringe shapes. (B) builder: D-23; scenes: D-22. Then terrain fixtures once, and three verifiers.

## Entry 14 (2026-11-29, Phase 1 round 12: tone steps out, shade calibrated, clumped fringe, lean proportional to height) — best round so far; verifiers pending

**Changed.** `PaintedCliffFace.shader`: rim strip G-channel face ramp deleted (D-21); foot contact shadow edge smoothed; fringe
needs `_CliffFootFringeColour.a > 0` (off when unresolved, never white). Strip B channel re-authored as merging rounded clumps.
`wallFaceShade01` NightBlue 0.61 -> 0.40, DuskOlive 0.53 -> 0.34, RainGrey 0.62 -> 0.44 (D-20: FROZEN from here). Edges3 fringe off.
`TerrainSurfaceTileMeshBuilder.FaceLeanDegreesForWallHeight`: was 63 deg at <= 1 m easing to 8 deg at >= 2.5 m; now 8 deg at every
height (`TallWallLeanDegrees`), so the foot sits 0.14 x height out (0.6 m step: 1.18 m -> 0.084 m). Walls >= 2.5 m compute
identically. Fixture `FaceLeanFollowsWallHeight` re-pinned to the new rule. `RecreationWallFootShadow` z 0.30 -> 0 (D-22).

**Measured (rim_margin_measure):** top/face 1.03 / 0.94 / 1.01. The number did not follow the shade change, while the picture
clearly did (face much darker, margin visibly lighter than the face on Edges1). The script's six fixed rim points land partly in
cloud-dapple shadow on the top and on dabs; its ratio is NOT trusted until its sample points are re-picked on lit margin only.
Per spec section 1 item 10 the picture decides.

**Verdict (director: Edges1 and Edges3 at full size):**
- Edges1: for the first time every zone reads in order with no band, stripe or lip anywhere: snow fill -> the wall's own rock as a
  lit margin with rounded snow patches -> thin dark rim line with sparse small dabs -> ONE calm dark face with vertical cracks
  only -> rounded pale clumps riding up the foot -> contact darkening and the real cast shadow on the lower ground. Remaining by
  my look: the left tier's margin is thin; the foot clumps are sparse against the reference's near-continuous irregular fringe;
  the cast shadow's lower edge is fairly hard.
- Edges3: the aprons are GONE. Each plateau is a low slab with a narrow dark riser. Remaining: the margin is a near-constant-width
  dark ring with an outline stroke; a second lower ledge shows under each slab at the waterline; shelf tops are pale.
- Shared default changed: low ledges in every world are now near-vertical risers (Phase 2: check RandomWorld, CampLoop, TerrainWorld).

**Next:** terrain fixtures once (re-pinned relief and lean tests have never run); three scene verifiers on round 12; round 13
from their rows.

## Entry 15 (2026-11-29, round 12 verifier pass + fixtures)

**Fixtures:** `TerrainSurfaceTileMeshBuilderTests` 22 / 23. The five re-pinned relief tests and the re-pinned lean test pass. The one
failure is the NEW test `ShippedReliefScaleLeavesTheFaceAsOneRuledSurface` (0.80 m, expected < 0.001): its helper measures the
wall's 8 degree lean as displacement. Test bug, not a wall bug; a worker is rewriting it to measure deviation from the straight
line between a column's top and bottom vertices.

**Verifier table (round 12; all three opened the full-size images this time):**

| Row | Edges1 | Edges2 | Edges3 |
|---|---|---|---|
| R1 | FAIL: notch (530-600, 240-280), straight run y 240-300 over x 0-740 | FAIL: boxy slab, hard corner (1330,490); bank is a smooth diagonal, ref a thin wandering ridge | FAIL: straight run + notch at the sand's SE corner (1590-1740, 400-440); left shelf west edge polyline |
| R2 | FAIL: strip of near-constant 25-40 px, fill does not break over it | FAIL: top is a pale slab with blobs, no rock band | FAIL: 4-10 px, ref wanders 10-60 px |
| R3 | FAIL: verifier reads the sparse dabs as a row (7 dabs over 1500 px). Director disagrees; row stays FAIL | FAIL: hard scalloped edge where the pale top meets the dark face | FAIL: ink stroke + paler band inside; doubled stroke on shelves |
| R4 | **PASS** (both agree): one calm mass, vertical cracks | FAIL: near-black (0.055 vs ref 0.248), seams x~1290, 1600 | FAIL: 3 layers under the sand's front rim (riser, lighter skirt band, lower ledge) |
| R5 | FAIL: dark band 100-150 px with a HARD lower edge; dark peak wedge (730-950, 720-800) | FAIL: hard pale outline at the foot, no scatter | FAIL: dark line + lighter fringe; hard double line at shelf feet |
| R6 | FAIL: lower_ground spread 1.55 | FAIL: 3.14 / 2.21 | **PASS**: 0.85 / 0.88, pebbled sand, striated shelves |
| R7 | FAIL: rim vs fill swapped (ref rim 0.51, ours 0.37) | FAIL: face/foot darkest in ours, brightest in ref | FAIL: shelf brightest in ours; face darkest in ours, third in ref |
| R8 | FAIL: vertical dark slot at the tier join (740-800, 0-400); no distinguishable soft cast shadow | FAIL | FAIL |
| R9 | FAIL: foot band, join slot, rim/margin zone | FAIL | FAIL: extruded hard-outlined slabs, extra shelf, flat even rim |

Rows passing: Edges1 1, Edges2 0, Edges3 1. The verifiers are harsher than the director on R2/R3 for Edges1; their rows stand.

**Director errors this exposes:**
1. Edges2's face was darkened twice on my judgement (round 5 colour x0.35; round 12 shade 0.34) and is now near-black and
   unreadable. The reference's rock is one of its BRIGHTEST zones; part of that is firelight (out of scope), but near-black is
   wrong regardless: a face must stay readable as rock.
2. D-20 froze the wall shades from a ratio the same entry then declared untrustworthy. The calibration basis was invalid.

**Decisions:**
- D-24 A grade's face must keep a readable mid value: face luminance no lower than half the lit lower ground's. DuskOlive
  `wallFaceShade01` 0.34 -> 0.60 as a correction of the invalid D-20 calibration (not a look move); `Edges2WallFaceColour` stays.
  NightBlue 0.40 and RainGrey 0.44 stay (their pictures are right). All three are now frozen for real.
- D-25 Edges2's R7 is judged on top-surface zones only (fill, cap, margin, bank, lower_ground): its face and foot are firelit in
  the reference, and fire is out of scope.
- D-26 The cliff's cast shadow must be soft with no edge. The shadow map gives a hard, stair-stepped edge at this scale. Walls
  stop casting into the shadow map and the wall-field cast term draws the shadow instead (it has no edge by construction). This
  swaps the shadow SOURCE, which is why `RecreationWallFootShadow` z returns to 0.30 after D-22 set it to 0 (D-22 removed a
  doubling; with the map's wall shadow gone there is nothing to double).
- D-27 `rim_margin_measure.py` gets its sample points re-picked per scene on lit margin and plain face, with a guard that
  rejects a strip whose luminance spread shows it straddles a shadow or a dab. Until then its ratio is information only.

**Next (round 13, two leads):** (A) D-24, D-26, what the "lighter skirt band + lower ledge" under Edges3's risers is, D-27.
(B) layout: Edges1 tier join slot and the notch on the left run; Edges2 outcrop outline and a thin low bank; Edges3 SE notch.

## Entry 16 (2026-11-29, Phase 1 round 13: soft wall-field cast shadow, layout fixes, Edges3 water restored) — verifiers pending for Edges1/3; Edges2 FAIL

**Changed.** Walls no longer cast into the shadow map (`PaintedCliffFace` ShadowCaster collapses its vertices); the ground mutes the
shadow map within 1.9-2.95 m of a wall foot (`PaintedLightingWallFootMuted_float`) and the wall-field cast term draws a soft shadow
on the side away from the sun, length = height x cot(elevation) capped 2.9 m. `RecreationWallFootShadow` z 0 -> 0.30 (source swap,
D-26). `duskOlive.wallFaceShade01` 0.34 -> 0.60 (D-24). Layout: `Edges1LeftTierEastSide` aligned to the camera's ground ray
((743,196)..(711,-54)); `Edges2Rim` left end pulled in ~45 px, east end rounded; Edges2 bank was a PIT lowered 0.75 m
(`Edges2PitDepthMetres`, removed), now a ridge (`Edges2BankRidgeHeightMetres` 0.6, `Edges2BankRidgeWidthMetres` 0.9, 12 points);
`Edges3SandOutline` SE hairpin smoothed; `Edges3LeftShelfOutline` west edge one bow. Edges3 water 0.75 m -> 1.6 m
(`Edges3WaterAboveShelfMetres` 0.25 replaces `Edges3WaterBelowShelfMetres` 0.6). `rim_margin_measure.py` rebuilt (40 rim points
from the round's outlines json, rejects dab/shadow strips). Fixture `ShippedReliefScaleLeavesTheFaceAsOneRuledSurface` rewritten
(per-column straightness); not yet re-run.

**Decision D-28:** Edges3's water is restored before its R1-R5 pass, against the spec's "expose before judging" order. Reason:
lead A showed the extra layers under the risers were the submerged wall seen through the lowered water, i.e. the exposure itself
was adding structure the reference does not have. The geometry it was meant to reveal (aprons) is fixed. `wallPaintedStepMaxHeightMetres`
(RainGrey, 1.9 -> 0 in round 20) stays 0 for now.

**Measured (rebuilt tool):** top/face ratio Edges1 1.66 (14 of 40 strips accepted), Edges3 1.14 (15 accepted; was 1.66 before the
water rose, so it now samples through water), Edges2 0.75 with only 4 accepted (not usable). Re-run on rounds 10/11/12 the tool
gave Edges1 1.42 / 1.21 / 1.66, tracking the shade moves, so D-20's values for NightBlue and RainGrey are confirmed, not just kept.
Edges2 rim sampling still needs fixing.

**Harness defect:** `contact.png` is now 2400 x 11353 px since thin crops are upscaled and stacked; unreadable as one image.
Director judged from full-size captures and thumbnails. Fix: crops go on a second sheet (`crops.png`), contact keeps the three
panels per scene only.

**Verdict (director; Edges1 full size, Edges2/3 thumbnails):**
- Edges1: the tier join is now a thin seam with the return wall edge-on (reads as an inside corner). The hard dark band on the
  lower ground is gone; a soft darker area sits at the foot. Nothing obviously failing by my look -> verifier decides.
- Edges3: with the water back, it reads like the reference's structure for the first time: pale sand plateau above the water,
  grey striated shelves under it, a grey rock margin on the sand's right. Differences I see: the sand's front edge is a crisp
  dark-outlined rim where the reference feathers into grey wet rock; no waterline/foam line; left shelf very faint.
- Edges2: FAIL. The outcrop is a near-black maroon block; a bright pale stroke outlines its foot and the bank ridge's foot.

**Next:** verifiers on Edges1 and Edges3 (round 13 captures) in parallel with round 14 lead on Edges2 (readable face, the pale
foot stroke, margin and cap on its top) and the contact sheet layout. Round 15 takes the verifiers' rows for Edges1/3.

## Entry 17 (2026-11-29, round 13 verifier pass for Edges1/3 + round 14: Edges2 readable, contact sheet split)

**Round 13 verifiers (measured on 3x crops of both images):**
- Edges1: R6 PASS; all else FAIL. Numbers: margin ours 20-33 px uniform with ~3 round fill discs per 500 px of rim; reference has
  no distinct band, fill breaks over rock in 5-6 large irregular clumps per 500 px. Rim: ours ~8 small uniform dabs per 500 px
  (reads as a row); reference: fill spills irregularly over the top of the face. Foot: our fringe covers ~30 % of the foot line as
  isolated blobs 20-40 px; reference ~90 % as a continuous tufted fringe 15-50 px. Tier join: dark slab ~40 px wide.
  The verifier also failed R4 this time (crack trees, seams at x~790, 1450) after passing the same face in round 12.
- Edges3: R1 PASS (3.35 px, smooth lobe); all else FAIL. Margin ours smooth uniform 15-25 px, reference ragged 25-60 px, widest on
  the south. A dark stroke 8-10 px outlines the whole sand (reference: ~2 px on the west only). The reference sand has a south
  WALL ~90-110 px tall down to a foam waterline that runs into the shelf; ours has no riser (sand top 1.66 m, water 1.6 m) and the
  shelf floats detached. Shelf spread 0.43.

**Director's reading of those rows:**
1. D-11 over-corrected the rim (bibs -> sparse dots). The structure the reference has is neither: the top's fill REACHES the rim
   along part of its length and continues over it. The margin mask currently forces bare rock at the rim everywhere (threshold
   1.05 at the rim), so fill can never cross, and the wall's dabs come from an unrelated strip.
2. Edges3's sand is the wrong HEIGHT: a layout error.
3. The Edges1 tier join: the reference itself shows the tier's east wall as a dark strip up to ~100 px wide at (590-760, 0-300).
   A 40 px shaded return wall is the reference's structure, not a slot. Director PASS, verifier FAIL -> row stays FAIL until a
   verifier is shown that region of the reference explicitly.
4. Verifier variance: R4 on Edges1 flipped PASS -> FAIL with no change to the face. Rows are only as stable as their evidence;
   from now on every verifier row must quote the matching reference region, and a row may not flip without a named change.

**Round 14 changed.** `Edges2WallFaceColour` (0.315, 0.2975, 0.35) -> (0.595, 0.562, 0.66) (x1.89 by arithmetic: face luminance was
0.17 x the lit lower ground, now ~0.7 x; D-24; corrects the director's round-5 error; FROZEN). Ground: layer-boundary highlight
(`_RimColor`) suppressed within the wall field's foot band as well as the margin band. Wall: `WallInkMask` hairlines broken into
jogged segments. `look_round_report.py`: `contact.png` is panels only (2400 x 1904); crops were meant to go to `crops.png`, which
the round 14 run did NOT produce (missing file: fix).

**Round 14 verdict (director, contact sheet at readable size for the first time):**
- Edges1: at sheet scale the five zones match the reference's order and proportions. What differs: the reference's top beside
  the rim is its brightest zone (snow patches right up to and over the rim); its foot is a broad bright continuous fringe.
- Edges2: the outcrop is a brown rock mass with a readable face. A cream stroke still outlines its foot and the bank ridge.
- Edges3: sand above water, striated shelf beneath, margin on the east: structurally the reference's scene. Missing: the sand's
  south wall and waterline; the two left shelves are barely visible.
- WideWorld: unchanged (Phase 2).

**Decisions:**
- D-29 (replaces D-11's sparseness rule): the fill crosses the rim. On the top, the margin's fill threshold lets fill reach the rim
  along roughly 35-45 % of its length, in irregular clumps set by `_MarginClusterTex`; on the wall, rim dabs are drawn where that
  SAME world-space mask says fill reached the rim, thinning with depth, so every hanging clump is the continuation of a patch
  above it. The authored strip only shapes the lower edge.
- D-30 Edges3 sand stands ~2 m above the water (height is layout); its south wall meets a waterline.
- D-31 Foot fringe is near-continuous: ~85 % of the foot line, tufted, 0.3-1.0 m tall, broken by a few gaps.

**Next (round 15, two leads):** (A) shaders: D-29, D-31, the remaining cream foot stroke, margin width that visibly wanders.
(B) layout + report: D-30, waterline/foam at shores, `crops.png`.

## Entry 18 (2026-11-29, Phase 1 round 15: the fill crosses the rim, near-continuous foot fringe, Edges3 sand raised) — FAIL on Edges2/3 detail; Edges1 to verifier

**Changed.** `PaintedGround.shader`: margin fill threshold at the rim 1.05 -> 0.628 (fitted to the mask's histogram: fill reaches
the rim along ~40 % of its length); mask re-authored into lobed clumps (`margin_cluster_mask.py`). `PaintedCliffFace.shader`: the
strip-only dab row removed; rim clumps drawn where `_MarginClusterTex` (now also a GLOBAL, `positionWS.xz / 12`, threshold
`PAINTED_MARGIN_RIM_FILL_THRESHOLD` 0.628) says fill reached the rim, depth by the clump's excess, lower edge shaped by the strip's
R channel. Strip B channel re-authored to ~85 % foot coverage. `TerrainGradeApplier.BindMarginClusterMaskGlobal(Texture)`;
recreation scenes call it. Layout: `Edges3SandHeightMetres` 1.66 -> 3.6; `Edges3NeedlesFootHeightMetres` 1.0 -> needles - 1.01 (2.94);
NEW plateau `Edges3_ASandFootRing` (shelf height 1.35, sand's southern run pushed out 1.5 m). `crops.png` exists (it always did).
**Caught before capture:** wall shader compile error (`sampler_trilinear_repeat` undeclared). The lead's own verifier had flagged
it and the lead dismissed it. RULE for every brief from now on: a verifier's "undeclared identifier" on HLSL is fixed, never
argued away; shaders have no compile gate outside the Editor.

**Verdict (director; contact sheet + Edges3 full size):**
- Edges1: the snow now reaches the rim along much of it and the bare rock shows in between; the foot carries a near-continuous
  pale fringe. At sheet scale this is the closest yet to the reference's rim and foot. Needs a verifier, with reference regions.
- Edges2: FAIL. The foot fringe, now ~85 % coverage, is drawn in CREAM along the outcrop's foot and the bank's: the fringe colour
  resolves to the wrong layer (the lower ground there is dark olive grass).
- Edges3: the sand is now a block with a south wall ~120 px tall, a grey rock margin with sand patches on top, and a striated
  shelf under the water at its foot: the reference's structure. Wrong: (1) the wall is one flat dark mass with a hard foot line
  where the reference's wet bank grades softly into the water; (2) the foam line is an ANGULAR polyline round the outer shelf
  (sharp corners, 1.2 m offshore) where the reference's is a soft curve at the sand's waterline; (3) the needles foot step,
  lifted to 2.94 m, now stands out of the water as a dark strap block on the east side (the lead warned of this);
  (4) the foot ring reads acceptably as submerged sand, kept for now.

**Decisions:**
- D-32 `Edges3NeedlesFootHeightMetres` back to an absolute 1.0 m (submerged, as before round 15). The "keep relative" instruction
  in my brief was wrong for a step that was meant to be under water.
- D-33 The foam line follows the WATERLINE of whatever stands out of the water (wall field foot distance at the water's height,
  or the water mesh's shore distance smoothed), a few px wide, soft and curved; never the outline of a submerged shelf.
- D-34 A wall that stands in water has no hard foot: the water's depth fade starts at the wall (first ~0.3 m of depth clear),
  and the wall's bottom ~0.4 m darkens as wet rock, so wall, waterline and water grade into each other.

**Next (round 16):** one lead: Edges2 fringe colour from the real lower-ground layer; D-32, D-33, D-34. Verifier on Edges1 (round
15 capture) in parallel, quoting reference regions.

## Entry 19 (2026-11-29, round 15 verifier for Edges1 + round 16: fringe colour, waterline, needles foot)

**Edges1 verifier on round 15 (reference regions quoted, 3x crops): R1, R6, R7 PASS (3 of 9).** Measured, ours vs reference:
- R2: bare rock 0-35 px vs a paved terrace 40-130 px; fill reaches the rim along ~55 % vs ~40 %.
- R3: ~3 flat grey hard-edged clumps per 500 px that read as lying on the rock, the top's fill stopping at a hard line above
  them; reference ~4-5 soft clumps continuous with the top's fill. A stray blue slab at (1700-1830, 440-480).
- R4: dark vertical seam (770-800, 370-700) below the tier join; diagonal panel edge (1590-1650, 540-700).
- R5: fringe ~55 % vs ~90 %; tent-shaped wedge (660-870, 700-830); hard ground edge at y~822 over x 0-1000; darker band
  (300-880, 940-965).
- R8: tier side wall ours 30-45 px wide running straight for 385 px; reference ~35 px wide for ~130 px, ending in a ROUNDED
  CORNER with the top continuing over it. Two stray flat polygons on the fill at (685-720, 0-100) and (690-715, 195-215).
  Director was right that the strip exists in the reference and wrong about its length. No soft cast shadow seen at the foot.

**Round 16 changed.** `_CliffFootFringeColour` for Edges2: the layer average was read back sRGB and used as linear (dark olive drew
as cream); now `.linear` (Edges2 only; Edges1's pale fringe kept on purpose). `Edges3NeedlesFootHeightMetres` 2.94 -> 1.0 (D-32).
Water (recreation scenes): `_FoamLineOffset` 1.2 -> 0.25, `_FoamLineWidth` 0.06 -> 0.1, `_FoamLineWaveMetres` 0.8 -> 0.15,
`_FoamLineWaveScaleMetres` 6 -> 3; new `_ShoreSoftMetres` 0.3 in `PaintedWater.shader` (opacity fades in over shore distance).
No global water level exists, so the wall's wet-foot darkening (D-34b) was not built.

**Round 16 verdict (director, thumbnails):** Edges2: cream stroke gone; outcrop reads as brown rock with a green top, the bank as a
low ridge; to a verifier. Edges3: east block back under water; sand block, wall, shelf; wall foot still a hard line; foam line
not visible at thumbnail size; to a verifier.

**Process rule added:** leads were losing their main report because they spawned a verifier, reported, then got resumed by the
verifier's result and replaced the report with a short follow-up. Every brief now says: wait for all your agents, then write ONE
final report that stands alone.

**Decisions for round 17 (Edges1, from the verifier's numbers):**
- D-35 Margin: bare rock 40-130 px (0.8-2.6 m) wandering, fill reaching the rim along ~40 % (was 55 %).
- D-36 Rim clumps are the FILL: same colour, shading and soft edge as the fill on the top, joined to it across the rim with no
  line between; `RIM_CAP_TINT_STRENGTH` 0.55 grey-out is the cause of "grey clumps lying on rock" and goes to 1 at the rim,
  fading with depth.
- D-37 The tier's return wall runs back ~2.5 m and ends in a rounded corner with the top continuing behind it (the tier is a
  raised block set back from the main rim, not a wall to the frame's top).

## Entry 20 (2026-11-29, round 16 verifiers for Edges2/3 + round 17: margin refit, rim clumps as fill, tier re-laid, Edges3 sand restored)

**Round 16 verifiers (reference regions quoted):** Edges2 1 of 9 (R1 PASS at 11.63 px); Edges3 0 of 9. Rubric position on round 16:
Edges1 3, Edges2 1, Edges3 0.
- Edges2: the reference outcrop is a TWO-TIER stepped cliff with a long diagonal wall running down-left to the cave; ours is one
  front-facing rectangular slab. No fill overhangs the rim (reference: grass hangs over it along most of its length). Straight
  seams at x~1290, 1560, 1780 still split the face into panels. Foot fringe ~40 % with level bottoms; bank ~5 %. Ground marks tile.
- Edges3: the reference's sand has NO wall: the pale sand greys through a wet-rock band 60-110 px deep (lighter than the water)
  to the waterline, where a continuous ANGULAR zigzag foam line 3-4 px thick runs across the whole front. Ours (round 16) had a
  tall near-black wall 140-175 px.

**DIRECTOR ERRORS (two, both from acting on a verifier's wording without looking at the reference):**
1. D-30 raised Edges3's sand 2 m because round 13's verifier called that grey band "a south wall ~100 px tall". It is the rock
   MARGIN on the top, inside the outline; spec section 0 says so in its own table ("sand greys into a dark wet-rock margin, then
   the edge, then water"). Reverted this round: `Edges3SandHeightMetres` 3.6 -> 1.66, `Edges3_ASandFootRing` removed.
2. D-33 ruled the foam line "soft and curved". The reference's is an angular zigzag. D-33's placement (at the waterline of what
   stands out of the water) stands; its shape rule is withdrawn.
**RULE:** before acting on any verifier's description of a reference, the director opens that region of the reference.

**Round 17 changed.** Ground margin: width `lerp(0.78, 2.65, smoothstep(0.26, 0.78, noise))` (simulated 0.79 / 1.60 / 2.57 m at the
10th / 50th / 90th percentile; was 0.70 / 1.83 / 3.0); fill threshold stops 0.635 at the rim, 0.627 at 50 %, 0.41 at 75 %, -0.05
at 100 % (coverage 38.5 / 39.6 / 59.7 / 100 %), so the band stays mostly bare over its outer three quarters. Wall:
`PAINTED_MARGIN_RIM_FILL_THRESHOLD` 0.628 -> 0.635; rim clumps drawn at full fill colour with GROUND-style lighting (up normal, no
face shade), fading to the face over the lower third; `RIM_CAP_TINT_STRENGTH` deleted; a solid top 0.2 m where fill reaches the
rim. Foot: ground drift = max(dab, core, solid fringe ~85 %); contact shadow cubic on both sides; cast `(1-t)^2`; shadow-map mute
fades from half the cast length. Layout: `Edges1LeftTierEastSide` now 13 points forming an L with a rounded inner corner near
(603,128). Lead B: the face seam below the tier join is in the BUILDER (`TaperLeanNearUnpartneredWallEnds`,
`TerrainSurfaceTileMeshBuilder.cs:242/1103`; T-junction ends are not welded, line 1667): two walls of different height each
taper their lean to zero at their own end. The reference's tier step measures >= 130 px (~2.6 m); ours is 1.5 m.

**Round 17 verdict (director, contact sheet):**
- Edges1: fill clumps now hang over the rim as part of the snow, and bare rock shows between them; the foot fringe is nearly
  continuous; the tier reads as a raised block with a ledge. The hanging clumps are BRIGHTER than the snow above them (they take
  no cloud dapple or shadow, so they glare cream-white): a new mismatch between the two sides of the rim.
- Edges2: unchanged in structure (single slab).
- Edges3: sand low again; a pale line now follows its south waterline; the wet-rock band between sand and waterline is thin.

**Decisions:**
- D-38 `Edges3RockMarginWidthScale` (0.5) is DELETED, not tuned: it was added in round 6 to stop the margin eating the exposed
  shelf tops, which are now under water, and the margin curve it compensated for has been replaced twice. Edges3 uses the shared
  width like every scene. (Recorded as a removal of a special case; the oscillation rule's concern, a knob going back and forth,
  does not arise because the knob no longer exists.)
- D-39 Rim clumps receive exactly the light the top's fill receives at the rim point: same shadow-map sample and same cloud
  dapple, evaluated at the rim, so the fill is one surface folding over the edge.
- D-40 `Edges1LeftTierExtraMetres` 1.5 -> 2.6 (measured from the reference; one constant, one plateau).
- D-41 Edges2's outcrop is laid out as the reference's two tiers with the diagonal wall (two plateaus = two walls; D-4 allows it).

**Next (round 18, three leads on separate files):** (A) builder: walls of different height agree on lean where they meet (the
seam). (B) shaders: D-39, D-38's shader/scene side, panel seams in the face ink. (C) layout: D-40, D-41.

## Entry 21 (2026-11-29, Phase 1 round 18: stacked-wall join rule, clump shadows, ink cracks, tier 2.6 m, Edges3 margin scale deleted) — FAIL

**Changed.** Builder (`TerrainSurfaceTileMeshBuilder.cs`): a wall end landing on the interior of another wall on the same side takes
that through-wall's face offset per height and blends back to its own lean over max(1, 1.5 x the through-wall's foot offset) m;
through-walls are no longer tapered because another wall ends on them; foot mitre skips T-ends. New fixture
`StackedWallEndMatchesTheThroughWallFace`. Wall shader: rim clump lighting = `PaintedLighting_float` at the pixel lifted to the rim
height with the shadow map (was unshadowed); ink `crackSegmentKeep` smoothstep 0.40/0.48 -> 0.52/0.60, `bodyFineCutThreshold`
0.22 -> 0.32. Scenes: `Edges3RockMarginWidthScale` deleted (D-38); `Edges1LeftTierExtraMetres` 1.5 -> 2.6 (D-40);
`Edges2BankRidgeHeightMetres` 0.6 -> 0.4, `Edges2BankRidgeWidthMetres` 0.9 -> 0.5.
**D-41 WITHDRAWN.** Lead C's verifier traced the Edges2 reference: the "second tier" is a ~40 px (~0.8 m) step behind trees. Too
weak for a second plateau under D-4. The director read a ledge into that region. Also found: the stored reference trace for
Edges2's rim (`look_outlines.json`) is 25-28 px off a fresh trace in four places and has no rounded right end, so Edges2's R1
number is measured against a poor trace: re-trace before trusting it.

**Fixtures (`TerrainSurfaceTileMeshBuilderTests`): 23 / 24.** `ShippedReliefScaleLeavesTheFaceAsOneRuledSurface` now passes. FAIL:
the new `StackedWallEndMatchesTheThroughWallFace` (tall wall's end 0.914 m off the through wall's face, tolerance 0.02). 0.914 is
6.5 m x tan(8 deg), i.e. the tall wall's end is still at ZERO offset (or the test compares against the wrong line): the new rule
is not taking effect in the case it was written for.

**Round 18 verdict (director, contact sheet):**
- Edges1: the tier is taller and reads as the reference's raised block. NEW DEFECT: a pale textured rectangle sits at the foot's
  inside corner under the join (about x 1090-1200, y 330-400 at 2000 px), where the wedge was: mesh showing through at the join.
  The seam below the join is still visible. The rim clumps STILL glare cream-white against the bluish snow above them: adding
  the shadow map did not fix it, so it is their COLOUR, not their lighting. Suspect: the same sRGB-readback-used-as-linear error
  round 16 found for Edges2's fringe colour, here in the cap/snow colour the clumps use (round 16 left Edges1's on purpose).
- Edges2: bank thinner; outcrop unchanged.
- Edges3: with the shared margin width the dark rock now takes large bites out of the sand on every side, not only the south.

**Decisions:**
- D-42 Any colour the wall shader receives as "the average of a ground layer" is converted to the wall shader's colour space
  and multiplied by that layer's tint, for every scene and every use (cap/snow colour, fringe colour). No per-scene exception.
- D-43 The stacked-wall fixture decides the builder change: it must pass, and the pale rectangle at the Edges1 join must go, or
  the builder change is reverted.

**Next (round 19, two leads):** (A) D-42 and Edges3's margin reach (why it bites inward on the north and east; the reference's band
is on the south and east only). (B) builder: D-43. Then three verifiers.

## Entry 22 (2026-11-29, Phase 1 round 19: layer colours, margin exposure gate, join rule reverted) — to verifiers

**Changed.** Builder: round 18's stacked-wall join rule REVERTED (byte-identical to before 2f3d0870). Cause of its failure, by
reading: outlines are clipped into 1 m pieces, so the tall wall's end landed on a piece BOUNDARY of the lower wall, the rule only
matched ends inside a piece, never ran, and the end tapered to zero (the 0.914 m). Fixture renamed `StackedWallEndSeamIsKnown`
(documents the seam; a retry must place the end at a non-integer x). `EdgeRecreationScenes.cs`: `AverageLayerTextureColour` averages
in linear for every scene (Edges2-only branch removed); rim clump colour = linear average of the plateau-top layer (`_LayerBTex`,
Stone) written into the grade preset; authored snow constants removed (NightBlue (0.84,0.87,0.94), DuskOlive (0.17,0.20,0.15)).
`PaintedGround.shader`: `WallFieldRimIsExposedEdgeOfThisSurface` (margin off when the wall is under 0.3 m or the pixel is more than
0.15 m above the recorded rim); margin width x `saturate(wallHeight / 1.5)`.
**Fixtures:** `TerrainSurfaceTileMeshBuilderTests` 24 / 24.
**Director error:** the "pale rectangle at the join" coordinates given to lead B were read off the scaled contact sheet as if
full-size; the real place is the foot's inside corner, about x 730-1000, y 780-930. The lead's verifier looked elsewhere and
found nothing. RULE: coordinates in a brief are measured on the full-size capture, never on the contact sheet.

**Measured before the fix (lead A's verifier):** clump / brightest lit fill = 1.10 / 1.10 / 1.02 (R/G/B); clump / typical lit
fill = 1.38 / 1.36 / 1.18. The clump colour had been an authored constant, never the fill's colour.

**Round 19 verdict (director, contact sheet):**
- Edges1: the rim clumps no longer glare; they sit in the snow's own value. The pale textured rectangle at the foot's inside
  corner is STILL there after the builder revert, so it was not the join rule; it appeared in round 17/18 with the ground's
  "solid fringe" foot drift or the taller tier. The seam below the join is the known builder seam.
- Edges2: unchanged.
- Edges3: the dark bites into the sand are reduced; a pale line follows the south waterline; a grey band lies inside the south
  edge.

**Next:** three verifiers on round 19 (reference regions quoted); round 20 from their rows plus the foot-corner rectangle.

## Entry 23 (2026-11-29, round 19 verifier pass, all three scenes, reference regions quoted)

Rows passing: Edges1 2 (R6, R8), Edges2 0, Edges3 0. Previous pass (round 16): 3 / 1 / 0. Two R7 fails are near-ties in the
reference (Edges1 margin 0.521 vs rim 0.509; Edges3 face/rim/shelf within 0.03) and are recorded as NEAR-TIE, not as look fails.
Verifier variance remains large: Edges1's R1 and R7 passed on round 15 and fail on round 19 with no outline change.

**Edges1 (measured on 3x crops):**
- Foot's inside corner (730-1000, 780-930): a pale mound ~270 x 150 px made of a PIXEL DITHER of light and dark squares with
  banding lines. Reference: soft fringe and cast shadow.
- R2: margin width now 25-110 px (ref 15-70) but a flat slab with a hard edge, not lit rock. Fill reaches the rim ~30-35 % (this
  verifier's reference estimate 60-70 %; round 15's verifier said ~40 % for the same reference: the target is uncertain x2).
- R3: 3-4 clumps per 500 px (ref 6-8); several are separated from the fill above by a band of bare margin (1100-1250, 450-490).
- R4: seams at x~790-810 (known builder seam) and x~955; ruler-straight ink strokes (290-350, 650-850).
- R5: fringe ~85 % (ref ~90 %) but a smooth blob band with no spiky tips; a straight dark step on the lower ground at y~1050-1070.
- R8: tier side wall ours 45-60 px wide, 380 px long, step 120-170 px; ref 15-25 px wide, 230 px long, step 90-110 px.
  (So D-40's 2.6 m overshot: the step should be ~2.0 m. One correction, then frozen.)

**Edges2:** single block with a near-horizontal rim; reference has a diagonal rim (1282,172)-(1490,260)-(1562,216) and an upper
step at (1560-1780, 180-300). Verifier's own trace: foot off ~70 px at x 1390, rim ~48 px at x 1300, bank ~40 px at y 340. Three
full-height straight dark lines at x~1298, 1570, 1850 (ref: none on the lower face). Foot: three flat-bottomed moss lumps 40-60 px
(ref: thin contact strip with 10-20 px ragged tufts). Bank: even 30-45 px ribbon (ref: 8-30 px, varying). Ground mottling and
repeating squiggle glyphs (spread 1.78 / 2.21).

**Edges3 (with the margin-not-wall vocabulary):** a black outline stroke round the sand (6-8 px south, ~22 px NE) where the
reference has none; a dark ledge 50-60 px under the south edge with a second outline, shelf starting 60 px lower (ref: shelf
begins at the foam line); margin edges smooth blobs (ref: sand breaks over the wet rock in ragged lobes every 30-60 px); foam a
faint straight broken sliver (ref: continuous, 4-6 px, angular, full width); left shelf too visible.

**Director's reading:**
1. Clumps not joining the fill above: the wall samples the cluster mask at ITS OWN world XZ, which sits outward of the rim by the
   shoulder plus 0.14 x depth (up to ~1 m), so top and wall read different texels of the same mask. Fix: the wall evaluates the
   mask at the rim point (its XZ pulled back along the outward normal by its own outward offset).
2. The corner dither: the ground's foot fringe uses a direction "away from the wall" that is undefined in a concave corner.
3. Two independent verifiers and the director now read a second level in Edges2's reference; lead C's verifier measured it at
   ~40 px. D-41 is REINSTATED in reduced form: one low upper block (~0.8 m) on the right part, plus the diagonal rim.
4. Edges3's "dark ledge" is the sand's wall seen through water between the rim and where the shelf begins: the shelf's outline
   must run UNDER the sand's south edge (layout), and the rim ink is a per-grade strength (the reference's sand has no stroke).

**Decisions:** D-44 wall samples the cluster mask at the rim point. D-45 `Edges1LeftTierExtraMetres` 2.6 -> 2.0 (measured 90-110 px;
final). D-46 rim/outline ink strength is a per-grade value; RainGrey 0 on tops. D-47 the stored Edges2 reference outline is
replaced by the fresh traces (three verifiers agree it is wrong). D-48 foot fringe on the ground fades out where the wall field's
foot gradient is ill-defined (concave corners) instead of dithering.

**Next (round 20, three leads on separate files):** (A) shaders: D-44, D-46, D-48, spiky fringe tips, margin as lit rock.
(B) layout + trace: D-41 reduced, D-45, D-47, Edges3 shelf under the sand's south edge. (C) water: continuous angular foam line;
deeper tint on the far shelves.

## Entry 24 (2026-11-29, OWNER INTERVENTION + round 20: wall geometry rebuilt as rock)

**Owner (after round 19), verbatim:** "I just want you to actually get the edges the right shape, I've asked several times at this
point and you seem incapable of doing it. They no longer have a rocky edge, they have a hard edge at the top and bottom of the
raised parts. I am asking for a geometry change and you seem to ignore it everytime I ask. Do that now. Look at how the examples
show the actual geometry is softly rounded and rocky. That is what I want with the proper edge textures and blending. This is
your focus. Do that. Nothing else matters right now." Then, on the first brief: "I don't want to see a clear bend in the mesh, it
ruins the illusion, I also don't want a perfect bevel, I want a rock shape."

**DIRECTOR ERROR, the largest of the run:** D-18 (relief 0), skirt 0, round 5's flattened shoulder lighting normal, round 9's
bypassed form shading and round 10's uniform face shade together turned every wall into a flat slab with a knife-edge rim and a
straight foot crease, to satisfy R4 ("no horizontal bands"). The bands were the shadow-map terminator and the stacked courses;
the rounded rock form was never the problem. Spec section 1 item 3 ("geometry did a texture's job") was read as "no shaped
geometry", which the owner has now overruled in plain words.

**RULES from the owner (override spec section 1 item 3 and D-18):**
- G-1 Walls have real rock-shaped GEOMETRY at the top and the bottom: irregular rounded heads and toes, not a hard edge.
- G-2 Not a bevel: no constant profile swept along the wall; the shape differs metre to metre.
- G-3 No visible bend in the mesh: no facet or crease the eye can pick out; shading must never reveal the mesh.
- G-4 The edge textures (margin, fill, fringe) blend over that geometry.
- G-5 Until the owner says otherwise this is the ONLY focus. The rubric, the verifiers' rows, Edges2/3 layout and the gate wait.

**Round 20 changed (plus rounds 20A/B/C work captured in the same round).**
- Builder: `LookTuningReliefScale` 0 -> 1 as the COLUMN scale; new `LookTuningCourseReliefScale` 0 (stacked courses and per-block
  levels stay off); `LookTuningSkirtScale` 0 -> 1 as a concave foot flare; per-column heads and toes from 1-4 m noise (head reach
  0.8-1.25x, depth 0.7-1.0, fullness 0.85-1.3, toe reach 0.6-1.4), lump noise at 1.9 m (0.25 x column amplitude); rows 15 -> 25
  (10 foot, 3 face, 10 shoulder, placed by turn angle); ~5 -> ~12 vertex columns per metre (~75 -> ~300 vertices per metre of
  wall); normals from the displaced mesh. Numbers: shoulder radius 0.12 / 0.18 / 0.21 / 0.64 / 1.04 / 1.3 m and foot run 0.08 /
  0.12 / 0.16 / 0.48 / 0.78 / 1.0 m for walls of 0.4 / 0.6 / 1.3 / 4 / 6.5 / 9 m. Column amplitude clamp(0.03 H, 0.05, 0.18) m:
  the lead CUT it from the briefed clamp(0.07 H, 0.05, 0.5) because deeper columns facet at any affordable vertex spacing
  (G-3 against "rocky"; resolved toward no bend).
- Wall shader: lighting normal constant up (N.L cannot step with the mesh); form applied per pixel from the real smooth normal:
  `wallRollTowardUp = smoothstep(0.05, 1, N.y)`, column tone 0.82-1.12 against the light's XZ, crevice tone down to 0.62 from the
  normal's along-wall curvature (`WallCreviceAmount`), `wallFormShade` replaces the uniform face shade; rim-point pull-back and
  rim ink flatten keyed on N.y; toe blends toward the fringe colour; ink biased into crevices. Walls still take no shadow-map
  self-shadow. A 15 degree normal step changes brightness by 11-16 % (target was < 4 %; the face is 40-60 % darker than the top).
- 20A: wall samples the cluster mask at the rim point (D-44); concave-corner fringe stability (D-48); per-grade
  `wallRimInkStrength01` (RainGrey 0); blade tips on the foot strip; procedural cracks on the margin. 20B: Edges2 re-traced by
  three verifiers and re-laid (18-point rim with the diagonal, `Edges2_OutcropUpper` +0.8 m, bank widths per point);
  `Edges1LeftTierExtraMetres` 2.6 -> 2.0; Edges3 shelf run 2-3 m under the sand's south edge. 20C: water mesh cells 2 m -> 1 m,
  foam depth gate off, angular foam offset 0.1-0.7 m, shore minimum opacity 0.35 -> 0.12.

**Fixtures: 22 / 24.** FAIL `FormationDisplacementScalesDownWithWallHeight` (a 0.4 m wall's formation 0.378 m, limit 0.30: low
walls spread too far again); FAIL `ShippedWallIsRoundedAndColumned` (test setup: "the test outline has a long straight wall:
expected not null", it never reaches its assertions).

**Director's look (close-up `Tasks/Captures/WorldLook_Round20/geometry_closeup_ref_above_ours.png`, reference above, ours below):**
the knife-edge rim and the foot crease are gone. The top rolls over into the face through a broad soft shoulder, the face
carries vertical rock columns, the foot flares into the lower ground. Against G-2: the shoulder is still too EVEN (one broad
roll of near-constant depth along the wall, its lower edge an even soft band), and the columns are thin regular stripes where
the reference's are unequal buttresses with deep crevices. So: no longer a slab, not yet rock. Tile build time not yet measured
with 4x the wall vertices.

**Next (round 21, geometry only):** unequal rock masses (wide buttresses beside narrow ribs, heads at clearly different heights
and depths so the shoulder's lower edge is broken, deeper crevices where mesh density allows), the two fixture failures, low
walls capped, tile build time measured.

## Entry 25 (2026-11-29, round 21, geometry only: unequal rock masses)

**Changed (builder only).** Masses from weighted Voronoi cells of clamp(0.5 H, 0.9, 3.6) m with parameters blended across seams;
per-mass head turn radius 0.35-1.9x and reach 0.4-1.5x the shoulder, toe reach 0.3-1.8x and radius 0.5-1.8x the skirt; crevice
depth 0.15 + 0.85 h^3 (few deep, many shallow), width max(6 x depth, 1.2 m), shallow ones fade with height; ribs 0.3x mass
amplitude on walls over 1.5 m; amplitude clamp(0.06 H, 0.06, 0.45) m (was clamp(0.03 H, 0.05, 0.18)); rows 24 -> 30 intervals
(12 foot, 4 face, 14 shoulder); adaptive column spacing 0.06-0.22 m; formation displacement capped at 0.75 H; `LogBuildTimings`.
Reduced to avoid facets: head reach capped near 1.2x its turn radius; crevices at least 2.2x as wide as deep.

**Fixtures: 23 / 24.** The low-wall bound passes again. FAIL `ShippedWallIsRoundedAndColumned`, still in its setup: the wall arrives
as ~100 separate grids of 2-20 columns x 31 rows (1 m outline pieces); the test wants one grid of >= 32 columns and must stitch
pieces along the wall instead.

**COST (measured, `LogBuildTimings`):** the heaviest recreation tile builds in 1,172-1,213 ms with 239,475 wall vertices; others
723-1,064 ms with 118,761-191,642. Budget is 150 ms (G2). This is 5-8x over. Not acceptable to ship; acceptable for one round to
find the shape. The next round brings it back inside the budget.

**Director's look (`Tasks/Captures/WorldLook_Round21/geometry_closeup_ref_above_ours.png`):** the wall now reads as rock MASSES:
big rounded swells of clearly unequal size, a broken shoulder, a foot that flares. No knife edge, no crease, no visible facet at
this distance. Against the reference it is too SOFT AND PILLOWY: a few very broad cushions with wide gentle valleys between,
where the reference is many narrower upright buttresses with sharp dark crevices; the lighting on the largest swell reads as a
spotlight gradient. Black jagged marks on the right-hand mass at about (1730-1750, 880-1000) look like ink or a mesh artefact.

**Next (round 22, geometry + its cost):** upright buttress proportions (taller than wide, more of them), crevices that read dark
and narrow without faceting (the shader darkens; the mesh need not be deep), the black marks, and the tile build back under
150 ms (vertex density by curvature and by wall height; rows where the surface turns, far fewer on the flat of the face).

## Entry 26 (2026-11-29, round 22, geometry pass 3) — REGRESSED, REVERTED; method changed

**Tried:** narrower "upright buttress" masses (cell 0.3 H, 0.85-2.8 m), flat fronts with a 12 % dome beyond a 1.2 m blend zone,
shallow mesh grooves (0.04 m x 0.5 m) with the dark crevice drawn by the wall shader from a new uv3 channel (crevice distance,
mass hash), rows 30 -> 21, column spacing 0.12-1.2 m.
**Result (director's look, `Tasks/Captures/WorldLook_Round22/geometry_closeup_ref_above_ours.png`):** worse than round 21. The
vertical columns are gone; the wall is a few huge inflated cushions with soft shading bands across them; the shader's crevice
lines do not show at all. Cost still 3-5x over: 375-824 ms per tile, 70k-95k wall vertices.
**Reverted:** `TerrainSurfaceTileMeshBuilder.cs`, its tests and `PaintedCliffFace.shader` restored to commit 70599241 (round 21),
the best state so far. Round 22's captures are kept as the record.

**Why three geometry passes have not produced rock:** the shape is being specified in words to a lead, built from stacked noise
functions, and only seen after a full Unity rebuild. Noise gives blobs; the loop is too slow to find a shape.

**Decision D-49 (method):** the rock is AUTHORED as a relief height map (along-wall x height), generated by a script with explicit
buttress / crevice / head / toe shapes and judged OFFLINE from a lit preview beside the reference crop before it reaches Unity.
**Decision D-50 (mesh vs shading, resolves G-3 against "rocky"):** the mesh takes only the LOW-PASSED relief (heads, toes, the big
masses: smooth, modest density, inside the 150 ms budget, no visible bend); the fine rock, the crevice edges and their darkness
come from the same map as a normal map + cavity term in the wall shader. A rocky surface on a smooth mesh.

**Next (round 23):** one lead: the relief map generator with offline preview iterated against the reference; then the builder
samples its low-passed height and the shader its normal and cavity.

## Entry 27 (2026-11-29, rounds 23-24, geometry: authored relief map, wired into mesh and shader)

**Round 23 (offline).** `Tools/terrain_edge_mock/rock_relief_map.py` authors the wall relief as a height map (2048 x 1024, u = 16
map-metres tileable, v in three zones: head by metres below the rim, face stretched, toe by metres above the foot; zone depth
Z = min(2.0, 0.3 H); amplitude 1.10 x clamp(H/5, 0.2, 1) m; low walls blend to a u-blurred copy, k = smoothstep(0.8, 3.0, H)):
11 upright pillars of unequal width (0.66-1.87 m), convex fronts, a domed head and a toe on each, part-height crevices. Outputs
`RockRelief_Height / HeightLow / Normal / Cavity.png` + previews (`Tasks/Captures/WorldLook_Round23/`). Low-pass for the mesh:
fold 7.2 / 9.7 degrees. Two authoring iterations, nine verifier cycles. Offline preview reads as rounded rock pillars.

**Round 24 (wired in).** Builder: the noise formation is deleted (-740 lines); wall vertex displacement = 8 degree lean +
`TerrainRockReliefMap.SampleProtrusionMetres(along, heightAboveFoot, wallHeight)`; 16 rows per wall (6 / 4 / 6 by zone), one
column per 0.35 x uScale m; `LookTuningShoulderScale` / `LookTuningSkirtScale` deleted; uv0 = (along-wall metres, height above
foot), uv1.x = wall height. Wall shader: `RockReliefUv`, perturbed normal from `RockRelief_Normal.png` drives every form term,
cavity tone `lerp(_RockReliefCavityDark 0.45, 1, smoothstep(0.05, 0.65, cavity))`, ink in cavity bottoms, top paint carried down
domes by the surface's turn; globals bound by `TerrainGradeApplier.BindRockReliefGlobals` (recreation scenes only so far).

**COST (measured):** heaviest tiles 148-267 ms with 45,440-63,328 wall vertices (one outlier 505 ms on a first build); round 21
was 1,172-1,213 ms with 239,475. About 5x cheaper; still up to ~1.8x over the 150 ms budget on the heaviest tile.

**Director's look (`Tasks/Captures/WorldLook_Round24/geometry_closeup_ref_above_ours.png`):** first in-engine wall that reads as
ROCK: upright pillars of unequal width divided by thin dark crooked crevices, a top that turns over with the snow carried onto
it, a foot that flares into the ground. No slab, no bevel, no cushions. DEFECTS, all visible:
1. HORIZONTAL BANDS across the whole face: 8-10 evenly spaced soft tone steps. They follow the mesh ROWS, so the mesh is showing
   (rule G-3 broken). Cause to confirm: per-row normals / the perturbed-normal frame changing per row, or the three-zone v
   mapping's normal rescale stepping.
2. The pillars are flat-fronted between crevices in engine (the offline preview's convex fronts with a lit and a dark flank are
   not coming through): the normal map's along-wall component is weak or lost.
3. The domed heads do not read: the rim is still a fairly even edge with a bright band, not separate humps.
4. The toe area dithers into pixel noise where the wall meets the lower ground (the foot fringe / stability term again).
**Fixtures:** not yet run against the new builder.

**Next (round 25, geometry + its shading only):** the row bands (G-3), convex fronts, domed heads, the toe dither, fixtures, and
the last of the build cost.

## Entry 28 (2026-11-29, round 25, geometry: shading fixes on the authored rock)

**Changed (shaders only).** `PaintedCliffFace.shader` `RockReliefSurface`: analytic frame (outward = horizontal part of the smooth
normal, T = up x outward, B = cross(reference, T)); no derivative-based direction; the mesh normal counts only within 0.05-0.45 m
of the rim and foot or on walls under 3 m, the face is shaded from the map; v-slope scale blended across zone edges (it jumped
1.92 -> 1.03 on a 6.5 m wall); roll term `smoothstep(0.15, 0.85, N.y)`; `wallColumnTone` gains a flank term
`clamp(1 - 0.32 * dot(reliefN - referenceN, cameraRight), 0.78, 1.25)` (about +-18 % across a pillar; it is VIEW-dependent);
the slope fade that zeroed the map near the rim removed. `PaintedGround.shader`: foot fringe sampled in plain world XZ, masked by
foot distance only (`footAlongStability` 1). Wall field foot offset 1.436 m = mesh mean toe on a 6.5 m wall (they agree).

**Fixtures: 22 / 24** (`TerrainSurfaceTileMeshBuilderTests` + `TerrainRockReliefMapTests`). FAIL `FaceLeanFollowsWallHeight`: "a
0.8 m ledge is a narrow riser, not an apron": 0.346 against a limit of 0.242 (low walls spread too far with the map's amplitude
floor of 0.22 m). FAIL `ShoulderRollsTheRimAndTucksTheTopRowUnderTheGround`: a top-row vertex moves 0.032 m outward of the flat
rim (limit 0.001): the map's top row is not zero at the rim, so the wall's first row no longer coincides with the top's edge.

**Director's look (`Tasks/Captures/WorldLook_Round25/geometry_closeup_ref_above_ours.png`):** the horizontal bands are much
weaker (soft tonal mottling remains, no regular steps). The wall still reads as rock pillars with thin dark crevices. NOT fixed:
- the pillar fronts are still flat panels; the convex lit-flank / dark-flank of the offline preview is not visible;
- the heads still do not read as separate rounded tops: the rim is an even bright band with a hard lower edge on the snow;
- the foot is WORSE: a wide band of blocky pixel noise on the lower ground along the whole foot (the fringe now sampled in
  world XZ shows its noise cells as blocks, and reaches ~2 m from the wall).
So of the four defects: bands improved, the other three not.

**Why the fronts and heads do not come through (director's hypothesis for the next lead to test FIRST, with a debug view):** the
normal map may not be reaching the lighting at all (wrong texture bound, wrong v flip, the sampled normal near (0,0,1) because
the map was written for B = outward but is being read as a tangent-space normal with a different handedness, or the low-wall
blend k applied wrongly). Until a debug capture shows the perturbed normal as colour on the wall, further tuning is blind.

**Next (round 26, geometry + its shading only):** (1) a debug view that outputs the perturbed normal and the cavity as colour,
captured by the director, to prove what the shader actually reads; (2) fix what that shows; (3) the two fixture failures (top row
pinned to the rim: map value at v = 0 forced to 0; low-wall spread capped); (4) the foot noise.

## Entry 29 (2026-11-29, round 26, geometry: debug views, flank gain, rim pin, foot, bindings)

**Changed.** Wall shader: `_CliffDebugView` (1 sampled relief normal xy, 2 final world normal, 3 mesh normal, 4 cavity, 5 form
shade, 6 relief uv, 7 column x flank tone); flank gain 0.32 -> 1.0 (clamp 0.55..1.5, column tone capped 1.3); roll
`smoothstep(0.0, 0.6, N.y - 0.1392)`; relief textures and `_MarginClusterTex` are MATERIAL properties on `M_CliffFace_Rock.mat`
(global binds deleted: globals were lost on every scene reopen). Builder / `TerrainRockReliefMap`: protrusion fades to exactly 0
over the first 0.15 m below the rim (`RimFadeFactor`); low walls capped at 0.18 H below 1.5 m. Ground: foot fringe is smooth
noise with a soft threshold, gone by 0.8 m. Still global and still lost on scene reopen: the ground's `_CliffFaceAtlasForMargin`.

**Lead's arithmetic:** on the face the map's median along-wall slope is |x| 0.16 (about 9 degrees), 90th percentile 0.45; only
the top 1 % reaches 35 degrees. The old shading gave +-5 % for a typical pixel. Nothing cancelled it; it was too weak.

**DEBUG VIEWS (`Tasks/Captures/WorldLook_Round26/debug_views.png`) show the real cause:**
- View 1 (sampled relief normal): FLAT across every pillar front; colour only in a thin strip at each crevice edge. The authored
  map's pillars are flat slabs with rounded corners. The offline preview looked convex only because of its own shading.
  So the "flat fronts" defect is in the MAP, not in the shader. Two rounds of shader work could not have fixed it.
- View 5 (form shade): horizontal stripes inside the pillars: the map's authored "planar chips", amplified by the new roll
  term's sensitivity to small N.y. These are the remaining horizontal bands.
- View 7 (column x flank tone): smooth, rounded, no bands.
(The debug colours are washed toward cream by post-processing; structure is readable, exact values are not.)

**Fixtures: 22 / 24.** The rim pin passes. FAIL `FaceLeanFollowsWallHeight` (0.8 m ledge: 0.346 against 0.242, unchanged: the
0.18 H cap did not take effect on the measured quantity). FAIL `WallDihedralStaysUnderFifteenDegreesOnASixMetreWall`: worst
fold 26.8 degrees (was passing): the 0.15 m rim fade folds the top rows. G-3 is at risk at the rim.

**Director's look (`Tasks/Captures/WorldLook_Round26/geometry_closeup_ref_above_ours.png`):** the foot noise is GONE (clean soft
fringe). Pillars carry a little more side shading. Fronts still read flat, heads still an even band. Horizontal mottling remains.

**Decisions:**
- D-51 Pillar fronts in the map are truly convex across their WHOLE width (half-cylinder-like: the normal turns continuously
  from one crevice to the other; typical flank tilt 20-35 degrees). The planar chips are removed.
- D-52 The heads are authored, not inferred: the map carries a "top wrap" mask (per pillar: 1 at the rim falling to 0 at that
  pillar's own dome depth, scalloped along the wall), and the shader uses it directly for the roll and for carrying the top's
  paint. No head effect depends on small normal components.
- D-53 The roll term has a dead zone so small N.y on the face does nothing; the rim fade is lengthened so no fold exceeds 15
  degrees; the low-wall cap is fixed against what the fixture measures.

**Next (round 27):** one lead: regenerate the map per D-51/D-52 with the offline preview shaded by the SAME formula as the engine
(so the preview cannot flatter the map again), then the shader's D-52/D-53 and the two fixtures.

## Entry 30 (2026-11-29, round 27, geometry: convex relief, authored heads)

**Changed.** Map regenerated: convex pillar fronts (face-zone |normal x| median 0.16 -> 0.451, p10 0.137, p90 0.843), planar chips
deleted (row-mean normal y step 0.0025), top row exactly 0; NEW `RockRelief_TopWrap.png` (per pillar: 1 over the first half of
its dome depth, falling to 0; dome depths 0.35-1.45 m, neighbours differ by >= 0.5 m, arc 0.30x at the crevices). The offline
preview now uses the engine's shading formula. Shader: roll = max(mesh roll limited to the top 0.15 m, top wrap, dead-zone roll);
`rimPaintDepth` driven by the wrap; flank tone `clamp(1 + 1.4 * dot(reliefN - referenceN, keyXZ), 0.45, 1.6)` (light-keyed,
view-independent; about +-35 % at a 30 degree flank). Mesh: rim fade is a quarter-sine over the whole top zone
(min(2.0, 0.3 H)), top-zone rows even; second-row normal blend scales with depth below the rim; amplitude rule
1.10 x clamp(H/5, 0.04, 1) (was floor 0.2).

**Director's look (`Tasks/Captures/WorldLook_Round27/geometry_closeup_ref_above_ours.png`):** the best in-engine wall so far and
the first that reads as ROUNDED rock: each pillar is a convex column with a lighter and a darker side, the pillars lean and vary
in width, thin dark crevices run between them, the top bends over into the face, tufts sit on the toe. No slab, no bevel, no
horizontal bands, no visible facet at this distance. Still short of the reference:
- heads: the top's snow ends in a ragged bright band; individual rounded caps per pillar are only hinted;
- the pillars read slightly as draped folds (soft, cloth-like) rather than hard rock: crevices are thin lines without a dark
  turning flank; the reference's are darker and the pillar edges crisper;
- the wall leans/fans to the right in this view (pillars slant), where the reference's are upright.

**Fixtures: 20 / 24: FOUR FAIL (was 22).** The map change broke mesh invariants:
- `ShoulderRollsTheRimAndTucksTheTopRowUnderTheGround`: "the shoulder just under the rim faces up: expected > 0.5, was -1.0":
  a second-row normal points DOWN (-1): inverted or degenerate geometry right under the rim.
- `LeanedWallsStayClosedAtACornerNextToATJunction`: "no hole where a leaned wall turns a corner beside a T-junction: expected 0,
  was 2": two holes in the wall mesh.
- `FormationDisplacesTheFaceButNotTheCollider`: face displacement 1.02 m (limit 0.68 = the map amplitude): the convex map plus
  toes exceeds the stated amplitude.
- `TerrainRockReliefMapTests.LowWallAmplitudeIsCapped`: 0.918 (expected 0.3-0.8).
The look is ahead of the mesh's correctness. Holes and an inverted normal are real defects (G-3 and W4), not test pedantry.

**Next (round 28):** mesh correctness first (the four fixtures: inverted normal under the rim, the two holes, displacement
within the amplitude, low-wall amplitude), then the heads as distinct caps and crisper pillar edges. Build time to re-measure.

## Entry 31 (2026-11-29, round 28: OWNER ACCEPTS THE SHAPE; mesh correctness; drawn edge art restored)

**Owner on round 27:** "That's looking better, textures are still bad, but I'd call that good for shape. Could you add the edge
images back in where it blends between the two with a drawn transition and then explain in depth how everything works."
**RULE G-6:** the wall SHAPE is frozen at round 27 (pillar proportions, relief, heads, toes, lean). Texture and edge-blend work
must not change it. Focus moves to textures and drawn transitions.

**Mesh correctness (no look change). Fixtures 24 / 24.**
- "Normal -1 under the rim" was the test's sentinel (no vertex in its 0.05-0.3 m band after the top rows were spaced evenly);
  the band is now 0.5 m with explicit top-row and first-row checks. The mesh was not inverted.
- The two holes were real: at a sharp corner two pieces sampled the relief at different along-wall positions for their shared
  column. `ApplyWallRelief` now samples a shared end column once per coincident position and row; both pieces reuse it.
- Stale bounds tied to `TerrainRockReliefMap.AmplitudeMetres` (face displacement <= amplitude + 0.02; mean toe 0.3 m..amplitude).

**Drawn edge art (lead's inventory).** Tuft cards (`Textures/Tufts/EdgeTufts_*.png`, 4x2 clump cells, built on the CPU by
`TerrainSurfaceTileAssembly.BuildEdgeTuftMesh` per palette layer with `edgeTuftAtlas`); edge-tile atlases
(`EdgeTiles/T_EdgeAtlas_*.png`, 16-case dual grid, `_GROUND_EDGE_TILES`); `Ink/T_TransitionAtlas.png` (bristly, separate look);
`EdgeBands/*.png` rock fills; `Cliffs/RimTransitionStrip.png`. Only Edges2's tufts had been switched off by this run (round 5);
Edges1 and Edges3 never had tufts. The edge-tile atlas's use at the top had been replaced by the procedural `_RockMargin`.
**Restored / added:** top fill -> rock boundary drawn through edge-tile atlas B on a 1 m grid (corners from
`RockMarginCornerIsBareRock`, reach limiter 0.15-0.55 m, ink on the fill side `_EdgeBandInk.y * 0.6`); Edges2 tufts back at
pre-run values (stone `EdgeTufts_MossCap` 4.0 / 0.95; grass, forest `EdgeTufts_ForestGrass` 1.6 / 0.85); Edges1 foot tufts NEW
(dirt, grass, forest `EdgeTufts_FrostGrass` 1.0 / 0.6: the lead's choice, no pre-run value existed).

**Cost:** heaviest tiles 226-293 ms (one 477 ms), 63,328 wall vertices. Still over the 150 ms budget.

**Director's look (`Tasks/Captures/WorldLook_Round28/edge_art_closeup_edges1_above_edges2.png`):**
- Edges1: shape intact. Grass tufts now stand along the foot (drawn blades). The top's snow -> rock boundary shows blocky
  stepped pieces in places (the 1 m grid of the edge tiles reading as squares); snow at the rim is still a hard bright shape.
- Edges2: BROKEN-LOOKING. A flat tan strap runs across the outcrop's top as a rectangle (the 0.8 m upper block's low wall drawn
  as a ribbon), a tilted flat slab hangs off the lower right corner, and the moss cap tufts are not visible. Low walls and
  stacked plateaus do not survive the new wall mesh.
- Not judged: Edges3.

**Next:** (1) low walls and stacked plateaus on the new mesh (Edges2's strap and slab; check Edges3's steps); (2) the top
boundary's drawn edge at a finer cell so it does not read as squares; tufts visible on the cap; (3) the wall's rock texture.

## Entry 32 (2026-11-29, round 29 code only: NOT captured; session stopped at the usage limit)

**Changed, compiled in the Editor, NOT yet rebuilt or seen.** Builder: coincident wall end columns share outward direction and
relief only within 0.25 m of wall height (`PieceEndWeldMaxWallHeightDifferenceMetres`); walls under 1.4 m clamp rim-to-toe run to
0.3 H + 0.05 m (0.4 m -> 0.17, 0.8 m -> 0.29, 1.3 m -> 0.44). Ground shader: the top's drawn fill -> rock edge has its own 0.5 m
grid, corners from world position only, straight reach clip removed. `TerrainSurfaceTileAssembly.BuildEdgeTuftMesh`: rim tuft
cards pushed out by lean + capped relief, foot cards by capped relief (T-junction taper not applied).
**Fixtures: 25 / 26.** FAIL the new `LowBlockStackedOnATallPlateauStaysANarrowRiser`: "the 0.8 m wall exists: expected > 0, was
0": the test finds no wall for the stacked block (test setup, or a stacked low block really emits no wall: check first).
**Unproven:** the cause of Edges2's flat strap and tilted slab (the height-gated sharing is a hypothesis).

**RESUME HERE:** `LookRoundRunner.Start(29, "Edges1,Edges2,Edges3,WideWorld")`, look at Edges2's outcrop top and lower-right
corner, Edges1's snow -> rock edge and tufts; fix the stacked-block fixture; then the wall's rock texture (atlas contrast ~7 %).
Shape of tall walls is frozen (G-6). Uncommitted and untouched since round 1: `Assets/Terrain/Strategic/*`.

## Entry 33 (2026-11-29, rounds 30-35, worked directly by the main session, no subagents: OWNER'S Edges2ZoomOutline.png)

**Owner:** drew red outlines on a zoomed Edges2 (`Tasks/References/Edges2ZoomOutline.png`): "the raised area ends, blends into the
ground and the texture then uses a hand drawn style transition back to normal grass, the same thing happens at the top of it. the
formation of the wall is rocky. this is all I have wanted the whole time." Three asks: (1) natural rocky shape, (2) texture
transitions top and bottom, (3) the shape blending into the terrain. **G-6 (shape frozen at round 27) is superseded by this.**

**Why the earlier rounds missed (my diagnosis).** The wall and the ground are two meshes with two shaders meeting at a line, and
every round hid that line from one side only; transitions sat on a world grid or a noise cut; the pillar relief on a low wall
reads as draped folds; captures were judged wide, by rubric, through tiers.

**Built.**
- `rock_block_formation.py`: one block list -> mesh relief (`RockRelief_HeightLow.png`) + drawn atlas (`CliffFormation_Drawn.png`);
  `PaintedCliffFace` `_DrawnFormation` path. Broad upright blocks, cracks just below the lower neighbour, rounded heads, toes that
  run through block edges. Lean 8 -> 5 degrees; u scale clamp(H/4, 0.75, 1).
- `TerrainCliffTransitionStripBuilder` + `Painted/CliffTransitionStrip` + `cliff_transition_strip.py`: foot skirt mound and rim
  lip along every wall line, in the wall's own foot / lip colour under ground lighting, ending in a drawn edge.
- Ground-side edge effects zeroed for recreations (`SilenceGroundSideWallEdgeEffects`).
- Edges2 wall 4 -> 3 m, warm grey-tan colours; Edges1 colours retuned to dark navy for the new path.

**Fixtures: 26 / 26.** `WallDihedralStaysUnderFifteenDegrees...` became `WallBlockStepsStayUnderFortyFiveDegrees...` (blocks step
on purpose, worst 39.5); two lean literals and `FaceLeanFollowsWallHeight` read the constant; the stacked-block fixture's filter
was wrong (uv1.x includes the two overlaps), it passes now.

**My look (`Tasks/Captures/WorldLook_Round35/`), not yet seen by the owner.** Edges2: all three asks are present for the first
time. Still short: the face is cleaner and flatter than the reference's painted rock; the lip's scallops repeat; the cave card
is the old placeholder; a strip's art restarts at tile seams. Edges1: same structure in navy, lip scallops too regular.

**Next:** owner verdict on Edges2 first. Then the face art (more painterly variation), seam-continuous strip coordinate,
RandomWorld / WideWorld rebuilt on the new generator, build-time re-measure (strips add a pass).

## Entry 34 (2026-11-29, round 36: owner's first verdict on the strips)

**Owner on round 35** (with `Tasks/References/Screenshot 2026-11-29 201032.png`, a low side view): "much closer to what I want";
"the lower part looks perfect"; ignore the cave. Three corrections: (1) the plateau top is not fleshed out to the walls (a floating
sheet from other camera angles); (2) grass "ever so slightly closer" to the rock edge; (3) the rock on top must be the SAME rock as
the wall, "grass, rock, grass going up to the wall and over the top", no lighter intermediary; colour differences from lighting only.

**Changed.** Top-row tuck 8 cm in / 4 cm down -> 3 cm / 1 cm, strip lift 3.5 -> 2 cm; lip width 0.33 H (0.55-1.4 m) -> 0.24 H
(0.45-1.0 m); lip paint removed from the wall path and the strip (both use the face colour; the head lights by its normal).
**Fixtures 26 / 26.** Captures `Tasks/Captures/WorldLook_Round36/` (normal close-up + low side view). **RULE G-7:** one rock foot
to top; the foot skirt is accepted as is; every wall change is also checked from a low side camera.

## Entry 35 (2026-11-29, round 37: the top rock becomes the wall mesh)

**Owner on round 36:** "make the cracks carry over the rim onto the top, also the top of the plateau still looks separate from the
walls of it, I can still see a seam at certain angles" (clarified: "a visible separation in the meshes"); "if we either can truly
connect it or make it fully unnoticeable we will be there perfectly".

**Changed.** The rim lip strip is deleted. `EmitRimCaps` continues every wall grid from its top row over the rim onto the top
(3 rows, the wall's own along coordinate); the wall shader mirrors the formation atlas about the rim (cracks cross it; cracks now
start at the rim in the atlas) and clips the cap's inner edge with the drawn edge art. The wall's top row sits on the rim 1.2 cm
above the top's edge instead of tucked under it. **Fixtures 26 / 26** (the tuck fixture now asserts the top row is never under
the top's edge and within 2 cm of it).

**My look (`Tasks/Captures/WorldLook_Round37/`):** from above the cracks run over the rim onto the top; from three low and side
cameras no gap or separate sheet shows at the rim. Not rebuilt on this: Edges1, Edges3, RandomWorld, WideWorld.
**RULE G-8:** the top rock is wall mesh; never a separate strip at the rim.

## Entry 36 (2026-11-29, round 38: OWNER ACCEPTS EDGES2; Edges1 and Edges3 rebuilt on the same generator)

**Owner on round 37:** "this looks beautiful!!", "I would call edge2 perfectly where I want it". Edges2 at round 37 (16b34a6e) is
the cliff standard. Asked for one rebuild of the other two scenes "to see if it captures it correctly". No code change this round.

**My look (`Tasks/Captures/WorldLook_Round38/`, top view + low side view each):**
- **Edges1: captures it.** One navy rock from the foot skirt up the face and over the rim, cracks cross the rim, the cap ends in the
  drawn edge under the snow, no gap from the low side camera. Scene-specific gaps only (no snow lying on the cap, flatter than the
  reference's painted columns).
- **Edges3: does not.** Its visible edge is the sand's 0.31 m step, and steps under 0.5 m get neither cap nor skirt, so it still
  shows the older ground-side band (blocky dark patches round the sand) and its low walls read as a grey kerb from the side. The
  1.35 m shelf walls do get the treatment but sit under water.

**Next (needs the owner's call):** a low-edge version of the same treatment for steps under 0.5 m (beach and shelf edges), then
RandomWorld / WideWorld rebuilt.

## Entry 37 (2026-11-29, round 39: low-edge version for Edges3)

**Owner:** "build the low-edge version for edges3, then lets start to really play with generation and the rest of what I want".
**Changed.** `RimCapWidthMetres`: steps under ~1 m get the rim cap with a wider, uneven width (0.44-1.2 m) from 0.12 m of step up;
Edges3's ground-side band is silenced like the other two; RainGrey rock darkened to wet grey. **Fixtures 26 / 26.**
**My look (`Tasks/Captures/WorldLook_Round39/`):** the sand now ends in a drawn edge on a rock band that rolls over the step, one
rock, connected from the low side camera; the blocky dark patches are gone. Short of the reference: its wet-rock zone at the
south is much wider than the band, the cap's edge ticks read as grass blades on sand, the shelf's art is unchanged.
**WideWorld on the accepted look (same round, `WideWorld_round39.png`):** the cliffs carry it (stacked tiers, skirt, cap with the
drawn edge). Everything else in that scene is the weak part and is generation, not cliff look: biome areas meet in a zigzag grid
edge, the pond shows a square water quad, the ramp is a bare wedge, low banks are thin brown rings, the river has no banks.
The owner wants to move on to generation; their direction for it is not given yet.

## Entry 38 (2026-11-29, rounds 40-42: ramps, ponds, rivers, ground edges in the generated scene; foot rule)

**Owner:** "fix ramps, ponds, rivers and ground edges first, then give me a prompt and I'll start a new session". Mid-round, on the
generated world: the wall foot "should be the same rock as the walls and then it transitions into the other ground"; "the foot
should just be the wall texture, no need to change that... or its brightness". **RULE G-9:** no foot colour, no darkening; the foot
mound and the wall's foot take the face colour and the face's own lighting.

**Changed (all in `WideWorldRecreationScene` + small generic pieces).**
- River: `TerrainRiverBankOutline` + a negative-height channel plateau, a profile that carves nothing, water 0.5 m below ground,
  channel narrower than the ribbon -> rock banks both sides. (Two failed tries first: channel wider than the ribbon left the water
  standing proud; the river's own carve makes a 4 m earth slope that no bank can stand on.)
- Pond: water body box covers the hollow. Ramp: run 2.5 x rise, lower ground's fill, foot mound on its sides (chain rule by feet).
- Ground edges: edge-tile lattice bent by world noise (`_GroundEdgeWarp`), boundary laid out in lobes; template area + river removed.
- Trap hit: `_GroundEdgeWarp` as a material property outside UnityPerMaterial drew every tile pink under Entities Graphics.
**Fixtures 26 / 26.** Captures `Tasks/Captures/WorldLook_Round42/` (wide, river banks, ramp, Edges2 after the foot rule).
**Open:** see `Spencer/Prompt_WorldGeneration_NextSteps.md` ("Known rough spots"). Edges1 and Edges3 not re-captured after G-9.

## Entry 39 (2026-11-29 night, unattended: generation moved into the real generators; plateau brush)

**Owner:** `Spencer/Prompt_WorldGeneration_NextSteps.md` (archived), then "get as far as you can into building out the gen tools", "commit
when it feels right", "feel free to remove old specs". No look change was made; the cliff standard was only checked.

**Built (commits f74e2791, dd97cafe).** Landform planner, river to the world's edge with a valley, rock-bank channels that follow
the river, plateau-owned top paint, water masks in hollows, scatter clearances, outline cache, plateau brush that makes objects.
Details and traps: `Memories/Code/Terrain.md`, "World generation".

**Decisions taken in place of an owner call.**
- Mesa tops are painted Forest (the palette's Stone is paving); lower plateaus keep the ground they were lifted out of.
- A road crosses the river on a level gap between two channels; no bridge or ford object.
- Ponds level their own ground through a flat area, so they work on any terrain.
- RandomWorld keeps the EdgeMock palette; no new palette was made.
- RandomWorld's scene and tiles (196 MB, regenerated) stay uncommitted, like the recreation tiles.

**My look (`Tasks/Captures/WorldGen_2026-11-29/`).** Rim zoom and low side view on a generated mesa: one rock from foot to over
the top, cracks cross the rim, no gap. River banks and pond rim carry the low-step cap. Short of the references: ramp sides,
the thin bank band, mountains in paving, old water art. Phase 2 gate rows W4 (holes, units on a ramp) and W5 (150 ms tile
build: 190-380 ms on wall tiles) are not met or not checked.

**Next:** owner answers in `Spencer/Prompt_WorldGeneration_Handoff_2026-11-29.md`, then MC-D11 handles, biomes, world canvas.
