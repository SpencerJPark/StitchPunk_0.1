# Prompt: make the big world performant

Paste this into a new session with the Unity Editor open (any scene; restart the Editor first if it has been open all day).

---

Run `Assets/_Vault/Tasks/Plans/BigWorldPerformance_Run.md` from where its ledger
(`Assets/_Vault/Tasks/Plans/BigWorldPerformance_Run_Ledger.md`) says it stopped, through to its close. You are the director.

The sole goal: the 11 x 11 test world `_BigWorld` is performant, still good to look at, and zooms in and out with a clean
transition. Nothing else is in scope.

The target machine is the Switch: measure and judge on the Switch tier first. The zoomed-out view is one of the main ways the
player moves through the world, so it must look nice and run well while travelling, not only as a still. Anything too small to
see from far away should not be rendered at all, and must leave by fading, not popping.

- Read the run spec in full, then the ledger's last two entries, then section 9 of `Tasks/Plans/BigWorldTest_System.md` (the
  baseline), then in `Memories/Code/Terrain.md` the sections "Far view", "Streaming and the abstract tier", "Traps" and
  "Terrain Workbench, fourth sitting". Read `Systems_Animation.md` and `Systems_AI.md` only when the unit lever starts.
- If `Assets/Scenes/_BigWorld.unity` is missing, build it first as the run spec's section 7 says (about 40 minutes, seed 20261206).
- Follow section 2 exactly: measure before every change, counts over Editor frame time, workers for code, proof by capture
  pair and by the zoom strip, other worlds unchanged.
- Start with section 4: build the measuring harness and fill in the missing baselines. Then the levers, in the order the
  Switch-tier numbers say (the run spec expects the far-view stand-in's own look first on Switch, shadows first on PC).
- I am away. Do not stop to ask me anything. Where a decision is open, take the default in the spec, write it in the ledger as
  decided in place of an owner call, and keep going. If a lever cannot pass its proof after three honest attempts, log what
  was tried, park it, and continue with the next.
- Append to the ledger after every lever. Commit and push as each lever passes; commit by path, never `git add -A`; never add
  `_BigWorld` to git.
- Finish with the closing report in section 6: the cost table before and after, what was cut and what it saved, what looks
  different, every decision you made for me, and the list of things only my eyes can judge.
