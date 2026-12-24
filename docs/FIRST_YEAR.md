# Guided first year

**Status: built.** Milestone 3, step 4. Code: `Ideas/FirstYear.cs`, `client/scripts/Main.Tutorial.cs`. Numbers: `defines.json` (`first_year`).

Tick **Guide my first year** when choosing a nation, or open it later from the Game menu. It replaces the old panel tour. The simulation picks three tasks that fit the nation:

| Task | How it is chosen | Done when |
|---|---|---|
| Sign a treaty | Landlocked: access to a neighbour's ports. Else the strongest willing neighbour as an ally, else research with the largest willing economy | Any treaty is signed |
| Fix a shortage | The worst shortage after the first month that a willing nation can supply | Imports arrive by agreement and the shortage has halved |
| Pass a test of strength | See below | See below |

| Situation | Test of strength |
|---|---|
| Already at war | End the war |
| A hostile neighbour we outmatch 1.5 to 1, with no nuclear deterrent | Win a border conflict: end it with a score of +20 or more |
| Hostile nations, but no fair fight | Impose a sanction on one |
| Nobody is hostile | Send an envoy to a large economy |

Each task gives +3 legitimacy and +10 influence. The last card asks for a first ambition, so the player always has a next goal.

## Rules

- Suggestions are renewed each month if they stop being possible. The guide ends when all three are done, or after 24 months.
- Only players have a guide. AI nations already do all three things.
- The client shows the texts and points at buttons. It decides nothing.

## Measured

A script that does only what the cards say finished every task with 12 nations on two seeds each: Ethiopia in 11 months (Eritrea takes that long to offer peace), Iran in 7, the United States in 4, the others in 2 to 5.
