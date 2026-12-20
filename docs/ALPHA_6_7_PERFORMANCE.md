# Alpha 6.7 performance and reproducibility

## Same-machine comparison

The most useful render comparison is [run 50633884447](https://github.com/DB345/sharrum/actions/runs/50633884447). One AMD EPYC 9V45 runner rendered the same US campaign with a stationary camera at zoom 5, 1920×1080. All three processes used Godot 4.4.1 .NET, Xvfb, Mesa llvmpipe and dummy audio. The GPU was emulated on the CPU. These results cannot predict a consumer GPU's frame rate.

The debug survey sampled 60 consecutive frame intervals after five settling frames per mode, then read the viewport. Times below are mean / middle sample / 95th percentile in milliseconds. RSS is the Godot process working set in MiB at the end of the sample. The clock counts elapsed time between callbacks including rendering and scheduling. The run used the same fixed order once, with a separate data directory per process. Baseline is instrumented 6.6 at 338db4be. High and Low use 137aa87f, before the small front-line, hosted-history and tooltip fixes. Both use the same terrain and models as the Windows candidate.

| Version | Political ms | MiB | Terrain ms | MiB | Peak MiB |
| --- | --- | ---: | --- | ---: | ---: |
| 6.6 default | 525.78 / 526.36 / 543.99 | 1336 | 524.90 / 524.39 / 542.39 | 1355 | 1399 |
| 6.7 High | 544.65 / 542.04 / 561.51 | 1248 | 540.35 / 540.46 / 557.19 | 1266 | 1328 |
| 6.7 Low | 453.22 / 452.31 / 471.88 | 1243 | 440.00 / 435.04 / 476.34 | 1265 | 1317 |

High added 18.87 ms (+3.6%) on Political and 15.45 ms (+2.9%) on Terrain. Low saved 72.56 ms (13.8%) and 84.90 ms (16.2%) relative to baseline. High reached the frame-40 checkpoint in 27.05 s versus 30.13 s on 6.6. This includes startup and 40 rendered frames. It is not a pure asset load measurement. Low was switched at runtime and received extra settling frames, so its startup time is omitted.

## Resolution survey

[Alpha 6.6](https://github.com/DB345/sharrum/actions/runs/50582958489) and [Alpha 6.7](https://github.com/DB345/sharrum/actions/runs/50632507182) used independent workers. 6.7 here is c1749a39 with the new vegetation grid, before chart persistence. Compare spread with the paired test above. The 1440p session stopped after sampling two modes. Lower resolutions continued through the interface survey. Peak memory therefore spans different workloads.

| Width | Build | Political ms | MiB | Terrain ms | MiB | Frame 40 s | Peak MiB |
| ---: | --- | --- | ---: | --- | ---: | ---: | ---: |
| 1366 | 6.6 | 502.90 / 501.70 / 508.09 | 1339 | 494.20 / 493.56 / 499.43 | 1414 | 33.87 | 2159 |
| 1366 | 6.7 | 537.58 / 536.75 / 542.41 | 1246 | 508.45 / 508.15 / 514.75 | 1233 | 26.19 | 2053 |
| 1600 | 6.6 | 615.73 / 612.80 / 631.74 | 1335 | 607.74 / 606.21 / 625.29 | 1412 | 34.10 | 2233 |
| 1600 | 6.7 | 846.46 / 844.96 / 853.18 | 1162 | 807.86 / 805.65 / 823.28 | 1209 | 40.51 | 2107 |
| 1920 | 6.6 | 669.60 / 667.68 / 675.71 | 1333 | 640.21 / 637.55 / 653.48 | 1351 | 37.03 | 2176 |
| 1920 | 6.7 | 920.72 / 918.66 / 932.33 | 1215 | 908.02 / 905.98 / 916.05 | 1263 | 47.83 | 2157 |
| 2560 | 6.6 | 1050.19 / 1049.73 / 1057.74 | 1355 | 1035.97 / 1034.67 / 1045.37 | 1379 | 55.47 | 1429 |
| 2560 | 6.7 | 856.05 / 855.71 / 867.78 | 1320 | 844.42 / 845.68 / 853.33 | 1371 | 44.68 | 1387 |

### Cost and follow-up

The inherited relief and landform source images occupy about 5.1 and 2.0 MiB on disk. The new geographic depth and vegetation grids add 958,816 and 414,067 bytes compressed. Texture memory also includes decoded pixels, mip levels and render targets. Peak RSS includes engine, world, simulation, GUI and renderer.

The strongest performance signal is the lower cost when the reduced settings disable detail and motion together. This experiment does not isolate an individual shader. Inspect the neighboring landform samples, bicubic river reads, weather overdraw, repeated map copies and close-up animated viewports on a physical GPU. The client already uses periodic baked fields, cached shared poses, viewport filtering, instanced parts and rate-limited freight. Profile GPU time, frame pacing at 1× and 5×, dedicated VRAM, cold load and peak memory on Windows before choosing a different default.

## Headless simulation

[Ten-year timing](https://github.com/DB345/sharrum/actions/runs/50632855965) ran seed 1 for 3,653 days in 15.761 s. Daily work averaged 1.169 ms against 8 ms, monthly processing 96.9082 ms against 150 ms and year time 1.5761 s against 5 s. Regular snapshots took 0.0637 ms against 2 ms. **Monthly snapshots took 20.913 ms against 20 ms**, within the benchmark tolerance but over the nominal target. The speed-five year measurement was 3.0418 s against 60 s. This is headless timing.

Each observer reached 2050-01-01 after 18,628 days. Times are seconds on separate workers. No simulation speedup is attributed to the client. Hash comparisons use the unmodified simulation. See [regression and reports](https://github.com/DB345/sharrum/actions/runs/50585050941).

| Seed | Baseline s | Repeat s | Identical terminal hash |
| ---: | ---: | ---: | --- |
| 1 | 80.45 | 69.21 | `6b19c3459dc593dad85a3133bdec7738` |
| 2 | 78.29 | 67.16 | `a534929e4aab9de5e7202a52b92d3e29` |
| 3 | 75.30 | 66.34 | `ba397a0d3c5edffcdf7929073e9d4585` |
| 4 | 76.44 | 68.04 | `5ec12e29315d02e3488515f152de0a8a` |
| 5 | 70.93 | 61.21 | `b9046b815c0cf51fda82b4c1fd83d290` |

Two concurrent independent seed-1 processes [ran through 2200-01-01](https://github.com/DB345/sharrum/actions/runs/50632978516) in 567.23 and 542.26 seconds. Both ended after 73,414 days at `bc5d65f171a83d0d90434f111bc3f493`. This verifies repeatability of the recorded terminal states, not balance.

## Shutdown diagnostics

Earlier verbose captures retained Ogg playback objects and the Accord stream. The revised shutdown stops music and sound players, releases their streams, gives the audio mixer time to drain and handles window close. Four verbose 1600×900 detail sessions in the resolution survey no longer logged the retained-resource warning. Save/load also exposed a scene callback surviving reload. The new cleanup removed the observed disposed-object exceptions. Verify with real audio output and repeated native window closes on Windows. VSync changes were unsupported under the test display.

### Native Windows check

[Windows startup and rendering](https://github.com/DB345/sharrum/actions/runs/50634897566) ran the actual scanned executables. The bundled host advanced 31 days in 0.66 s to 1999-02-01. The client also reached February 1 after 31 ticks headlessly. A separate formation capture on the Windows virtual desktop used ANGLE over the Microsoft Basic Render Driver. The renderer reported 1 FPS at capture, a single software-rendered startup observation. The 1366×768 request produced a 1028×749 image due to the virtual desktop. The right side of the HUD is clipped there. This image is excluded from the resolution benchmark. All four Windows runtime hashes matched the downloaded package, including the client executable, resource pack, managed client assembly and host executable.
