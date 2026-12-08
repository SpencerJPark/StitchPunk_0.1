# CLAUDE.md

Before editing a folder, read its context note in `Assets/_Vault/Memories/Code/` (named after the folder). `RULES.md` = hard conventions, `Contracts.md` = cross-feature request/event index, `Gotchas.md` = silent-failure traps. Game overview and status: [`Assets/CLAUDE.md`](Assets/CLAUDE.md). Prefer the repo's `dots-*` scaffolding skills over hand-written boilerplate.

Ask follow-up questions until you are ~95% confident before making changes. After solving a non-obvious problem or adding a system/folder, update the matching `_Vault/Memories/Code/*.md` so the next session skips the rediscovery.

## Environment

- **Unity 6000.5.0f1 (6.5), DOTS:** Entities/Physics 6.5, Burst, Collections, Mathematics, Jobs; URP 17.5 (2.5D); Cinemachine 3.1, Input System 1.19, UniTask, Reflex (DI), Rive (UI). Verify real API signatures in `Library/PackageCache` before calling — there is no compiler mid-task.
- **Unity MCP is live** (`mcp__UnityMCP__*`), and only while the Editor is open.
- **Never bring Unity to the front** (hard rule, owner 2026-12-07: it interrupts their other work). Nothing needs focus: play mode, scene loads, imports, compiles (`AssetDatabase.Refresh()` through `execute_code`) and `ScreenCapture` all run unfocused. For edit-mode ticks, `delayCall`, Scene-view GUI and window repaints call `BackgroundEditorPump.KeepAwakeForMinutes(30)` through `execute_code` first; capture editor windows from behind with `Tools/devloop/unity_capture.ps1 -OutFolder <folder>`. `unity_focus.ps1` refuses without `-Force`; do not pass it.

## Commands

Editor-driven; there is no CLI build for the game.

- **Compile gate (after every `.cs` change):** `python Tools/devloop/devloop.py gate <package-or-assembly>` — offline Roslyn, no Editor needed, ~5s for one assembly and ~90s for a whole package. It harvests the compile arguments Unity already wrote, so the real Entities source generators run. Exit 0 pass, 1 errors, 2 could-not-check (`GATE STALE` means the Editor has not recompiled since a reference changed — reopen it once; never read a 2 as a pass). A subagent runs this before writing its report; it is the only gate that works inside one.
- **The gate is a floor, not the Editor pass.** It sees `error CS####` only — not Burst `BC####`, ILPostProcessing, baking or runtime. For those, and for anything in `Assets/`: save → `mcp__UnityMCP__refresh_unity` → poll `editor_state.isCompiling` until false → `mcp__UnityMCP__read_console`. Editor closed? Grep the **project-relative** `Logs/Editor.log` and confirm its mtime is newer than your edit — the `%LOCALAPPDATA%` copy is a stub that always greps clean. If it hasn't recompiled, say so and fall back to static review rather than claiming it compiles. Ignore the root `*.csproj` files; Unity regenerates them.
- **Convention lint:** `python Tools/devloop/devloop.py lint [paths]` (default: the current git diff) checks the five mechanical rules — `var`, single-letter names, `.Run()` on a job, `EnabledRef` naming, `Handles.`/`OnGUI` in a package `Editor/`. It deliberately covers nothing visual; `EditorStyleConformanceTests.cs` owns that.
- **Rebake:** authoring/baker/SO changes need a re-bake — reopen the subscene or re-enter Play mode. "Compile + rebake + play" is the standard verification pass.
- **Play-test:** user-driven. Main scene `Assets/Scenes/Game.unity`; DOTS sandbox `Assets/Scenes/SubScenes/DOTSTestScene.unity`. Anything on-screen needs the user to look or share a screenshot.
- **Tests:** EditMode fixtures in `Assets/_Scripts/Tests/`; PlayMode fixtures (need a `World`/`EntityManager`) in `Assets/_Scripts/Tests/PlayMode/` (`StitchPunk.Tests.PlayMode.asmdef`, added 2026-08-29 — mirrors `com.dotsanimationtoolkit`'s own PlayMode assembly: manual `World` + `GetOrCreateSystem<T>().Update(...)`, no scene/GameObjects needed). Run via `mcp__UnityMCP__run_tests` (poll `mcp__UnityMCP__get_test_job`). No headless CLI. Test only what actually needs testing — real logic, real invariants, real regressions. No coverage-chasing, no fixtures for trivial accessors or for Unity's own behaviour. If you cannot revert the fix and watch the test fail, delete the test.

## Subagent Delegation

- **Spawn `worker` (edits) or `verifier` (read-only checks), never `general-purpose`.** Both are Sonnet, both carry a read guard that refuses whole-file reads over 300 lines, and both have a hard turn cap (40 / 25). The cap is the budget: a task that cannot finish in 40 turns is scoped wrong, not under-resourced. Measured 2026-09-08: the median agent crosses 100k tokens at turn 32.
- **A capped agent is never resumed.** The harness result will invite you to SendMessage it to continue; do not, that grows the same context. Read its diff, then spawn a fresh `worker` with only the remaining scope.
- **Brief checklist before every spawn:** at most two files to edit, named; reading limited to named line ranges (grep the member, read 40 lines either side); the snippets it needs pasted into the brief rather than rediscovered; no Unity MCP compile or test gate inside the agent unless the gate is the task; **"run `python Tools/devloop/devloop.py gate <package>` before writing your report"** — this is what stops a broken edit surviving to the orchestrator and costing a fresh respawn; "at turn 30 stop editing and write your report"; report of 30 lines or fewer.
- **Every finished agent gets a ledger line** injected into your context by `.claude/hooks/agent_result_ledger.py` (rows in `.claude/subagent-ledger.tsv`): peak tokens, turns, guard denials, verdict. HIGH or OVER means the next brief in that family gets split further.
- **If a subagent's output needs checking, spawn a `verifier`** rather than re-deriving the work in the orchestrator's own context.

## Editor UI (hard rule)

Any editor window, panel, overlay or Scene-view tool, in a package or in `StitchPunk.Editor`, is built to `Docs/AnimationToolkit/EditorStyleGuide.md` (rules R01–R22, shadcn/ui + Blender, approved by the owner; do not re-litigate its look). A brief for UI work must (1) name the guide and the rule ids to audit, (2) require a before/after capture of every affected tab (recipe: `Memories/Code/AnimationToolkit.md`, "A session CAN see the editor UI"; repaint ~20 times before `GrabPixels`), and (3) be judged by the orchestrator reading those captures, never by a green gate. The owner should be able to do the task by pointing at the world: direct manipulation in the Scene view first, panels second, no tab that is only a form. If a task has no capture, it is not done.

## Architecture

`Assets/_Scripts/` splits into `StitchPunk.*` assemblies by folder: `Components/` (data only, no logic), `Authoring/` (MonoBehaviour + nested `Baker`, no game logic), `Data/` (SOs + blob structs), `Systems/` (all gameplay), `MonoBehaviours/` (hybrid bridge), plus `UI/ Core/ Utils/ Editor/ Tests/`. `Core/Unused/` is legacy parking — never reference it.

**Absolute rules** (full set in `RULES.md`): never `var`, never single-letter names — explicit types, names read like docs. Never `.Run()` a job — `.Schedule()` / `.ScheduleParallel()` into `state.Dependency`.

**Names are the documentation.** Be verbose when naming — a long, explicit method or field name that states exactly what it does communicates better than a short one propped up by a comment. Do not write a `<summary>` on every function; most need none, and a summary that just restates the signature is noise. Comment only what the code cannot say: a *why*, a non-obvious constraint, a silent-failure trap. One or two lines, never a multi-paragraph `<remarks>` essay. Code should read like the logic it is.

**Every group is declared in [`Assets/_Scripts/Systems/SystemGroups.cs`](Assets/_Scripts/Systems/SystemGroups.cs)** — the single ordering manifest. Place new systems with `[UpdateInGroup]`, never ad-hoc ordering, and put the file in the folder named after its group. Scene gating is group-level; do not add per-system `RequireForUpdate<GameSceneTag>`.

Sim order: `GameManager → WorldTime → Player → UtilityAI → MinionActionSelection → ActionSelection → StateMachine → Item → Movement → Buildings → Trade → PlayerResource → Combat → Health → Design → Animation`. LateSim: `Spawn → SpawnInit → Ragdoll → Sound → Despawn → Save`.

**AI is a decision/execution split:** awareness systems in `UtilityAISystemGroup` score options into a `UtilityActions` buffer → the winner is written into the `StateMachine` component → `BehaviorExecutionSystem` interprets the chosen `BehaviorSO`'s blob-baked command sequence. Read `Systems_AI.md` before touching AI.
