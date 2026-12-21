# Alpha 6.7.3 · Materials and motion

Private preview on `chatgpt/alpha-6.7.1-models-and-borders`. Compare with [6.7.2](ART_REVIEW_6_7_2.md) at c828c46c. Windows payload [8705cb88](https://github.com/DB345/sharrum/commit/8705cb88be7c9fb947bf6fbfd5d72529d004d6a0) changes presentation and verification only. The stable and simulation branches remain separate.

## Try it

1. In F10 select High or Ultra and animated models. Inspect a stationary army and watch the soldier breathe and look around. Order a march, resume time and inspect again. The field portrait uses the current order state. Expand takes an independent copy of the activity at that moment. Drag horizontally and use the wheel. Close and reopen to refresh. The campaign clock continues.
2. Compare wheeled and tracked units. Follow the tread around an idler. In an active battle, look for the gun recoiling down its own axis and smoke dispersing above the muzzle. The animation represents activity. Its cadence and number of flashes have no tactical meaning.
3. Open a coastal metropolis. Press F6 to compare day and night. The streets, traffic and boats are illustrative. Population, infrastructure, regional style, local light level and war damage still come from the province view.
4. Try the still model setting. Confirm the camera responds to deliberate input but automatic movement stops. Disable war effects to suppress the inspection flash and smoke.

## Artistic changes

- Ground vehicles and infantry now use different finishes for cloth, optics, paint, rubber and steel. A seamless filtered height field supplies grain, patch variation and surface relief. The shader uses rest coordinates to keep paint attached to moving parts. The same material code also covers aircraft and ships. Reflected sky and ground are approximations.
- A two-link leg solves for the knee and ankle. The foot stays level in stance and rolls through swing. Special forces stand to march. The torso and helmet have separate pivots. Boot shadows follow the animated soles. The vehicle belt follows a closed path and the barrel has its own recoil transform. Low irregular earthworks replace oversized oval props in combat.
- The district renderer separates roof courses, plaster walls, glass, tree canopies and street paving. Night scenes use individual lit rooms, moving headlamps and warm pools around lamps. Two layers of moving water detail break up reflections. Boats roll at their moorings.
- The map now refreshes each moving class and pose once per draw frame at most. Removed a second sampling limit that stepped at 14 or 24 Hz. Airframes bank and pitch together. Ship roll combines two periods and foam fades at both ends of the wake.
- The map uses the pause state in the snapshot for marching and firing instead of guessing from the last date change. The inspector eases into and out of travel, and its expanded camera holds the requested angle. The still option bypasses position interpolation so a stale map position does not linger until another redraw.
- First launch now scales the logical canvas when the OS constrains the window. The 1028 × 749 Tokyo capture shows the date, speed and bottom controls within the frame. Long outliner labels can still truncate. Prefer 1366 × 768 or larger.

## Evidence

- [Motion and regression run](https://github.com/DB345/sharrum/actions/runs/50697294860) on 72c33cc9. The complete simulation suite passed 418 of 418 tests in 11 minutes 30 seconds, with no skips. Subsequent edits affected the client, verification scripts and documentation. The simulation and content did not change.
- [Campaign and gallery captures](https://github.com/DB345/sharrum/actions/runs/50697624360) on b42decd1 include all 16 classes, Italy, navy, air, four capitals, Tokyo at night and a narrow first-run view. The subsequent changes affected field studies and tests. The 19-pair offline review uses this gallery and these campaign views plus the final inspector stills. Each pair uses original PNG captures. Navigation and split controls passed a Node DOM test double. Browser rendering remains unverified.
- [Final verification](https://github.com/DB345/sharrum/actions/runs/50698001734) on 8705cb88. Godot 4.4.1 .NET passed the title and illustration checks, inspector cache and toggle checks, terrain shaders, 16-class pose tests, contact material isolation and effect toggles. The study produced 18 images. Input events opened the harbor and armor dialogs, dragged by −0.228 radians and requested 1.12× zoom. The Linux software renderer warned that it could not set V-Sync.
- The silent showcase uses 576 Godot frames from the final commit with a scripted camera, representative activity inputs and FFmpeg captions in DejaVu Serif and Sans. All eight shots have 72 unique frames each. The encoded 1024 × 576 H.264 file decoded successfully at 30 fps for 19.2 seconds. Playback speed does not measure live game performance. No font files were added to the package.
- Windows passed all 34 targeted tests, the 98-family command inventory, 313 neighboring land pairs and the check for mouse-test code in the exported binary. ClamAV reported zero infected files out of 586 scanned. ZIP integrity passed again after downloading. The archive is 173,207,430 bytes, 16,617 bytes larger than 6.7.2. SHA-256 for [artifact 17395780164](https://github.com/DB345/sharrum/actions/runs/50698001734/artifacts/17395780164) is `6593aad6273444f62110b750e674a0f3b2e7d56761e1c14dd38189cdefb2c4cd`.
- Windows rendered Tokyo at 1028 × 749 using ANGLE on the Microsoft Basic Render Driver. No client errors were logged. The client and packaged host reached 1 February 1999. The seed-1 host report matches 6.7.2 in every field except wall time and timing, including state hash `fc0529a23f228a5e31eabac821d4f7ba`. All 49 content files matched 6.7.2 byte for byte. The four hashes recorded on Windows match the downloaded EXE, PCK, client DLL and host EXE.

## Cost of smoother movement

A local Godot 4.8 headless microbenchmark measured only the moving map pose function. For each class, construct one moving stage, discard one batch of 160 updates, then time 12 batches of 160 calls to `motion(t,false)` with t advancing by 1/60 second. The numbers below are the median per call, in microseconds. Both runs used an illustration preload substitute in the partial checkout. The map path never opens that illustration. These measurements exclude GPU work, C# drawing, loading and campaign simulation.

| Moving class | 6.7.2 µs | 6.7.3 µs |
| --- | ---: | ---: |
| Infantry | 49.8 | 164.3 |
| Armor | 130.1 | 326.0 |
| Mechanized | 150.7 | 259.8 |
| Air defense | 71.8 | 138.3 |
| Artillery | 121.7 | 346.8 |

The richer poses cost more CPU time, especially the tracked classes. Matching formations share a rendered pose, so their joints can move in sync. The inspector uses a separate stage. No hardware frame-rate improvement is claimed.

## Remaining work

Use the same saved game to profile CPU and GPU frame times on an ordinary PC at High and Ultra. Include multiple simultaneous battles, dense cities, a long session and the date line. Prioritize measurements of the track transforms and the cost of redrawing shared viewports. Check the switch between kneeling and walking, stationary to marching transitions and battle effects under pause. Test high UI scale, old saves and live multiplayer before considering stable promotion. The portable executable is unsigned. The presentation remains stylized, with repeated buildings, simplified anatomy and simulated reflections.
