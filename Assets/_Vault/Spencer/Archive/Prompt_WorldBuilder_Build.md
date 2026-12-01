# Prompt: build the World Builder spec

Paste this into a new session.

---

Build `Assets/_Vault/Tasks/Plans/WorldBuilder_System.md`, in its build order, starting at step 1 (F1 river gap, F2 roads stop at
both banks).

Before writing code:
1. Read the spec in full, then `Assets/_Vault/Memories/Code/Terrain.md` section "World generation".
2. Ask me the open decisions for the phase you are about to start, not all of them at once. Take the default if I am away.
3. Open the reference images named in the Terrain note before any change that touches how a cliff or ramp looks.

While building:
- Work directly in the session, keep Unity open, show me captures (above and low side) after each step.
- The Edges2 cliff look is the standard. Do not restyle it.
- Commit after each numbered step with the EditMode suite green. Check `git diff --cached` before every commit: I may have
  files staged that are not yours.
- Stop for me at the handle gestures (step 3): you cannot drive Scene-view mouse input, so tell me exactly what to try.

When a step is done, tick it in the spec's Log with the commit hash and what was not verified.
