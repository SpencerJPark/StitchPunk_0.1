---
title: Hot Reload (patch changed editor-tool methods without a domain reload)
status: active
created: 2026-12-12
area: code
---

# Hot Reload — spec

Status 2026-12-12: specced, not built. This picks up SE6, which was deferred in
[`../Verification/SeamlessEditor_System.md`](../Verification/SeamlessEditor_System.md) §4 SE-D6. That spec's §3.1-§3.2
and §11 hold the reload numbers quoted here. The owner made the three framing calls on 2026-12-12 (§4: HR-D1 to HR-D3).
HR0 is a set of probes, and nothing else is built until they are logged in §10.

## 1. The ask

The Seamless Editor work made the Scene view never go white, but **the save → see-the-change wait for code is
unchanged**. On `_BigWorld`, a change to an editor tool costs the compile (`bee` 0.7 s best, 6-11 s typical, 32 s
worst) plus a 12 s domain reload, then the windows rebuild. That is **~18-23 s typical**. Unity's own Mono teardown and
rebuild is 3-6 s of every reload, and nothing we own can go under it (SeamlessEditor §3.2). Only skipping the domain
reload gets under it. A method-body hot reload tool does that by compiling the changed file and patching
the new method body into the running Editor.

Owner scope (HR-D3): **editor tools first.** That means the terrain editor, the toolkit windows and the Scene-view
tools: the code the owner and the sessions iterate on most, with no Burst in it.

## 2. The short answer (expected; HR0 confirms or refutes)

| Edit | Today (save → change visible) | With hot reload (target) | Gain |
|---|---|---|---|
| Method body in an editor tool, `MonoBehaviour` or `[ExecuteAlways]` script | ~18-23 s | **≤ 1.5 s** | ~15x |
| New private method or local function | ~18-23 s | ≤ 1.5 s if the tool supports it (both claim to) | ~15x |
| New field, changed signature, new type, `[InitializeOnLoad]` static constructor | ~18-23 s | unchanged: the tool must fall back to a real reload | 1x |
| A `[BurstCompile]` method | ~18-23 s | unchanged: neither tool patches Burst code (Burst is closed) | 1x |
| asmdef, package or define change | ~18-23 s | unchanged | 1x |

**Unity 7 makes this a bridge.** Unity 7 is announced for early 2027. Unity says it replaces domain reloads with code
reloads and assembly-load-context unloading (Unity's June 2026 CoreCLR update). So the tool is worth it only if HR0
shows it is reliable *now*, and the project code it needs must stay tiny and easy to delete. That is why HR2's bridge
assembly compiles only when a tool is installed (§5), and why nothing in the game references a tool.

## 3. Evidence and constraints

- **The two candidates (HR-D1: test both, keep the winner).**
  - *Hot Reload for Unity* (hotreload.net): commercial and closed source. Older terms made it free for Unity Personal,
    with a paid Indie/Pro licence otherwise. It claims to support Entities `SystemAPI` and Jobs code and waits for the
    source generators before patching.
  - *FastScriptReload* (github.com/handzlikchris/FastScriptReload): MIT and free. Its last release, 1.8 (Nov 2024),
    added Unity 6 support. Its open PR #209 (Oct 2026) says it breaks on Unity 6.6+ because of API changes. We are on
    6000.5.
  - Neither tool states support for Unity 6.5. That is HR0's first question.
- **Burst.** 233 of our script files carry `[BurstCompile]`. A patched C# body does not change the Burst-compiled code
  that actually runs, so an edit there would *look* applied and do nothing. HR0 must check that each tool says so
  (P5), because a silent stale patch is worse than a slow reload.
- **Static constructors and `[InitializeOnLoad]` do not re-run on a patch.** Neither does `CreateGUI`, `OnEnable` or a
  UI Toolkit tree that is already built. A patched window method takes effect only the next time it is called. A
  layout edit therefore needs the open windows rebuilt after a patch (HR2).
- **Public repo.** Third-party files stay local (memory: public repo). `.gitignore` already ignores every folder under
  `Packages/` except the four first-party packages it allow-lists (lines 81-89). Unity loads such an embedded folder
  without a `manifest.json` line. So a local install changes no tracked file (HR-D2).
- **Our gate is unaffected.** `devloop.py gate` compiles offline from the harvested arguments and never looks at the
  running Editor. But **a hot-patched Editor is not a compile gate**: Burst, ILPostProcessing, bakers and new fields have
  not run. Every "Editor pass" in CLAUDE.md must still force a real recompile (`refresh_unity` with `mode: force`).
- **Sessions edit files constantly.** Several Claude sessions save `.cs` files while the owner works. Each save is a
  patch attempt, so half-finished edits from a worker could patch into the owner's running Editor. HR0 P6 measures
  how the tools behave on a file with a compile error and on a burst of saves.

## 4. Decisions (HR-D*)

- [x] **HR-D1 Tool.** Owner 2026-12-12: spike both on the same probe edits and keep the one that patches more of our
  edit types correctly. Ties go to FastScriptReload (free, open source, no licence to track).
- [x] **HR-D2 Install.** Owner 2026-12-12: a local embedded package folder under `Packages/`, gitignored, with no
  `manifest.json` change. Other clones and worktrees simply do not have it.
- [x] **HR-D3 Target code.** Owner 2026-12-12: editor tools (`StitchPunk.Editor`, `StitchPunk.Editor.Terrain`,
  `DotsAnimationToolkit.Editor`, `WorktreeToolkit.Editor`, `PlaytestCopilot.Editor`). `MonoBehaviour` and gameplay
  edits are measured in HR0 for information only. A "Burst off while iterating" toggle is out of scope.
- [ ] **HR-D4 Licence.** If Hot Reload wins HR0 and its current terms charge for this account's Unity plan:
  ← DECISION (owner): buy it, or keep FastScriptReload if FastScriptReload passed the HR3 bar? Recommend buying only if
  Hot Reload beats FastScriptReload on at least two of the five editor edit types in P2.
- [ ] **HR-D5 Unity Auto Refresh.** Both tools work best when Unity does not also recompile on every save. Otherwise
  the patch lands and then a full reload follows anyway, which erases the gain. ← DECISION (owner): let the tool
  manage refresh (scripts compile for real only on Play, on a manual refresh, or when the tool falls back), or keep
  Unity's auto refresh and accept that hot reload helps only while the Editor is unfocused? Recommend letting the tool
  manage it. HR0 P4 measures whether a deferred real compile ever leaves the Editor running stale code without saying
  so.
- [ ] **HR-D6 Keep or uninstall at Unity 7.** ← DECISION, recorded now so nobody has to rediscover it: at the Unity 7
  upgrade, delete the tool folder and the bridge assembly, and re-measure Unity's own code reload against §2.
  Recommend yes.

## 5. Design

There is no ECS data and no system group. This is editor tooling only.

- **The tool**, in `Packages/<tool package folder>/` (exact package name read from its `package.json` in HR0),
  untracked.
- **`StitchPunk.Editor.HotReloadBridge`**, a new asmdef with Editor platform only, in
  `Assets/_Scripts/Editor/HotReloadBridge/`. Its `versionDefines` set `STITCHPUNK_HOT_RELOAD` when the winning tool's
  package is present, and `defineConstraints: ["STITCHPUNK_HOT_RELOAD"]` stops it compiling at all otherwise. Clones
  without the tool never compile it. It is the only code that names the tool's API. Its job:
  - After every patch, call `SceneView.RepaintAll()` and rebuild the open windows that registered a rebuild callback.
  - Log `[HotReload] patched <file> <ms>` and `[HotReload] fell back to a full reload: <reason>`, so
    `Logs/Editor.log` shows what happened. The probe timer also reads these lines.
  - Menu `Stitch Punk/Dev/Hot Reload/Force Real Recompile`: one click back to ground truth.
- **`EditorHotReloadNotifications`**, a static class in `StitchPunk.Editor` that compiles without the tool. It has one
  `public static event Action AfterMethodsPatched` and a `RegisterWindowRebuild(EditorWindow window, Action rebuild)`
  helper that drops windows once they are destroyed. The bridge raises the event. The windows depend only on this, so
  deleting the tool or the bridge never breaks a window. The package windows (`ClipEditorWindow` and its siblings) cannot
  reference `StitchPunk.Editor`, so the toolkit gets its own copy of the same seam in `DotsAnimationToolkit.Editor`. That
  copy is a small public static event, and the bridge raises it too. ← DECISION (build time): if HR0 shows the
  toolkit windows already rebuild on the next repaint, skip the toolkit copy.

## 6. Skills Needed

None of the `dots-*` scaffolds apply: no components, systems, bakers or blobs. `dots-test` covers HR2's one
EditMode fixture. The Editor UI hard rule (CLAUDE.md) does not apply, because HR2 adds a menu item and log lines and no
panel.

## 7. File manifest (expected; HR0 may change it)

| File | Change | Phase |
|---|---|---|
| `Packages/<tool>/` | local install, untracked (HR-D2) | HR0 |
| `Assets/_Scripts/Editor/HotReloadBridge/StitchPunk.Editor.HotReloadBridge.asmdef` | new: Editor only, `versionDefines` + `defineConstraints` | HR2 |
| `Assets/_Scripts/Editor/HotReloadBridge/HotReloadBridge.cs` | new: patch hook → repaint, rebuild, log; force-recompile menu | HR2 |
| `Assets/_Scripts/Editor/EditorHotReloadNotifications.cs` | new: tool-free event + window-rebuild registry | HR2 |
| `Packages/com.dotsanimationtoolkit/Editor/.../ToolkitHotReloadNotifications.cs` | new, only if HR0 needs it (§5) | HR2 |
| `Assets/_Scripts/Editor/Terrain/Window/TerrainEditorWindow.cs`, `ClipEditorWindow.cs` | register their existing rebuild | HR2 |
| `Assets/_Scripts/Tests/EditorHotReloadNotificationsTests.cs` | destroyed windows are dropped, others are rebuilt | HR2 |
| `Tools/devloop/hot_reload_probe.py` | new: runs the probe edits and times save → `[HotReloadProbe]` line | HR0 |
| `Vault/Code/Editor.md`, `Gotchas.md`, `RULES.md`?, root `CLAUDE.md` | "a hot-patched Editor is not a gate" + how to force a real recompile | HR3 |

## 8. Phases

### HR0 — Probes (parent only, Editor; nothing is built until these are logged in §10)

The parent session runs all of it. Subagents never get the Editor. One tool is installed at a time: install, run
P1-P7, uninstall (delete the folder, then a real recompile), then the other tool. Before starting, check peer sessions
(`ListAgents`) and announce the Editor use.

- [ ] P0 **Baseline without a tool.** Use the same probe edits as P2 and measure save → the edited code's
  `[HotReloadProbe] <token>` log line. Each probe edit changes a token that the edited method logs, and the probe script
  records the file's save time. 5 runs each, `_BigWorld` open, Editor kept awake with `BackgroundEditorPump`. This is
  the "today" column of §2, measured instead of derived.
- [ ] P1 **Install and boot.** The tool installs into `Packages/` on 6000.5.0f1. Record: the console after a real
  recompile shows 0 new errors, the `git status` shows no tracked change, and the tool reports itself ready. A tool
  that fails here is out.
- [ ] P2 **The five editor edit types** (HR-D3), 5 runs each, median and worst:
  - E1 a method body in a static editor class (`TerrainEditorGroundPreview`).
  - E2 a method body in an `EditorWindow` in `Assets/` (`TerrainEditorWindow`).
  - E3 a method body in a **package** editor window (`ClipEditorWindow`). This checks the tool watches embedded
    `Packages/` folders at all.
  - E4 a new private method called from an existing one.
  - E5 a lambda or local function edit inside a UI Toolkit callback.
  Record: patched or fell back, save → probe-line ms, and whether the change is visible without a manual click.
- [ ] P3 **Out-of-scope edits, for information:** E6 an `[ExecuteAlways]` `MonoBehaviour` body (`TerrainPlateau`), E7 a
  non-Burst `ISystem` method using `SystemAPI` (source generators), E8 a new field, E9 a signature change. For E8 and E9
  record whether the tool falls back to a real reload *on its own* or leaves the Editor half-patched.
- [ ] P4 **Deferred real compile (HR-D5).** With the tool managing refresh: patch E1, then press Play. Does Play run the
  patched code or a freshly compiled assembly? Is there ever a state where the Editor's assembly and the source
  disagree with no log line? Then `refresh_unity mode: force` must give a clean real reload.
- [ ] P5 **Burst honesty.** Edit the body of one `[BurstCompile]` job's `Execute`. Pass only if the tool refuses or warns.
  A silent "patched" with the old Burst code still running is a fail for that tool.
- [ ] P6 **Session safety.** Save a file with a compile error: the tool must reject it and keep the last good patch.
  Then save 10 edits to 3 files within 5 s, as a worker wave would: does it settle on the final source, or does it
  get stuck?
- [ ] P7 **Cost of having it installed.** Domain reload time with the tool installed against P0's baseline (from the
  SeamlessEditor §9 `awk` recipe), plus Editor idle CPU. If having the tool installed adds more than 1 s per real
  reload, that eats into what it saves.

### HR1 — Pick (parent; owner call only if HR-D4 triggers)

- [ ] T1.1 Score both tools on P2 (patched and visible, ≤ 1.5 s median), P5 and P6 (hard pass/fail) and P7. Keep the
  winner installed and uninstall the other. Record the table in §10. If neither passes P5 and P6, **stop**: write
  why in §10, close the spec as "measured, not adopted", and leave Unity 7 as the answer.

### HR2 — Bridge (one worker; files named in §7)

- [ ] T2.1 `EditorHotReloadNotifications` + its fixture. Revert-to-fail: comment out the destroyed-window drop and the
  test must fail.
- [ ] T2.2 The bridge assembly: `versionDefines` keyed to the winner's package name, the patch hook,
  `[HotReload]` log lines and the force-recompile menu. Gate `StitchPunk.Editor`, then remove the tool folder, run a
  real recompile and check the bridge silently drops out (0 errors). Then put it back.
- [ ] T2.3 Register rebuilds on `TerrainEditorWindow` and `ClipEditorWindow` (the toolkit seam only if §5 says so).
- [ ] T2.4 Re-run P2 E2, E3 and E5 and record whether a layout edit now shows without a click.

### HR3 — Rules and notes (parent)

- [ ] T3.1 Root `CLAUDE.md` Commands: one line saying a hot-patched Editor is not a gate, and the Editor pass still
  starts with `refresh_unity mode: force`. Add a `Gotchas.md` entry for each P3-P6 trap found, and an `Editor.md`
  section on the bridge and the notifications seam. Install steps go in `Vault/Code/Editor.md`, because the tool is
  local and a new clone needs to know it exists.
- [ ] T3.2 ⏸ Owner checkpoint: a day of real work with it. Does the loop feel faster, or do the fallbacks and the
  "is this patched or real?" doubt cost more than they save?

## 9. Acceptance (`_BigWorld` open, Editor kept awake, dev machine)

- A1 E1-E3 median save → visible change ≤ 1.5 s, against P0's baseline (expected 18-23 s).
- A2 P5 and P6 pass: no silent stale Burst patch, and a broken save never replaces a good patch.
- A3 No tracked file changes on install or uninstall. A clone without the tool compiles and behaves exactly as today.
- A4 Having the tool installed adds ≤ 1 s to a real domain reload (P7).

## 10. Log

- 2026-12-12 Spec written. HR-D1 to HR-D3 settled by the owner. Research: no vendor statement of Unity 6.5 support for
  either tool; FastScriptReload PR #209 reports a 6.6+ break; Unity 7 (early 2027) replaces domain reloads with code
  reloads. HR0 is next.

## Open decisions

- [x] HR-D1 tool: both, keep the winner
- [x] HR-D2 install: local embedded package folder, untracked
- [x] HR-D3 target: editor tools
- [ ] HR-D4 licence, only if Hot Reload wins and charges
- [ ] HR-D5 Unity Auto Refresh: tool-managed (recommended) or Unity's
- [ ] HR-D6 uninstall at Unity 7 (recommended yes)
- [ ] §5 toolkit seam copy: decided at build time from HR0
