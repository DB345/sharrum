# Ambitions

**Status: built.** Milestone 3, step 1. All numbers are in `content/ambitions.json` and `defines.json` (`ambitions`).

## How it plays

- Politics → Ambitions offers three goals that suit the nation. The player picks one. The offers change each January until then.
- Each goal lasts 12–20 years and shows its target, where the nation stands now, progress, time left and how to do it. Progress also stays at the top of the National watch list.
- **Success:** a permanent bonus, legitimacy and influence. **Failure or giving up:** legitimacy falls.
- Each later success is worth 20% less, so bonuses stay bounded. A finished goal is not offered again for 40 years.
- Ethiopia, Iran and the United States start with fixed offers. Every other nation is offered the goals that fit its biggest problems.

## Goals

"Start" is the value on the day the goal is chosen.

| Ambition | Target | Years | Permanent reward |
|---|---|---|---|
| Close the income gap | income: start × 1.45 | 20 | manufacturing +2.0%, services +2.0% |
| Build the nation | development: start × 1.2 | 20 | agriculture +2.0%, manufacturing +2.0% |
| Grow our own food | food: start × 1.15 (limit 0.95), held 3 years | 15 | agriculture +4.0%, mortality -3.0% |
| A secure sea route | sea route: reach 1, held 5 years | 15 | services +3.0%, manufacturing +1.0% |
| Lead a regional bloc | bloc: start +2 (limit 6), held 3 years | 20 | services +2.0%, stability +0.08 |
| Sound finances | debt: start × 0.7 (limit 0.5), held 4 years | 15 | tax efficiency +1.0%, services +1.0% |
| Care for every citizen | social: reach 1, held 5 years | 15 | mortality -4.0%, stability +0.08 |
| Reliable power | power: reach 1.1, held 5 years | 15 | manufacturing +2.0%, power demand -2.0% |
| A nation of science | science: start +2 | 15 | research +4.0%, tech +1.0% |
| A nation of traders | trade: start +4, held 3 years | 12 | services +3.0% |
| Years of calm | stability: reach 1.2, held 6 years | 20 | stability +0.12 |
| Hold the border | defence: start × 1.4 (limit 1.2), held 3 years | 15 | army quality +5.0%, stability +0.04 |
| Reliable friends | allies: start +1, held 3 years | 15 | stability +0.05, services +1.0% |
| Rise among the powers | rank: start × 0.95, held 2 years | 20 | research +2.0%, manufacturing +2.0% |
| Stay ahead | lead: start × 1.1, held 3 years | 20 | research +3.0%, tech +2.0% |
| Reclaim lost land | reclaim: start -1, held 2 years | 20 | stability +0.1, army quality +2.0% |
| A greater nation | land: start +4 provinces | 20 | extraction +3.0%, army quality +2.0% |
| Masters of the region | puppets: start +1 | 20 | stability +0.05, services +2.0% |
| A clean economy | transition: start +0.18 | 15 | transition +3.0%, tech +2.0% |
| Earn the people's trust | legitimacy: start +12 (limit 70), held 4 years | 15 | stability +0.08, tax efficiency +0.5% |
| Good neighbours | neighbours: start +20 (limit 10), held 4 years | 15 | services +2.0%, stability +0.05 |

## What the AI does

AI nations choose by need and then pursue the goal: they shift budgets, court the neighbours it depends on, sign access and trade treaties, seek allies, and build farms or academies.

## Rules for new goals

- The leader's temperament and dream change which goals are offered and chosen ([LEADERS.md](LEADERS.md)).
- A new kind of goal needs a measure, a need and a value text in `Ambitions.cs`, and an AI action if the AI cannot already affect it.
- The target must be out of reach on the first day and possible within the time limit.
