# DOTS Animation Toolkit — package roadmap after A81 (written 2026-09-10)

> **Status:** 📝 nineteen specs written 2026-09-10; A82 and A83 built and accepted 2026-09-12; A84 built 2026-09-12 as `0.31.0` and A85 built 2026-09-13 as `0.32.0`, both accepted 2026-09-13. A86 (`0.33.0`) built 2026-09-13 and accepted the same day. A87 (`0.34.0`) built 2026-09-13 and accepted the same day (D1: a seek fires nothing, as built; D5: the flash stays, and now also shows on a selected pin). A89 built 2026-09-13 as `0.35.0` (A88 unbuilt; it takes the next free minor) and accepted the same day. T8 was answered, and its three follow-ups (T9–T12) are built. A91 built 2026-09-13 as `0.36.0` and accepted the same day (a real player build was attempted 2026-09-13 but blocked by unrelated game compile errors; accepted as working for now, check tracked in `Vault/Spencer/verify-a91-player-build.md`); every A94 prerequisite is now built. A90 built 2026-09-13 as `0.37.0` and accepted the same day. A88 built 2026-09-13 as `0.38.0` (the specced `0.35.0` went to A89; 13 T0 drifts settled in its §7); its T9 owner checkpoint is open. A92 built 2026-09-14 as `0.39.0` (13 T0 drifts in its §7; cutscene part tracks included and merge payloads left raw, owner calls 2026-09-14); its T10 owner checkpoint is open. A93 (`0.40.0`), A94 (`0.41.0`) and A95 (`0.42.0`) built 2026-09-14 in one parallel worktree batch, integrated in `ffdc6754` (A93's routing asset default moved to `Assets/Generated/DotsAnimationToolkit/` by Conformance_D); their T16, T14 and T15 checkpoints were answered the same day and reworked as A93F, A94F and A95F (specced, `0.43.0`–`0.45.0`). A93F (`0.43.0`), A94F (`0.44.0`) and A95F (`0.45.0`) built 2026-09-14 in a second parallel worktree batch, integrated in `f67b47e3` (EditMode 851, PlayMode 285); their A93F T10, A94F T12 and A95F T10 checkpoints were accepted the same day ("these look good for now"). A96 (`0.46.0`), A97 (`0.47.0`) and A98 (`0.48.0`) built 2026-09-14 in a third parallel worktree batch, integrated in `e7ae55f9` (EditMode 857, PlayMode 285); the same day A98 T13 was accepted and A96 T13 and A97 T11 were answered, reworked as A96F (`0.49.0`) and A97F (`0.50.0`), specced. A96F (`0.49.0`), A97F (`0.50.0`) and A99 (`0.51.0`) built 2026-09-15 in a fourth parallel worktree batch, run unattended overnight and integrated in `9271b512` (EditMode 863, PlayMode 285); their T7/T7/T12 checkpoints closed under the standing rule with the ⚠ questions kept in HANDOFF §4. A101 built 2026-09-15 as `0.52.0` in the same unattended run (two waves, 31 workers, before/after captures in `Library/A101Captures/`; T33 closed under the standing rule with D7/D11/D13 ⚠ kept in HANDOFF §4). A100 built 2026-09-15 as `0.53.0`. A102 (release readiness) built 2026-09-15 as `0.54.0` in a parallel batch with two game specs: Conformance_A green, a Samples~ conformance fixture, and the Samples~ compile, player build and clean-project import all passed. A103 (UA + A79 as one spec, `Code_Audit_2026-09.md` §3.2) built 2026-09-15 as `0.55.0` through `/worktree-run`; its S6 checkpoint closed under the standing rule with Q1–Q3 kept in HANDOFF §4. Phase 6 (the editor UI pass to the owner-approved style guide, A104–A107) specced 2026-09-15. A104 built 2026-09-15 as `0.56.0` through `/worktree-run` (merged `dbaf12c8`, EditMode 876, PlayMode 285; gates 17/17, 28/28, 30/30); its S5 checkpoint is open and its §7 S3 audit lists nine findings (F1–F9) for A105–A107, including magenta still in the Cutscenes viewport. A105 + A106 + A107 ran together as the Phase 6 close. A105 (`0.58.0`), A106 (`0.59.0`) and A107 (`0.60.0`) built 2026-09-19 in three parallel worktrees and integrated on trunk the same day (EditMode 968, PlayMode 304). Phase 0 of that run reconciled all three specs against trunk first: 22 of their 79 findings were already built by the eight A105-* trunk passes and A108, and nine new findings came from fresh captures - so the specs' 1.1 sections now hold the residual only. **Phase 6 is complete.** Open for the owner: the four questions in HANDOFF section 4 (Texture Packer's Save as recipe, Rigs chip density, Health's filter segments, and CT3's deliberate cutscene rail opacity).
> **Where:** every spec lives beside this file in `Vault/Specs/AnimationPackage/`. Each
> spec's §0 is its session prompt — paste it into a fresh Sonnet session.
> **What this replaces:** `Vault/Archive/AnimationToolkit/Handoff_NextFive_2026-09-09.md` items 1 and 2 are
> re-specced here as A82 and A83; items 3 (A79), 4 (release readiness) and 5 (PlayerUnit) stay
> where they are and are not in this roadmap.

## 1. The order, with checkboxes

> **Owner to-do:** none open. On 2026-09-14 the owner accepted A98 T13 ("uncompressed is fine") and answered A96 T13
> and A97 T11 "yes" (reworked as A96F and A97F). Earlier: on 2026-09-14 the owner accepted A93F T10, A94F T12 and A95F T10
> ("these look good for now"). Earlier that day the owner accepted A87's follow-up, A88 T9 and A92 T10 without a hands-on look ("assume they
> pass unless there's something really game breaking I need to check"), and answered A93–A95 (reworked as A93F–A95F).

Tick a box only when the spec's own status line says built **and** its ⏸ owner checkpoint (if any)
has been answered. A spec's session ticks its own tasks inside the spec; this list is the owner's
view. Versions are the expected `CHANGELOG.md` slot; if the changelog has moved, take the next
free minor and correct the spec's status line.

### Phase 0 — the two prerequisites (sequential, in this order)

- [x] **A82 — One catalog column, one cover-pane split** (`0.29.0`) — [`A82_SharedCatalogColumn_Spec.md`](A82_SharedCatalogColumn_Spec.md). Extracts `ToolkitCatalogColumn<TAsset>` from the five near-identical catalogs and a `CoverPaneSplitView` that remembers its divider. Every later tab builds on both.
- [x] **A83 — Decompose `ClipEditorWindow.cs` into pane elements** (`0.30.0`) — [`A83_WindowDecomposition_Spec.md`](A83_WindowDecomposition_Spec.md). Four sequential extractions behind a characterisation pass. No behaviour change. After this, every tab task below is parallel-safe against the window file.

### Phase 1 — infrastructure (A84 first; A85–A92 are independent of each other and can run in any order, or in parallel sessions on separate branches)

- [x] **A84 — Asset Reference Index** (`0.31.0`) — [`A84_AssetReferenceIndex_Spec.md`](A84_AssetReferenceIndex_Spec.md). One editor service answering "where is this rig / clip / set / profile / event key / tag used". Fixes the tag-bound undercount in delete confirmations. A92, A93 and A94 read it.
- [x] **A85 — Event payload schema** (`0.32.0`) — [`A85_EventPayloadSchema_Spec.md`](A85_EventPayloadSchema_Spec.md). A registry entry says what `intParam` / `floatParam` mean; the Clip Editor shows a dropdown instead of a raw integer; generated constants carry the meaning.
- [x] **A86 — One event editing surface for clips and cutscenes** (`0.33.0`) — [`A86_UnifiedEventEditing_Spec.md`](A86_UnifiedEventEditing_Spec.md). Same inspector, lane drawing and validation for `EventMarker` and `CutsceneEventMarker`; serialized types untouched.
- [x] **A87 — Scrub crossings and sound on scrub** (`0.34.0`) — [`A87_ScrubEventCrossings_Spec.md`](A87_ScrubEventCrossings_Spec.md). Playhead-before / playhead-after crossing detection in the editor, an editor-only preview `AudioClip` per registry entry. Lifts the standing "do not start it" (HANDOFF §5) on the owner's 2026-09-10 instruction.
- [x] **A88 — Layered event preview in the Actor Editor** (`0.38.0`) — [`A88_LayeredEventPreview_Spec.md`](A88_LayeredEventPreview_Spec.md). Per-layer marker strip under the composited preview; inactive and crossfade-source layers drawn as non-emitting.
- [x] **A89 — Stale VAT bake detection** (`0.35.0`) — [`A89_StaleVatBakeDetection_Spec.md`](A89_StaleVatBakeDetection_Spec.md). Compute the source hash without baking; badge the VAT Bake tab and the clip set when it differs from `VatTextureSetAsset.sourceHash`.
- [x] **A90 — Camera-data fallback warning** (`0.37.0`) — [`A90_CameraDataWarning_Spec.md`](A90_CameraDataWarning_Spec.md). A project with no `AnimationToolkitCameraData` writer gets one warning naming the sample, not silent spherical billboarding.
- [x] **A91 — Profile P2 at save and at build** (`0.36.0`) — [`A91_ProfileP2AtBuild_Spec.md`](A91_ProfileP2AtBuild_Spec.md). Animation-name membership checked on asset save and as a build preprocessor; the bake still cannot do it and the spec says why.
- [x] **A92 — Project-wide refactor operations** (`0.39.0`) — [`A92_RefactorOperations_Spec.md`](A92_RefactorOperations_Spec.md). Re-key an event, merge two keys, replace a tag across every clip, set, profile and cutscene in one undo step. Needs A84.

### Phase 2 — tabs (A93 and A94 first; the rest in any order)

- [x] **A93F — Events tab rework** (`0.43.0`, built 2026-09-14, T10 accepted 2026-09-14) — [`A93F_EventsTabRework_Spec.md`](A93F_EventsTabRework_Spec.md). Owner's A93 answer: routing removed, the right column lists the animations using the event, `AnimEventBufferApi` helper, no event entities.
- [x] **A94F — Health tab rework** (`0.44.0`, built 2026-09-14, T12 accepted 2026-09-14) — [`A94F_HealthTwoPanel_Spec.md`](A94F_HealthTwoPanel_Spec.md). Owner's A94 answer: big Scan, list + detail panel, Delete behind confirmations, a "Health (n)" count, and the Clip Editor's error badge removed in Health's favour.
- [x] **A95F — Sprite Sheets over existing arrays** (`0.45.0`, built 2026-09-14, T10 accepted 2026-09-14) — [`A95F_SheetsFromArrays_Spec.md`](A95F_SheetsFromArrays_Spec.md). Owner's A95 answer: every project `Texture2DArray` listed, frames named by number until renamed; baked sheets import as grid PNGs with the project arrays' own settings.
- [x] **A93 — Events tab** (`0.40.0`) — [`A93_EventsTab_Spec.md`](A93_EventsTab_Spec.md). Registry catalog, payload + usage, a routing table baked to a blob hosts read, a consumer-stub generator. Needs A84, A85.
- [x] **A94 — Health tab** (`0.41.0`) — [`A94_HealthTab_Spec.md`](A94_HealthTab_Spec.md). One project-wide findings list replacing the per-clip badge for cross-asset problems. Needs A84, A89.
- [x] **A95 — Sprite Sheets tab** (`0.42.0`) — [`A95_SpriteSheetsTab_Spec.md`](A95_SpriteSheetsTab_Spec.md). `Texture2DArray` flipbook builder with a contact-sheet preview, writing the layer indices sprite tracks already expect; frame-by-name picker on sprite keys. Atlas output dropped 2026-09-12 (spec D0).
- [x] **A96F — Create also assigns** (`0.49.0`, built 2026-09-15, T7 closed under the standing rule) — [`A96F_CreateAssignsMaterial_Spec.md`](A96F_CreateAssignsMaterial_Spec.md). Owner's A96 answer: Create writes the new material onto the part's renderer in the rig's source prefab and says what it replaced.
- [x] **A96 — Materials tab** (`0.46.0`, built 2026-09-14, T13 answered, reworked as A96F) — [`A96_MaterialsTab_Spec.md`](A96_MaterialsTab_Spec.md). Every actor material against the shader contract; create-from-template.
- [x] **A97F — Skipped row adds its tag to the rig** (`0.50.0`, built 2026-09-15, T7 closed under the standing rule) — [`A97F_SkippedRowAddsTag_Spec.md`](A97F_SkippedRowAddsTag_Spec.md). Owner's A97 answer: a ● row's menu can put the track's tag on a rig part (one undo step, a confirm when the part wears another tag).
- [x] **A97 — Retarget tab** (`0.47.0`, built 2026-09-14, T11 answered, reworked as A97F) — [`A97_RetargetTab_Spec.md`](A97_RetargetTab_Spec.md). Clip × rig binding table with per-row tag remap and roster coverage.
- [x] **A98 — Capture tab** (`0.48.0`, built 2026-09-14, T13 accepted 2026-09-14) — [`A98_CaptureTab_Spec.md`](A98_CaptureTab_Spec.md). PNG sequence (and optional GIF) from the preview camera for a clip, profile animation or cutscene.
- [x] **A99 — Ragdoll tab** (`0.51.0`, built 2026-09-15, T12 closed under the standing rule; RG-T4/T7/T10 still for the owner's eyes) — [`A99_RagdollTab_Spec.md`](A99_RagdollTab_Spec.md). Bodies, limits and the drop simulation get their own three-column home; the Clip Editor keeps only the preview toggle.
- [x] **A100 — Stats tab** (`0.53.0`, built 2026-09-15; Phase 2 complete) — [`A100_StatsTab_Spec.md`](A100_StatsTab_Spec.md). Play-mode counts: actors, events per frame, LOD histogram, VAT texture memory, group timings.

### Phase 3 — consistency (alone, after the A96F/A97F/A99 batch has merged; it edits files those specs edit)

- [x] **A101 — Editor chrome consistency** (`0.52.0`, built 2026-09-15 unattended, T33 closed under the standing rule; D7/D11/D13 ⚠ kept in HANDOFF §4) — [`A101_EditorChromeConsistency_Spec.md`](A101_EditorChromeConsistency_Spec.md). Owner's 2026-09-15 ask: the Clip Editor and Texture Packer lead; every other tab adopts their spacing, headers, primary action, hints and status rows through four shared elements (`ToolkitChrome`, `ViewportFrameElement`, `CatalogSidebarElement`, `PathPickerRowElement`); a `Conformance_I` ratchet keeps inline visual styles out; the cutscene timeline draws ruler + ghost lanes when nothing is loaded. Two waves (7 then 21 Sonnet workers), three ⚠ interpretations at its checkpoint.

### Phase 4 — release readiness (after Phase 3)

- [x] **A102 — Release readiness** (`0.54.0`, built 2026-09-15, no owner checkpoint) — [`A102_ReleaseReadiness_Spec.md`](A102_ReleaseReadiness_Spec.md). The package description's three "before 1.0" checks (Samples~ compile, a player build, a clean-project import) all passed on the stage; Conformance_A goes green by recording the Editor assembly's URP reference; `SamplesCompileConformanceTests` guards sample asmdefs and `using` lines on disk.

### Phase 5 — unified authoring (after Phase 4; supersedes `UnifiedClipAuthoring_System.md` P1–P5 and A79)

- [x] **A103 — Unified authoring and the whole-animation VAT preview** (`0.55.0`, built 2026-09-15, S6 closed under the standing rule; Q1–Q3 in HANDOFF §4) — [`A103_UnifiedAuthoringAndVatPreview_Spec.md`](A103_UnifiedAuthoringAndVatPreview_Spec.md). One `RegistryTargetPoser` behind both previews: a targetless rig builds an empty-target registry and previews; the Clip Editor gains a *Baked VAT* viewport toggle, a VAT binding row (by name) and read-only lanes for imported clips; the VAT Bake preview plays every baked part and poses the cutout half behind *VAT parts* / *Other parts* toggles beside Ghost. UA's three decisions recorded as A103-D1/D2/D4; ⏸ S6 asks three visual questions.

### Phase 6 — editor UI to the style guide (A104 alone → A108 alone → A105 + A106 + A107 in parallel)

Binding reference: [`Packages/com.dotsanimationtoolkit/Documentation~/EditorStyleGuide.md`](../../../Packages/com.dotsanimationtoolkit/Documentation~/EditorStyleGuide.md), approved by the owner 2026-09-15. Before captures of all 15 tabs: `Library/UIAudit/`.

- [x] **A104 — Style foundation** (`0.56.0`, built 2026-09-15, S5 open) — [`A104_StyleFoundation_Spec.md`](A104_StyleFoundation_Spec.md). Tokens from `--unity-colors-*`, the shadcn tab list, segmented control, neutral primary and button variants, flat list rows, card/badge/empty/property-row builders, the neutral preview material that ends the magenta, and a style conformance ratchet.
- [x] **A105 — Asset tabs pass** (`0.58.0`, built 2026-09-19) — [`A105_AssetTabsPass_Spec.md`](A105_AssetTabsPass_Spec.md). Texture Packer (no recipe required), Flipbooks, Clip Sets, Rigs (chips + detail card), Materials, Events.
- [x] **A106 — Preview tabs pass** (`0.59.0`, built 2026-09-19) — [`A106_PreviewTabsPass_Spec.md`](A106_PreviewTabsPass_Spec.md). Retarget, VAT Bake, Capture, Ragdoll (to the style guide's reference composition), Stats, Health.
- [x] **A107 — Timeline tabs pass** (`0.60.0`, built 2026-09-19) — [`A107_TimelineTabsPass_Spec.md`](A107_TimelineTabsPass_Spec.md). Clip Editor, Actor Profiles (hover play), Cutscenes; ends with the final 15-tab audit.
- [x] **A108 — Chrome consistency pass 2** (0.57.0, built 2026-09-17) — [`A108_ChromeConsistencyPass2_Spec.md`](A108_ChromeConsistencyPass2_Spec.md). The owner's review of the A105 pass: 12px card gutters in Actor Profiles and the Actor Inspector, one button family (one variant each, one radius, one height per action run), icons tinted so they read on the white primary, and fifteen drawn one-tone tab glyphs (Rigs is bones, Ragdoll is a body). Runs alone on the shared style layer.

### Phase 7 — consistency pass 3 (the owner's circled captures)

- [x] **A109 — Consistency pass 3** (`0.61.0`, merged 2026-09-30) — one button height, boxed icon header actions, outlined destructive buttons, Flipbooks *Make editable*.

> **Spec files cleared 2026-09-30.** Every spec above is built; the files were removed from this folder in `c64bb0b5`. Read one back with `git show c64bb0b5^:Vault/Specs/AnimationPackage/<name>`. **Next: RC1** — `Vault/Archive/Spencer/next-session-rc1-spec-prompt.md`.

### Phase 8 — asset pipeline

- [x] **A113 — Cutout sheets** (`0.67.0`, specced 2026-11-21, built + Editor-gated 2026-11-22; T17 owner gestures open) — many pieces from one atlas by alpha, sheet flipbooks on the AtlasRect path, rotation, Assemble mode with Layered or Merged (rigid-bone VAT) output. `A113_CutoutSheets_Spec.md`.
- [ ] **A115 — Merged VAT groups and ragdoll** (specced 2026-12-06, not built; Phase 0 is a measuring gate) — bake a layered character's garments into one mesh per material from the toolkit's own clips; ragdoll and corpses held in a pose-row texture, baked deaths as the cheap tier. `A115_MergedVatGroupsAndRagdoll_Spec.md`.

## 2. Standing owner calls these specs inherit (do not re-ask)

- Names, never numbers, in game code and editor surfaces (HANDOFF §5).
- No manual asset wiring: vocabularies auto-create under `ProjectSettings/`.
- Events are authored loosely; downstream systems read and redirect. **The package ships no
  handler** — A93's routing table is data a host reads, and the stub generator writes into the
  host's project, not the package.
- Runtime events stay on the per-actor `AnimEventOutput` buffer; the package creates no event entities (owner,
  2026-09-14, after the structural-cost trade-off). Routing was removed with A93F.
- Editor tabs: one big, obvious primary action; a list beside a detail panel instead of buttons packed into rows;
  destructive actions only behind a confirmation naming the asset and its usage (owner, 2026-09-14).
- Texture arrays are made by Unity's importer from grid PNGs; toolkit bakes copy an existing array's import
  settings rather than choosing formats (owner, 2026-09-14).
- Unseen owner checkpoints may be closed as accepted unless something is game breaking (owner, 2026-09-14).
- Sound mixing is not this package. A87 plays a preview clip in the editor and nothing else.
- New rigs are created fresh; build no migration paths. A86 therefore leaves both marker types'
  serialized fields alone.
- UI Toolkit only in editor sources (`Conformance_E`); one `<summary>` per file (`Conformance_F`);
  static-class suffix vocabulary (`Conformance_G`, plain nouns go on the allowlist).
- Every new tab: a `ClipEditorTab` value, a `ToolbarToggle` in `tab-strip`, a cover pane in the
  UXML, a `BindTab` line, a `Show…Tab` call, and a `ClipEditorLayoutTests` update. Each tab spec
  lists these six edits as one orchestrator task ("window wiring"), done after the wave so the
  wave never touches `ClipEditorWindow.cs`. Tab order in the strip (owner, 2026-09-14; Ragdoll moved after Actor Profiles 2026-09-15): Texture Packer, Flipbooks, Clip Sets, Rigs,
  Materials, Events, Clip Editor, Retarget, VAT Bake, Actor Profiles, Ragdoll, Cutscenes, Capture, Stats, **Health last**; a new
  tab goes beside the tab its work belongs with, never after Health, and takes the next free `ClipEditorTab` number
  (numbers are ids, not positions).

## 3. Execution protocol (binding for every session running a spec here)

This is the Cutscene roadmap's §4 protocol with the 2026-09-08 subagent budget rules folded in.

1. **Read, in order:** repo root `CLAUDE.md`; `Vault/Archive/AnimationToolkit/HANDOFF.md` §2, §3, §5, §6;
   `Vault/Code/RULES.md`; the spec in full; then only the files the spec's §3
   names, at the line ranges it names. Do not read the other specs in this folder.
2. **Ground before writing (T0).** Every spec's T0 is the orchestrator's: baseline gate, record
   discovered totals, verify the names the spec uses still exist (`grep`, not whole-file reads), and
   run any probe the spec asks for. Names were verified on 2026-09-10 against `63190d66`; if one has
   drifted, follow the code and log the drift in the spec's §7.
3. **You are the orchestrator; you alone touch `mcp__UnityMCP__*`.** Spawn `worker` (edits) or
   `verifier` (read-only), never `general-purpose`. Every worker brief: the spec path, the task's
   text, its "Files" and "Read" lines, the §4 block it builds, the hard rules (no `var`, no
   single-letter names, explicit types; one `<summary>` per file ≤3 lines, no `§` or amendment
   citations in shipped code), and the closing lines "at turn 30 stop editing and write your report;
   report ≤ 30 lines; never call any `mcp__UnityMCP__*` tool." At most two files per worker, named
   line ranges only. **Spawn from the repo root.** A capped worker is never resumed: read its diff,
   spawn a fresh worker for what is missing.
4. **Waves.** Tasks marked `[parallel-safe]` in one wave spawn together; wait for all; one compile
   gate over the wave; then the fixtures the wave's tasks name. Tasks not marked are the
   orchestrator's own or sequential.
5. **Prove a test can fail.** Before keeping any fixture, revert the fix and watch it fail; a test
   that passes both ways is deleted. Roughly two fixtures per spec, often zero for UI wiring.
6. **Full suites once, at the spec's end** (`DotsAnimationToolkit.Tests.EditMode`, then
   `.PlayMode`). The discovered total must not drop. Then the spec's drive step: run the feature
   against a real asset, prove writes persist by reloading from disk, capture the tab, and look at
   the capture.
7. **Commit per wave**, `A8x-Tn:` prefix naming every task, staging paths explicitly, never
   `git add -A`. Push when green.
8. **⏸ owner checkpoints are real stops.** End the session with the message the spec gives.
9. **Escalate, never quietly re-spec.** A spec/reality conflict is a §7 note and a question at the
   end, not a silent doc edit.
10. **Close:** the spec's status line, `HANDOFF.md` §4 (one paragraph), `CHANGELOG.md`, the
    `Documentation~` page the spec names, and `Vault/Code/AnimationToolkit.md` if
    you learned a trap. Tick the spec's box in this file.

## 4. Shared vocabulary (every spec uses these names)

- **Catalog column** — the boxed two-line row list with search, New, Refresh and right-click
  Rename/Delete that A75/A76/A80/A81 each built by hand; A82's `ToolkitCatalogColumn<TAsset>`.
- **Cover pane** — a full-window `VisualElement` in `ClipEditorWindow.uxml` shown for one tab
  (`clip-editor__cover-pane`), e.g. `texture-packer-pane`.
- **Shared selection** — `ActiveAssetSelection` (`Editor/ClipEditor/Shared/`), one per window,
  the Clip Set and Rig every tab reads and writes.
- **Registry** — the three vocabulary ScriptableObjects under `ProjectSettings/`:
  `TargetTagRegistry`, `AnimEventKeyRegistry`, `AnimationNameRegistry`, reached only through
  `VocabularyRegistryProvider` and persisted only through its `Persist` overloads.
- **Pulse / window** — the two event channels: `AnimEventOutput` (one frame) and `AnimEventMask`
  (a bit held open for `windowSeconds`). Keys 16–79 are maskable; above 79 pulse-only.
- **Gate** — HANDOFF §3 steps 1–2 per wave; steps 3–4 once per spec.
