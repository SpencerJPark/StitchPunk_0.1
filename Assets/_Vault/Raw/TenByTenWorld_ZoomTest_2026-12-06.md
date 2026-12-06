# 10 x 10 world test: extreme zoom in and out, never see the edge (owner, 2026-12-06)

Owner's words, said during the Terrain Workbench run's fourth sitting:

> After we get to a good point of optimization and balancing visuals, I'd like to do a proper test on a 10X10 world, the idea
> is that the front and sides are ocean so that's what you see and the back area is the horizon. Even though they will only
> need the real info for the spaces around them, in the extreme zoom out you can see further. At no point do I want the player
> to see the edge of the world. I need it to be performant and look good, so maybe units outside the 3 by 3 fade, they use
> less animations like their faces don't need to update since they are so small, various other things should have lods and
> mips, this is the idea. Extreme zoom out and in

## What it asks for
- A 10 x 10 tile world (1 km square) as the proper test, after optimisation and look balancing are in a good place.
- Front and both sides end in ocean; the back ends in a horizon. The player never sees the edge of the world at any zoom.
- Full detail only around the player (the 3 x 3); the extreme zoom-out shows further.
- Cost falls with distance: units outside the 3 x 3 fade, and animate less (no face updates at that size); other things get
  LODs and mips.
- Both ends matter: extreme zoom out and extreme zoom in.

## What already exists that it builds on (check before speccing; names from `Memories/Code/Terrain.md`)
- Tile streaming around the focus (`TerrainStreamingSystem`, load 1 / unload 2) and the far-view stand-in (`Strategic_*`, 4 m mesh,
  dither handover, residency texture so a missing tile never shows sky).
- Units in unloaded tiles already go abstract (`AbstractTransitionSystem`): simulated cheaply, not drawn. "Fade" and "fewer
  animations" for units that ARE still visible from far is new.
- Grass thins and grows with zoom under one scaling rule; budgets per platform tier in `TerrainPlatformProfile`.
- Water bodies and ponds exist; an ocean ring and a horizon backdrop do not.

## Open questions to settle in the spec (not asked yet)
- How far the camera may pull out and tilt: that fixes how wide the ocean and how deep the horizon must be for "never see the edge".
- Whether far units are drawn at all past some distance (dots, simple cards) or fade to nothing.
- Which platform tier sets the pass mark for the test.

Not part of the Terrain Workbench run. To be planned as its own spec once that run closes.
