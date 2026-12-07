# World Look + World Builder: autonomous run

Status 2026-12-05: CLOSED. Look accepted at round 37; open gates W4 and W5 carried to Verification/verify-world-look.md.

Written 2026-11-29 after Movable Cliffs look round 20. One Fable session runs this from start to finish with no owner
checkpoints. It supersedes the open waves of `MovableCliffs_System.md` (waves 4-5 and section 9) and inherits that
spec's settled decisions (MC-D1..D14) and its findings log (section 8: read the round 19 and 20 entries, nothing older).

**The order is absolute. Phase 1 (the look) must pass its gate before any tool, biome or generator work starts.**
The owner has said the same thing for twenty rounds: make it look like the examples. Everything else waits.

## 0. The references are the only target

All in `Assets/_Vault/Tasks/References/`. Open them before anything else and again at the start of every round.

| File | What it is | What to take from it |
|---|---|---|
| `Edges1.png` | Tall snowy cliff | Top fill -> flagstone slab band beside the rim -> rounded shoulder -> face -> foot |
| `Edges2.png` | Low forest outcrop + dirt bank | Mossy cap drooping over a thin chipped lip, blocky cracked face, cave, hatched bank |
| `Edges3.png` | Sand shore + rock shelves | Sand greys into a dark wet-rock margin, then the edge, then water |
| `sheet_edges3_groundGeometry.png` | Owner's yellow lines over Edges3 | **The real geometry.** Smooth lobed outlines. Everything ragged is texture inside them |
| `wide-world.jpg` | Wide shot of a generated world | **The end goal.** Stacked tiers, rock margins, scalloped inked rims, banks, shelves, biome regions |

"1 to 1" means the same structure, silhouettes, edge character, value order and painting technique, at thumbnail size
and at full size. The art itself must be original: authored by our generators and tools, never pixels copied or traced
from the screenshots, and no characters, creatures or props from the reference game. Characters, UI text, fire and
creatures in the references are out of scope and never count as a difference.

### What every reference boundary does (the recipe)

From the top surface outward, every plateau edge in every reference has the same five zones:

1. **Fill**: the top's own surface (snow dabs, moss, sand, grass).
2. **Rock margin**: a 1-3 m band of bare rock ON THE TOP SURFACE between the fill and the rim. Width wanders. The fill
   breaks up over it (dabs, tufts, tears), never a line, never a stripe of constant width. Edges1: cracked grey
   flagstone. Edges3: sand greys, then dark wet rock. `wide-world.jpg`: brown rock around every grass patch.
3. **Rim**: a soft rounded turnover with real radius. No knife edge, no separately coloured lip band, no dashed ink.
   The margin's rock and the fill's dabs carry over it.
4. **Face**: ONE calm mass of one hue with thin vertical ink cracks and columns. No horizontal strata, no stacked
   blocks, no chunky 3D relief. Top dabs thin out down the first ~40 %.
5. **Foot**: the lower ground's own paint climbs the bottom of the face (dabs, tufts, a talus scatter), with a contact
   shadow and a cast shadow on the lower ground. No skirt wedge, no stripe, no line.

Outlines are **smooth, lobed, organic curves** (the yellow lines). Never round or oval, never polylines, never notched.

## 1. What went wrong in rounds 1-20 (each is a rule now)

1. **Judged one scene.** Every round judges Edges1, Edges2 and Edges3 together. A pass on one is a fail.
2. **Invented the target.** No mock, no "look target" of our own. Ours is only ever shown beside its reference.
3. **Geometry did a texture's job.** Relief columns, chunks, bites, notches, skirts, straps and per-style wall shapes
   all tried to draw rock with mesh. Raggedness belongs in the ground shader's edge bands (the wall field) and the
   face atlas. One formation for all walls (MC-D14); never add shape parameters.
4. **Over-corrected outlines.** Round -> jagged and notched. The truth is smooth lobes. `TerrainOutlineDetailSettings
   .Shared` now has notches, juts and chunks off and `curveSmoothing01` 1. Do not turn them back on.
5. **Left out the rock margin.** The owner asked for it at least four times ("sand ends, turns to rock, then the rocky
   edge"; "the edges where the snowy top turns into the cliff side"). Zone 2 above is mandatory on every wall.
6. **Ignored the foot.** The foot band was anchored to the painted outline and drew under the leaning wall. Anything
   beside a wall reads the wall field (`_WallFieldTex`), never the splat SDF, never uv2/uv3.
7. **Harsh or noisy transitions.** Froth, noise cuts, dashed ink, cream and brown stripes of even width. One clean
   transition per boundary; subtract before adding.
8. **Wrong bevel, three ways.** Knife edge, then a pale lip band, then a shrunken shoulder. Full-size rounded shoulder
   carrying the top's paint.
9. **Tuned values back and forth.** Snow dab coverage went up and down for eight rounds while the structure was wrong.
   See the oscillation rule in section 4.
10. **Called it "marginal" on a metric.** A number never overrides the picture. A verifier's pass is a hypothesis.
11. **Could not see what was being judged.** Water hid the Edges3 geometry. If a thing cannot be seen, expose it first.
12. **Deferred art to the owner.** There is no owner in this run. When a generator hits its limit, author better art
    (section 5), do not write "needs painted art".
13. **Asked and waited.** No checkpoints, no questions. Decide, record the decision in the ledger, move on.

## 2. How the run is organised (observer of observers)

Three tiers. Context is the scarce resource; every rule here exists to keep the director small.

| Tier | Who | Model | Does | Never does |
|---|---|---|---|---|
| 0 Director | The pasted session | Fable | Holds this spec and the ledger; starts round leads; drives Unity (compile, rebuild, capture) through ONE scripted call per round; looks at ONE contact sheet per round; gives the verdict | Reads source files, writes code, tunes values, re-derives a lead's work |
| 1 Round lead | A fresh agent per round or per sub-spec | Sonnet | Reads the round brief and the named code ranges; cuts the work into worker tasks; spawns them; runs the compile gate; returns a report of 30 lines or fewer | Touches Unity MCP; runs more than one round; survives into the next round |
| 2 Worker / verifier | Spawned by a lead | Sonnet (Haiku for greps and inventories) | One or two named files per worker; one scene or one question per verifier | Spawns further agents; edits outside its named files |

- **A round lead is a new session.** It starts cold from a brief the director writes (section 4). It is never resumed:
  a capped or finished lead is replaced by a fresh one given only what remains.
- Phase 1 leads work on trunk (the look needs the one open Editor). Phases 3-5 leads are `spec-lead` agents run through
  `/worktree-run`, one per sub-spec, in parallel where the sub-spec marks `[parallel-safe]`.
- Only the director calls `mcp__UnityMCP__*`. The Editor is one serial resource.
- All of CLAUDE.md's delegation rules hold (two-file briefs, pasted snippets, gate before report, ledger lines).
- **Peers:** `ListAgents` before trunk work. A busy peer on main means work in a worktree and agree merges.

### The ledger (survives compaction)

`Assets/_Vault/Tasks/Plans/WorldLook_Run_Ledger.md`, appended by the director after every round, never rewritten:
phase, round number, commit, per-scene verdict per rubric row, the single biggest difference named per scene, every
parameter changed (name, old, new), every decision made in place of an owner call, what the next round does. After a
context summary the director re-reads this spec's sections 0-4 and the last three ledger entries, nothing else.

## 3. Phase 0: the harness (one lead, before any look work)

The director's cost per round today is about ten tool calls and four full-size images. Cut it to two calls and one
image. Tasks, each a worker brief:

- **H1 `round-lead` agent.** `.claude/agents/round-lead.md`: Sonnet, 60 turns, no Unity MCP, no worktree, may spawn
  `worker`, `verifier` and Haiku `Explore`; report of 30 lines or fewer at turn 50. Modelled on `spec-lead.md`.
- **H2 `LookRoundRunner`** in `Assets/_Scripts/Editor/Terrain/Recreations/`. One static call
  `LookRoundRunner.Start(int roundNumber, string scenes)` starts an `EditorApplication.update` state machine: for each
  scene open -> relayout -> rebuild and paint -> wait for live baking (poll until two consecutive captures are
  pixel-identical, 60 s cap) -> warm-up capture -> capture. Progress and result in `SessionState`. It must survive the
  MCP call returning early. Captures at 2000x1125 into `Tasks/Captures/WorldLook_RoundNN/`.
- **H3 `look_round_report.py`** in `Tools/terrain_edge_mock/`. Builds, per round: `contact.png` (one image, 2400 px wide:
  three rows of reference | ours | 50/50 overlay, plus the fixed zone crops under each), `crops/` (the fixed zones of
  H4 for reference and ours at equal scale) and `metrics.json` (per zone: mean luminance and hue ours vs reference,
  luminance spread, boundary profile step count via the existing `boundary_profile.py`, overlay offset via
  `recreation_compare.py`). The runner calls it when the last capture lands.
- **H4 Fixed zones.** `Tools/terrain_edge_mock/look_zones.json`: per scene, named rectangles in reference pixel space
  (2000x1125): `fill`, `margin`, `rim`, `face`, `foot`, `lower_ground`, plus `shore` and `shelf` for Edges3 and `bank`
  and `cap` for Edges2. Chosen once by a verifier looking at the references; never moved afterwards.
- **H5 Geometry overlays.** Extend `trace_owner_geometry.py` so each scene has an outline overlay: Edges3 from the
  yellow sheet (exists); Edges1 and Edges2 traced by a worker from the references in the same smooth style (plateau
  rim and foot lines only). The runner draws the scene's detailed outline projected onto the capture so silhouette
  error is a number (mean distance in pixels) and a picture.
- **H6 Wide-world scene.** `Assets/Scenes/EdgeRecreations/WideWorld.unity`: a generated (not traced) test world with the
  ingredients of `wide-world.jpg`: two stacked tiers, a low plateau, a river with banks, a sand shelf, a pond, two
  ground regions. Built by the existing generator and plateau objects. The runner captures it as scene 4 from a
  matching camera height. It joins the gate in Phase 2, but exists from Phase 0 so regressions show early.
- **H7 Focus.** The runner's caller pattern: one PowerShell call `Tools/devloop/unity_focus.ps1` then
  `unity_dialogs.ps1`; poll `SessionState` with one `execute_code`. No sleeps chained in the director.

Exit: one `LookRoundRunner.Start` call plus one poll yields `contact.png` + `metrics.json` for all scenes. Commit.

## 4. Phase 1: the look gate

### The round loop

1. **Director** runs the round (H2), reads `contact.png` and `metrics.json`. Nothing else.
2. **Director** spawns three `verifier`s in parallel, one per scene. Each reads that scene's reference, capture, zone
   crops and outline overlay, fills the rubric below row by row with PASS or FAIL plus the pixel evidence, and names
   the **three most obvious differences at thumbnail size** (downscale to 500 px first, then look). 25 lines each.
3. **Director** writes the verdict. A row passes only if the verifier AND the director's own look at the contact sheet
   agree. The director names the single biggest difference per scene. That, and only that, is the next round's work.
4. **Director** writes the round brief and spawns one round lead (or two in parallel when their files do not overlap).
   The brief contains: the biggest difference per scene in one sentence each, the rubric rows it must flip, the zone
   crop paths, the files and line ranges known to matter, the parameters that are frozen, and "structure before
   values".
5. **Lead** delivers code and art through workers, gate green, report. Director commits and pushes with explicit
   paths (`git diff --cached` first), appends the ledger, goes to 1.

### Rules of the loop

- **Order of attack inside a scene:** silhouette (outline overlay) -> rock margin -> rim -> foot -> face -> fill and
  value order -> water (Edges3) -> trees, props, dapple. Do not polish a later item while an earlier one fails.
- **Oscillation rule.** The ledger records every parameter change. A parameter moved in both directions is frozen at
  its current value; the fix must be structural (a different technique, texture or mask), never the same knob again.
- **Three-strike rule.** A rubric row that fails three rounds running triggers an escalation from section 5; the
  lead for that row is briefed to replace the technique, not adjust it.
- **Expose before judging.** Edges3 water stays at 0.75 m until its R1-R5 rows pass, then goes back to 1.6 m
  (`Edges3WaterBelowShelfMetres`, RainGrey painted step) and R8 is judged.
- **Global means global.** Any change to shared defaults (formation, outline detail, wall shader) is judged on all
  three scenes and WideWorld in the same round.
- **Budgets hold:** tile mesh build 150 ms (G2), wall field bake under 10 ms. A lead that breaks one fixes it in the
  same round.
- **Fixtures:** terrain EditMode group once per round, not per edit. A fixture that pins a look the references
  contradict is changed to pin the generator maths, not kept.

### The rubric (per scene; every row must pass)

| Row | Passes when |
|---|---|
| **R1 Silhouette** | Outline overlay mean error <= 12 px at 2000 px, and no run reads as a straight segment or a notch. Lobes match the reference's lobes |
| **R2 Rock margin** | A bare-rock band is visible on the top surface along the whole rim; width wanders between about 0.5 and 3 m; the fill breaks up over it; no constant-width stripe; its value sits between fill and face |
| **R3 Rim** | Rounded turnover; no line, no lip band of another colour, no pale or hatched strip; the top's paint carries over it |
| **R4 Face** | One calm mass; hue and mean luminance within 10 % of the reference zone; vertical ink cracks only; no horizontal bands; no facet reads as a separate plane |
| **R5 Foot** | The lower ground's paint climbs the face; talus or tufts present; contact shadow present; no skirt, wedge, stripe or hard line; boundary profile steps <= reference |
| **R6 Fills** | Each ground fill reads as the reference's surface at full size (dab clusters, frost rings, patchy olive, pebbled sand); zone luminance within 10 %, spread within 30 % |
| **R7 Value order** | Brightest to darkest zone order equals the reference's; grade and mood match (dark, cool, graded) |
| **R8 Scene specific** | Edges1: T-junction tier joins with no slot or seam; cast shadow on the lower ground. Edges2: mossy cap droops over a thin chipped lip, cave mouth framed, bank is a low hatched slope. Edges3: sand greys into dark wet rock inside one outline, shelf striations under water, thin foam line, no strap wall |
| **R9 Thumbnail** | A fresh verifier's three most obvious differences at 500 px are all out-of-scope items (characters, creatures, fire, text, exact prop placement) |

### The gate

Phase 1 is done when **all three scenes pass R1-R9 on two consecutive rounds** with no code change between them other
than the second round's rebuild (this catches capture luck: bake lag, cloud dapple, async shader compiles). Then: raise
nothing, tune nothing, commit, write the Phase 1 close entry in the ledger with the three final sheets.

There is no round limit. There is no "marginal". If the gate has not been met, Phase 2 has not started.

## 5. Escalations when a technique runs out

Use in this order when the three-strike rule fires. Each is a lead's whole round.

1. **Author the texture, do not generate it.** A worker writes the atlas as deliberate strokes (SVG or a PIL script
   placing hand-chosen polylines, plates, cracks and dabs with explicit coordinates), judged against the zone crop at
   equal scale before it goes near a shader. Noise is allowed for value wash only, never for shapes.
2. **More resolution where the camera looks.** Texel density of fills and atlases to at least 64 px per metre at the
   recreation camera; mip bias checked in a capture crop.
3. **Decal layer.** A sparse layer of authored marks (plate cracks, big dab clusters, tears) placed along the wall
   field's rim and foot lines, for what a tiling texture cannot do.
4. **Screen-anchored ink.** Ink lines drawn at constant pixel width with anti-aliasing (the current wall cracks are
   aliased one-pixel lines).
5. **Change the mask source.** If a boundary still reads hard, move its mask to the wall field with a wider soft
   ramp plus authored break-up, rather than noise thresholds.

## 6. Phase 2: the look holds in a generated world

Gate: `WideWorld` passes R2-R7 against `wide-world.jpg` (same rubric, rows read against that image), and:

- **W1** Every generated plateau top has the rock margin; every tier is stacked rock on rock with its shadow.
- **W2** Rivers and ponds have banks (low wall + margin), a sand shelf reads as Edges3.
- **W3** Generator output is plateau, ramp, road and water OBJECTS, editable and lockable (MC-D9), never baked bytes.
- **W4** `RandomWorld`, `CampLoop` and `TerrainWorld` rebuild with no holes (magenta check 0), no missing scripts, and
  units walk a ramp with zero pops (the wave 0 probe).
- **W5** Budgets: tile build 150 ms, one-tile rebuild under 1 s, Switch budgets in `TerrainBudgetCheck` green.

Two consecutive passing rounds, as in Phase 1. Look values move from the recreation code into `TerrainCliffStyle`,
`TerrainGradePreset` and palette assets so a biome can reference them (no look value left in
`EdgeRecreationScenes.cs` that the game needs).

## 7. Phases 3-5: tools and generation (only after Phase 2)

Each phase: the director has one round lead write the sub-spec into `Tasks/Plans/` in the house format for Sonnet
sessions (exact type and member names, per-task fixtures, `[parallel-safe]` markers), then runs it with
`/worktree-run`. Every open question is decided in the sub-spec and logged in the ledger; none is left for the owner.

**Phase 3 Plateau tools** (MovableCliffs wave 4, MC-D9, D11, D11a, D12, D13). Brush stroke creates or reshapes a
plateau OBJECT (footprint traced to control points on mouse-up, as a pure tested function); Scene-view handles to
move, raise, reshape and stack; ramp placement; ghost preview and partial rebuild; list + detail panel; lock toggle;
"regenerate this tile" that respects locks. Editor UI to `Docs/AnimationToolkit/EditorStyleGuide.md` (audit R01, R02,
R07, R12 at least), direct manipulation first, before and after captures of every affected tab judged by the
director. Gate: a scripted session builds the Edges3 layout from an empty tile using only the tools' public commands,
and the result passes Phase 1's R1 for Edges3.

**Phase 4 Biomes.** `TerrainBiome` asset as outlined in `MovableCliffs_System.md` section 9: palette + edge set, cliff
style and plateau rules, scatter and decal sets, structure recipes, grade preset, base height shape; borders blend
over a band. First set, from the owner's list: grassland, forest, deep forest with big plateaus, snow, beach, ocean,
badlands, mountains, farmland, flat city, trench war zone. Gate: each biome generates one tile that passes R2-R5 and
R7; a two-biome border tile shows a blended band, no tile-line seam.

**Phase 5 World canvas.** `TerrainWorldMap`: a grid of cells grown from the centre, one cell per 100 m tile, each
painted with a biome; roads, rivers, lakes and rail drawn as strokes across cells; nothing generated until
**Generate**, which turns cells into tile scenes and strokes into the existing road, water and feature objects; then
refine by moving and raising things; double-click a cell opens its tile. Grows out of the Tiles panel's Painter2D map.
Gate: a scripted session paints a 5x5 map with four biomes, a river, a lake and a road, generates it, and a wide
capture passes the Phase 2 rubric against `wide-world.jpg`; regenerate leaves locked objects untouched.

**Settled here (were open):** MC-Q2 pits stay. MC-Q3 units may drop off a low ledge and never off a tall cliff.
MC-Q4 grade preset moves to the biome in Phase 4. MC-Q5 shape by rule, dressing by wall-field bands and authored art.

## 8. Phase 6: close

- Retire this spec and `MovableCliffs_System.md` to `Tasks/Verification/` with `verify-world-look.md` (what an owner
  play pass should look at, with the final sheets).
- `Memories/Code/Terrain.md`, `Shaders.md`, `Editor.md`: the traps found. `Tasks/Roadmap.md`: milestone status.
- Final report to the owner: the final sheets, every decision taken in place of an owner call (from the ledger),
  what was not verified in play, and anything that still differs from the references by the director's own harsh look.

## 9. State at the start of this run (commit 0f5d6ceb)

- **Built in rounds 19-20:** per-tile wall field (`BakeWallFieldPixels`, `_WallFieldTex`, `SampleWallField`); formation
  scales shoulder 1, skirt 0, relief 0.25; ledge shade off; rim and foot dab spill that thins with depth; Edges1 slab
  band; smooth curved outlines; Edges3 retraced from the yellow sheet; Edges3 water lowered to 0.75 m.
- **Fails today (director's look):** Edges1 rim snow too bright and opaque, face lacks dense vertical ink, foot has no
  tuft fringe. Edges2 face is pale banded plaster, cap and lip wrong, never rebuilt on curved outlines. Edges3 sand
  margin is a hard dark band, needles ground leaks into the sand's east side, shelf tops are pale, water untuned.
  No scene has been checked against R9. RandomWorld, CampLoop and TerrainWorld have not been rebuilt on the new
  defaults.
- **Tools that exist:** `EdgeRecreationCapture` (`OpenRecreation`, `RebuildAndPaint`, `Capture`),
  `EdgeRecreationScenes.RelayoutOpenScene`, `_GroundEdgeDebugView`, `LookTuning*Scale`, `recreation_compare.py`,
  `boundary_profile.py`, `trace_owner_geometry.py`, the generators in `Tools/terrain_edge_mock/`.
- **Traps:** `Memories/Code/Terrain.md` (captures after a domain reload show only trees until `OpenRecreation` runs
  again; rebuilds outlast the MCP call; first capture after a shader edit is black; cloud dapple drifts measurements).
