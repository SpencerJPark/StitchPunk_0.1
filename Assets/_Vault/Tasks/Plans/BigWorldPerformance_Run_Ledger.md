# Big World performance run: ledger

Append only. One entry per lever that passes or is parked. Resume from the last two entries.
Run spec: `Tasks/Plans/BigWorldPerformance_Run.md`. Baseline: `Tasks/Plans/BigWorldTest_System.md`, section 9.

## Entry 0 (2026-12-06): run written, not started

- Owner direction recorded in the run spec, section 1: performant, still good to look at, a clean zoom transition; units fade
  when far; shadows capped; the big world is a test and stays out of git; 11 x 11 is right.
- Baseline on `_BigWorld` (seed 20261206): default zoom 77 SetPass / 341 draws / 0.79 M triangles; full zoom-out 95 to 110 /
  1,800 to 2,025 / 12 to 15 M; with sun shadows off 58 / 855 / 3.0 M.
- Not yet measured: the zoom in between, a crossing with tile loads, a crowd, the Deck and Switch tiers.
- Nothing is built. First work: section 4 (the harness and the missing baselines), then lever L1.
- Two sweeps run ahead of the run (in the run spec under L1): shadow reach 2,500 -> 1,050 m gives 14.7 -> 9.9 M triangles; cascades 4 -> 2 -> 1 give 14.7 -> 9.7 -> 8.3 M; shadows off 3.0 M. One cascade still draws about 5.3 M triangles of casters: the lever is the casters, not the map. Profile cap and cascade count were restored (2,500 m, 4).
