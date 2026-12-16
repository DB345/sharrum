# Phase 19b · Map art

The [world map](../screenshots/phase19-world.jpg) uses a curated palette for 25 countries, including their occupation stripes. Other countries keep their generated colours. An ocean grid marks 15-degree intervals. Country labels anchor to owned provinces, with larger labels taking priority where they would overlap.

On the [regional map](../screenshots/phase19-europe.jpg), gold rings indicate the centres of owned capital provinces from 1.4×. Ivory dots at 2.4× and above show selected cities at fixed geographic coordinates. These points are visual references only. They do not model city populations. Other map modes omit both marker types.

[Unit badges](../screenshots/phase19-units.jpg) pair a ship, aircraft or crossed rectangle with a count. The gold dot on a ship denotes a carrier fleet. Political mode shows foreign units from 2×. Home armies move below the capital ring and their click targets follow them.

The [previous playtest checklist](phase-18-playtest.md) is archived separately.

The Godot client built without warnings. Four software-rendered checks covered the world, Europe, the US east coast and Population mode. Explicit disposal of temporary mesh wrappers eliminated shutdown leak reports in the repeat runs. All four screenshots matched their pre-cleanup renders byte for byte.

### Phase 19b
1. Compare the political world map with the closer view of Europe. Check label size and country contrast.
2. Zoom past 1.4× for capital rings and 2.4× for city dots. Switch to Population to compare.
3. Select a home army near the capital and check the highlighted counter and route.
4. Compare the ship, aircraft and land icons with their counts in Army.
