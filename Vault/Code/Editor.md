---
tags: [memory, code, editor, tooling]
related: "[[RULES]], [[Shaders]], [[Data]], [[Systems_Animation]]"
---

# _Scripts/Editor — Editor Tooling

`Assets/_Scripts/Editor/` compiles into **`StitchPunk.Editor`**, except `Editor/Terrain/`, which is its own
**`StitchPunk.Editor.Terrain`** (split 2026-12-12: same references, no dependency either way, so terrain
tooling edits recompile only that assembly). Keep it that way: terrain tools must not call into the rest of
Editor, and the rest must not call terrain. `StitchPunk.Tests` references both by GUID. A new top-level
Editor feature with as much code as Terrain gets its own asmdef the same way (and a row in
`Tools/devloop/devloop_tools/packages.py` so the gate knows it).

The asmdef does **not** restrict platforms, so **every file here must be wrapped in
`#if UNITY_EDITOR … #endif`**. Forgetting the guard breaks player builds with
"UnityEditor does not exist in the current context".

The project's hard rules ([[RULES]]) apply to Editor code too: **no `var`**, no
single-character names, explicit types everywhere.

---

## Inventory

| Path | What it is |
|---|---|
| _(Texture Channel Packer)_ | **Moved into the toolkit 2026-09-10 (Amendment A81)** — now the DOTS Animator's **Texture Packer** tab, `Packages/com.dotsanimationtoolkit/Editor/TexturePacker/`; see the package's `Documentation~/texture-packer.md`. Nothing game-side remains. |
| `DirectionSetContext/UnitDirectionSetContextProvider.cs` | The game's half of the toolkit's direction-set context seam (`DirectionSetsPanel_System.md` §4, 2026-08-29). `[InitializeOnLoad]` registers it with `DirectionSetsPanel.SetContextProvider`; it flattens every `UnitSO`'s idle/moving/stance/action mappings into `"<Unit> · <state>"` entries carrying the set, plus the rig **and clip set** resolved from the prefab's `ActorAuthoring` (first set, warning when there are several), and the unit's `animationDirections`. **The direction-set authoring tool itself is no longer game-side** — it is a tab of the toolkit's Clip Editor. |
| `DialogueEditor/` | `DialogueSequenceEditorWindow` (GraphView node editor for `DialogueSequenceSO`) + `DialogueSequenceSOEditor`. |
| `AnimationEditor/` | Hybrid preview-scene animation tooling: `AnimationClipEditorWindow`, `AnimationPreviewController(+Editor)`, `EditorAnimationSystem`, `EditorApplyAnimatedPoseSystem`, `AnimationClipUtilities`. |
| `NarrativeEditor/` | `NarrativeEventSOEditor` custom inspector. |
| `TextureArrayBuilder.cs` + `TextureArrayConfig.cs` | Builds `Texture2DArray` assets from a folder of slices (body-part texture arrays). |
| `PainterlyMaskGenerator.cs` | Procedurally generates the painterly stroke mask. |
| `PainterlyGradientLUTGenerator.cs` | Bakes the 64×64 gradient-map palette atlas (see [[Shaders]]). |
| `ColorRampGenerator.cs` | `ColorRampSO` inspector (live gradient preview + **Bake Ramp Texture**) and **Stitch Punk ▸ Bake All Color Ramps** → `Assets/Textures/ColorRamps/T_Ramp_<name>.png`. These 1D ramps are what `PainterlyShader` remaps `_MainTex` luminance through (inverted: light → ramp start). Bakes overwrite in place so texture GUIDs survive; **renaming the SO mints a new texture**. See [[Shaders]]. Replaced `RampShaderGUI.cs`, deleted 2026-07-28 — it baked a non-asset `Texture2D` that could never serialize. |
| `Terrain/` | Ground tile tooling (`Archive/Specs/TerrainTiles_System.md`). `TerrainSplatCodec` (mask PNG I/O + SDF encode, ported because `PaintedGround`'s Editor lives in `Assembly-CSharp-Editor`, which asmdefs cannot reference), `TerrainTileAssets` (paths + material wiring), `TerrainTileCreator` (`Stitch Punk ▸ Terrain ▸ Create Tile… / Adopt Selected Ground As Tile`). The mask PNG is the source of truth; the `_SDF` PNG is derived. |
| `Terrain/` (P1-P2, see `Terrain.md`) | `TerrainMeshBuilder`, `TerrainHeightBrush` (pure), `TerrainTileBuilder` (mesh + MeshCollider sub-asset of the tile data), `Brushes/TerrainBrushOverlay` (Scene-view ray march + `Stitch Punk ▸ Terrain ▸ Brush` menu), `Brushes/TerrainHeightSculptor` (stroke → brush → mesh). `TerrainCompositor`, `Brushes/TerrainPaintBrush` (P3), `TerrainScatterPlanner`/`TerrainTileSampler`/`TerrainDecalScatterer`/`TerrainScatterGenerator` (P6-P7), `Water/` (P5b: `TerrainRiverBuilder`, `TerrainWaterBodyBuilder`, `TerrainWaterBaker`), `Roads/` (P5: `TerrainRoadRasterizer`, `TerrainRoadBaker`), `Window/` (P4 + Generate, Roads, Water, Decal and Scatter panels: `TerrainEditorWindow`, `TerrainToolPanel` base, Tiles/Paint/Height panels, `TerrainEditor.uss`). Tile assets now live in `Assets/Terrain/Tiles/Tile_x_z/`. |
| `Terrain/` (Terrain Workbench, 2026-12-05, see `Terrain.md`) | `Art/` (art contract: `TerrainArtSlot` slot table, `TerrainArtValidator`, `TerrainArtTemplateWriter`, `TerrainArtImportPostprocessor`, `TerrainBakeSet` + `TerrainBakeSetBaker`, `TerrainPaletteGroundArray`, `TerrainArtSlotField`, `TerrainBakeSetRow`, `TerrainArtPreviewWindow`). `Window/` Look tab (`TerrainLookPanel`, `TerrainLookPalettePicker`, `TerrainLookHealthStrip`, `TerrainLookPlantDetail`, `TerrainLookWindDetail`, `TerrainLookBiomeDetail` and siblings) with `TerrainLookApplier` beside the window folder; `TerrainUiLists` (flat list rows shared by the panels); world canvas (`TerrainTilesPanel`, `TerrainWorldCanvasElement`, `TerrainWorldCanvasActions`, `TerrainWorldMapLogic`); `TerrainRailCard` (Roads tab Rail mode); `TerrainEditorCapture`. |
| `ItemSOEditor.cs`, `BehaviorSOEditor.cs` | Custom inspectors for the SO data assets. |
| `SearchableEnumDrawer.cs` | `PropertyDrawer` giving long enums a searchable popup. |
| `ShowWhenDrawer.cs` | `PropertyDrawer` for `[ShowWhen("siblingBool", shownWhen)]` (`Data/Attributes/ShowWhenAttribute.cs`) — hides the field entirely unless a SIBLING bool matches; works in nested classes/list elements. Used by `PaletteSlot` (min/max only when `useFullRange` off) and `ColorVariation` (`alternative` only when `hasAlternative` on). |

---

## Pattern: feeding host data into a toolkit tool without coupling the package

`PackagingConformanceTests` (d) forbids any `com.dotsanimationtoolkit` file from naming `StitchPunk`
or a host `Assets/` folder, so a toolkit panel can never reference a game type. Two shapes have been
used for the seam, and the second replaced the first:

- **Event-shaped (retired 2026-08-29).** The package exposed `public static event System.Action
  OnDirectionSetsButtonClicked` and a `ToolbarButton` that only showed when it had a subscriber; the
  host opened its own window from the click. Gone with `DirectionSetEditorWindow`.
- **Data-shaped (current).** The package declares an interface —
  `IDirectionSetContextProvider` + `DirectionSetContextEntry { label, set, previewRig,
  actorDirections }` — and the host registers an implementation via
  `DirectionSetsPanel.SetContextProvider`. The tool stays *in* the toolkit and works standalone
  (no provider = the dropdown hides); the host supplies only pre-labelled strings and toolkit
  assets. Prefer this shape: it keeps the sellable tool sellable instead of making the package a
  launcher for a game-side one.

The panel it feeds is a **tab** of the Clip Editor, not a toggled cover pane — since 2026-08-29 the
toolkit's top bar is four exclusive tabs and `SetActiveTab` is their only writer. If a host ever
needs to open one, the entry points are `ClipEditorWindow.FocusClipEditing` /
`FocusVatBakeSettings` / `FocusDirectionSetsTab(asset)`; do not reach for a `Show…Tab` method.

**Whichever shape, the host's registration must sit in a `static` constructor decorated with
`[InitializeOnLoad]`.** A bare `static` ctor only runs the first time something touches the type,
and nothing ever touches a registration class — so without the attribute the hook silently never
happens on a fresh domain load (found 2026-08-29: the old toolbar button was missing entirely until
the window was opened by hand once). Do not drop the attribute.

## Pattern: GraphView node windows

Two node editors use `UnityEditor.Experimental.GraphView` — `DialogueSequenceEditorWindow`
here, and the toolkit's `TexturePackerGraphView` (`Packages/com.dotsanimationtoolkit/Editor/TexturePacker/`,
hosted in a panel rather than a window). The shared skeleton:

- `EditorWindow.CreateGUI()` builds a `Toolbar` (from `UnityEditor.UIElements`) plus a
  `GraphView` with `flexGrow = 1`.
- The `GraphView` subclass wires `SetupZoom` + `ContentDragger` + `SelectionDragger` +
  `RectangleSelector`, inserts a `GridBackground` at index 0, and sets
  `graphViewChanged = OnGraphViewChanged`.
- Ports come from `node.InstantiatePort(Orientation.Horizontal, direction, capacity, type)`.
  **Always fully qualify `UnityEditor.Experimental.GraphView.Direction`** — it collides
  with other `Direction` types in scope.
- `GetCompatiblePorts` must reject same-node and same-direction ports, or GraphView
  offers self-connections.

### Gotchas learned here

- **`Port.Capacity.Single` does not enforce itself.** Connecting a second edge to a
  single-capacity input silently leaves both attached. Tear the old edge down inside
  `graphViewChanged` (`edge.output.Disconnect(edge)`, `edge.input.Disconnect(edge)`,
  `RemoveElement(edge)`) before the new one lands.
- **`RemoveElement(edge)` does not disconnect its ports.** Any node that outlives the
  removal keeps reporting `port.connected == true`. Disconnect both ends explicitly.
- **`port.connected` is stale inside `graphViewChanged`** — the removals have not been
  applied yet. Re-read it one frame later via `schedule.Execute(…).ExecuteLater(0)`.
- Make a node undeletable with `capabilities &= ~(Capabilities.Deletable | Capabilities.Copiable)`.

---

## Pattern: reading source texture pixels

The toolkit's `TexturePackBaker.DecodeSource` (`Packages/com.dotsanimationtoolkit/Editor/TexturePacker/`)
is the reference implementation. Two tiers:

1. **Byte-exact (preferred):** `File.ReadAllBytes(path)` → `Texture2D.LoadImage(bytes)`.
   Bypasses the importer entirely, so sources need **no** Read/Write-enabled,
   uncompressed, or linear import settings — and the bytes are exactly what was painted.
   Only decodes **PNG and JPG**.
2. **Blit fallback:** `Graphics.Blit` the imported texture into a temporary
   `RenderTexture` (`RenderTextureReadWrite.Linear`) → `ReadPixels` → `GetPixels32`.
   Reads any displayable texture (TGA/PSD/EXR), but the values have passed through the
   importer, so an sRGB-flagged source comes back colour-converted. Logs a warning.

## Pattern: writing a texture asset in place

`File.WriteAllBytes(absolutePath, texture.EncodeToPNG())` then
`AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate)`.
Overwriting the file **preserves the texture's GUID**, so every material reference and
import setting survives a re-bake. Only stamp `TextureImporter` settings when the file
did not exist beforehand — a repack must never silently undo the user's import config.

---

## Texture Channel Packer — moved to the toolkit (2026-09-10, Amendment A81)

The packer is now a tab of the DOTS Animator: `Packages/com.dotsanimationtoolkit/Editor/TexturePacker/`,
documented in the package's `Documentation~/texture-packer.md`. The game-side folder, its
`Window ▸ Stitch Punk ▸ Texture Channel Packer` entry and `TexturePackRecipeSO` are gone (no recipe
asset ever existed in `Assets/`, so nothing needed migrating).

---

## Pattern: capturing an editor tab from a session

`TerrainEditorCapture.CaptureTabs(string folder, Vector2 windowSize, int[] panelIndices)` (`Terrain/Window/TerrainEditorCapture.cs`) opens the Terrain Editor at the given size and writes one PNG per panel index. Default folder is `Library/TerrainEditorCaptures`; the no-argument entry captures all 12 tabs.
To capture a state that needs a selected row (a list row, a plant, a layer), select it first through reflection from `execute_code`: get the panel, call its private `SelectRow(int)` (`TerrainLookPanel.SelectRow`) with `BindingFlags.NonPublic | BindingFlags.Instance`, then capture in a separate call. `execute_code` with `NonPublic` needs `safety_checks: false`, or it returns `success: false` with null data and nothing runs.
Recipe for repaint count and DPI scale: `Code/AnimationToolkit.md`, "A session CAN see the editor UI".


## Part sheets: `ContentAuthoring/PartSheetBuilder.cs` (2026-12-07)

Builds a `PartSheetSet` (table sub-asset, unit-quad mesh, material) from posed quads. Phase 1 reads one view from
`Prefabs/Units/Visuals/MaleHead.prefab` and puts the result on `MaleCitizen`'s `BaseHead`. It also rebuilds the
eye and mouth meshes, which stay separate entities until slot frame tracks (A116). Owner fields on a slot that
already exists are kept across a rebuild; drawings and states per variant are re-read from the sheet's flipbook
layout every time. `Build` refuses to write when `PartSheetSet.FindFirstProblem` returns a message.
`SeedMaleHeadSheetLayouts` wrote the eight sheet layouts once and skips a sheet that has one.

## Part sheets: `ContentAuthoring/PartSheetAssemblyHost.cs` (2026-12-07)

**0.74.0 addition:** `PreviewOptions` gives Skin / Hair swatches and a Zombie switch; the palettes are loaded by path because their `paletteType` fields do not match their names (Blood is typed Hair, HairColors is typed Shirts). A part's `unshaded` and `castsNoShadow` become the slot's `lit` and `castsNoShadow` (table row 1, third channel).

The game's side of the toolkit's sheet assemblies: `FillSetFromAssembly` (assembly to `PartSheetSet`),
`RenderPreview` (in-memory set, table, mesh and material drawn by a hidden camera), `Build` (names from the
assembly name minus `_SheetAssembly`). Sheet kind is kept from the existing set or guessed from the texture name
("HairSdf" switch, "Sdf" recolour, else colour). The preview object must not sit on layer 31: this project's
URP renderer draws nothing there. Once a head has an assembly, build it from the Assemblies tab, not from
`PartSheetBuilder.BuildMaleHead`, which re-reads the old one-view prefab.

## Pattern: keeping assets loaded across a domain reload (2026-12-12)

Hold the references from a `ScriptableObject` created with `HideFlags.HideAndDontSave`, and find it again after the reload with `Resources.FindObjectsOfTypeAll<T>()`. It survives the reload with its serialized fields intact, and those references keep the assets out of the post-reload unused-asset sweep. `TerrainEditorGroundKeepAlive` holds the terrain ground this way (see `Terrain.md`, Seamless Editor). Draw such held meshes in the Scene view with `Graphics.RenderMesh` from `RenderPipelineManager.beginCameraRendering`, not from `Handles` or `OnGUI`.

## Building and prop art: `ContentAuthoring/WorldCardArtBuilder.cs` + `WorldCardArtLayouts.cs` (AS7-AS8, 2026-12-15)

One packed sheet, `Assets/Art/WorldCards/WorldCards.png` (4 x 4 cells, two spare; R/G/B = the three colours, A = shape,
black = ink, 512 px a metre, 2 m a cell), becomes a distance field array, cuts, one assembly an object, one baked
`WorldCardSet`, and the art on each building and ground prop prefab. The layouts file says which cut goes where; the
builder file turns that into assets. Rules worth keeping:

- **One scale for every card** (`SliceMetres`), so ink lines match between objects. Slopes, boulders and the loot crate are stretched.
- **Rebuild Art keeps existing cuts, poses and colours** and adds the ones that are missing. *Reset Poses* is the one that
  overwrites them. Changing the layout of an existing object in code shows nothing until a reset.
- **A draw splits by mesh, material, the set of `[MaterialProperty]` components, layer and shadow settings.** Any other
  component only makes a new chunk. `BanditLootCrate` is a dollhouse piece, which adds `_DollhouseFade`, so loot crates are
  a second draw; the shape set shader has no fade, so the crate switches off at the end of the fade instead of dissolving.
- **The grave's renderers sit on `Mound` and `Hole` themselves**, not on an `Art` child: `HarvestedNodeStumpPresentationSystem`
  writes those two objects' `LocalToWorld` directly.
- **Loose cards lie back** against their pile: one that stands up is a spike from its side.
- **A building's art follows its state by writing the art entity's existing properties**, so it stays in the shared draw:
  `CampStoreArtSystem` swaps a store's shape (empty, part full, full), `SmelterArtSystem` swaps the fire colour. Their data
  sits on the building root. A new look is a new shape in the same set plus its name on the prefab.
- **Town pieces** (`ShopStall`, `TownHouse`, `TownBench`, `TownTable`) are shapes in the same set with prefabs in `Assets/Prefabs/Town/`. Rebuild Art makes a
  prefab that is missing. `OpenWorldSliceTownBuilder` places them and paints each stall. After a rebuild check `git diff` on `WorldCardSet.asset`: once, right
  after a test run, the set and its material went back to their old contents on disk (cause not found); a second rebuild held.
- Heights stay under the labels: `STORE_PANEL_HEIGHT_METRES` and `SMELTER_PANEL_HEIGHT_METRES`.

## Animal art: `ContentAuthoring/WildlifeArtBuilder.cs` (WL-D7, 2026-12-15)

`Assets/Art/Wildlife/Wildlife.png` (9 x 10 cells of 896 x 672, two spare, packed like the building sheet, facing right) becomes one
`WildlifeSet`: one traced cut and one shape a frame, named `Wolf Stand`, `Wolf StepA`, `Wolf FrontStand`, `Wolf AwayStepA`, `Wolf BackGraze` and so on (no view name = the side), the same names
`AnimalCardAuthoring` looks up. The sheet is drawn by `Tools/wildlife_art/draw_animals.py`
(`side_views.py` also draws the away view: the same body made shorter, with a head from `end_views.py`).

- **A cell is as tall as the animal's card** (`heightMetres`), not a fixed number of metres, so a rabbit gets as many pixels as a bear.
- **Every frame's pivot is the bottom centre of its cell**, so swapping frames never slides the body. Keep a new frame lined up on the sheet.
- **The sheet is full size:** 8064 x 6720 of the importer's 8192, so more frames need smaller cells. It bakes 4 pixels to 1 (224 x 168 a slice, about 17 MB), the buildings 2 to 1. A distance field can't be block compressed, so this is the way to save memory.
- **Add frames at the end of the sheet** (after `OtherViews`): a cell's number is its slice, so inserting one moves every outline after it.
- **Rebuild Art keeps existing outlines**; after changing the sheet use *Retrace Outlines*, or new art is clipped to the old shape.
- `PackedArtSheetBaker` is the part it shares with the building art: sheet to distance field, and baking a lit shape set.
