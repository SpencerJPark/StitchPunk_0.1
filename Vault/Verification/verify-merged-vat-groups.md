---
title: Verify Merged VAT Groups (A115)
status: awaiting play-test
created: 2026-12-07
area: Animation Toolkit
---

## Goal
Confirm the A115 build (spec: [A115_MergedVatGroupsAndRagdoll_Spec.md](A115_MergedVatGroupsAndRagdoll_Spec.md),
toolkit 0.70.0) on the test citizen: a merged citizen looks the same as a layered one, ragdolls and dies without
splitting up, and costs less. Compile, EditMode and PlayMode are green. The numbers and everything already watched
are in section 7 of the spec. This list covers what only the owner's eye or a real play session can show.

## Setup
- [ ] Open `Assets/Scenes/Sandbox/TestArea.unity` and enter Play. If the scene comes up empty right after a recompile, stop
      and enter Play again.

## Alive
- [ ] A citizen walking and idling looks the same as before the merge (garments, head, hands, feet all move).
- [ ] **Known gap: attacks.** An attack plays on the Action layer and a merged garment draws only the Base layer.
      Watch a citizen attack. If the arms do not swing, that is this gap, and it is the next fix (spec section 7,
      "Deviation recorded").
- [ ] Hit flash and wind-up tint show on the merged garments.
- [ ] Design colours on merged garments. Not seen yet: the citizen has no design colours in `TestArea`.

## Dying
- [ ] Kill one citizen. It falls as one body, the head stays attached, and nothing jumps on the first frame.
- [ ] It stops moving about four seconds after the kill and stays where it fell.
- [ ] Kill more than 32 at once. The ones over the budget play a recorded fall instead of the live ragdoll, and
      hold the last frame with the head down. Judge whether the recorded falls are good enough next to the live
      ones. They fall left or right only.
- [ ] Revive a citizen that died each way. It stands up and plays Idle again.

## Editor (Clip Editor)
- [ ] **Rigs tab, Merge groups:** Suggest groups, Add group, Add piece, and **Pick pieces in preview** (click a
      piece on the character; this click was never tried in the Editor).
- [ ] **Bake tab:** the Merge Groups card rows fit on one line each (changed after the last capture) and Bake
      works. The Deaths card regenerates the 24 clips.
- [ ] Known gap: the Bake tab's preview does not play merge groups.

## Cost (Editor numbers in spec section 7)
- [ ] The measured saving alive is 34% of animation plus transform cost at 500 citizens (same-sitting figure; 70%
      was predicted). The profiler pass in spec section 7 says why and lists what is left. The largest remaining
      cost is the citizen prefab's 12 unanimated child entities, a prefab call rather than a toolkit one.
- [ ] A 100 against 100 fight was not measured.
- [ ] No player build was made.
