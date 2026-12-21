# Alpha 6.7.4 · Seasonal surfaces and movement

Private Windows x64 preview built from [5d1f30dd](https://github.com/DB345/sharrum/commit/5d1f30dda540c1924cbd1b35ef522112e1d484c2) on chatgpt/alpha-6.7.1-models-and-borders. Compare with [6.7.3](ART_REVIEW_6_7_3.md). No simulation, command, scenario, save or network changes. The subsequent benchmark and UI probes run only in test jobs.

## What to look for

- Choose a land formation and open the 3D inspector. Painted surfaces have rubbed edges, scuffs and grime lower on the hull. Optical glass catches the sky and metallic parts have a sharper response than rubber. Snow collects on ledges and shoulders. Damp fabric darkens. Puddles and tracks break up the road.
- Inspect a coastal city at day and night. Compare balcony rails, awnings, recessed windows, wet roads and broken foam beside moored vessels. Cars, beams and headlights now wrap as a group. Each ship uses one shared rocking transform. Districts are representative illustrations and local traffic is decorative.
- Toggle F7 with the normal panel open. SkyAt reads existing seasonal data. Snow cover above 0.30 takes priority over ground wetness above 0.65. Turning weather off selects the clear finish. Wet ground does not establish that rain is currently falling. The small shared map models retain a lighter treatment. Close and reopen an expanded study to refresh its selection.
- Drag in two dimensions, scroll and double-click to reset. Zooming past the old artillery threshold no longer changes the camera elevation. The expanded viewer can demonstrate activity while the campaign is paused. Use still models in F10 to stop automatic inspector movement.
- Watch the rifle and hands stabilize as the torso turns, and watch the boots, idlers, tyres and turret. The military map clock freezes on pause and keeps fractional redraw time at the 30 or 60 Hz target. Actual cadence depends on available frame time. The pose shader submits one shared set of joint transforms per active class and pose. Movement is illustrative and never determines battle outcomes.

## Measurements

[Baseline](https://github.com/DB345/sharrum/actions/runs/50698785085) and [final](https://github.com/DB345/sharrum/actions/runs/50700017452) headless Godot 4.4.1 .NET runs. The median of 12 batches of 160 moving pose updates follows one warmup batch per class. These are script evaluation and submission costs on separate runners. GPU vertex work and rendering are excluded.

| Moving class | 6.7.3 µs per update | 6.7.4 µs per update |
| --- | ---: | ---: |
| Infantry | 159.3 | 10.0 |
| Armor | 333.9 | 2.0 |
| Mechanized | 261.4 | 2.0 |
| Air defense | 142.7 | 2.2 |
| Artillery | 335.4 | 2.0 |

The [initial renderer comparison](https://github.com/DB345/sharrum/actions/runs/50699392509) showed a regression from 325.7 to 355.4 ms for five classes. Removing subpixel surface work and simplifying small round parts at map scale reduced instanced triangles across those five poses from 112,512 to 81,630. Full-size studies keep the higher detail.

[Matched rerun](https://github.com/DB345/sharrum/actions/runs/50700031377) with the 6.7.3 and final scripts and shaders in sequence on one Mesa llvmpipe runner. Each scene warms up for eight frames. The next 40 samples include pose updates, waiting for the frame and reading one viewport back. Each column lists median and p95 in milliseconds.

| Isolated scene | 6.7.3 | 6.7.4 |
| --- | ---: | ---: |
| Five moving map classes, 256 × 192 each | 322.6 / 331.8 | 142.3 / 145.9 |
| Moving armor, 680 × 344 | 210.8 / 217.6 | 225.1 / 232.0 |
| Night harbor, 680 × 344 | 185.7 / 194.1 | 199.1 / 211.3 |

This is a forced-readback software test. The map workload fell by 56% in the matched run. Both detailed views cost about 7% more. Full campaign frame times, consumer GPU behavior, memory use and loading times remain unmeasured for this pass.

## Verification

- The complete simulation suite passed 418 of 418 with no skips in 11 minutes 50 seconds on the baseline commit. No subsequent changes to simulation code or content. The Windows packaging job reran 34 targeted tests on the payload revision. All passed. The palette check covered 194 countries and 313 land pairs. The inventory found all 98 order families.
- The [rendered campaign probe](https://github.com/DB345/sharrum/actions/runs/50700141435) ran Italy at 1366 × 768. It injected Space to run and pause, toggled F7 twice while paused on 8 January, and resumed through 13 January. It checked the actual military clock after both redraws and bounded the elapsed time on resume. The release excludes the click probe.
- Godot checked all 16 model classes. Fixed camera and ground tests found 5,211 changed samples for infantry, 3,446 for armor, 2,526 for mechanized and 970 for air defense. Expanded harbor and armor tests injected a two-axis drag, wheel zoom and double-click reset. The captures include 30 inspector tests, a class gallery, army, navy, air and six capital views including a narrow layout. The study job logged a Godot EditorSettings lookup error after the headless editor import. None of the five rendered test logs reported runtime or shader errors.
- The offline comparison has eight condition pairs and 19 pairs against 6.7.3. The packaged HTML passed a scripted navigation and comparison control check. The silent 19.2-second film uses eight scripted camera passes through production scenes at 30 fps. All 72 frames in each shot are distinct. The H.264 export decoded end to end. FFmpeg added the caption strip using DejaVu Sans and Serif. These are controlled inspector studies. The campaign screenshots are separate.
- ClamAV found zero infected files among 586 scanned. ZIP integrity passed. The unsigned portable download is 173,214,696 bytes. SHA-256 is `520f4f0dc6e4f8c3369147314c0f9c1323ee731171871bfc26569ef6134f77ed`.
- All four Windows file hashes match the native runner for the client executable, pack, client assembly and host executable. All 49 packaged content files match 6.7.3. Both executables reached 1 February 1999. The entire seed 1 host report matches the previous preview apart from timing. State hash `fc0529a23f228a5e31eabac821d4f7ba`.
- Windows captured Tokyo using ANGLE on Microsoft Basic Render Driver after an OpenGL fallback warning. The virtual desktop constrained the requested 1366 × 768 window to 1028 × 749. The speed buttons and map controls were visible. Some long outliner entries still truncate. The software adapter logged 1 FPS during the smoke test. No client runtime errors were logged.

## Next playtest

1. Extract the entire ZIP into a fresh directory and run Meridian.exe. Keep a separate copy of older saves. Compare High and Ultra with several different moving formations and both expanded and closed panels. Check F3 and record the hardware and resolution.
2. Compare a wet coast, snowy inland campaign and clear region. Inspect artillery at maximum zoom. Try F7, F10 still mode and a double-click reset after tilting. Check the first and last vehicle in a street for detached lights.
3. Cross the international date line in a Pacific campaign. Pause, pan across the seam, order a move and resume. Confirm the model, counters, selection and aircraft still agree.
4. Repeat after save and load and with a resumed multiplayer host. Long observers, extended combat, hardware profiling and a multiplayer campaign remain open for this preview. Review ship and aircraft geometry separately in the next art pass.
