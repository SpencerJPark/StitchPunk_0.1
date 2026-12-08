# Build performance test (big world)

Editor frame times swing 2x between runs and carry safety checks, so the 60 fps target is judged from a development build. You make and run the build; a session reads the file it leaves behind. No build of this world has been made yet, so a build that fails or looks wrong is itself the first finding: say what happened.

## Make the build

1. `File > Build Profiles`. Add `Assets/Scenes/_BigWorld.unity` to the scene list and put it first (the list holds only `Game.unity` today). Do not commit that change unless you want it kept.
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
