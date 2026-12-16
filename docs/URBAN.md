# Deterrence map and urban growth

## Deterrence map mode

Press **'** (apostrophe) or click **Deter.** for the Deterrence map. Political labels no longer carry `[I]`, `[II]`, `[III]`, `[+]` or `[!]` markers.

| Icon | Meaning |
|---|---|
| Grey-blue ring with a plus | Public acquisition program in progress, with no protection yet |
| Gold disc | Tier I: minimal deterrent |
| Orange diamond | Tier II: regional deterrent |
| Red trefoil | Tier III: strategic deterrent |
| Violet warning triangle | Deterrence gap: tier kept, protection suspended |

Each nation is filled in its tier colour. Nations without a deterrent are muted. Icons keep a fixed screen size and stay visible for small states. The **Nation overview** shows the same icon above the figures. Hover over the icon or its line for an explanation plus missile defense, status and any project.

[World view](screenshots/deterrence-map.jpg) · [Nation overview](screenshots/deterrence-overview.jpg)

## Urban growth (first stage)

Cities are painted into the land surface of the Political and Terrain views as a satellite-style texture. Press **F6** to cycle night view: a live day-night line, the whole world at night, then off.

- **Spread**: each province has a built-up share from its urban population, which depends on population density and development. A metropolis larger than its own province spills into its neighbours over up to three rings. London therefore sprawls across the south-east, not a single dot. An organic noise field decides where built-up land falls inside each province, so cities grow outward with ragged edges as the share rises.
- **Texture**: up close you see a street grid that turns between neighbourhoods, with arterial roads every few blocks. Downtown blocks have dense grey and brown roofs. Suburbs have scattered houses under tree canopy, fields at the edge and occasional parks. When zoomed out, the detail fades to an even built-up tone.
- **Industry**: in provinces with high industry, some districts become yards of large pale sheds.
- **Highways**: thin grey trunk roads link neighbouring cities with good infrastructure, from 1.6× zoom.
- **Night**: land and sea darken and streets glow. Arterials and downtowns shine brightest. Brightness per person rises with development. A national blackout darkens that nation's cities.

[Central Europe](screenshots/urban-day.jpg) · [London streets](screenshots/urban-streets.jpg) · [Europe at night](screenshots/urban-night.jpg)

`UrbanView` (sim) is derived from the economy each time it changes, uses no randomness and adds no save data. `MapView.Urban.cs` spreads coverage and uploads it to a per-province texture, and `client/terrain/land.gdshader` draws the city. All thresholds are in the `urban` section of `content/defines.json`.

## War damage

Cities in contested ground burn. Occupied provinces (controller differs from owner), provinces under siege (growing with siege progress), battle sites and bombed provinces get soot-scorched blocks, flickering fires that glow at night, and smoke plumes that drift downwind over the map. Only built-up land burns, so empty occupied countryside shows just the occupation stripes. The intensity is read from the snapshot (`MilitaryWorld` and province control) and needs no sim state. Weights are `urban.war_*` in `defines.json`; plume size is `smoke_length` / `smoke_min`. Preview with `--burn PROVINCE` (repeatable).

[London burning](screenshots/war-burning.jpg) · [Occupied Eritrea](screenshots/war-occupied.jpg)

## Unit models

From 5× zoom (`client.unit_model_zoom`), armies and fleets are drawn as small animated models of their most numerous unit type instead of counters. A count tag and strength bar sit underneath, and a pennant in the side colour shows whose they are.

- **Land:** infantry, special forces, mechanized, armour, artillery and air defence.
  - *Moving:* soldiers march, wheels and tracks roll and kick up dust, guns travel with the barrel down.
  - *Idle:* soldiers stand at ease, guns and launchers are raised, radar turns.
  - *In battle:* muzzle flashes, recoil, gun smoke and missile launches.
- **Sea:** carrier, destroyer, submarine, transport and patrol boat. Moving ships push a bow wave and trail a V-shaped wake; idle ships bob in spreading ripples.
- **Air:** fighter, CAS, bomber, transport and drone, seen from above. Wings with no mission are parked on an apron beside their base. Wings on a mission circle overhead in a loose echelon (up to three aircraft) with ground shadows. Fighters and bombers trail contrails. Below them is the mission: bomb sticks and bursts for bombing and interdiction, tracer for CAS, parachuted crates for supply. In zoomed-in view, every side's wings are shown.
- **Battles:** armies in a battle are never nested. The attacking side lines up on the left facing right, the defenders on the right facing left, and shell bursts (flash, smoke, flung earth) and tracer fill the ground between. In counter view the battle keeps its red disc.
- **Front lines:** every border between provinces held by nations at war (or in a border conflict) gets a glowing red line, with small teeth from 2.5× zoom, in every map mode. Occupation moves the line. `--follow-battle` points the camera at the first live battle.
- **Trails:** a marching army leaves boot prints (foot units) or twin track marks (vehicles and guns) that fade back toward where it set out, and short dashes in its side colour run ahead to where it is going. Fleets show the same dashes ahead of the wake.
- **Explosions:** a nuclear test (flash, shock ring, fireball, a mushroom cloud with a sunlit top and a spreading base surge, about 9 s) goes off at a nation's test site when it climbs a deterrence tier. The test site is its owned province farthest from its capital. A missile arcs in and bursts on any province whose bomb damage rises; several landing together arrive as a staggered salvo. These are detected by comparing snapshots, and nothing plays on load. Fires and smoke off turns them off. The sim has no nuclear use yet (last-resort use is on the roadmap's "Later" list), so tests are the only nuclear explosions. `--nuke-test PROVINCE` and `--strike PROVINCE` loop an effect for previews.
- **Weather:** where snow lies, models stand on trampled snow with snow on helmets and roofs and flakes falling. Where the ground is soaked, rain streaks past. Ships roll much harder, with whitecaps and bow spray, in rough seas: a storm on any coast of the zone, winter gales beyond 42° latitude, or the tropical cyclone season. Hidden weather (F7) turns this off. `--unit-gallery --gallery-sky snow|rain` previews it.
- **Places:** from 0.7× the model zoom, in Political and Terrain views. Big coastal cities (`urban.port_min_population`) get a port with piers, a crane and docked ships on the coast point nearest the city. Every province basing air wings gets a runway. Every capital gets a landmark whose style follows its region: spires in northern and western Europe, columns and a dome in southern and eastern Europe, a dome and minarets from North Africa to South Asia, a pagoda in East and South-East Asia, a capitol in the Americas, and a modern tower elsewhere. Windows light up at night.
- **Stacks:** markers standing still in the same province or sea zone nest into one marker with a "+N" badge. Your own unit is shown first, then the largest. Click the stack to fan it out into a compact grid over its own spot, then click the unit you want; any other click folds it back. A stack holding your selected unit stays open, and units on the move are never hidden. Parked air wings at one base share one apron.
- Models face the way they are heading and glide smoothly between daily positions. They stop walking when the game is paused.
- All art is drawn from primitives in `client/scripts/Ui/UnitModels.cs`, with no image assets. `--unit-gallery` shows every model in every pose. The sim adds only `Lead` (the main unit or ship type) to `ArmyMarker` and `FleetMarker`.

[Unit gallery](screenshots/unit-gallery.jpg) · [On the map](screenshots/unit-map.jpg) · [Aircraft over Paris](screenshots/unit-air.jpg) · [Front line in the Horn of Africa](screenshots/war-front.jpg) · [Nuclear test](screenshots/war-nuclear-test.jpg)

## Graphics settings and performance readout

The Game menu (F10) has a Graphics section, saved with the other preferences:
- **Unit models:** counters only, still models, or animated models. Animation redraws the unit layer every frame while models are on screen.
- **Fires and smoke**
- **City texture:** streets, highways and night lights. Off shows plain terrain.
- **Readout (F3):** frame rate, frame time (and the worst frame in the last second), CPU time, simulated days per second, draw calls and memory. The text turns yellow below 50 FPS and red below 30, so a player's real hardware settles the [minimum specs](WINDOWS.md). `--perf` shows it at startup and `--menu` opens the menu.

## Live day-night line

F6 cycles through a live day-night line, full night and off. In live mode the sun stands over the longitude where it is noon in real UTC time right now, at the declination of the game's season. Land and sea darken through a soft twilight band; the shaders invert the Miller projection per pixel. City lights come on as each city passes into dusk, and the sun moves every 5 s. `--live-night --sun HOURS` fixes the hour for previews.

[Dusk over Africa and Europe](screenshots/live-night.jpg) · [Places in north-west Europe](screenshots/places.jpg) · [Units in snow and rough seas](screenshots/unit-gallery-snow.jpg)

## Intelligence map

Press `\` for the Intelligence map mode (player view, from `IntelMap` in the snapshot).

- **Province colours:**
  - Our country is blue, brighter while counterintelligence is funded.
  - Nations where we hold a network are teal, deepening with progress, and green once the network is ready.
  - The current focus is highlighted cyan.
  - Our fabricated claims are orange.
  - Nations that caught our agents (and so hold a claim on us) are red.
  - Nations whose nuclear command is disrupted are violet.
- **Overlay:**
  - Dashed spy threads arc from our capital to each network. The filled part shows progress, and light pulses run along the one being built.
  - An eye watches over every finished network.
  - A shield sits over our capital while counterintelligence runs.
  - A flickering broken ring marks disrupted command.
  - A fist with a unit count marks every insurgent (red) or separatist (orange) movement.
- **Operations:** each new covert operation flashes on its target's capital, labelled success or failure and exposed or undetected. Exposure of foreign agents flashes on our own capital. Flashes show in every map mode.
- `--spy A,B,...` builds networks in turn and `--intel-flash PROVINCE` loops a flash, for previews.

[Intelligence map](screenshots/intel-map.jpg)

## Tutorial

A ten-step tour runs on first launch and can be replayed from the Game menu (F10 → Tutorial). It covers choosing a nation, time, moving the map, map modes, the budget, armies, diplomacy and spies, and saving. A step that asks for an action (for example "press F") ticks itself off when the player does it. The control it talks about pulses with a gold outline. Finishing or skipping saves `tutorial_done` in the preferences. `--tutorial` forces the tour and `--tutorial-step N` opens it at a step. Code: `Ui/Tutorial.cs` and `Main.Tutorial.cs`.

## Sound and music

All audio is synthesised in code when the game starts (`Ui/SoundBoard.cs`), so there are no audio files to download.

- **Music:** two 32-second ambient loops built from detuned sine pads.
  - A calm major progression plays at peace.
  - A darker minor one with a low drone and a slow drum plays while the player is at war.
  - The two crossfade over six seconds. The loops are synthesised on a background thread and start when ready.
- **Effects:**
  - a soft click on every button;
  - a two-note chime for new warning alerts;
  - distant artillery when one of our battles starts;
  - a blast for missile strikes and a long rumble for nuclear tests;
  - a radio burst for covert operations.

  The same effect plays at most every 120 ms.
- **Settings:** Game menu → Music / effects (off, 25–100%), saved as `music_volume` and `effects_volume`.

[Tutorial](screenshots/tutorial.jpg)

