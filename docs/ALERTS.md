# Alerts

**Status: built.** Milestone 3, step 6. Code: `Presentation/AlertRanking.cs`. Numbers: `content/alerts.json`.

Every alert has a cost in points, from 0 to 100, and alerts are sorted by it.

- **Icon and sound now:** the five most costly alerts, if they cost at least 25 points. Offers that wait for an answer always show.
- **Monthly briefing:** everything else, listed under its section. The top bar shows how many, for example "+3".

The cost is the points in `alerts.json` plus 10 points for each percent of GDP lost in a year. The simulation measures that loss for shortages, deficits, sanctions, power subsidies and bombing, and the tooltip gives it in money.

## Rules

- Every new alert needs a rule in `alerts.json`. A test fails if one is missing.
- Use `answer` only for an offer that expires. Standing invitations must compete on cost, or they push out real danger.

## Measured (seed 1, 10 years, no orders given)

| | Icons shown | New alarm sounds a year |
|---|---|---|
| United States | 9.8 → 4.3 | 4.8 → 1.3 |
| Iran | 9.5 → 4.3 | 2.8 → 1.2 |
| Ethiopia | 13.7 → 4.9 | 3.9 → 1.5 |
