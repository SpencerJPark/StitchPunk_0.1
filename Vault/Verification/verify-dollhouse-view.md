---
title: Verify — Dollhouse View
status: awaiting owner play pass
created: 2026-12-11
area: Player / Presentation
---

# Verify — Dollhouse View

Spec: [DollhouseView_System.md](DollhouseView_System.md) (build log in section 8). Built 2026-12-11. Captures: `Captures/DollhouseView/`.

## Goal

With the coat open, nothing stands between the camera and the coat: props, trees and wheat on that line fade out as whole pieces and come back when the coat closes. Nothing hides in normal play.

Checked by a session through captures and entity state in `_BigWorld.unity`, with the coat opened from code. The owner has not pressed the key; every box below is still his.

## Play checks

- [ ] **Open the coat behind a gravestone** (the four crosses in `_BigWorld`, around x 3.5 to 8.3, z −7.35; stand a few metres north of them). The crosses in front of the coat fade out over a quarter second, with no outline left behind. (`03_`, `04_`, `05_`, `06_`)
- [ ] **Open it in the wheat.** Wheat between the camera and the player goes; wheat to either side stays. (`06_`)
- [ ] **Open it behind a tree.** The tree goes. (`01_` before, `02_` after)
- [ ] **Open it beside the caravan and beside the deployed workstation.** Whichever is in the way goes as one piece. Not captured by the session.
- [ ] **Close the coat.** Everything is back by the time the camera has pulled out. (`07_`)
- [ ] **Walk behind a crate, a tree and the caravan with the coat closed.** Nothing hides.
- [ ] **The fade reads right at a quarter second.** If it should be slower or faster, the number is `DollhouseViewMath.FadeSeconds`.
- [ ] **The corridor is wide enough.** Nothing is left over the edges of the coat; if something is, raise `Coat Menu Controller > View Corridor Radius Metres` on `CoatStage.prefab` (1.5 now).
- [ ] **Save with the coat open, load.** No prop is left hidden.

## Known, not faults

- The crate, fence, stone wall and workstation placeholder use the stock URP Lit material and cannot dither: they stay solid for the quarter second and then switch off. They will fade once they are on `3DShader`.
- Interiors (the front of a building going away when the player is inside) are not built; there is no enterable building yet.
