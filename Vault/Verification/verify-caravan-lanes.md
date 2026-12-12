# Verify — Caravan Lanes

Spec: [CaravanLanes_System.md](CaravanLanes_System.md). Built 2026-12-11. Scene: `Assets/Scenes/Sandbox/TerrainWorld.unity`. Captures: `Captures/CaravanLanes/`.

Checked by a session through captures and entity state. The owner has not driven it; every box below is still his.

## Play checks

- [ ] **Two wagons pass, near view.** Stand beside the junction west of the start (around x −65, z −20) about a minute in. Opposing wagons pass without touching, each on the left of its direction of travel. (`01_`, `01b_`)
- [ ] **A wagon on a bend, near view** stays inside the road and on its side. (`02_`)
- [ ] **Near view driving reads as loose, not crazy.** A slow sideways drift of up to half a metre, no swerves, nobody in the trees.
- [ ] **Two wagons pass, fully zoomed out.** Double-size wagons pass side by side with a gap. They overhang the drawn road: that is CL-Q2. (`03_`, `03b_`)
- [ ] **Zoomed out, wagons hold their line.** Measured 0.02–0.14 m mean from the lane line over 30 s.
- [ ] **No trees or rocks within 4 m of a road edge.** (`04_`)
- [ ] **Bays sit 14 m from the road centre** and wagons pull in and out without clipping the road traffic.
- [ ] **A wagon coming into view** is already on its lane, on the ground, driver on the seat, and does not pop. (`05b_`)
- [ ] **Nothing near the start blocks a wagon.** The bandit wagon passes the start area on the main road; if it stops there it should be to fight, not because it is stuck.

## Decisions to make

- **CL-Q1** road width 10 m: keep?
- **CL-Q2** far-view road 18 m: not built (the profile field is dead). Want it? It is a change to the far-view builder.
- **CL-Q3** the 4 m verge clears every scattered feature: keep?
- **CL-Q4** rail thresholds 0.15 → 0.45 on `TravellingCaravanSettingsAuthoring`: tune by eye.
- **CL-Q5** an unseen wagon passes through anything on the road and hurts nobody: accept?
- The start area was moved off the road (caravan, gravestones, player start 7 m south; five trees and two scrap piles 9 m north). Move them where you want them.

## Known problems

See section 8 of the spec: the go-round deadlock, a wagon wedged on a static obstacle, units and the cutscene cart still standing on the road at the origin.
