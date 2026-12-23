# Design: four paths at the Automated tier

**Status: proposal, not built.** Milestone 2, step 4. Numbers are starting points to tune.

## Why

About 57 nations are Automated by 2100 and 105 by 2200 (seed 1). They all play the same and their economies look the same ([evaluation](../reports/evaluation-6.9.md)). Paths therefore have to *create* differences; sorting nations by their current economy would put nearly all in one group.

## How it plays

When a nation reaches the Automated tier, it chooses a path in Politics → Ideas. **A nation with no path gets no bonus**, so doing nothing has a price. Paths change slowly: one switch every 20 years, with five years of no bonus in between.

| Path | Who can take it | Strength | Cost |
|---|---|---|---|
| **Resource state** | Resources at least 2% of output (9 of 55 in the 2099 check) | Extraction +40%, resource income to the state +50% | Research −15%, technology output −10%. Income follows world prices |
| **Finance hub** | Stability at least +1 and debt below 80% | Services +20%, cheaper borrowing, more tax collected | Manufacturing −15%. Recessions hit twice as hard, and a default ends the path |
| **Research power** | Research budget at least 2.5% of output | Research +20%, technology output +8% | Bonus stops if the budget falls below 2.5%. Power demand +10%, more unrest from lost jobs |
| **Welfare state** | Anyone | Older people's lost output replaced at 40% instead of 25%, stability +0.5, attracts migrants | Social need +3% of output, research −5% |

If a nation stops qualifying, a two-year warning starts before the bonus ends.

## Rules for balance

- Each path should be worth about the same in total output (within 3%), so world output stays at 20–40 times 1999.
- By 2150 no path holds more than half of the path-takers, and each except Resource state holds at least 10%.
- Each path must be the best choice for at least one major nation.

## AI

The AI scores the paths it qualifies for by fit (resources, stability and debt, research budget, age of population), plus its need and a small seeded personality spread. It protects the chosen path, for example by keeping research above 2.5%.

## Build

- **Reuse, not a new system.** Paths are a fourth choice in National ideas and use the existing effect format. New effects are needed only for resource income, borrowing cost, recession depth, replaced output and social need.
- **Data:** `content/automated_paths.json` with a schema; thresholds in `defines.json`.
- **Save:** path, start date and warning date per nation. Save format 15; older saves load with no path.
- **Screen:** a fourth row in the Ideas tab with gains, costs and requirements, one alert when a choice is open, and the path in the nation card and Ledger.
- **Tests:** eligibility, effects, loss and switching, AI choice, a player with no path, save and load, and determinism.
- **Proof:** full tests, seeds 1–5 to 2050, then 10 new seeds to 2200 against the balance rules above and the Milestone 2 pass mark.

## Decisions for the owner

1. Should a nation that chooses nothing get no bonus? Recommended: yes.
2. Should switching be allowed? Recommended: once every 20 years.
3. Should the fix for neglected social spending come first? Recommended: yes. Otherwise the Welfare state has a cost that players can ignore.
