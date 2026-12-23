# Alpha 6.9: realism and playability

2026-12-23, at commit `59ae569`. Based on 15 campaigns to 2200, 3 to 2024, 14 fifty-year player experiments, and the real client run at 1600×900 with software graphics.

**Limits.** Nobody has playtested this build for this report. Frame rate and feel on a real PC are not covered. "Real" figures are approximate, from general knowledge, and were not looked up. The player experiments use two seeds, so read them as a direction, not a precise size.

## Verdict

- **Realism: good for the world as a whole, weak country by country.** World totals follow history. Most rich countries grow too fast, China too slowly, and every country starts too alike.
- **Playability: the interface works, but choices matter too little.** A player who gives no orders for 50 years does about as well as the AI. This matters more than any missing feature.

## Realism

| World, 1999 → 2023 | Real (approx.) | Game (median) |
|---|---:|---:|
| Output | ×2.0 | ×2.3 |
| Population, 2023 | 8.0 bn | 7.6 bn |
| Electricity, 2024 | 30,000 TWh | 27,900 TWh |
| Wind / solar, 2024 | 2,500 / 2,000 TWh | 5,200 / **0** TWh |
| Years of falling world output | 2 (2009, 2020) | 0 in four of five seeds |

| Output, 1999 → 2024 | Real (approx.) | Game (3 seeds) |
|---|---:|---:|
| China | ×7 | ×2.5–3.9 |
| Japan | ×1.2 | ×2.3–2.4 |
| Italy | ×1.1 | ×2.0–2.3 |
| Brazil | ×1.7 | ×3.0–3.2 |
| South Africa | ×1.7 | ×3.1–3.5 |
| United States | ×1.7 | ×1.8–2.0 |
| India, Vietnam, Ethiopia, South Korea | ×4, ×4, ×7, ×2.5 | ×4–5, ×4–5, ×6–7, ×2–2.5 |

**Works:** world output, population and electricity; India, Vietnam, Ethiopia and South Korea; 7–12 wars in the 2000s.

**Weak:**

1. **China never overtakes.** The United States leads in output in 2200 in 9 of 15 campaigns and Japan in 6. About 7 of the 1999 top ten are still there.
2. **Countries start alike.** All begin at 45% debt and +0.50 stability. Italy and Japan were above 100% debt; many states were far less stable.
3. **No shocks.** The oil price stays within about 12% of its 1999 level, and world recessions are almost absent before 2025.
4. **Automated economies are identical.** In the 2099 world checked, technology is 46–56% of output in 54 of 55 Automated nations. Resources pass 5% only in Saudi Arabia (8%) and Qatar (50%).
5. **Late energy.** In 2200 (seed 1), gas makes 75,000 TWh and fusion 83. Warming reaches 3.6 °C.
6. **Details.** Japanese and Korean leaders get Chinese-style names, and Iranian leaders Indian-style ones. US factory pay shows as $167,264 in 1999. Migration is low: the US population is flat to 2024 (really about +20%).

## Playability

**Works:** all 80-odd views opened without a crash. The map, country picker, search (Ctrl+K), tooltips and screen layout are clear. The pointer test passed 54 of 54 province clicks and every button on the first three screens; it hit my time limit before the rest.

**The main problem: doing nothing is a good strategy.** Output in 2049 compared with the AI running the same country:

| Country | No orders (seed 1, 2) | Simple growth budget (seed 1, 2) |
|---|---:|---:|
| United States | 0.99, 1.12 | 1.22, 1.37 |
| Italy | 0.98, 0.89 | 1.01, 1.04 |
| Nigeria | 0.88, 0.84 | 1.06, 0.80 |

- With no orders, debt fell to about zero in all six runs. AI debt was 68–91% of output.
- The reason: social needs rise with age, but underpaying barely hurts. Paying 23% too little costs 0.23 stability on a −3 to +3 scale and saves about 6% of output a year. Nigeria paid 38% of its need for decades and still had stability above zero in 2049, although its legitimacy fell to 13 of 100 in one of the two seeds.

**Other problems:**

1. **Decisions are frequent and tiny.** About 3.2 a year, or 640 in a campaign, from 57 stories. One repeated 34 times in 50 years. None moves more than 0.06% of output. By default each one pauses the game, which at speed 4 is about every 6 seconds. A monthly briefing window also opens over the map by default.
2. **Too many alerts.** 18–26 a year, mostly standing notices repeated: trade agreements available, concession bids, flash floods.
3. **Too much on screen for a new player.** 9 main panels, a national office with 7 tabs, 23 map modes and about 98 kinds of order.
4. **Long names are cut off** in the watch list and technology tree, and the top bar needs scrolling at 1600 pixels.

## Recommended order

1. **Make neglect cost something:** underpaid social needs should hurt growth and approval, more steeply the larger the gap. Small change; fixes the main problem.
2. **Step 4, the four Automated paths** ([design](../docs/AUTOMATED_PATHS.md)). Fixes weak point 4.
3. **Fewer, bigger decisions:** about one a year, worth 0.5–2% of output, tied to the country's situation. Leave the monthly briefing closed by default.
4. **Different starts:** real 1999 debt and stability, plus stronger catch-up for China and slower growth for rich countries.
5. **Step 6, rankings that move,** then world shocks.
6. **Quick fixes:** leader names, wage display, repeated alerts, cut-off names.
