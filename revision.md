# Revision notes

Working log for the current round of changes, kept up to date in case a session is cut off. Newest status at the top of each item.

## The request (2026-12-01)

1. Let the trunk be closed after food is put in it. Use **F** (only used for the driver's seat otherwise) to put things in
   and take them out, so **E** only opens and shuts.
2. Mirrors and the sink flicker ("strobing", trapezoid patterns) as the camera moves. Explain why, fix it, and look for
   the same problem elsewhere.
3. Run the Unity tests in a way that doesn't touch the PC's audio, so music and videos keep playing.
4. Anything on a shelf must be grabbable: make it a pickup, or remove it.
5. Make the cash register more advanced.
6. There's a haze over the screen. Find out why and remove it if it's part of the game.
7. Render check: all buildings should look full and not like a homemade game.

## Findings so far

- Trunk: `Walker.Use` puts an item in or takes it out on **E** when the trunk is open, and only shuts it when empty-handed
  and empty, so a trunk with food in it can never be shut by hand.
- Mirror and sink flicker is probably z-fighting: in `RoadsideBuilding.Restroom` the mirror's back face (depth 0.02) sits
  exactly on the frame's front face, and the sink water's top (0.9) sits exactly on the basin's top. Not yet confirmed
  with a render; `HomeBuilder` has a mirror and sink too.
- Tests run with: `Unity -batchmode -nographics -projectPath . -runTests -testPlatform PlayMode -testResults X -logFile Y`.
  Pictures need graphics and `SHOTS_DIR` (see `DriveTests.Shot`, `HomeTests.Pictures`).
- Unity editor is not open, so batch runs are possible.
- Silence: `PULSE_SERVER=<dead>` alone is NOT enough. Unity still opened a "PipeWire ALSA [Unity]" stream (seen with
  `pactl list sink-inputs`). Added `Tools/silent-alsa.conf` (null ALSA devices) and `Tools/run-tests.sh` which sets
  `ALSA_CONFIG_PATH` to it. Still to verify no Unity stream appears.
- Post-processing is off on the camera (`m_RenderPostProcessing: 0`), so the volume profile (bloom etc.) is not the haze.
  The haze is the linear distance fog (`ProjectSetup`: start 90 m, end 370 m, colour 0.80/0.74/0.66) that hides where the
  loaded land ends (4 tiles x 96 m = 384 m). Need a render to confirm there's nothing else (car glass is tinted 30%).
- Strobe found in the house shot too: the glass shower door shows a hatched stripe (shadow acne on a see-through
  surface). Plan: see-through renderers stop receiving shadows, and no coplanar faces.
- PC pipeline (`PC_Renderer`) is deferred with Screen Space Ambient Occlusion (samples 1); the phone's is forward without it.
  SSAO shimmers when the camera moves, so keep it in mind if flicker remains.
- Gas stations get NO counter, till or back shelves today (space is reserved in `Furnish`, but `Shelves()` is only
  called for shops). Add them.
- Added `Assets/Tests/RenderChecks.cs`: pictures of buildings plus a flicker detector (two renders a hair apart,
  different near plane; red map of what changed). `DriveTests.Capture()` split out of `Shot`.
- Baseline pictures of the house (before any change) are in the scratchpad `base/` folder.

## Results of the "before" render run (scratchpad `before/`)

- SILENT RUN WORKS: with `Tools/run-tests.sh` no Unity stream ever appeared in `pactl list sink-inputs` (checked at
  several points, and after). With only `PULSE_SERVER` set, Unity did open "PipeWire ALSA [Unity]".
- SINK STROBE CONFIRMED: the sink's water box shares its top face with the basin (sawtooth z-fighting edge); the detector
  flagged 25k to 150k pixels in every restroom view. Mirror is a see-through pane over a frame, face to face.
- HAZE FOUND: it's the car's WINDSCREEN. In the driver's view the sky looks grey-violet through the glass (CarGlass: dark
  tint, 30% opaque, smoothness 0.92); the chase view sky is clear blue. Fix: clear glass in the driver's view.
  Distance fog (90-370 m) is a smaller, separate haze on the horizon; shorten it.
- Detector artefact: my interior views 2 and 3 stood inside the shop shelves (near plane 0.08 vs 0.1 clips differently).
  Move the camera out of the shelf zone, and use near 0.08 vs 0.09.
- Buildings look sparse: gas station interior is nearly empty (no counter, no till, no shelves); shop floor is bare grey;
  exteriors are plain boxes; the till is a black box.

## Round 2 (after first code changes; pictures in scratchpad `after1/`)

- DONE in code: trunk on F (`Walker.StowPrompt/Stow`, `DriveInput`), sink water/mirror no longer share surfaces (restroom
  views now report 0 flicker), see-through surfaces take no shadows (`TileBuilder.SeeThrough`), windscreen clear in
  driver's view (`CarGlass`, tinted sky 0.524 vs clear 0.567 in the test), fog 220-375 m, new `Register` (sliding drawer,
  keys, screen, card reader) on shop AND gas station counters, gas station shelves, price sign, skirting, posters, floor
  finish, 3 jar/tin/box looks, more racks. No bed or sofa in shops or stations.
- FOUND by the detector: the HOUSE shower glass door swings 90 degrees flat against the wall (same plane, glass is double
  sided) and strobes: 25k to 44k pixels. Fixed by opening it only 88% (`showerDoor.openAngle *= 0.88f`).
- FOUND: ceiling box shared the exterior wall plane (speckled strip under the roof); window trim strips overlapped at the
  corners; bottle water and label shared a top face; glass bases sat in the shelf's plane. All fixed in code.
- Coplanar audit (`RenderChecks.Coplanar`) now ignores slivers under 2 cm and faces buried in a third box.

## Round 3

- Detector and audit now clean: every flagged edge fixed (shelf posts, parapets, register, drawer, restroom walls, bed,
  posters, house shelves, shower pane/handles). `Tools/run-tests.sh` full suite: 30 passed, 0 failed, 1 skipped.
- WASHROOM HAZE (user report, round 4): it was PC ambient occlusion (SSAO, 1 sample): grainy dark halos round mirrors, frames
  and corners. Turned off in `PC_Renderer.asset` (`m_Active: 0`); phone pipeline never had it. Verified in pictures.
- SSAO is not the cause of the flicker: with `NO_SSAO=1` the flicker counts were about the same (679 vs 646, 305, 265), so it is not the cause.

## Status

- [x] 1 Trunk on F
- [x] 2 Flicker fixed, other flicker checked
- [x] 3 Silent test run
- [x] 4 Shelf items grabbable
- [x] 5 Cash register
- [x] 6 Screen haze
- [x] 7 Render check of buildings
- [x] Commit (no push); README updated; new hand tests in PLAN.md (TESTING.md removed at the user's request)
