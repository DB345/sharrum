# Phase 16.1 — Climate core

## Decisions

- The meter starts at +1°C. The model adds annual electricity emissions in Mt and manufacturing output times 0.32 Mt per billion in 1999 dollars. Each monthly pulse integrates one twelfth of that rate in Gt. Each cumulative Gt adds 0.00048°C. These are game balance assumptions.
- Stage thresholds are +1, +1.5, +2, +2.5, +3 and +4°C. Each step reduces hot-zone productivity by 1.8 percentage points, cuts arid and subtropical harvests by six points, increases northern boreal and polar harvests by seven points and discounts sea links entirely north of 66° by ten points. The ordinary trade market transmits harvest changes to food prices, shortages and unrest. Automated investment uses heat-adjusted returns and AI trading uses the revised routes.
- Every stage crossing damages coastal lowland infrastructure and industry. Monthly storm probability rises by 12 percentage points per stage. A storm removes 8% of local infrastructure and industry, subject to the development floor.
- From +3°C each exposed non-capital province has a 0.2% annual flood chance. Capitals remain habitable so every country has a domestic refuge. All three cohorts relocate together. Flooded provinces retain territorial ownership but stop producing and cannot receive development investment. International refugee waves belong to Phase 16.3.
- Energy shows the meter and damage totals. Adaptation, accords and technology responses belong to Phase 16.2. The full climate panel and risk map belong to Phase 16.4.

## Verification

- Five observer campaigns reached January 2100. Warming by seed was +2.470, +2.560, +2.483, +2.479 and +2.533°C. All five met the +2 to +3.5°C target. Storm counts were 87, 94, 84, 73 and 92. None crossed the +3°C flood threshold by 2100. Controlled high-warming tests cover flooding. The 2150 no-solution check belongs to Phase 16.2.
- The combined sanity command returned 4 because seeds 2 and 3 produced 11 new nations by 2100 against a ceiling of 10. The five counts were 10, 11, 11, 8 and 10. Other checked criteria passed. The politics threshold was unchanged.
- A real version 2 save advanced through the March 1999 pulse with 0.8405 Gt newly accumulated. The Godot 4.4.1 client built cleanly and the world meter rendered in Energy at 1280×720.
- All 289 Release tests passed. All seven enforced ten-year benchmark checks passed. Monthly pulses averaged 162.83 ms and monthly snapshots 21.95 ms, above the nominal 150 and 20 ms targets but within the 20% allowance.

## Playtest checklist
1. Open Energy (N) as a nation or observer and hover over the world CO₂ line. Compare power and industrial emissions.
2. Compare food production in hot and northern countries as warming crosses +1.5°C and +2°C. Check prices and shortage alerts in Trade.
3. Follow an Arctic trade route through a stage change. Compare it with a route farther south.
4. At +3°C and above, check the flood and relocation totals in Energy. Compare the population of an affected province with its national capital.
