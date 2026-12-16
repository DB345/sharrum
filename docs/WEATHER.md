# Terrain and seasonal weather

Press **E** for terrain or **Q** for political colours over the relief. Press **F7** to hide or show the seasonal overlay. Open **Game → Map weather → Apply settings** to save your preference. Hover over a province or select it to see conditions even when the overlay is hidden.

Open **Game (F10) → Political opacity**, choose a percentage and click **Apply settings**. The default 55% lets the terrain show through. At 0% the country tint disappears while borders, labels and city markers remain. At 100% national colours dominate, with relief shading and waterways still visible.

[Winter in Europe](screenshots/political-winter.jpg) · [Summer in the Himalayas](screenshots/political-relief.jpg)

Gold rings mark capital provinces and ivory dots mark selected cities. City dots have fixed locations and sizes. Zoom in to see [urban footprints](URBAN.md) that grow with population and development.

[January in Europe](screenshots/weather-january.jpg) · [July at the same location](screenshots/weather-july.jpg) · [Great Lakes political map](screenshots/weather-lakes.jpg)

## How to read the map

- Pale snow retreats as the local temperature rises. Snow cover is an estimate of the share of a province under snow, not accumulated depth.
- Clouds, rain streaks and snow speckles change with campaign days. Zoom in to see individual marks. The seasons reverse across the equator. Forests gain amber tones in autumn.
- Weather is estimated from the date, location, elevation class, terrain, climate, coastal exposure and global warming. Monthly gameplay uses the same local weather model. Rivers and lakes provide geographic context without introducing new borders or crossings.
- Other map modes retain their original data colours. F7 also hides the monthly effects on the political and terrain views. Drought adds ochre, storm damage darkens the ground and flash flooding adds a blue wash. Permanent inundation remains visible as water. The Risk map retains its detailed hazard colours.

## Monthly gameplay

[February heating in Russia](screenshots/weather-heating.jpg) · [July Risk map](screenshots/weather-risk.jpg)

On the first day of each month the simulation samples four weekly readings from the preceding 28 days. The province panel distinguishes today's weather from the latest monthly effects. Turning off the overlay has no effect on the simulation. Press **R twice** for Risk or open **Energy → Climate** for national counts.

| Effect | Trigger and consequence | Player response |
|---|---|---|
| Drought | Two consecutive hot, dry months reduce local agricultural output by 9%. A national water crisis and local drought use the larger of the two losses. Long-term climate effects still apply. | Drought farming and desalination reduce the local loss. |
| Flash flood | Very wet, above-freezing lowlands may lose 2.5% of infrastructure. The province stays inhabited. Permanent inundation remains a separate sea-level hazard. | Improve infrastructure to rebuild. Coastal sea walls reduce damage. |
| Heating | Weekly means below −5 °C add 0.4% electricity demand per degree, capped at 12% per sample. The national result is population weighted. | Check the demand breakdown and plan generation or imports before winter. |
| Changing land cover | At least 1 °C warming above the starting climate allows dry and wet months to accumulate. Extra evaporation along existing desert edges increases with warming. At 36 net months, persistent drying can replace forests with plains or plains with desert. Wet conditions can open up tundra or desert and expand forests. Recovery to neutral restores the original cover. | Check Terrain and province details. New desert reduces harvests by 12%. Greening can raise yields by 2.5%. |
| Regional storms | A storm hits a centre and adjacent land provinces. Hurricanes originate on warm tropical or subtropical shores during cyclone season. At most one regional event occurs per month. Higher warming stages raise the odds. | Follow the alert to the hardest hit province. Sea walls limit coastal damage. |

On the Risk map pink marks hurricanes, purple regional storms, deep blue temporary floods, brown current drought and light blue permanent inundation. Other colours show underlying exposure and protection. Province detail lists overlapping impacts.

The starting values are in the climate section of `content/defines.json`. Starting terrain continues to govern movement and construction costs. The changing vegetation layer affects harvests and visible terrain.

## Rebuilding the artwork

The client embeds the prepared rasters and two shaders. No downloads are needed to play. The source is public-domain [Natural Earth](https://www.naturalearthdata.com/). To regenerate the rasters, install Python, Pillow and NumPy, then run from the repository root.

```sh
art=$(mktemp -d)
curl -fsSL https://naturalearth.s3.amazonaws.com/50m_raster/NE2_50M_SR_W.zip -o "$art/earth.zip"
unzip -q "$art/earth.zip" -d "$art"
for layer in lakes rivers_lake_centerlines; do
    curl -fsSL "https://raw.githubusercontent.com/nvkelso/natural-earth-vector/master/geojson/ne_50m_$layer.geojson" -o "$art/$layer.json"
done
python3 scripts/build_terrain.py "$art"
```

The build script reads the projection parameters from the map geometry. It projects the relief and inland water to the same Miller coordinates used by the province meshes. Small differences between the raster and political boundaries are possible along the coast.

## Verification
The combined release suite passed 327 of 328 tests. The long-term vegetation test exposed stalled desert margins. After adding evaporation along the previous month's desert boundary, all 18 focused weather and climate tests passed in Debug. The corrected release build passed all seven enforced ten-year performance budgets. Godot checks used software rendering.
