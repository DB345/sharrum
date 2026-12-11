# Sharrum — milestone 1.2: the map on screen, first balance pass

This is the first playable shell. Godot shows the Cartographer's painted map draft 2 with the slice's 260 land provinces drawn on top, runs the C++ simulation clock from 1350 BCE, and lets you click provinces to inspect them.

```
sharrum/
  core/        engine-independent C++ simulation (tested; see core/README.md)
  extension/   Godot GDExtension wrapper: the SharrumSim class
  game/        the Godot 4.5 project (map, UI, shader, data files)
```

## Status

| Part | Status |
| --- | --- |
| Core simulation + map index | Built and tested: all 41 checks pass, including rulers, succession, AI policy and full 1350-900 BCE era runs |
| GDExtension wrapper (`extension/`) | Compiled against godot-cpp 4.5 on Linux; not yet built on Windows |
| Godot project (`game/`) | Smoke test passes on Godot 4.5; the main scene renders and plays on Linux |

Expect a small fix or two on the first build. If the compiler or Godot prints an error, paste it to the tech team.

## One-time setup (Windows)

1. Install **Godot 4.5** (standard version, not .NET) from godotengine.org.
2. Install **Visual Studio 2022 Community** with the "Desktop development with C++" workload. It includes CMake.
3. Install **Git** (git-scm.com). The build uses it to download godot-cpp automatically.

## Build and run

Open "Developer PowerShell for VS 2022" in the `sharrum` folder:

```
cmake -S extension -B build-ext
cmake --build build-ext --config Release
```

The first build takes several minutes, because it compiles Godot's C++ bindings. It writes `game/bin/sharrum.dll`.

Then open `game/project.godot` in Godot and press **Play** (F5).

Optional headless check from the `game` folder (run the import once first, or open the project in the editor once):

```
godot --headless --import
godot --headless --script res://tests/smoke_test.gd
```

## Exporting a playable build

Release exports need a second, release build of the extension (the editor uses the first):

```
cmake -S extension -B build-ext-release -DGODOTCPP_TARGET=template_release
cmake --build build-ext-release --config Release
```

Then use Godot's Project > Export (presets for Web and Linux are included; install the export templates when Godot asks). The web build and its extra steps are in `CLAUDE.md`.

## Controls

- Click or tap a province to see its population, grain, unrest and its realm's Strain.
- Drag to pan; use the mouse wheel or pinch to zoom.
- Space pauses; keys 1–3 or the buttons set the speed.
- The map-mode dropdown switches between Realms, Strain, Grain stores, Unrest and Drought.
- "Debug: drought over Anatolia" lets you watch Hatti's Strain climb.
- "Play as" hands one realm to you: set its grain tax, palace rations and famine relief with the sliders on the right. Every other realm is run by its ruler's AI.
- The chronicle (bottom left) reports successions and rulers' policy changes.

## Core tests on their own

```
cmake -S core -B build-core
cmake --build build-core --config Release
build-core/Release/sharrum_tests game/data core/tests/fixtures/provinces.rle
```

## Known limits

- The map is the Cartographer's draft 2: 260 land provinces and 26 sea zones, with coastlines from Natural Earth. Sea zones are drawn but not simulated yet (they're listed in `game/data/map/sea_zones.csv` for the naval milestone).
- Most provinces still have placeholder names ("Province 134"); only those holding a known city are named.
- Realm borders c. 1350 BCE are a first pass: Ahhiyawa, Wilusa, Seha, Arzawa, Hatti, Isuwa, Mitanni and Alashiya, with 126 provinces left to independent peoples (Kaska, Lukka, Thrace and others).
- Balance pass 1: population growth with land limits, grain spoilage, palace famine relief, and the Late Bronze Age dry period (harvests fall from about 1250 BCE, worst 1180-1050, recovered by 950). With no AI rulers yet, the do-nothing history is: calm golden age, collapse around 1180-1120 BCE that hits the palace kingdoms hardest, recovery by 900 BCE.
- Population, grain and metal numbers are still placeholders.
- Data is loaded from the project folder, which works when running from the editor. Exported builds will need the files packed differently; that comes later.
