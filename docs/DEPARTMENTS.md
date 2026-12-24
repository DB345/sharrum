# Departments

**Status: built.** Milestone 3, step 3. Code: `Affairs/Departments.cs`. Numbers: `defines.json` (`departments`).

In World (F2) → Cabinet, the player can hand over trade, energy, industry or the navy. Each minister follows one order and lists its latest acts. The player can still give orders and can take a department back at any time.

| Department | What the minister does |
|---|---|
| Trade | Signs and replaces trade agreements, opens mines |
| Energy | Subsidies, plant policy, public plants, power links |
| Industry | Industrial policy, plants |
| Navy | Builds ships, moves fleets, guards trade routes, blockades enemies |

| Order | Effect |
|---|---|
| Balanced | The same decisions an AI nation makes |
| Save money | No mines, public plants, power links or ships. Power subsidies aim for half. Firms may still build with their own money |
| Prepare for war | Strategic goods count triple, arms industries as in wartime, more spare power, a full naval budget, half the usual cash reserve |

## Rules

- Ministers use the AI's own routines, so there is no second set of decisions to maintain. AI nations always run on "Balanced".
- A minister never scraps the player's ships.
- To add a department: call `Departments.Runs` in place of the human check, and `Departments.Note` after each act.

## Measured (seed 1, 15 years, no other orders)

| | Final approval, no ministers | Final approval, four "Balanced" ministers | Alerts a month |
|---|---|---|---|
| United States | 58% | 66% | 10.3 → 8.6 |
| Iran | 5% | 62% | 11.7 → 8.6 |
| Ethiopia | 2% | 15% | 13.7 → 12.9 |

Ministers do not replace the player: Ethiopia still needs peace and a balanced budget. This is one seed, so treat approval as a rough guide.
