# Stand-in players

**Status: built.** Milestone 3, step 5. Code: `StandIns.cs`, `StandInRun.cs`. Numbers: `defines.json` (`stand_ins`).

Four scripted players each lead the United States, Iran and Ethiopia. They use only orders a real player can give.

| Player | What it does |
|---|---|
| Passive | Nothing at all, not even answering peace offers |
| Builder | Works on "Build tall" focuses, triples development spending, cuts the army, hands energy and industry to ministers |
| Conqueror | Works on conquest focuses, saves up, builds an army and attacks the weakest land neighbour, with or without a cause |
| Trader | Signs trade agreements and treaties with the largest economies, sends envoys |

Run them with `dotnet run --project src/Meridian.Headless -c Release -- --stand-ins 1 2 3 --years 20`. Add `--enforce` to fail on a failed check. The observer workflow runs this for every release tag and manual run.

## How they are judged

The outcome is the average of national power (without unspent influence), income per head and approval, each against the best of the four players.

| Check | Fails when |
|---|---|
| `no_single_best` | One strategy comes first from all three starts by at least 0.02 |
| `passive_never_best` | Doing nothing comes first from any start |
| `no_snowball` | A conqueror multiplies its share of world GDP by more than 4 |

## Results after the conquest changes (seeds 1–3, 20 years): all three pass on every seed

| | Passive | Builder | Conqueror | Trader |
|---|---|---|---|---|
| United States | 0.74 | 0.95 | 0.80 | **0.98** |
| Iran | 0.47 | 0.92 | 0.51 | **0.94** |
| Ethiopia | 0.20 | **0.98** | 0.76 | 0.89 |

Conquest now moves land (about 50 provinces for the United States on two seeds of three) and beats doing nothing on average, but it stays the hardest path. Iran's conqueror still loses land.

## Results with national drive (seeds 1–3, 20 years): all three pass

| | Passive | Builder | Conqueror | Trader |
|---|---|---|---|---|
| United States | 0.71 | **0.97** | 0.95 | 0.96 |
| Iran | 0.58 | 0.91 | 0.53 | **0.97** |
| Ethiopia | 0.20 | **0.97** | 0.82 | 0.91 |

The first check is close: on seed 3 alone the builder wins from all three starts.

A passive United States now falls clearly behind. Building tall is as good as any strategy. Attacking without cause as Iran still fails.

## Results after Milestone 5 (seeds 1–3, 20 years): all three pass

| | Passive | Builder | Conqueror | Trader |
|---|---|---|---|---|
| United States | 0.91 | 0.95 | 0.93 | **0.96** |
| Iran | 0.62 | 0.90 | 0.59 | **0.98** |
| Ethiopia | 0.21 | **0.97** | 0.86 | 0.87 |

## Results after Milestone 3 (seeds 1–6, 20 years): all three pass

| | Passive | Builder | Conqueror | Trader |
|---|---|---|---|---|
| United States | 0.95 | 0.96 | 0.94 | **0.97** |
| Iran | 0.51 | 0.91 | 0.68 | **0.96** |
| Ethiopia | 0.24 | **0.91** | 0.82 | 0.90 |

## What this showed after Milestone 3

- **The first check passes narrowly.** It passes for every choice of three of the six seeds. If standing abroad were scored as well, the trader would win from all three starts. It is only reported, because friends already pay through trade, income and safety.
- **Conquest never pays.** The conqueror comes third or last from every start. It gains 0 to 6 provinces as the United States and up to 7 as Iran, and is then punished by wars the Council approves.
- **The United States hardly needs a player.** A passive one scores 0.95 and the best 0.97. Iran and Ethiopia collapse without one.
- **Extra development pays slowly.** Tripling it adds about 4% to American income per head in 20 years.
