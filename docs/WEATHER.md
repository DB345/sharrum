# Terrain and seasonal weather

Press **E** for terrain or **Q** for political colours over the relief. Press **F7** to hide or show the seasonal overlay. Open **Game → Map weather → Apply settings** to save your preference. Hover over a province or select it to see conditions even when the overlay is hidden.

[January in Europe](screenshots/weather-january.jpg) · [July at the same location](screenshots/weather-july.jpg) · [Great Lakes political map](screenshots/weather-lakes.jpg)

## How to read the map

- Pale snow retreats as the local temperature rises. Snow cover is an estimate of the share of a province under snow, not accumulated depth.
- Clouds, rain streaks and snow speckles change with campaign days. Zoom in to see individual marks. The seasons reverse across the equator. Forests gain amber tones in autumn.
- Weather is estimated from the date, location, elevation class, terrain, climate, coastal exposure and global warming. This is illustrative weather. The economy, province ownership, pathfinding, climate risks and simulation RNG are unchanged. Rivers and lakes provide geographic context without introducing new borders or crossings.
- Other map modes retain their original data colours. F7 affects only seasonal tint and precipitation.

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
