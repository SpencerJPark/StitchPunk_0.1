---
title: Array Shapes Phase 1 — AS1 array recipes and AS2 cuts per slice (run spec)
created: 2026-12-15
area: run
status: "Running 2026-12-15, in parallel with the Open World Slice Phase 2 run. Two tracks: as1-arrays and as2-cuts."
---

# Array Shapes Phase 1 (run spec)

Design source: `Vault/Specs/ArrayShapes_System.md` (rev 3): §1 inventory, §2 decisions AS-D1–AS-D5, §3.1 (AS1) and §3.2
(AS2), §4 phase rows AS1 and AS2, §5 owner answers. Decisions are settled; do not re-ask them. AS0 (the Unity probe)
is the director's and is not part of this run; nothing here depends on it.

## 1. How the run works (read this first: it differs from the OWS runs)

- A second Claude session is the director of the Open World Slice run and **owns the Unity Editor and the stage
  worktree** for the whole of this run. This run must not disturb it.
- Two leads in parallel, each in its own worktree (`as1-arrays`, `as2-cuts`), spec path = this file. Workers are Sonnet.
- **No Unity at all:** no `mcp__UnityMCP__*`, and **no `worktree.py gate`** (the broker compiles on the stage, which
  the other session is using). The gate for every wave is the offline one:
  `python Tools/devloop/devloop.py gate DotsAnimationToolkit.Editor` (and `DotsAnimationToolkit.Authoring` /
  `DotsAnimationToolkit.Tests.EditMode` when touched), plus `python Tools/devloop/devloop.py lint`.
  Check the assembly names in the asmdefs before the first gate. Exit 2 / `GATE STALE` is not a pass: report it.
- EditMode fixtures: write them and gate them offline. They are run in Unity later, at integration, by the director.
- Editor UI captures (CLAUDE.md "Editor UI" rule) cannot be taken in this run. Build to
  `Documentation~/EditorStyleGuide.md` and list, in the report, every tab and state to capture at 873 × 475. The track is
  **code-complete, not done**, until those captures are judged.
- Leads set `worktree.py status <id> ready` when code-complete; nobody merges. Merging waits for the owner's word.

## 2. The seam

| Shared file | as1-arrays | as2-cuts |
|---|---|---|
| `Editor/TexturePacker/**`, new `Editor/TexturePacker/Arrays/**` | owns | never |
| `Editor/Flipbooks/FlipbookBaker.cs` (grid placement, `ApplyImportSettings`) | owns; may extract shared helpers | never |
| `Authoring/Assets/FlipbookAsset.cs` | owns: adds `Data` to `FlipbookReadMode` (AS-D3), nothing renamed | **read only**: slice names = `frames[i].name` by `frames[i].index` |
| `Editor/Cutouts/**` | never | owns |
| `Editor/SheetAssemblies/**` | never | read only (part picker is AS3; just keep `slice/cut` addressable) |
| `Tests/EditMode/` | new files `TextureArrayRecipe*Tests.cs` | new files `CutoutSliceCuts*Tests.cs` |
| `Documentation~/texture-packer.md`, `flipbooks.md` | owns | never |
| `Documentation~/cutouts.md` | never | owns |
| `Vault/Code/AnimationToolkit.md`, `Vault/Code/Gotchas.md` | append a new section at the end only | same |
| `CHANGELOG.md`, `package.json`, `Documentation~/index.md`, conformance pins | **never** (stay with the stage; one integration commit) | never |
| `Vault/Specs/ArrayShapes_System.md` §6 build log | never: the parent session writes it | never |

The package is `Packages/com.dotsanimationtoolkit/`; all paths above are relative to it except `Vault/`.

## 3a. Track as1-arrays — array recipes in the Texture Packer (spec §3.1, AS-D1–D4)

1. `TextureArrayRecipeAsset` (new ScriptableObject; `TexturePackRecipeAsset` untouched): array settings (resolution,
   profile = `FlipbookReadMode` incl. new `Data`, colour space, compression, mips, filter, wrap, output path) and an
   ordered `List<TextureArraySliceRecipe { stableId, name, PackChannel[4], sourceLayouts }>`. Profile drives defaults:
   Colour = sRGB + compressed; DistanceField* and Data = linear + **uncompressed** (AS-D3).
2. Texture Packer sidebar gets a third mode **`Images | Recipes | Arrays`**. Arrays mode: sidebar lists array recipes
   (create / rename / delete in place like the other catalogs); a middle **slice list** column (thumbnail, name, drag to
   reorder, rename in place, delete, duplicate); the existing graph canvas edits the **selected slice's** four channels
   exactly as a single recipe today. Dropping several images on the slice list makes one slice per image, RGBA straight.
3. Bake: compose each slice with `TexturePackMath.ComposePixels` (per-slice distance field when the profile asks, cells
   1×1), stack into the grid PNG with `FlipbookBaker`'s placement, rewrite in place (GUID kept), **write the importer's
   array settings (rows, columns, colour space, compression, mips) on every bake**, write or refresh
   `<Array>_Flipbook.asset` beside it with slice names (in order, `index` = position) and `readMode`.
4. Names (AS-D4): slice names unique within the recipe; empty or duplicate name = validation error shown in the UI and
   refusing the bake, never a silent default. Only Save writes the recipe; Bake writes the texture.
5. EditMode tests (real logic only): compose of a packed slice; stack order after reorder; rename keeps the flipbook in
   step; the importer settings follow the slice count; validation rejects duplicate/empty names.
6. Docs: `texture-packer.md` gets an Arrays section; `flipbooks.md` notes the `Data` read mode and that a recipe-made
   array's flipbook asset is written by the packer.

Done when (offline): gates green; tests written; a report naming the captures to take (Arrays mode empty, with 3 slices,
slice selected in the graph, validation error).

## 3b. Track as2-cuts — many named cuts per slice (spec §3.2, AS-D4, AS-D5, AS-Q3)

1. `CutoutAsset` over an array gets a mode **Union** (today, default, byte-for-byte unchanged behaviour and data) or
   **Cuts**, and a stored list of cuts `{ stableId, name, sliceName, kind (Outline | Hull), outlinePixels, pivot,
   vertexBudget }`, addressed as `slice/cut`. Old assets load as Union with an empty list.
2. Cutouts tab, array source: a **slice strip** of thumbnails (selects the slice shown on the canvas), and the Union / Cuts
   switch. In Cuts mode:
   - **Find islands** runs `CutoutIslandFinder` on the selected slice or on every slice (same join distance and alpha
     threshold as `CutoutSheetBatchWriter`), one cut per island, traced **Outline** by default (AS-Q3), auto-named
     (`<slice>_<n>`), replacing only previous auto cuts of that slice.
   - **Draw** on the canvas: click points to close a polygon, or drag a rectangle (a 4-point cut). Direct manipulation
     on the canvas first, inspector second (CLAUDE.md).
   - Per cut: rename in place, split (by a drawn line, or along the island finder on its area), merge two cuts,
     vertex count, Outline / Hull.
   - Per cut "Save mesh" through the GUID-stable `CutoutMeshWriter` path.
3. Names (AS-D4): cut names unique within a slice; a cut whose `sliceName` no longer exists in the flipbook is a visible
   validation error, never index 0. Reordering slices in AS1 must not break cuts (they key by slice **name**).
4. A small public lookup for later phases: resolve `slice/cut` → the cut's outline and slice index, so AS3's part picker
   needs no new parsing.
5. EditMode tests: island find on one slice makes N named cuts; Union mode output unchanged for an old asset; split and
   merge keep point order valid; a renamed/missing slice reports instead of resolving to 0.
6. Docs: `cutouts.md` gets a "Cuts per slice" section.

Done when (offline): gates green; tests written; a report naming the captures to take (slice strip, Union vs Cuts,
after Find islands on a 5-part slice, drawing a cut, a validation error).

## 4. Rules for both leads

- Read `.claude/agents/spec-lead.md` semantics as pasted in your brief; CLAUDE.md's brief checklist for every worker;
  `Vault/Code/RULES.md`; the `Vault/Code/AnimationToolkit.md` sections on the Texture Packer (A81, A114), catalog
  columns (A82), "Never rebuild a pane from a value-changed callback", and the style layer (A104).
- Commits with explicit paths, never `git add -A`. One commit per wave at least.
- Report (≤ 30 lines): commits, offline gate and lint verdicts, what is unverified, the capture list, and a
  **"how to see it" line per item** for the director at integration.
