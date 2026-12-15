---
title: Array Shapes Phase 2 — AS3 3D assemblies and AS4 fuse + shape sets (run spec)
created: 2026-12-15
area: run
status: "Running 2026-12-15 beside the Open World Slice run. Two tracks: as3-assemblies and as4-shapesets."
---

# Array Shapes Phase 2 (run spec)

Design source: `Vault/Specs/ArrayShapes_System.md`: §2 (AS-D6–AS-D10), §3.3 (AS3), §3.4 (AS4), §3.6 (part ids),
§4 rows AS3 and AS4, §5 owner answers (including the AS2 follow-ups). Decisions are settled; do not re-ask them.
AS1 and AS2 are merged (toolkit 0.78.1): array recipes, and named cuts per slice with several shapes per cut.

## 1. How the run works (same as Phase 1)

- Another Claude session directs the Open World Slice run and **owns the Unity Editor and the stage** for the whole
  run. No `mcp__UnityMCP__*`, no `worktree.py gate`, never touch the stage checkout except to read and to junction its
  `Library`.
- Gate every wave offline: junction `Library`, `touch -d 2020-01-01` the worktree's asmdefs,
  `python Tools/devloop/devloop.py gate com.dotsanimationtoolkit`, `python Tools/devloop/devloop.py lint <changed .cs>`
  (lint without paths skips untracked files), remove the junction with `cmd /c rmdir`. Exit 2 / STALE is not a pass.
- Write a `.meta` beside every new file (`fileFormatVersion: 2` + a fresh 32-hex `guid`) so the stage never has to.
- EditMode fixtures are written and gated offline; the director runs them at integration. UI captures are listed, not
  taken: a track is **code-complete, not done**, until its captures are judged.
- Leads set `worktree.py status <id> ready` when code-complete. Nobody merges; the parent session merges.

## 2. The contract (already committed: `ea2d5380`, both branches start from it)

Wave 0 was written by the parent session. Both tracks build on it and **neither changes its signatures**; a needed
change goes in the report instead.

- `SheetAssemblyPose` (Editor/SheetAssemblies/SheetAssemblyAsset.cs): new `forward`, `pitchDegrees`, `yawDegrees`
  (zero on old assets), `HasThreeDimensionalPose`, `PieceToAssemblyMatrix(bool mirroredFacing)`. Assembly space:
  posed units, y up, **−z toward the viewer**, so draw-order `depth` (lower = nearer) and `forward` (higher = nearer)
  share z. Euler order roll → pitch → yaw (`Quaternion.Euler(pitch, yaw, roll)`); a mirrored facing mirrors x.
- `SheetAssemblyPart.cutAddress` (`slice/cut` on the part's `cutout`, Cuts mode) and `UsesCut`. Empty = today's part.
- `SheetAssemblyPieceGeometry.BuildPosedPieces(assembly, facingIndex, pieces, problems)` → `SheetAssemblyPosedPiece`
  per part, in part order: piece-space positions (pivot at the origin, one unit = the whole slice), slice UVs,
  front-facing triangles (Unity clockwise, mirrors handled), `array`, `sliceIndex`, `pieceToAssembly`,
  `AssemblyPosition(i)`, `AssemblyNormal`. A cut part uses the cut's pivot and every shape of the cut; a sheet part
  pivots at the slice centre and uses the union trim or the whole square. **AS3 draws these; AS4 fuses these**, so what
  is posed is what is fused.
- `SheetAssemblyFuseHook.FuseRequested` (`Action<SheetAssemblyAsset, int facingIndex>`): AS3's inspector button raises
  it (hidden while null); AS4 registers it from an `[InitializeOnLoad]` constructor.
- Tests: `Tests/EditMode/SheetAssemblyPieceGeometryTests.cs`.

## 3. The seam

| File | as3-assemblies | as4-shapesets |
|---|---|---|
| `Editor/SheetAssemblies/**` (canvas, inspector, list, preview bar, host) | owns | read only |
| The §2 contract files | read only (report needed changes) | read only |
| New `Editor/SheetAssemblies/ThreeD/**` (viewport, handles, picking) | owns | never |
| `Editor/Cutouts/**` | read only (`CutoutCutLookupApi.ListAddresses`, `TryResolve`) | may add **one** "Add to shape set…" action to `CutoutCutsCard.cs` / the controller |
| New `Authoring/Assets/ShapeSetAsset.cs`, new `Editor/ShapeSets/**` | never | owns |
| `Tests/EditMode/` | new `SheetAssembly3D*Tests.cs` | new `ShapeSet*Tests.cs` |
| `Documentation~/` | new section in the assemblies doc (find it: `grep -l "Assemblies" Documentation~/*.md`) | new `shape-sets.md` |
| `Vault/Code/AnimationToolkit.md`, `Gotchas.md` | append a section at the end | same (the parent resolves the append conflict) |
| `CHANGELOG.md`, `package.json`, `Documentation~/index.md`, conformance pins | never | never |

## 4a. Track as3-assemblies — parts from cuts, 3D pose, 2D | 3D toggle (spec §3.3)

1. **Parts become cuts.** The part picker offers the cuts of a cutout in Cuts mode (`CutoutCutLookupApi.ListAddresses`)
   besides today's flipbook / union cutout. Choosing one sets `part.cutout` + `part.cutAddress` and the part's flipbook
   from the cutout's source, so validation and the 2D canvas keep working. A cut that no longer resolves is a visible
   part problem (`FindFirstProblem`), never slice 0. The 2D canvas draws a cut part with the cut's trim and pivot (use
   `SheetAssemblyPieceGeometry` for the shape so 2D and 3D agree).
2. **Pose fields.** The inspector shows forward, pitch and yaw in 3D mode (2D mode keeps today's x, y, roll, draw
   order). Old assemblies open unchanged in 2D.
3. **2D | 3D toggle** in the canvas header (a segmented control like the other tabs'), showing the same view.
4. **The 3D viewport:** the Clip Editor's orbit camera rig (`ClipEditorWindow.CameraNavigation.cs`; read the
   `Vault/Code/AnimationToolkit.md` sections "The viewport camera is an orbit rig", "A cover pane that owns a
   PreviewRenderUtility must be disposed by the host", "Never write GUIUtility.hotControl from the preview tick"). Each
   piece drawn as a mesh built from `BuildPosedPieces`, textured with its slice (a small editor-only preview material/
   shader for Texture2DArray slices is fine; check the existing preview shaders first). A ground grid and a 1-unit
   reference.
5. **Handles:** move (3 axes) and rotate (3 rings) on the selected piece, snapping to a grid step and 15°, Ctrl to
   disable snapping. Pieces are picked by clicking them in the viewport. **No `Handles.` / `OnGUI` in the package Editor
   folder** (lint rule): draw handles yourself (GL / mesh into the preview, or UI Toolkit elements over it) and hit-test
   in screen space.
6. **Fuse button** on the inspector: "Fuse into shape set…", raises `SheetAssemblyFuseHook.FuseRequested(assembly,
   facingIndex)`, hidden while the hook is null.
7. Tests (real logic only): pose round-trip (a 1-facing assembly of 6 cuts posed in 3D saves and reopens identical);
   old assembly has zero 3D fields; snapping math; screen-space picking of the nearest piece; cut part with a missing
   slice reports a problem.
8. Undo for every pose edit, like the 2D canvas. UI to `EditorStyleGuide.md` (R01–R22). Direct manipulation in the
   viewport first, inspector second.

Captures to list: 2D mode unchanged; 3D mode with 6 posed cuts; move handle; rotate handle; a cut part in the picker;
a part problem.

## 4b. Track as4-shapesets — fuse into shape sets (spec §3.4, AS-D7–AS-D10, §3.6)

1. **`ShapeSetAsset`** in `Authoring/Assets/` (the AS5 baker needs it; it may not name Editor types, so sources are
   `UnityEngine.Object` + facing index or cut address). Holds: source array, triangle budget T (auto = the largest
   shape, or owner-set), per shape `{ stableId, name, source, facing or cut address, corners (position, uv, slice
   index, normal, part id) , bounds }`, and the baked outputs: template mesh, shape table texture, union bounds, and
   the table layout numbers AS5 needs (width, rows per shape, texels per corner).
2. **Fuse** (Editor/ShapeSets/): from `SheetAssemblyPieceGeometry.BuildPosedPieces`, one fused triangle list per
   assembly view, ordered by part (AS-D8, so blends morph piece to piece). Part id = part index. Every piece must use
   the set's array; another array is a refusal with a reason. Re-fusing a view updates its shape in place (same name,
   same stableId).
3. **Standalone cut shapes:** a single `slice/cut` becomes a one-piece shape (flat, pivot at the cut's pivot). One
   action in the Cutouts tab, "Add to shape set…" (see §3).
4. **Bake:** pad every shape to T with **zero-area triangles** (all three corners on one point; pick the shape's bounds
   centre and say so); template mesh = 3T unshared vertices, index list 0..3T−1, **UV1.x = corner index**, rest
   positions = shape 0, `bounds` = union of every shape (AS-D10); shape table = RGBAFloat, linear, point, no mips, no
   compression, 3 texels per corner (0: position xyz + part id, 1: uv xy + slice index, 2: normal xyz), rows in the VAT
   layout with shape = frame (read `Shaders/Includes/ToolkitVat.hlsl` for `ToolkitVatTexelUV` / rows per frame and
   match it exactly). Template mesh and table are written GUID-stable (rewrite in place, like the packer).
5. **UI:** a UI Toolkit inspector for `ShapeSetAsset` (`CreateInspectorGUI`, no IMGUI): shapes listed with triangle
   count against T (the shape driving T marked), rename, remove, reorder, T field, Bake, and a **preview**: a shape
   dropdown A, a dropdown B and a blend slider, rendered with `PreviewRenderUtility` into an image, the blend done on
   the CPU by lerping corner positions (texture switches at halfway, AS-Q2) so no AS5 shader is needed. Register
   `SheetAssemblyFuseHook.FuseRequested` to a small "pick or create a shape set, name the shape" popup.
6. Tests: padded triangles have zero area; table round-trips (write then read back every corner); two assemblies with
   different cuts and piece counts fuse into one set with one T; triangle order follows part order; a piece on another
   array is refused; union bounds contain every shape.

Captures to list: the shape set inspector with 3 shapes (budget row), the preview mid-blend, the fuse popup, the
Cutouts "Add to shape set…" action.

## 5. Rules for both leads

- Read `CLAUDE.md`, `Vault/Code/RULES.md`, the `Vault/Code/AnimationToolkit.md` sections named above plus the
  style layer (A104) and catalog columns (A82). No `var`, no single-letter names, explicit types, verbose names,
  comments only for a why. No `AssetDatabase.SaveAssets` calls in code paths run on load.
- Delegate edits to Sonnet workers (`general-purpose`, `model: "sonnet"`), two named files each, line ranges and
  contract snippets pasted in the brief, offline gate before reporting, 40-turn budget, 30-line report. Commit each
  wave with explicit paths, never `git add -A`.
- Report (≤ 30 lines): commits, gate and lint verdicts, what is unverified, the capture list, a "how to see it" line
  per item, any contract change you needed, and owner questions (batched; decide sensibly and note it).
