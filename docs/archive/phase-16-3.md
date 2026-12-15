# Phase 16.3 — Other crises

## Decisions

- Trade partners and land neighbors approximate travel. Social spending represents healthcare capacity alongside biotech research and the vaccine platform. Affected markets increase pharmaceutical demand.
- Debt makes crashes more likely. Regional crashes share a continent, while global crashes affect all live countries.
- Hot provinces face rising water risk as warming advances. Desalination reduces risk and drought-resistant farming limits crop damage. Disputes reduce bilateral opinion so existing diplomatic rules determine escalation.
- War, collapse and flooding can trigger annual refugee movements. Hosts need a stable, controlled capital. Distance, policy and available capacity determine placement. Transfers move age cohorts and feed existing immigrant-share politics. Flood departures come from people already relocated to the capital.
- Each active emergency costs 0.4% of annual GDP at an annualized rate when relief is funded. Relief reduces eligible losses and unrest by 55%. Default suspends payments. Indebted AI countries prioritize pandemics and refugee arrivals. Players can change the policy in Budget. The climate panel, map mode and alerts belong to Phase 16.4.

## Verification

- Godot client built and launched under Xvfb. Checked the US Budget panel at 1280×720 after 40 days. Expenses scroll while totals and the relief control remain visible.
- Nine focused tests passed, including migration from a Phase 16.2 save.
- All five observer campaigns reached 2050-01-01 and passed the sanity checks. Counts cover the full campaign.

| Seed | Pandemics | Global crashes | Regional crashes | Water shortages | Refugee waves |
|---|---|---|---|---|---|
| 1 | 2 | 1 | 5 | 198 | 318 |
| 2 | 5 | 1 | 2 | 177 | 157 |
| 3 | 7 | 1 | 0 | 215 | 219 |
| 4 | 2 | 1 | 3 | 189 | 221 |
| 5 | 4 | 3 | 0 | 206 | 308 |

All 306 Release tests passed. The enforced ten-year benchmark passed every target, averaging 0.81 ms per day, 139.55 ms per monthly pulse and 17.54 ms per monthly snapshot.

## Playtest checklist
1. Open Budget (F) and hover Emergency relief. Check that peacetime months without emergencies cost nothing.
2. During an emergency, compare the remaining months in the tooltip with the monthly relief expense.
3. Toggle relief off, advance a month and check the expense disappears. Re-enable it during the same emergency.
4. Save and reload during an emergency. Check the remaining duration and relief setting.
