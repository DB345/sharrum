# Phase 17 — Strategic AI integration

## Decisions

- Implemented 17.1 through 17.5 as one milestone at the owner's request. Use one consolidated verification pass and targeted follow-ups.
- Keep domain-specific eligibility, spending caps and treaty checks. Compare utilities locally. A budget share and the value of a trade agreement use different units. Actions can coexist in the same review. The overlay shows the latest recorded choice per area, including reviews that hold an existing policy.
- Government research and election rules modify leader and faction biases. Vulnerability signals cover internal movements, strategic gaps, exhaustion and sanctions. They raise opportunity without overriding legality.
- National reviews scheduled for the next month are spread over the last seven days of the current month. No queue is needed in the save. The overlay uses a separate immutable history that resets on load.
- For the 2200 test, compare membership of the three highest-ranked nations. Reordering alone does not count. Normalize GDP, military strength, technology, population, influence and strategic status to the leader in each category before weighting. Evaluate GDP concentration at campaign end and the nation-count range at opening and every month.
- Run `SEEDS="$(seq -s ' ' 1 20)" bash scripts/observe.sh 2200-01-01`. The script caps simultaneous processes and checks all reports together.

## Verification

- The Release suite passed 310 of 311 tests on the first pass. The opening energy price check caught a 0.788 price ratio for Russia. The AI now avoids further discretionary subsidy increases when power is already below its starting price and the subsidy exceeds its starting level. All 14 energy tests then passed. A focused follow-up on strategy, conflict, sanctions and workforce passed 31 tests.
- The enforced ten-year benchmark passed all targets. The average daily tick took 1.18 ms, monthly pulse 105.33 ms and monthly snapshot 16.97 ms.
- Godot built without warnings. Checked the F8 overlay in observer mode with `--ai 183 --advance 390` at 1280×720.
