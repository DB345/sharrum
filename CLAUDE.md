# CLAUDE.md — Instructions for Claude Code

You are building **Project Meridian** (working title): a modern-day grand strategy game that combines Europa Universalis IV-style conquest with Hearts of Iron IV-style resource management. It covers 1999 to 2200 on a real world map, with fictional names for countries. It is single-player only.

The owner wants you to build and test every layer **without needing him**. Work autonomously and do not stop to ask questions. When something is ambiguous, pick the simplest option that keeps the game fun, record it in `docs/DECISIONS.md`, and continue.

## Read first, every session
1. `docs/PROGRESS.md`: where you left off
2. `docs/ROADMAP.md`: only the current phase (or sub-phase) and its acceptance criteria
3. `docs/GDD.md`: only the sections (§) the current phase cites. It is the source of truth for *what* to build.
4. `docs/DECISIONS.md`: owner decisions and recent choices (do not relitigate them). Older per-phase decisions are in `docs/archive/DECISIONS-to-phase-12.md`: search it for the systems you are about to touch.
5. `docs/ARCHITECTURE.md`: how the code fits together. Use `docs/CODEMAP.md` to find files.

## Keeping token use low
- **Find before you open.** Search `docs/CODEMAP.md` or use `grep -n` to locate code. Open a file only to change it or call into it, and read just the part you need. Do not explore folders file by file.
- **Never read archives whole.** `docs/archive/` holds past notes; `grep` it.
- **Use the short script output.** `scripts/test.sh` and `scripts/observe.sh` print only failures and summaries. Set `VERBOSE=1` only when the summary isn't enough to diagnose a problem, and then read the specific log in `reports/` with `grep` or `tail`, not whole.
- **Do not read raw reports.** For sanity checks, read `python3 scripts/sanity_summary.py` output. Open `reports/*.json` only for a specific figure, with a targeted query.
- **Tune with sweeps.** For balance work, use `scripts/sweep.py` with 3–5 seeds and short runs instead of editing and rerunning by hand. Use many seeds only to confirm.
- **One sub-phase per session.** When a phase lists sub-phases, finish one, commit it, update PROGRESS.md and stop. The next session starts clean.
- **Keep PROGRESS.md and DECISIONS.md short.** At the end of a phase, collapse its PROGRESS notes into one table row and move the full notes and its Claude decisions to `docs/archive/` (append to the archive files).

## Tech stack (fixed)
- **Godot 4.x (.NET edition)**, **C# / .NET 8**
- Solution layout:
  - `src/Meridian.Sim/`: pure C# class library containing ALL game logic. It has **zero Godot references**.
  - `src/Meridian.Sim.Tests/`: xUnit tests for the sim.
  - `src/Meridian.Headless/`: console app that runs the sim with no graphics (observer mode, reports, benchmarks).
  - `client/`: Godot project. It handles rendering, input and UI only, and reads sim state through a read-only view API.
  - `content/`: all data-driven content (JSON) plus `defines.json` for every tunable number.
  - `tools/`: data pipelines (e.g., the map builder).

## Hard rules
1. **No game logic in the Godot client.** The client only reads state and sends player commands (`ICommand` objects) to the sim.
2. **Every tunable number lives in `content/defines.json`** or a content file, never as a magic number in code.
3. **Determinism:** all randomness goes through the sim's seeded `Rng`. The same seed and the same commands must produce the same state hash on the same machine. Iterate over collections in a stable order (sort by ID). Do not use `Dictionary` iteration order for game outcomes.
4. **Every system ships with an AI behavior.** Computer-run nations and corporations must be able to use a feature in the same phase it is built. A feature the AI can't use is not done.
5. **Save/load must round-trip** every new piece of state, verified by a test (save → load → hash equals).
6. **Real country names only:** countries use their real 1999 names and adjectives (owner decision 2026-12-12). Every other name stays fictional: no real leaders, companies, blocs or organisations, and no real flags. Provinces, regions, sea zones, blocs, leaders and nations born after 1999 use generated names (see GDD §2), which must not equal a real country name.
7. **Placeholder art is fine.** Use flat colors, simple shapes and system fonts. Function before polish.

## Definition of done (per milestone)
- All tests pass: `scripts/test.sh` (short output; `dotnet test` works too)
- Determinism test passes (two runs, same seed → identical state hash at 1 year and 10 years)
- Save/load round-trip test passes
- Headless observer run completes without exceptions: `dotnet run --project src/Meridian.Headless -- --seed 1 --until 2050-01-01 --report reports/latest.json`
- The phase's sanity checks in ROADMAP.md pass across 5 seeds
- The performance budget holds (ROADMAP.md §Performance)
- The client builds and launches, and the new feature is visible or usable (verify with a headless screenshot under xvfb when possible)
- `docs/PROGRESS.md` is updated, and any new choices are logged in `docs/DECISIONS.md`
- `python3 scripts/codemap.py` has been rerun, and `docs/ARCHITECTURE.md` is updated if a new system or pattern was added
- Commit with a clear message: `Phase N.M: <what was built>`

## When stuck
- If a test is flaky, fix the nondeterminism. Do not retry until it passes.
- If a design detail is missing, choose the simplest fun option and log it.
- If balance is off, adjust `defines.json`, re-run the observer sanity checks, and log the change.
- If a dependency or download is blocked, document it in PROGRESS.md and continue with the next unblocked task.

## Things you cannot judge, so flag them for the owner
Whether something is *fun*, art direction and naming taste. At the end of each phase, add a "Playtest checklist" to PROGRESS.md: 3–5 specific things the owner should try by hand.

## Scheduled Meridian cloud sessions

Read docs/CLOUD.md first when running the Meridian cloud task. Its queue,
branch limits and stop conditions govern these runs. Keep all hard rules above.
