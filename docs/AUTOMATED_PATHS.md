# Design: four paths at the Automated tier

**Status: built.** Milestone 2, step 4. Final numbers are in `content/automated_paths.json`; the table shows them. [Results and changes from the proposal](../reports/automated-paths-6.9.md).

## Why

About 57 nations are Automated by 2100 and 105 by 2200 (seed 1). They all play the same and their economies look the same ([evaluation](../reports/evaluation-6.9.md)). Paths therefore have to *create* differences; sorting nations by their current economy would put nearly all in one group.

## How it plays

When a nation reaches the Automated tier, it chooses a path in Politics → Path. **A nation with no path gets no bonus**, so doing nothing has a price. Paths change slowly: one switch every 20 years, with five years of no bonus in between.

| Path | Who can take it | Strength | Cost |
|---|---|---|---|
| **Resource state** | Resources at least 2% of output (9 of 55 in the 2099 check) | Manufacturing +35%, extraction +40%, resource income to the state +50% | Research −15%, technology output −3%. Income follows world prices |
| **Finance hub** | Stability at least +0.5 and debt below 80% | Services +20%, cheaper borrowing, more tax collected | Manufacturing −15%. Recessions hit twice as hard, and a default ends the path |
| **Research power** | Research budget at least 2.5% of output | Research +20%, technology output +8% | Bonus stops if the budget falls below 2.5%. Power demand +10%, more unrest from lost jobs |
| **Welfare state** | Anyone | Older people's lost output replaced at 33% instead of 25%, stability +0.5, attracts migrants | Social need +3% of output, research −5% |

If a nation stops qualifying, a two-year warning starts before the bonus ends.

## Rules for balance

- Each path should be worth about the same in total output (within 3%), so world output stays at 20–40 times 1999.
- By 2150 no path holds more than half of the path-takers, and each except Resource state holds at least 10%.
- Each path must be the best choice for at least one major nation.

## AI

The AI scores the paths it qualifies for by fit (resources, stability and debt, research budget, age of population), plus its need and a small seeded personality spread. It protects the chosen path, for example by keeping research above 2.5%, and a nation drawn to science raises its research budget before it chooses.

## Build

- **Reuse, not a new system.** Paths belong to National ideas. Their effects are multipliers of their own (`AutomatedPathDef`), because late technology bonuses add up to sums that would swallow another +20%.
- **Data:** `content/automated_paths.json` with a schema; thresholds in `defines.json`.
- **Save:** path, start date and warning date per nation. Save format 15; older saves load with no path.
- **Screen:** a Path tab with gains, costs and requirements, one alert when a choice is open, and the path in the nation card and Ledger.
- **Tests:** eligibility, effects, loss and switching, AI choice, a player with no path, save and load, and determinism.
- **Proof:** full tests, seeds 1–5 to 2050, then 10 new seeds to 2200 against the balance rules above and the Milestone 2 pass mark.

## Owner decisions (2026-12-23)

1. A nation that chooses nothing gets no bonus.
2. One switch is allowed every 20 years.
3. The fix for neglected social spending came first.
