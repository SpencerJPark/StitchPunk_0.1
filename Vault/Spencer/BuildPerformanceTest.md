# Build performance test (big world)

Editor frame times swing 2x between runs and carry safety checks, so the 60 fps target is judged from a development build. You make and run the build; a session reads the file it leaves behind. No build of this world has been made yet, so a build that fails or looks wrong is itself the first finding: say what happened.

## Or let it play itself

A session made the first build on 2026-12-08 at `C:\Users\spenc\StitchPunkBuilds\BigWorldBench`. Started with `-benchmark` it runs the zoom, travel and crowd legs by itself (about six and a half minutes, vsync off), writes `benchmark_<date>.tsv`, screenshots and profiler captures into the same `perf` folder, and quits:

`StitchPunk.exe -benchmark -screen-width 1920 -screen-height 1080 -screen-fullscreen 0`

Add `-job-worker-count 6` to try fewer job threads. Leave the computer alone while it runs: a compile in the background made one run read 20 to 40% slower. Results of the first runs: ledger entry 17 in `Archive/Specs/BigWorldPerformance_Run_Ledger.md`.

**Close Unity before a run.** With the Editor open the machine had 0.4 GB free, and the runs made that way read one and a half to two times slower (ledger entries 17 against 19; other causes were not ruled out). Compare runs only against other runs made with Unity closed.

## After Main Thread Frame Time Phases 0 to 2 (done 2026-12-08, ledger entry 19)

A session ran these with the owner's go-ahead; kept here as the recipe for the next phase. Rebuild first, then three runs, computer left alone:

1. `StitchPunk.exe -benchmark -screen-width 1920 -screen-height 1080 -screen-fullscreen 0 -job-worker-count 6` judges Phase 2 alone, against the 6-worker column of ledger entry 17.
2. The same without `-job-worker-count` judges the worker rule: the header line should read `job workers 5 (6 fast cores by Windows efficiency class)`.
3. The same with `-job-worker-count 19`, against entry 17's 19-worker column.

The table has two new columns: `fixed_steps_per_frame` (expect about the frame time divided by 16.7) and `job_wait_ms`. A session then reads the tables and runs `ProfilerCaptureJobWaitReport.WriteReport` on the 1,000-unit capture. What each run decides: ledger entry 18.

## Make the build

1. `File > Build Profiles`. Add `Assets/Scenes/Sandbox/_BigWorld.unity` to the scene list and put it first (the list holds only `Game.unity` today). Do not commit that change unless you want it kept.
2. Tick **Development Build**. The recorder only exists in development builds.
3. Optional, for two extra columns (main thread and GPU milliseconds): `Player Settings > Other Settings > Frame Timing Stats` on.
4. Build to a folder outside the repository and run it.

## Play for about four minutes

1. Walk around on foot for a minute.
2. Zoom out to the far view and back three or four times.
3. Stay zoomed out for a minute and travel.
4. Drive the caravan up close, then zoomed out.
5. Quit the game normally (the file is also rewritten every 20 seconds, so a crash loses little).

## Then a second run for the crowd

Start the build again so the first file stays a clean no-crowd reading.

1. Press `[` once. 250 citizens appear in front of the player and a line at the bottom left shows the count and the frame time.
2. Wait about 20 seconds (the first 6 are not recorded), look at it up close and zoomed out, then press `[` again.
3. Keep going until it is clearly unplayable, or to 2,000 (eight presses). Quit normally.

The clones copy one citizen, so they share its home and walk into one tight clump. That is the hard case for movement and the easy case for drawing.

## Hand it back

The file is `%USERPROFILE%\AppData\LocalLow\DefaultCompany\StitchPunkv0\perf\frame_times_<date>.tsv`. Tell the session "build run done"; it reads the newest file there.

It holds one row per zoom band (`up_close`, `zooming`, `far_out`): frames, mean, median, 95th and 99th percentile, worst frame, and the percentage of frames that missed 60 fps and 30 fps. Under it are the 15 worst frames with the second they happened and the zoom, which is how a tile-load hitch shows up.

The crowd run writes `crowd_<date>.tsv` beside it: one row per crowd size with frames, median, 95th percentile, worst frame and the percentage of frames that missed 60 fps (`CrowdStressSpawner`).

The same recorder runs in the Editor when the debug menu toggle **Frame time record** is on (`PlayerBuildFrameTimeRecorder`).
