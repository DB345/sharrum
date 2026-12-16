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

Zoom past 1.6× in the Political or Terrain view to see cities. Press **F6** for night view.

- **Footprints** grow with urban population. The urban share rises with development and population density. Richer cities sprawl, with fewer people per built-up km². Large cities may spill past small province outlines.
- **Industrial districts** (darker brown) scale with provincial industry.
- **Transport**: faint lines are road networks and pale gold lines are highway and rail trunks. A corridor is drawn between neighbouring cities when both have enough infrastructure.
- **Night lights**: glow size follows the footprint. Brightness per person rises with development. A national blackout darkens that nation's cities.

[Europe by day](screenshots/urban-day.jpg) · [Europe at night](screenshots/urban-night.jpg)

`UrbanView` is derived from the economy each time it changes. It consumes no randomness and adds no save data. All thresholds and colours are in the `urban` section of `content/defines.json`.
